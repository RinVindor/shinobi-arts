using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Kirigakure no Jutsu (Concealing Mist Technique), C-rank Ninjutsu (Suiton), hand seals.
    /// Source: ND20 Redux v1.30 (Rank 4 (C), cost 4, 50 ft spread centred on you, 30 ft high,
    /// broken up faster by wind). Narutopedia "Hiding in Mist Technique": seals Ox, Snake, Ram;
    /// Byakugan users see through the mist and sensors still find their targets.
    ///
    /// A thick mist fills the area around where you stand and stays there. Everyone inside
    /// gets heavy fog on their screen (the caster less, see HiddenMistCasterFogShare), and
    /// creatures inside lose their target and can't sense anything in the mist, the same way
    /// the smoke bomb works. Wind makes it fade faster. It never changes blocks.
    ///
    /// Sync: the server works out how deep in the mist each player is and puts it on the
    /// player as a WatchedAttribute; the client turns that into an ambient fog modifier.
    /// Performance: the server tick and the client fog tick only do work while a mist exists.
    /// </summary>
    public static class HiddenMistJutsu
    {
        public const string Code = "kirigakure";
        /// <summary>WatchedAttribute on a player: how deep inside a mist they are, 0..1 (absent when outside).</summary>
        public const string StrengthAttr = "shinobiarts:mist";
        /// <summary>WatchedAttribute on a player: true when the mist they're in is their own.</summary>
        public const string OwnAttr = "shinobiarts:mistown";

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Code,
                English = "Concealing Mist Technique",
                Romaji = "Kirigakure no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Water
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Code,
                Name = "Hidden Mist",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 5,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Water
            };
        }

        public static string Improves(string code)
            => code == Code ? "lasts longer, a wider and taller mist each tier, shorter cooldown, cheaper; seals become automatic at Adept" : null;

        // ---- Numbers (current proficiency and perks) ----

        public static float Cost(ShinobiConfig cfg, Entity e)
            => cfg.HiddenMistChakraCost * ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e)
            => cfg.HiddenMistCooldown * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, Code)) * JutsuMods.CooldownMul(e, Code);

        public static float Seconds(ShinobiConfig cfg, Entity e) => cfg.HiddenMistSeconds * ProficiencySystem.Power(e, Code) * JutsuMods.DurationMul(e, Code);

        /// <summary>Mastery tiers counted for the mist's size, perk bonus tiers included.</summary>
        static int SizeTiers(Entity e) => ProficiencySystem.GetTier(e, Code) + PerkSystem.BonusTiers(e, Code);

        /// <summary>Radius in blocks: grows by HiddenMistRadiusPerTier of the base with each mastery tier (twice the base at Master by default).</summary>
        public static float Radius(ShinobiConfig cfg, Entity e) => cfg.HiddenMistRadius * (1f + cfg.HiddenMistRadiusPerTier * SizeTiers(e)) * JutsuMods.AreaMul(e, Code);

        /// <summary>Height in blocks: grows by HiddenMistHeightPerTier of the base with each mastery tier.</summary>
        public static float Height(ShinobiConfig cfg, Entity e) => Math.Max(2f, cfg.HiddenMistHeight * (1f + cfg.HiddenMistHeightPerTier * SizeTiers(e)));
    }

    /// <summary>Server: casts and runs the mist clouds. Client: draws the fog for the local player.</summary>
    public class HiddenMistSystem : ModSystem
    {
        const string HarmonyId = "shinobiarts.hiddenmist";
        const string AmbientKey = "shinobiarts-hiddenmist";

        class MistCloud
        {
            public Vec3d Center;      // at the caster's feet
            public float Radius;
            public float Height;
            public double StartMs;
            /// <summary>Lifetime left in ms at a wind of zero; wind burns it faster.</summary>
            public double LifeLeftMs;
            public double TotalMs;
            public long CasterId;
            public readonly HashSet<long> Confused = new();
        }

        static HiddenMistSystem Instance;

        ICoreServerAPI sapi;
        Harmony harmony;
        readonly List<MistCloud> clouds = new();
        readonly Dictionary<string, long> lastCastMs = new();
        readonly HashSet<long> fogged = new(); // players we've put a mist attribute on
        long tickId;
        long lastTickMs;

        ShinobiConfig Config => (sapi as ICoreAPI ?? capi).ModLoader.GetModSystem<ChakraSystem>().Config;

        public override double ExecuteOrder() => 0.1;

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            Instance = this;
            api.Event.PlayerJoin += p => ClearPlayer(p?.Entity);      // never log in to a stale fog
            api.Event.PlayerLeave += p => { if (p?.Entity != null) { ClearPlayer(p.Entity); fogged.Remove(p.Entity.EntityId); } };

            harmony = new Harmony(HarmonyId);
            var sense = AccessTools.DeclaredMethod(typeof(AiTaskBaseTargetableR), "CanSense");
            if (sense != null) harmony.Patch(sense, postfix: new HarmonyMethod(typeof(HiddenMistSystem), nameof(SensePostfixR)));
            var targetable = AccessTools.DeclaredMethod(typeof(AiTaskBaseTargetable), "IsTargetableEntity", new[] { typeof(Entity), typeof(float) });
            if (targetable != null) harmony.Patch(targetable, postfix: new HarmonyMethod(typeof(HiddenMistSystem), nameof(SensePostfixLegacy)));
            if (sense == null && targetable == null) api.Logger.Warning("[shinobiarts] Hidden Mist: could not patch creature senses; the mist will be visual only.");
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            clouds.Clear();
            if (capi != null) capi.Ambient.CurrentModifiers.Remove(AmbientKey);
            if (Instance == this) Instance = null;
        }

        public void Cast(IServerPlayer player)
        {
            var e = player.Entity;
            var cfg = Config;
            long now = sapi.World.ElapsedMilliseconds;
            bool test = TestMode.On(e);

            if (!test && lastCastMs.TryGetValue(player.PlayerUID, out long last) && now - last < HiddenMistJutsu.Cooldown(cfg, e) * 1000)
            {
                player.SendIngameError("shinobiarts-cooldown", "Hidden Mist is not ready yet.");
                return;
            }
            var chakra = sapi.ModLoader.GetModSystem<ChakraSystem>();
            if (!chakra.TrySpendExact(e, HiddenMistJutsu.Cost(cfg, e), cfg.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[player.PlayerUID] = now;
            JutsuCooldowns.Start(player, HiddenMistJutsu.Code, HiddenMistJutsu.Cooldown(cfg, e));

            double life = Math.Max(5f, HiddenMistJutsu.Seconds(cfg, e)) * 1000.0;
            var cloud = new MistCloud
            {
                Center = e.Pos.XYZ,
                Radius = Math.Max(2f, HiddenMistJutsu.Radius(cfg, e)),
                Height = HiddenMistJutsu.Height(cfg, e),
                StartMs = now,
                LifeLeftMs = life,
                TotalMs = life,
                CasterId = e.EntityId
            };
            clouds.Add(cloud);

            var c = cloud.Center;
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/extinguish"), c.X, c.Y, c.Z, null, false, 32, 1f);
            Puff(cloud, burst: true);
            if (tickId == 0) { lastTickMs = now; tickId = sapi.Event.RegisterGameTickListener(Tick, 400); }
            UpdatePlayers();

            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, HiddenMistJutsu.Code, cfg.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltCastXp);
        }

        void Tick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            double elapsed = Math.Max(0, now - lastTickMs);
            lastTickMs = now;
            var cfg = Config;

            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                var c = clouds[i];
                // Wind (0 calm .. ~1 storm) burns the mist faster: moderate wind about 2x, strong wind 3x or more.
                double wind = 0;
                try { wind = sapi.World.BlockAccessor.GetWindSpeedAt(c.Center)?.Length() ?? 0; } catch { /* no weather: calm */ }
                double burn = 1 + Math.Max(0, wind - cfg.HiddenMistCalmWind) * cfg.HiddenMistWindFade;
                c.LifeLeftMs -= elapsed * burn;
                if (c.LifeLeftMs <= 0) { clouds.RemoveAt(i); continue; }
                Puff(c, burst: false);

                // Creatures caught in the mist lose whatever they were chasing (once per cloud each).
                sapi.World.GetEntitiesAround(c.Center.AddCopy(0, c.Height / 2, 0), c.Radius, c.Height / 2 + 1, ent =>
                {
                    if (ent is EntityAgent && ent is not EntityPlayer && ent.Alive && Depth(c, ent.Pos.XYZ) > 0 && c.Confused.Add(ent.EntityId))
                    {
                        ent.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.StopTasks();
                    }
                    return false;
                });
            }

            UpdatePlayers();

            if (clouds.Count == 0 && tickId != 0)
            {
                sapi.Event.UnregisterGameTickListener(tickId);
                tickId = 0;
            }
        }

        /// <summary>How deep inside the cloud a point is: 0 outside, rising to 1 two blocks in from the edge; thins out as the mist ends.</summary>
        static float Depth(MistCloud c, Vec3d p)
        {
            double dx = p.X - c.Center.X, dz = p.Z - c.Center.Z;
            double dy = p.Y - c.Center.Y;
            if (dy < -1.5 || dy > c.Height) return 0;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (d > c.Radius) return 0;
            double edge = Math.Min(1, (c.Radius - d) / 2.0);
            double top = Math.Min(1, (c.Height - dy) / 2.0);
            // The last few seconds the mist thins away instead of vanishing at once.
            double life = Math.Min(1, c.LifeLeftMs / 4000.0);
            return (float)Math.Max(0, Math.Min(edge, top) * life);
        }

        /// <summary>Server: puts each player's mist depth on them (only when it changes noticeably).</summary>
        void UpdatePlayers()
        {
            foreach (IPlayer p in sapi.World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e == null) continue;
                float best = 0; bool own = false;
                if (e.Alive)
                {
                    var eye = e.Pos.XYZ.Add(0, e.LocalEyePos.Y, 0);
                    foreach (var c in clouds)
                    {
                        float s = Depth(c, eye);
                        if (s > best || (s > 0 && s == best && c.CasterId == e.EntityId)) { best = s; own = c.CasterId == e.EntityId; }
                    }
                }
                best = (float)Math.Round(best * 20) / 20f; // steps of 0.05, so small moves don't resend
                if (best <= 0)
                {
                    if (fogged.Remove(e.EntityId)) ClearPlayer(e);
                    continue;
                }
                fogged.Add(e.EntityId);
                var wa = e.WatchedAttributes;
                if (Math.Abs(wa.GetFloat(HiddenMistJutsu.StrengthAttr) - best) > 0.001f) wa.SetFloat(HiddenMistJutsu.StrengthAttr, best);
                if (wa.GetBool(HiddenMistJutsu.OwnAttr) != own) wa.SetBool(HiddenMistJutsu.OwnAttr, own);
            }
        }

        static void ClearPlayer(Entity e)
        {
            if (e == null) return;
            if (e.WatchedAttributes.HasAttribute(HiddenMistJutsu.StrengthAttr)) e.WatchedAttributes.RemoveAttribute(HiddenMistJutsu.StrengthAttr);
            if (e.WatchedAttributes.HasAttribute(HiddenMistJutsu.OwnAttr)) e.WatchedAttributes.RemoveAttribute(HiddenMistJutsu.OwnAttr);
        }

        void Puff(MistCloud c, bool burst)
        {
            float r = c.Radius;
            var min = c.Center.AddCopy(-r * 0.85, -0.5, -r * 0.85);
            var max = c.Center.AddCopy(r * 0.85, c.Height * 0.7, r * 0.85);
            int n = burst ? (int)Math.Min(400, 160 * r / 15f) : (int)(20 + r * 3);
            sapi.World.SpawnParticles(new SimpleParticleProperties(n, n + 10, ColorUtil.ToRgba(150, 225, 230, 235),
                min, max, new Vec3f(-0.08f, -0.02f, -0.08f), new Vec3f(0.08f, 0.04f, 0.08f),
                4.5f, -0.002f, 4f, 7f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -16f),
                WindAffected = true
            });
        }

        // ---- Creature senses (same rules as the smoke bomb) ----

        static bool InMist(Vec3d p)
        {
            var list = Instance?.clouds;
            if (list == null || list.Count == 0) return false;
            foreach (var c in list) if (Depth(c, p.AddCopy(0, 0.5, 0)) > 0) return true;
            return false;
        }

        /// <summary>Creatures can't make out anything inside the mist, and one inside it can only sense things right next to it.</summary>
        static bool BlockedByMist(Entity seer, Entity target)
        {
            if (target == null || seer is EntityPlayer) return false;
            if (InMist(target.Pos.XYZ)) return seer == null || seer.Pos.SquareDistanceTo(target.Pos) > 2.25;
            return seer != null && InMist(seer.Pos.XYZ) && seer.Pos.SquareDistanceTo(target.Pos) > 2.25;
        }

        static readonly AccessTools.FieldRef<AiTaskBaseR, EntityAgent> TaskEntityR = TryFieldRef();

        static AccessTools.FieldRef<AiTaskBaseR, EntityAgent> TryFieldRef()
        {
            try { return AccessTools.FieldRefAccess<AiTaskBaseR, EntityAgent>("entity"); }
            catch { return null; }
        }

        static void SensePostfixR(AiTaskBaseR __instance, Entity __0, ref bool __result)
        {
            if (!__result || Instance == null || Instance.clouds.Count == 0) return;
            var seer = TaskEntityR == null ? null : TaskEntityR(__instance);
            if (BlockedByMist(seer, __0)) __result = false;
        }

        static void SensePostfixLegacy(AiTaskBase __instance, Entity __0, ref bool __result)
        {
            if (!__result || Instance == null || Instance.clouds.Count == 0) return;
            if (BlockedByMist(__instance?.entity, __0)) __result = false;
        }

        // ---------------- Client ----------------

        ICoreClientAPI capi;
        AmbientModifier fog;
        float shown;        // fog strength currently drawn (eases toward the target)
        long clientTickId;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            // Cheap check: only starts the per-frame easing while there is mist to show.
            api.Event.RegisterGameTickListener(_ =>
            {
                if (clientTickId == 0 && Target() > 0) clientTickId = capi.Event.RegisterGameTickListener(FogTick, 50);
            }, 250);
        }

        /// <summary>Client: fog weight (0..1) the local player should see right now.</summary>
        float Target()
        {
            var e = capi?.World?.Player?.Entity;
            if (e == null) return 0;
            float s = e.WatchedAttributes.GetFloat(HiddenMistJutsu.StrengthAttr);
            if (s <= 0) return 0;
            var cfg = Config;
            // Canon: Byakugan sees through the mist. The caster sees further through their own.
            if (AbilitySystem.IsActive(e, VisionJutsu.Byakugan)) s *= cfg.HiddenMistByakuganFogShare;
            else if (e.WatchedAttributes.GetBool(HiddenMistJutsu.OwnAttr)) s *= cfg.HiddenMistCasterFogShare;
            return Math.Clamp(s, 0, 1);
        }

        void FogTick(float dt)
        {
            float target = Target();
            // Rolls in over about a second, clears a little slower.
            float speed = target > shown ? 1.2f : 0.8f;
            shown += Math.Clamp(target - shown, -speed * dt, speed * dt);

            var mods = capi.Ambient.CurrentModifiers;
            if (shown <= 0.001f && target <= 0)
            {
                shown = 0;
                mods.Remove(AmbientKey);
                capi.Event.UnregisterGameTickListener(clientTickId);
                clientTickId = 0;
                return;
            }

            var cfg = Config;
            if (fog == null)
            {
                fog = new AmbientModifier
                {
                    FogColor = new WeightedFloatArray(new[] { 0.78f, 0.82f, 0.85f }, 0),
                    FogDensity = new WeightedFloat(cfg.HiddenMistFogDensity, 0),
                    FogMin = new WeightedFloat(cfg.HiddenMistFogMin, 0),
                    FogBrightness = new WeightedFloat(1f, 0),
                }.EnsurePopulated();
            }
            // Blend from the normal sky toward the full mist by how deep in it (and how fogged) the player is.
            float k = Math.Clamp(shown, 0, 1);
            fog.FogDensity.Value = cfg.HiddenMistFogDensity;
            fog.FogMin.Value = cfg.HiddenMistFogMin;
            fog.FogDensity.Weight = k;
            fog.FogMin.Weight = k;
            fog.FogColor.Weight = k;
            fog.FogBrightness.Weight = k;
            if (!mods.ContainsKey(AmbientKey)) mods[AmbientKey] = fog;
        }
    }
}
