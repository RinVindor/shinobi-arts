using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server-side fighting and wandering for one NPC shinobi.
    ///
    /// The NPC steers itself (walk vector, a jump when blocked), like summons do, instead of the game's path finder:
    /// the path finder's methods differ between game 1.22 and 1.23, and fights stay short and close to the camp.
    /// Every 250 ms it picks what to do; every tick it moves.
    ///
    /// In a fight it weaves hand seals for its nature's D rank jutsu (shown above its head like a player's seals),
    /// throws kunai and shuriken from range, closes in with its weapon, drops a smoke bomb and backs off when badly
    /// hurt, and dodges one hit per fight with Kawarimi. Chunin also cast Hell Viewing on players.
    /// Genjutsu hold it the way they hold creatures (frozen, blinded, fleeing or lured).
    /// </summary>
    public class NpcBrain
    {
        enum Mode { Idle, Return, Fight, Weave, Retreat }

        const string HellViewing = Genjutsu.HellViewing;
        /// <summary>Chakra a Chunin pays for Hell Viewing and an NPC pays for Kawarimi.</summary>
        const float HellViewingCost = 8f, KawarimiCost = 5f;
        /// <summary>Kawarimi carries the NPC this many blocks away from the attacker.</summary>
        const double KawarimiDistance = 6;
        const double MeleeReach = 1.7;
        /// <summary>Hell Viewing starts within the first range and still takes hold within the second when the seals are done.</summary>
        const float HellViewingRange = 12f, HellViewingHoldRange = 16f;
        const float BoltRange = 14f, ThrowMinRange = 4f, ThrowMaxRange = 16f;

        readonly EntityShinobiNpc npc;
        readonly ICoreServerAPI sapi;
        readonly Random rand = new Random();

        Mode mode = Mode.Idle;
        Entity target;
        long nextThinkMs, nextThrowMs, nextMeleeMs, nextBoltMs, nextGenjutsuMs, swingUntilMs, retreatUntilMs, nextWanderMs;
        bool usedKawarimi, usedRetreat;
        Vec3d wanderGoal;

        // Weaving
        string weaveJutsu;
        string[] weaveSeals;
        int sealsShown;
        long nextSealMs;

        // Stuck check while walking
        double lastGoalDist = double.MaxValue;
        long progressMs;

        public NpcBrain(EntityShinobiNpc npc)
        {
            this.npc = npc;
            sapi = npc.Api as ICoreServerAPI;
        }

        NpcConfig Cfg => NpcSystem.Config;
        long Now => sapi.World.ElapsedMilliseconds;
        float MaxChakra => npc.IsChunin ? Cfg.ChuninChakra : Cfg.GeninChakra;

        /// <summary>True while a fight is on (for the camp: nobody comes back during a fight).</summary>
        public bool Fighting => target != null;

        public void Tick(float dt)
        {
            if (sapi == null) return;
            if (mode != Mode.Weave) npc.Chakra = Math.Min(MaxChakra, npc.Chakra + Cfg.ChakraRegenPerSecond * dt);
            if (swingUntilMs > 0 && Now > swingUntilMs)
            {
                swingUntilMs = 0;
                npc.ServerControls.LeftMouseDown = false;
            }

            if (HeldByGenjutsu()) return;

            if (Now >= nextThinkMs)
            {
                nextThinkMs = Now + 250;
                Think();
            }
            Act();
        }

        // ---------------- Genjutsu ----------------

        /// <summary>Applies a genjutsu holding the NPC; returns true when it can't act on its own this tick.</summary>
        bool HeldByGenjutsu()
        {
            var genjutsu = sapi.ModLoader.GetModSystem<GenjutsuSystem>();
            if (genjutsu == null || !genjutsu.CreatureState(npc, out var effect, out var fleeFrom, out var lureTo)) return false;
            switch (effect)
            {
                case GenjutsuEffect.Dread:
                    return false;
                case GenjutsuEffect.Darkness:
                case GenjutsuEffect.Ignore:
                    // Can't see anyone: no target, mill about.
                    if (mode == Mode.Weave) Fizzle();
                    target = null;
                    mode = Mode.Idle;
                    return false;
                case GenjutsuEffect.Flee:
                    if (mode == Mode.Weave) Fizzle();
                    if (fleeFrom != null) MoveAwayFrom(fleeFrom, true); else Stop();
                    return true;
                case GenjutsuEffect.Lure:
                    if (mode == Mode.Weave) Fizzle();
                    if (lureTo != null) MoveTo(lureTo.Pos.XYZ, false, 1.2); else Stop();
                    return true;
                default:
                    // Terror, Daze, Sleep, Knocked out: frozen.
                    if (mode == Mode.Weave) Fizzle();
                    Stop();
                    return true;
            }
        }

        // ---------------- Deciding ----------------

        void Think()
        {
            if (target != null && !StillValid(target)) target = null;
            if (target == null) target = FindTarget();

            if (target == null)
            {
                if (mode == Mode.Fight || mode == Mode.Retreat || mode == Mode.Weave)
                {
                    if (mode == Mode.Weave) Fizzle();
                    EndFight();
                }
                return;
            }

            if (mode == Mode.Weave || (mode == Mode.Retreat && Now < retreatUntilMs)) return;
            mode = Mode.Fight;

            double dist = npc.Pos.DistanceTo(target.Pos.XYZ);
            var health = npc.GetBehavior<EntityBehaviorHealth>();
            if (!usedRetreat && npc.SmokeBombs > 0 && health != null && health.Health < health.MaxHealth * Cfg.RetreatHealthShare)
            {
                usedRetreat = true;
                npc.SmokeBombs--;
                NinjaToolsSystem.AddSmoke(npc.Pos.XYZ.AddCopy(0, 0.5, 0));
                retreatUntilMs = Now + 5000;
                mode = Mode.Retreat;
                return;
            }

            bool sees = CanSee(target);
            if (npc.IsChunin && target is EntityPlayer && sees && Now >= nextGenjutsuMs && dist <= HellViewingRange && npc.Chakra >= HellViewingCost)
            {
                StartWeave(HellViewing);
                return;
            }

            string bolt = NpcLoadout.BoltJutsuOf(npc.Nature);
            var elemental = sapi.ModLoader.GetModSystem<ElementalJutsuSystem>();
            if (bolt != null && elemental != null && sees && Now >= nextBoltMs && dist >= 3 && dist <= BoltRange && npc.Chakra >= elemental.NpcCost(bolt))
            {
                StartWeave(bolt);
                return;
            }

            if (sees && Now >= nextThrowMs && dist >= ThrowMinRange && dist <= ThrowMaxRange && npc.Kunai + npc.Shuriken > 0)
            {
                Throw();
            }
        }

        bool StillValid(Entity e)
        {
            if (e == null || !e.Alive || e.Pos.Dimension != npc.Pos.Dimension) return false;
            if (e is EntityPlayer ep && !Hostile(ep)) return false;
            var home = npc.Home;
            if (home != null && npc.Pos.DistanceTo(home) > Cfg.LeashRange) return false;
            return npc.Pos.DistanceTo(e.Pos.XYZ) <= Cfg.AggroRange * 2;
        }

        /// <summary>Players in survival mode are fair game; creative and spectator players are left alone.</summary>
        static bool Hostile(EntityPlayer ep)
        {
            var mode = ep.Player?.WorldData?.CurrentGameMode;
            return mode == EnumGameMode.Survival || mode == EnumGameMode.Guest;
        }

        Entity FindTarget()
        {
            Entity best = null;
            double bestDist = double.MaxValue;
            foreach (var player in sapi.World.AllOnlinePlayers)
            {
                var ep = player.Entity;
                if (ep == null || !ep.Alive || ep.Pos.Dimension != npc.Pos.Dimension || !Hostile(ep)) continue;
                double range = Cfg.AggroRange * (ep.Controls.Sneak ? 0.5 : 1.0);
                double dist = npc.Pos.DistanceTo(ep.Pos.XYZ);
                if (dist > range || dist >= bestDist || !CanSee(ep)) continue;
                best = ep;
                bestDist = dist;
            }
            return best;
        }

        /// <summary>Clear line between the NPC's eyes and the target's chest, and no smoke cloud in the way.</summary>
        bool CanSee(Entity e)
        {
            if (NinjaToolsSystem.BlockedBySmoke(npc, e)) return false;
            var ba = sapi.World.BlockAccessor;
            Vec3d from = npc.Pos.XYZ.Add(npc.LocalEyePos);
            Vec3d to = e.Pos.XYZ.AddCopy(0, e.LocalEyePos.Y * 0.7, 0);
            Vec3d step = to.SubCopy(from);
            double len = step.Length();
            if (len < 1) return true;
            int steps = (int)(len * 2);
            var pos = new BlockPos(npc.Pos.Dimension);
            for (int i = 1; i < steps; i++)
            {
                double t = i / (double)steps;
                pos.Set((int)Math.Floor(from.X + step.X * t), (int)Math.Floor(from.Y + step.Y * t), (int)Math.Floor(from.Z + step.Z * t));
                var block = ba.GetBlock(pos);
                if (block != null && block.SideOpaque.Any && block.CollisionBoxes != null && block.CollisionBoxes.Length > 0) return false;
            }
            return true;
        }

        void EndFight()
        {
            target = null;
            usedKawarimi = false;
            usedRetreat = false;
            Stop();
            var home = npc.Home;
            mode = home != null && npc.Pos.DistanceTo(home) > 4 ? Mode.Return : Mode.Idle;
        }

        // ---------------- Acting ----------------

        void Act()
        {
            switch (mode)
            {
                case Mode.Fight:
                    if (target == null) { mode = Mode.Idle; return; }
                    FightStep();
                    break;
                case Mode.Weave:
                    WeaveStep();
                    break;
                case Mode.Retreat:
                    if (target == null || Now >= retreatUntilMs) { mode = target == null ? Mode.Idle : Mode.Fight; return; }
                    MoveAwayFrom(target.Pos.XYZ, true);
                    break;
                case Mode.Return:
                    var home = npc.Home;
                    if (home == null || npc.Pos.DistanceTo(home) < 3) { mode = Mode.Idle; Stop(); return; }
                    MoveTo(home, false, 2);
                    break;
                default:
                    Wander();
                    break;
            }
        }

        void FightStep()
        {
            double dist = npc.Pos.DistanceTo(target.Pos.XYZ);
            if (dist > MeleeReach)
            {
                MoveTo(target.Pos.XYZ, dist > 4, MeleeReach * 0.8);
                return;
            }
            Stop();
            Face(target.Pos.XYZ);
            if (Now < nextMeleeMs) return;
            nextMeleeMs = Now + (long)(Cfg.MeleeCooldownSeconds * 1000);
            swingUntilMs = Now + 350;
            npc.ServerControls.LeftMouseDown = true;
            float damage = npc.IsChunin ? Cfg.ChuninMeleeDamage : Cfg.GeninMeleeDamage;
            target.ReceiveDamage(new DamageSource
            {
                Source = EnumDamageSource.Entity,
                SourceEntity = npc,
                CauseEntity = npc,
                Type = EnumDamageType.PiercingAttack,
                DamageTier = npc.IsChunin ? 2 : 1,
                KnockbackStrength = KnockbackCompat.Strength(0.25f)
            }, damage);
        }

        void Wander()
        {
            var home = npc.Home;
            if (home == null) { Stop(); return; }
            if (wanderGoal == null || npc.Pos.HorDistanceTo(wanderGoal) < 1 || Now > nextWanderMs)
            {
                if (Now < nextWanderMs && wanderGoal == null) { Stop(); return; }
                if (wanderGoal != null && npc.Pos.HorDistanceTo(wanderGoal) < 1)
                {
                    // Rest a while before the next stroll.
                    wanderGoal = null;
                    nextWanderMs = Now + 6000 + rand.Next(8000);
                    Stop();
                    return;
                }
                double angle = rand.NextDouble() * GameMath.TWOPI;
                double r = rand.NextDouble() * Cfg.WanderRange;
                wanderGoal = new Vec3d(home.X + Math.Cos(angle) * r, home.Y, home.Z + Math.Sin(angle) * r);
                nextWanderMs = Now + 15000;
            }
            MoveTo(wanderGoal, false, 0.8, 0.5);
        }

        // ---------------- Ranged ----------------

        void Throw()
        {
            nextThrowMs = Now + (long)(Cfg.ThrowCooldownSeconds * 1000 * (0.8 + rand.NextDouble() * 0.4));
            bool shuriken = npc.Shuriken > 0 && (npc.Kunai == 0 || rand.NextDouble() < 0.5);
            string metal = npc.ToolMetal ?? "copper";
            var stack = NpcLoadout.Stack(npc.World, "shinobiarts:" + (shuriken ? "shuriken-" : "kunai-") + metal, 1);
            if (stack?.Collectible is not ItemNinjaTool tool) return;
            if (shuriken) npc.Shuriken--; else npc.Kunai--;

            Stop();
            AimAt(target, out float yaw, out float pitch);
            float bodyYaw = npc.Pos.Yaw;
            npc.Pos.Yaw = yaw;
            npc.Pos.Pitch = pitch;
            tool.ThrowStack(stack, npc, 0f);
            npc.Pos.Yaw = bodyYaw;
            npc.Pos.Pitch = 0;
            npc.AnimManager?.StartAnimation("throw");
            sapi.Event.RegisterCallback(_ => npc.AnimManager?.StopAnimation("throw"), 500);
        }

        /// <summary>View angles (game convention: view = (-cos p sin y, sin p, -cos p cos y)) toward the target's chest, aimed a little high for the arc.</summary>
        void AimAt(Entity e, out float yaw, out float pitch)
        {
            Vec3d dir = AimDir(e);
            double flat = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
            yaw = (float)Math.Atan2(-dir.X, -dir.Z);
            pitch = (float)Math.Atan2(dir.Y + flat * 0.04, flat);
        }

        Vec3d AimDir(Entity e)
        {
            Vec3d from = npc.Pos.XYZ.Add(npc.LocalEyePos);
            Vec3d to = e.Pos.XYZ.AddCopy(0, e.LocalEyePos.Y * 0.7, 0);
            Vec3d dir = to.SubCopy(from);
            dir.Normalize();
            return dir;
        }

        // ---------------- Weaving and casting ----------------

        void StartWeave(string jutsu)
        {
            weaveJutsu = jutsu;
            weaveSeals = JutsuCatalog.Get(jutsu)?.Seals ?? Array.Empty<string>();
            sealsShown = 0;
            nextSealMs = Now;
            mode = Mode.Weave;
            Stop();
            if (weaveSeals.Length > 0) npc.AnimManager?.StartAnimation(NinjaAnimations.SealReady);
        }

        void WeaveStep()
        {
            if (target == null || !target.Alive) { Fizzle(); return; }
            Face(target.Pos.XYZ);
            if (Now < nextSealMs) return;
            if (sealsShown < weaveSeals.Length)
            {
                sealsShown++;
                float perSeal = npc.IsChunin ? Cfg.ChuninSealSeconds : Cfg.GeninSealSeconds;
                nextSealMs = Now + (long)(perSeal * 1000);
                string anim = sealsShown % 2 == 1 ? NinjaAnimations.SealA : NinjaAnimations.SealB;
                npc.AnimManager?.StopAnimation(sealsShown % 2 == 1 ? NinjaAnimations.SealB : NinjaAnimations.SealA);
                npc.AnimManager?.StartAnimation(anim);
                ShowSeals(SealDisplay.Weaving);
                return;
            }
            Cast();
        }

        void ShowSeals(int state)
        {
            if (weaveSeals == null || weaveSeals.Length == 0) return;
            var shown = new string[sealsShown];
            Array.Copy(weaveSeals, shown, sealsShown);
            sapi.ModLoader.GetModSystem<SealDisplay>()?.ShowFor(npc, shown, weaveSeals.Length, state);
        }

        void EndWeaveAnims()
        {
            npc.AnimManager?.StopAnimation(NinjaAnimations.SealReady);
            npc.AnimManager?.StopAnimation(NinjaAnimations.SealA);
            npc.AnimManager?.StopAnimation(NinjaAnimations.SealB);
        }

        void Cast()
        {
            // Breaking the line of sight, or getting far enough away, before the last seal escapes the genjutsu.
            if (weaveJutsu == HellViewing && (npc.Pos.DistanceTo(target.Pos.XYZ) > HellViewingHoldRange || !CanSee(target)))
            {
                nextGenjutsuMs = Now + 5000;
                Fizzle();
                return;
            }
            ShowSeals(SealDisplay.Done);
            EndWeaveAnims();
            string jutsu = weaveJutsu;
            weaveJutsu = null;
            mode = Mode.Fight;
            if (jutsu == HellViewing)
            {
                nextGenjutsuMs = Now + (long)(Cfg.HellViewingCooldownSeconds * 1000);
                npc.Chakra -= HellViewingCost;
                sapi.ModLoader.GetModSystem<GenjutsuSystem>()?.ApplyEffect(target, GenjutsuEffect.Terror, Cfg.HellViewingSeconds, npc);
                return;
            }
            var elemental = sapi.ModLoader.GetModSystem<ElementalJutsuSystem>();
            if (elemental == null) return;
            npc.Chakra -= elemental.NpcCost(jutsu);
            float power = npc.IsChunin ? Cfg.ChuninJutsuPower : Cfg.GeninJutsuPower;
            elemental.NpcBolt(npc, jutsu, AimDir(target), power);
            nextBoltMs = Now + 3000 + rand.Next(3000);
        }

        void Fizzle()
        {
            if (weaveJutsu == null) return;
            ShowSeals(SealDisplay.Fizzled);
            EndWeaveAnims();
            weaveJutsu = null;
            nextBoltMs = Now + 1500;
            mode = target == null ? Mode.Idle : Mode.Fight;
        }

        // ---------------- Damage ----------------

        /// <summary>Kawarimi: once per fight, a hit may land on a log instead. Returns true when the hit is dodged.</summary>
        public bool TryDodge(DamageSource src, float damage)
        {
            if (usedKawarimi || damage < 1f || npc.Chakra < KawarimiCost) return false;
            Entity attacker = src.CauseEntity ?? src.SourceEntity;
            if (attacker == null || attacker == npc) return false;
            if (rand.NextDouble() >= Cfg.KawarimiChance) return false;
            var academy = sapi.ModLoader.GetModSystem<AcademyJutsuSystem>();
            if (academy == null) return false;
            usedKawarimi = true;
            npc.Chakra -= KawarimiCost;
            if (mode == Mode.Weave) Fizzle();
            academy.SubstituteAway(npc, attacker, KawarimiDistance);
            if (attacker.Alive && attacker != npc) target = attacker;
            return true;
        }

        public void OnHurt(DamageSource src)
        {
            Entity attacker = src.CauseEntity ?? src.SourceEntity;
            if (attacker == null || attacker == npc || !attacker.Alive) return;
            if (attacker is EntityPlayer ep && !Hostile(ep)) return;
            // Being hit breaks the concentration of a weave.
            if (mode == Mode.Weave) Fizzle();
            target = attacker;
            if (mode != Mode.Retreat) mode = Mode.Fight;
        }

        public void OnDeath()
        {
            if (mode == Mode.Weave) Fizzle();
            EndWeaveAnims();
        }

        // ---------------- Moving ----------------

        void MoveTo(Vec3d goal, bool sprint, double stopDist, double speedMul = 1.0)
        {
            double dx = goal.X - npc.Pos.X, dz = goal.Z - npc.Pos.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            if (dist <= stopDist) { Stop(); return; }
            Steer(Math.Atan2(dx, dz), sprint, speedMul);

            // No closer for 3 seconds: try a jump, then give up a wander goal.
            if (dist < lastGoalDist - 0.3) { lastGoalDist = dist; progressMs = Now; }
            else if (Now - progressMs > 3000)
            {
                progressMs = Now;
                lastGoalDist = double.MaxValue;
                if (mode == Mode.Idle) wanderGoal = null;
            }
        }

        void MoveAwayFrom(Vec3d from, bool sprint)
        {
            Steer(Math.Atan2(npc.Pos.X - from.X, npc.Pos.Z - from.Z), sprint, 1.0);
        }

        /// <summary>Turns toward the heading (radians, game body-yaw convention) and walks; jumps when blocked.</summary>
        void Steer(double heading, bool sprint, double speedMul)
        {
            float yaw = (float)heading;
            float delta = GameMath.AngleRadDistance(npc.Pos.Yaw, yaw);
            npc.Pos.Yaw += GameMath.Clamp(delta, -0.4f, 0.4f);
            npc.Pos.HeadYaw = npc.Pos.Yaw;
            double speed = Cfg.MoveSpeed * GlobalConstants.OverallSpeedMultiplier * speedMul * (sprint ? 1.6 : 1.0)
                / Math.Max(1.0, Math.Abs(delta) * 3.0);
            var controls = npc.Controls;
            controls.WalkVector.Set(Math.Sin(npc.Pos.Yaw) * speed, 0, Math.Cos(npc.Pos.Yaw) * speed);
            controls.Forward = true;
            controls.Sprint = sprint;
            controls.Jump = npc.CollidedHorizontally && npc.OnGround;
        }

        void Face(Vec3d at)
        {
            float yaw = (float)Math.Atan2(at.X - npc.Pos.X, at.Z - npc.Pos.Z);
            float delta = GameMath.AngleRadDistance(npc.Pos.Yaw, yaw);
            npc.Pos.Yaw += GameMath.Clamp(delta, -0.5f, 0.5f);
            npc.Pos.HeadYaw = npc.Pos.Yaw;
        }

        void Stop()
        {
            var controls = npc.Controls;
            controls.WalkVector.Set(0, 0, 0);
            controls.Forward = false;
            controls.Sprint = false;
            controls.Jump = false;
            lastGoalDist = double.MaxValue;
            progressMs = Now;
        }
    }
}
