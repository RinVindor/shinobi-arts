using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Doton: Dochū Engyō no Jutsu (Underground Displacement Technique), C-rank Ninjutsu, Earth, hand seals.
    /// Source: ND20 Redux v1.30 p.154 (Ninjutsu (Doton), Rank 3 (C), cost 1, personal, 1 round/level,
    /// components C, H, Mas: soften the earth and move through it at your normal speed; within 5 ft of the
    /// surface you sense creatures standing above you; sand, dirt and firm earth only; the third mastery
    /// step leaves no tunnels, the fifth lets you burrow through hard ground and rock).
    /// Narutopedia counterpart: https://naruto.fandom.com/wiki/Earth_Release:_Hiding_Like_a_Mole_Technique
    /// (Doton: Moguragakure no Jutsu, C-rank, no seals listed).
    /// Here: cast on soft ground and you sink in. Move through soil, sand and gravel (stone and ore too at
    /// Master) without breaking a single block: walk and look to steer, Space rises, Sneak sinks. Rise out
    /// of the ground, break into a cave or water, or press the key again to come up. Near the surface,
    /// creatures and players above you show as outlines.
    ///
    /// Doton: Shinjū Zanshu no Jutsu (Headhunter Technique), D-rank Ninjutsu, Earth, hand seals.
    /// Source: ND20 Redux v1.30 p.194 ("Shinjuu Zanshu no Jutsu (Inner Decapitation Technique)",
    /// Ninjutsu (Doton), Rank 2 (C), cost 4, melee, one creature, components C, H: you must be moving
    /// underground; pull the subject into the earth up to its neck; it is immobilized until it escapes
    /// three times in a row; you end up halfway out of the ground).
    /// Narutopedia: https://naruto.fandom.com/wiki/Earth_Release:_Double_Suicide_Decapitation_Technique
    /// (D-rank, no seals listed). Narutopedia's rank wins over ND20. English name is the
    /// dub's "Headhunter".
    /// Here: while burrowing beneath a creature or player standing on soft ground, cast to drag them down
    /// up to the neck. They can't move until the hold wears off (players struggle free with any jutsu key),
    /// and you pop out of the ground beside them.
    /// </summary>
    public static class EarthBurrow
    {
        public const string Burrow = "dochuu";
        public const string Headhunter = "shinjuuzanshu";

        public const string BurrowAttr = "shinobiarts:burrow";       // tree: on + the player's saved fly/noclip settings
        public const string BuriedAttr = "shinobiarts:buried";       // tree on a buried player: x, y, z, by

        public static bool Is(string code) => code == Burrow || code == Headhunter;

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Burrow,
                English = "Underground Displacement Technique",
                Romaji = "Doton: Dochū Engyō no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
            yield return new JutsuInfo
            {
                Code = Headhunter,
                English = "Headhunter Technique",
                Romaji = "Doton: Shinjū Zanshu no Jutsu",
                Rank = "D",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Burrow,
                Name = "Underground Displacement",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 5,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
            yield return new NinjaAbility
            {
                Code = Headhunter,
                Name = "Headhunter",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 2,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
        }

        public static string Improves(string code) => code switch
        {
            Burrow => "moves faster underground, lower chakra drain, passes through stone and ore at Adept, when seals also become automatic",
            Headhunter => "reaches further, holds longer, shorter cooldown, cheaper; seals become automatic at Adept",
            _ => null
        };

        static float Frac(Entity e, string code) => ProficiencySystem.GetTier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        public static bool IsBurrowing(Entity e) => e?.WatchedAttributes.GetTreeAttribute(BurrowAttr)?.GetBool("on") == true;
        public static bool IsBuried(Entity e) => e?.WatchedAttributes.GetTreeAttribute(BuriedAttr) != null;

        public static float Speed(ShinobiConfig cfg, Entity e) => cfg.BurrowSpeedAtBeginner + (cfg.BurrowSpeedAtMaster - cfg.BurrowSpeedAtBeginner) * Frac(e, Burrow);
        /// <summary>How far to the side you sense creatures above you: 5 blocks at Beginner, +1 per mastery tier by default.</summary>
        public static float SenseRange(ShinobiConfig cfg, Entity e) => cfg.BurrowSenseRange + cfg.BurrowSenseRangePerTier * ProficiencySystem.GetTier(e, Burrow);

        public static bool CanPassStone(ShinobiConfig cfg, Entity e) => ProficiencySystem.GetTier(e, Burrow) >= cfg.BurrowStoneTier;
        public static float Drain(ShinobiConfig cfg, Entity e) => cfg.BurrowChakraPerSecond * ProficiencySystem.CostMul(e, Burrow) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Reach(ShinobiConfig cfg, Entity e) => (cfg.HeadhunterReach + cfg.HeadhunterReachPerTier * ProficiencySystem.GetTier(e, Headhunter)) * JutsuMods.ReachMul(e, Headhunter);
        public static float Cost(ShinobiConfig cfg, Entity e) => cfg.HeadhunterChakraCost * ProficiencySystem.CostMul(e, Headhunter) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
        public static float Cooldown(ShinobiConfig cfg, Entity e) => cfg.HeadhunterCooldown * Math.Max(0.4f, 1f - 0.1f * ProficiencySystem.GetTier(e, Headhunter)) * JutsuMods.CooldownMul(e, Headhunter);
        public static float HoldSeconds(ShinobiConfig cfg, Entity e) => (cfg.HeadhunterHoldSeconds + cfg.HeadhunterHoldPerTier * ProficiencySystem.GetTier(e, Headhunter)) * JutsuMods.DurationMul(e, Headhunter);
        public static float PlayerHoldSeconds(ShinobiConfig cfg, Entity e) => (cfg.HeadhunterPlayerSeconds + cfg.HeadhunterPlayerPerTier * ProficiencySystem.GetTier(e, Headhunter)) * JutsuMods.DurationMul(e, Headhunter);

        // ---------------- Ground rules (both sides) ----------------

        public enum Cell { Free, Ground, Blocked }

        static HashSet<EnumBlockMaterial> softCache;
        static List<string> softFrom;

        static bool IsSoft(ShinobiConfig cfg, EnumBlockMaterial mat)
        {
            if (softCache == null || !ReferenceEquals(softFrom, cfg.BurrowMaterials))
            {
                var set = new HashSet<EnumBlockMaterial>();
                foreach (var s in cfg.BurrowMaterials ?? new List<string>())
                    if (Enum.TryParse<EnumBlockMaterial>(s, true, out var m)) set.Add(m);
                softCache = set;
                softFrom = cfg.BurrowMaterials;
            }
            return softCache.Contains(mat);
        }

        /// <summary>What a block cell is to a burrower: open (no collision), earth they can pass, or a wall.</summary>
        public static Cell Classify(ShinobiConfig cfg, IBlockAccessor ba, BlockPos pos, bool stone)
        {
            var block = ba.GetBlock(pos);
            if (block == null || block.Id == 0) return Cell.Free;
            var boxes = block.GetCollisionBoxes(ba, pos);
            if (boxes == null || boxes.Length == 0) return Cell.Free;
            if (ba.GetBlockEntity(pos) != null) return Cell.Blocked; // chests, machines, anything built
            var mat = block.BlockMaterial;
            if (IsSoft(cfg, mat)) return Cell.Ground;
            if (stone && (mat == EnumBlockMaterial.Stone || mat == EnumBlockMaterial.Ore)) return Cell.Ground;
            return Cell.Blocked;
        }

        /// <summary>The cells a body with this box would fill with its feet at (x, y, z).</summary>
        public static void Body(Entity e, double x, double y, double z, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1)
        {
            var box = e.CollisionBox;
            double hw = box != null ? Math.Max(0.1, (box.X2 - box.X1) / 2) : 0.3;
            double h = box != null ? Math.Max(0.5, box.Y2 - box.Y1) : 1.8;
            x0 = (int)Math.Floor(x - hw + 0.01); x1 = (int)Math.Floor(x + hw - 0.01);
            z0 = (int)Math.Floor(z - hw + 0.01); z1 = (int)Math.Floor(z + hw - 0.01);
            y0 = (int)Math.Floor(y + 0.01); y1 = (int)Math.Floor(y + h - 0.01);
        }

        /// <summary>Whether the body at (x, y, z) touches a wall, and whether any of it is inside earth.</summary>
        public static void Probe(ShinobiConfig cfg, IBlockAccessor ba, Entity e, double x, double y, double z, bool stone, out bool blocked, out bool inGround)
        {
            blocked = false; inGround = false;
            Body(e, x, y, z, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1);
            var tmp = new BlockPos(0, 0, 0, e.Pos.Dimension);
            for (int bx = x0; bx <= x1; bx++)
                for (int by = y0; by <= y1; by++)
                    for (int bz = z0; bz <= z1; bz++)
                    {
                        // Never below the bottom of the world (the mantle layer), however fast you were moving.
                        if (by < 1) { blocked = true; continue; }
                        tmp.Set(bx, by, bz);
                        var c = Classify(cfg, ba, tmp, stone);
                        if (c == Cell.Blocked) blocked = true;
                        else if (c == Cell.Ground) inGround = true;
                    }
        }

        /// <summary>Whether a body could stand with its feet at y here: open cells for its height and something solid below.</summary>
        public static bool CanStand(ShinobiConfig cfg, IBlockAccessor ba, Entity e, double x, double y, double z)
        {
            Body(e, x, y, z, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1);
            var tmp = new BlockPos(0, 0, 0, e.Pos.Dimension);
            bool support = false;
            for (int bx = x0; bx <= x1; bx++)
                for (int bz = z0; bz <= z1; bz++)
                {
                    for (int by = y0; by <= y1; by++)
                    {
                        tmp.Set(bx, by, bz);
                        if (Classify(cfg, ba, tmp, false) != Cell.Free) return false;
                        if (ba.GetBlock(tmp, BlockLayersAccess.Fluid)?.IsLiquid() == true) return false;
                    }
                    tmp.Set(bx, y0 - 1, bz);
                    if (Classify(cfg, ba, tmp, false) != Cell.Free) support = true;
                }
            return support;
        }
    }

    /// <summary>Server and client systems for Underground Displacement and Headhunter.</summary>
    public class EarthBurrowSystem : ModSystem
    {
        const string HarmonyId = "shinobiarts.earthburrow";
        const string RootKey = "shinobiarts-buried";
        const string AmbientKey = "shinobiarts-burrow";
        static EarthBurrowSystem serverInstance;

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        Harmony harmony;
        ShinobiConfig Config => (sapi as ICoreAPI ?? capi).ModLoader.GetModSystem<ChakraSystem>().Config;

        public override double ExecuteOrder() => 0.1;

        // ======================= Server =======================

        class Burrower
        {
            public EntityPlayer Entity;
            public IServerPlayer Player;
            public double GoodX, GoodY, GoodZ;
            public long GraceUntilMs;
        }

        class Buried
        {
            public Entity Target;
            public EntityPlayer Caster;
            public double X, Y, Z;          // held feet position
            public double SurfaceY;         // feet height to lift back to
            public long UntilMs;
        }

        readonly Dictionary<long, Burrower> burrowers = new();
        readonly Dictionary<long, Buried> buried = new();
        readonly Dictionary<string, long> lastCastMs = new();
        readonly ConditionalWeakTable<Entity, object> aiHooked = new();
        static readonly object Mark = new();
        long serverTickId;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverInstance = this;
            serverTickId = api.Event.RegisterGameTickListener(ServerTick, 50);
            api.Event.PlayerNowPlaying += OnNowPlaying;
            api.Event.PlayerDisconnect += OnDisconnect;
            api.Event.PlayerDeath += (p, ds) =>
            {
                if (p?.Entity == null) return;
                if (burrowers.TryGetValue(p.Entity.EntityId, out var b)) StopBurrow(b, teleport: false, null);
                Release(p.Entity, lift: false);
            };

            // Inside the earth nobody chokes: the burrower, or a buried head right at ground level.
            var check = AccessTools.Method(typeof(EntityBehaviorBreathe), nameof(EntityBehaviorBreathe.Check));
            if (check == null) api.Logger.Warning("[shinobiarts] Breathing check not found; burrowing players may run out of air.");
            else
            {
                harmony = new Harmony(HarmonyId);
                harmony.Patch(check, postfix: new HarmonyMethod(typeof(EarthBurrowSystem), nameof(BreathePostfix)));
            }
        }

        static void BreathePostfix(EntityBehaviorBreathe __instance)
        {
            try
            {
                var self = serverInstance;
                var e = __instance?.entity;
                if (self == null || e == null) return;
                if (self.burrowers.ContainsKey(e.EntityId) || self.buried.ContainsKey(e.EntityId)) __instance.HasAir = true;
            }
            catch { }
        }

        /// <summary>Server: whether this player is underground right now (drains while true).</summary>
        public static bool InUse(EntityPlayer e) => serverInstance != null && e != null && serverInstance.burrowers.ContainsKey(e.EntityId);

        /// <summary>Server, from AbilitySystem when the toggle is switched on: sink into the ground. False = refused (message sent).</summary>
        public bool TryStart(IServerPlayer player)
        {
            var e = player?.Entity;
            if (e == null) return false;
            var cfg = Config;
            var mode = player.WorldData.CurrentGameMode;
            if (mode == EnumGameMode.Creative || mode == EnumGameMode.Spectator)
            {
                player.SendIngameError("shinobiarts-burrow", "Underground Displacement doesn't work in creative or spectator mode.");
                return false;
            }
            var ba = sapi.World.BlockAccessor;
            var below = new BlockPos((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y - 0.05), (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
            if (e.MountedOn != null || EarthBurrow.Classify(Config, ba, below, true) == EarthBurrow.Cell.Free || e.Pos.Y - Math.Floor(e.Pos.Y) > 0.2)
            {
                player.SendIngameError("shinobiarts-burrow", "Stand on the ground to sink into it.");
                return false;
            }
            bool stone = EarthBurrow.CanPassStone(cfg, e);
            double x = e.Pos.X, z = e.Pos.Z;
            double y = Math.Floor(e.Pos.Y + 0.05) - cfg.BurrowSinkDepth;
            EarthBurrow.Probe(cfg, ba, e, x, y, z, stone, out bool blocked, out bool inGround);
            if (blocked || !inGround)
            {
                player.SendIngameError("shinobiarts-burrow", stone
                    ? "The ground under you is too hard or built on. Stand on earth or rock."
                    : "You need soft earth under you (soil, sand or gravel). Rock opens up to you at Adept.");
                return false;
            }

            // Remember the player's own fly settings, then let them move through blocks.
            var wd = player.WorldData;
            var tree = new TreeAttribute();
            tree.SetBool("on", true);
            tree.SetBool("fm", wd.FreeMove);
            tree.SetBool("nc", wd.NoClip);
            tree.SetFloat("ms", wd.MoveSpeedMultiplier);
            tree.SetInt("lock", (int)wd.FreeMovePlaneLock);
            e.WatchedAttributes[EarthBurrow.BurrowAttr] = tree;
            e.WatchedAttributes.MarkPathDirty(EarthBurrow.BurrowAttr);
            ApplyModes(player, true);

            var b = new Burrower { Entity = e, Player = player, GoodX = x, GoodY = y, GoodZ = z, GraceUntilMs = sapi.World.ElapsedMilliseconds + 1500 };
            burrowers[e.EntityId] = b;
            e.TeleportToDouble(x, y, z);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/dirt1"), x, y + 1, z, null, true, 16, 1f);
            SpawnDust(x, y + cfg.BurrowSinkDepth, z);
            return true;
        }

        /// <summary>Server, from AbilitySystem when the toggle is switched off: come up straight above. False = no way up (message sent).</summary>
        public bool TrySurface(IServerPlayer player)
        {
            var e = player?.Entity;
            if (e == null || !burrowers.TryGetValue(e.EntityId, out var b)) return true;
            if (!FindSurface(e, strict: true, out double sy))
            {
                player.SendIngameError("shinobiarts-burrow", "Hard rock above you. Move under soft earth to come up.");
                return false;
            }
            StopBurrow(b, teleport: false, null);
            e.TeleportToDouble(e.Pos.X, sy, e.Pos.Z);
            SpawnDust(e.Pos.X, sy, e.Pos.Z);
            return true;
        }

        void ApplyModes(IServerPlayer player, bool burrowing)
        {
            var wd = player.WorldData;
            var e = player.Entity;
            if (burrowing)
            {
                wd.FreeMove = true;
                wd.NoClip = true;
                wd.MoveSpeedMultiplier = EarthBurrow.Speed(Config, e);
                wd.FreeMovePlaneLock = EnumFreeMovAxisLock.None;
            }
            else
            {
                var t = e?.WatchedAttributes.GetTreeAttribute(EarthBurrow.BurrowAttr);
                wd.FreeMove = t?.GetBool("fm") ?? false;
                wd.NoClip = t?.GetBool("nc") ?? false;
                wd.MoveSpeedMultiplier = t?.GetFloat("ms", 1f) ?? 1f;
                wd.FreeMovePlaneLock = (EnumFreeMovAxisLock)(t?.GetInt("lock") ?? 0);
                var gm = wd.CurrentGameMode;
                if (gm != EnumGameMode.Creative && gm != EnumGameMode.Spectator) { wd.FreeMove = false; wd.NoClip = false; }
            }
            if (e != null)
            {
                e.Controls.IsFlying = wd.FreeMove;
                e.Controls.NoClip = wd.NoClip;
                e.Controls.MovespeedMultiplier = wd.MoveSpeedMultiplier;
            }
            try { player.BroadcastPlayerData(false); } catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] Could not send burrow mode: {0}", ex.Message); }
        }

        /// <summary>Ends burrowing: puts the player's own fly settings back. With teleport, lifts them to the surface by any way up.</summary>
        void StopBurrow(Burrower b, bool teleport, string msg)
        {
            var e = b.Entity;
            burrowers.Remove(e.EntityId);
            ApplyModes(b.Player, false);
            e.WatchedAttributes.RemoveAttribute(EarthBurrow.BurrowAttr);
            sapi.ModLoader.GetModSystem<AbilitySystem>().Deactivate(e, EarthBurrow.Burrow);
            if (teleport && e.Alive)
            {
                if (!FindSurface(e, strict: false, out double sy)) sy = sapi.World.BlockAccessor.GetRainMapHeightAt((int)e.Pos.X, (int)e.Pos.Z) + 1;
                e.TeleportToDouble(e.Pos.X, sy, e.Pos.Z);
                SpawnDust(e.Pos.X, sy, e.Pos.Z);
            }
            if (msg != null) b.Player.SendIngameError("shinobiarts-burrow", msg);
        }

        /// <summary>The nearest feet height above where this body can stand. Strict: only through earth it can pass.</summary>
        bool FindSurface(Entity e, bool strict, out double y)
        {
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;
            bool stone = EarthBurrow.CanPassStone(cfg, e);
            double x = e.Pos.X, z = e.Pos.Z;
            int start = (int)Math.Floor(e.Pos.Y + 0.01);
            for (int yy = start; yy <= start + cfg.BurrowSurfaceSearch; yy++)
            {
                if (EarthBurrow.CanStand(cfg, ba, e, x, yy, z)) { y = yy; return true; }
                if (strict)
                {
                    EarthBurrow.Probe(cfg, ba, e, x, yy, z, stone, out bool blocked, out _);
                    if (blocked) break;
                }
            }
            y = 0;
            return false;
        }

        void OnNowPlaying(IServerPlayer player)
        {
            // Logged out (or the server stopped) mid-burrow: give back the normal movement and come up.
            var e = player?.Entity;
            if (e == null) return;
            if (EarthBurrow.IsBurrowing(e))
            {
                var b = new Burrower { Entity = e, Player = player };
                burrowers[e.EntityId] = b;
                StopBurrow(b, teleport: true, null);
            }
            if (EarthBurrow.IsBuried(e))
            {
                e.WatchedAttributes.RemoveAttribute(EarthBurrow.BuriedAttr);
                e.Stats.Remove("walkspeed", RootKey);
                if (FindSurface(e, false, out double sy)) e.TeleportToDouble(e.Pos.X, sy, e.Pos.Z);
            }
        }

        void OnDisconnect(IServerPlayer player)
        {
            var e = player?.Entity;
            if (e == null) return;
            if (burrowers.TryGetValue(e.EntityId, out var b))
            {
                // Come up now, and keep the mark so joining again checks once more (in case the move didn't save).
                var saved = e.WatchedAttributes.GetTreeAttribute(EarthBurrow.BurrowAttr)?.Clone();
                StopBurrow(b, teleport: true, null);
                if (saved != null) e.WatchedAttributes[EarthBurrow.BurrowAttr] = saved;
            }
            Release(e, lift: true);
            foreach (var h in new List<Buried>(buried.Values)) if (h.Caster == e) Release(h.Target, lift: true);
        }

        void ServerTick(float dt)
        {
            if (burrowers.Count == 0 && buried.Count == 0) return;
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;
            long now = sapi.World.ElapsedMilliseconds;

            foreach (var b in new List<Burrower>(burrowers.Values))
            {
                var e = b.Entity;
                if (e == null || !e.Alive || b.Player.ConnectionState != EnumClientState.Playing) { if (e != null) StopBurrow(b, false, null); continue; }
                if (!AbilitySystem.IsActive(e, EarthBurrow.Burrow))
                {
                    // Out of chakra (or an admin cleared it): forced up by any way.
                    StopBurrow(b, teleport: true, "Your chakra gives out and the earth pushes you up.");
                    continue;
                }
                var wd = b.Player.WorldData;
                if (!wd.NoClip || !wd.FreeMove) ApplyModes(b.Player, true); // something reset the fly mode

                if (now < b.GraceUntilMs) continue;
                bool stone = EarthBurrow.CanPassStone(cfg, e);
                EarthBurrow.Probe(cfg, ba, e, e.Pos.X, e.Pos.Y, e.Pos.Z, stone, out bool blocked, out bool inGround);
                if (blocked)
                {
                    // The client keeps itself out of walls; this only catches a slip or a cheat.
                    e.TeleportToDouble(b.GoodX, b.GoodY, b.GoodZ);
                    b.GraceUntilMs = now + 1000;
                    continue;
                }
                if (!inGround)
                {
                    // Came out into the open (the surface, a cave, water).
                    StopBurrow(b, teleport: false, null);
                    SpawnDust(e.Pos.X, e.Pos.Y, e.Pos.Z);
                    continue;
                }
                b.GoodX = e.Pos.X; b.GoodY = e.Pos.Y; b.GoodZ = e.Pos.Z;
            }

            foreach (var h in new List<Buried>(buried.Values))
            {
                var t = h.Target;
                if (t == null || !t.Alive || t.State != EnumEntityState.Active || now >= h.UntilMs)
                {
                    Release(t, lift: t != null && t.Alive);
                    continue;
                }
                if (t is EntityPlayer) continue; // the player's client pins itself
                t.Pos.SetPos(h.X, h.Y, h.Z);
                t.Pos.Motion.Set(0, 0, 0);
            }
        }

        // ---------------- Headhunter ----------------

        public void CastHeadhunter(IServerPlayer player)
        {
            var e = player.Entity;
            var cfg = Config;
            bool test = TestMode.On(e);
            if (!burrowers.ContainsKey(e.EntityId))
            {
                player.SendIngameError("shinobiarts-headhunter", "You must be underground (Underground Displacement) to drag someone down.");
                return;
            }
            string key = player.PlayerUID;
            long now = sapi.World.ElapsedMilliseconds;
            if (!test && lastCastMs.TryGetValue(key, out long last) && now - last < EarthBurrow.Cooldown(cfg, e) * 1000) return;

            var target = FindAbove(e, cfg, out double groundY);
            if (target == null)
            {
                player.SendIngameError("shinobiarts-headhunter", "No one standing on soft ground right above you.");
                return;
            }
            if (!test && !sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, EarthBurrow.Cost(cfg, e), cfg.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, EarthBurrow.Headhunter, EarthBurrow.Cooldown(cfg, e));

            // Down to the neck: the eyes stay just above the ground.
            double depth = Math.Max(0.4, target.LocalEyePos.Y - cfg.HeadhunterHeadAbove);
            var h = new Buried
            {
                Target = target,
                Caster = e,
                X = target.Pos.X,
                Y = groundY - depth,
                Z = target.Pos.Z,
                SurfaceY = groundY,
                UntilMs = now + (long)((target is EntityPlayer ? EarthBurrow.PlayerHoldSeconds(cfg, e) : EarthBurrow.HoldSeconds(cfg, e)) * 1000),
            };
            Release(target, lift: false); // a fresh hold replaces an old one
            buried[target.EntityId] = h;

            if (target is EntityPlayer tp)
            {
                var tree = new TreeAttribute();
                tree.SetDouble("x", h.X); tree.SetDouble("y", h.Y); tree.SetDouble("z", h.Z);
                tree.SetString("by", e.Player?.PlayerName ?? "someone");
                tp.WatchedAttributes[EarthBurrow.BuriedAttr] = tree;
                tp.WatchedAttributes.MarkPathDirty(EarthBurrow.BuriedAttr);
                tp.Stats.Set("walkspeed", RootKey, -1f, false);
                tp.TeleportToDouble(h.X, h.Y, h.Z);
                (tp.Player as IServerPlayer)?.SendIngameError("shinobiarts-buried",
                    "Hands burst from the ground and drag you under! Press any jutsu key to struggle free.");
            }
            else
            {
                var tm = target.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
                if (tm != null)
                {
                    if (!aiHooked.TryGetValue(target, out _))
                    {
                        var v = target;
                        tm.OnShouldExecuteTask += task => !buried.ContainsKey(v.EntityId);
                        aiHooked.Add(target, Mark);
                    }
                    tm.StopTasks();
                }
                target.Pos.SetPos(h.X, h.Y, h.Z);
                target.Pos.Motion.Set(0, 0, 0);
            }

            // ND20: you end up halfway out of the ground. Here: you climb out beside them.
            if (burrowers.TryGetValue(e.EntityId, out var b))
            {
                StopBurrow(b, teleport: false, null);
                var spot = SpotBeside(e, h.X, groundY, h.Z);
                if (spot != null) e.TeleportToDouble(spot.X, spot.Y, spot.Z);
                else if (FindSurface(e, false, out double sy)) e.TeleportToDouble(e.Pos.X, sy, e.Pos.Z);
            }

            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/dirt1"), h.X, groundY, h.Z, null, true, 16, 1f);
            SpawnDust(h.X, groundY, h.Z);
            player.SendIngameError("shinobiarts-headhunter", "Headhunter! They're buried up to the neck.");
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.HeadhunterCastXp);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, EarthBurrow.Headhunter, cfg.ProficiencyPerBoltHit);
        }

        /// <summary>The nearest creature or player standing on earth the caster can pass, above them and within reach.</summary>
        Entity FindAbove(EntityPlayer e, ShinobiConfig cfg, out double groundY)
        {
            groundY = 0;
            var ba = sapi.World.BlockAccessor;
            bool stone = EarthBurrow.CanPassStone(cfg, e);
            float reach = EarthBurrow.Reach(cfg, e);
            double headY = e.Pos.Y + (e.CollisionBox?.Y2 ?? 1.8);
            Entity best = null;
            double bestD = double.MaxValue;
            var tmp = new BlockPos(0, 0, 0, e.Pos.Dimension);
            foreach (var v in sapi.World.GetEntitiesAround(e.Pos.XYZ, reach + 1, cfg.HeadhunterMaxDepth + 4, v => CanBury(e, v, cfg)))
            {
                double dx = v.Pos.X - e.Pos.X, dz = v.Pos.Z - e.Pos.Z;
                double d2 = dx * dx + dz * dz;
                if (d2 > reach * reach) continue;
                double above = v.Pos.Y - headY;
                if (above < -0.6 || above > cfg.HeadhunterMaxDepth) continue;
                if (!v.OnGround && v is not EntityPlayer) continue;
                double gy = Math.Floor(v.Pos.Y + 0.05);
                double depth = Math.Max(0.4, v.LocalEyePos.Y - cfg.HeadhunterHeadAbove);
                // Everything their body would sink into must be earth the caster can pass (or open).
                EarthBurrow.Body(v, v.Pos.X, gy - depth, v.Pos.Z, out int x0, out int x1, out int y0, out _, out int z0, out int z1);
                bool ok = true, anyGround = false;
                for (int bx = x0; bx <= x1 && ok; bx++)
                    for (int by = y0; by < (int)gy && ok; by++)
                        for (int bz = z0; bz <= z1 && ok; bz++)
                        {
                            tmp.Set(bx, by, bz);
                            var c = EarthBurrow.Classify(cfg, ba, tmp, stone);
                            if (c == EarthBurrow.Cell.Blocked) ok = false;
                            else if (c == EarthBurrow.Cell.Ground) anyGround = true;
                        }
                if (!ok || !anyGround) continue;
                double d = d2 + above * above;
                if (d < bestD) { bestD = d; best = v; groundY = gy; }
            }
            return best;
        }

        static bool CanBury(Entity caster, Entity v, ShinobiConfig cfg)
        {
            if (v == null || v == caster || !v.Alive || v is not EntityAgent) return false;
            if (v.Code?.Domain == "shinobiarts") return false; // clones, summons, bolts
            if (v is EntityPlayer ep)
            {
                var mode = ep.Player?.WorldData?.CurrentGameMode;
                return mode != EnumGameMode.Creative && mode != EnumGameMode.Spectator && !EarthBurrow.IsBurrowing(ep);
            }
            var box = v.CollisionBox;
            if (box != null && (box.Y2 - box.Y1 > cfg.HeadhunterMaxHeight || box.X2 - box.X1 > cfg.HeadhunterMaxWidth)) return false;
            return v.GetBehavior<EntityBehaviorHealth>() != null;
        }

        Vec3d SpotBeside(EntityPlayer e, double x, double groundY, double z)
        {
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;
            Vec3d best = null;
            double bestD = double.MaxValue;
            for (int r = 1; r <= 2; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                        double cx = Math.Floor(x) + dx + 0.5, cz = Math.Floor(z) + dz + 0.5;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            double cy = groundY + dy;
                            if (!EarthBurrow.CanStand(cfg, ba, e, cx, cy, cz)) continue;
                            double d = (cx - e.Pos.X) * (cx - e.Pos.X) + (cz - e.Pos.Z) * (cz - e.Pos.Z) + r * 4;
                            if (d < bestD) { bestD = d; best = new Vec3d(cx, cy, cz); }
                            break;
                        }
                    }
            return best;
        }

        /// <summary>Server: a buried player's jutsu key is a struggle. True when it was used for that.</summary>
        public bool TryStruggle(IServerPlayer player)
        {
            var e = player?.Entity;
            if (e == null || !buried.TryGetValue(e.EntityId, out var h)) return false;
            var cfg = Config;
            if (!TestMode.On(e) && !sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, cfg.HeadhunterStruggleChakraCost, 0f))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra to struggle free.");
                return true;
            }
            h.UntilMs -= (long)(cfg.HeadhunterStruggleSeconds * 1000);
            player.SendIngameError("shinobiarts-struggle", "You heave against the earth!");
            SpawnDust(e.Pos.X, h.SurfaceY, e.Pos.Z);
            return true;
        }

        /// <summary>Lets a buried creature or player go; lift puts them back on top of the ground.</summary>
        void Release(Entity t, bool lift)
        {
            if (t == null || !buried.TryGetValue(t.EntityId, out var h)) return;
            buried.Remove(t.EntityId);
            if (t is EntityPlayer tp)
            {
                tp.WatchedAttributes.RemoveAttribute(EarthBurrow.BuriedAttr);
                tp.Stats.Remove("walkspeed", RootKey);
            }
            if (lift)
            {
                t.TeleportToDouble(h.X, h.SurfaceY + 0.05, h.Z);
                SpawnDust(h.X, h.SurfaceY, h.Z);
                (t as EntityPlayer)?.Player?.Let<IServerPlayer>(sp => sp.SendIngameError("shinobiarts-buried", "You pull yourself out of the ground."));
            }
        }

        void SpawnDust(double x, double y, double z)
        {
            var props = new SimpleParticleProperties(12, 18, ColorUtil.ToRgba(200, 110, 85, 60),
                new Vec3d(x - 0.6, y, z - 0.6), new Vec3d(x + 0.6, y + 0.3, z + 0.6),
                new Vec3f(-0.6f, 0.4f, -0.6f), new Vec3f(0.6f, 1.6f, 0.6f), 1.2f, 0.6f, 0.4f, 1f, EnumParticleModel.Cube);
            props.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -0.4f);
            sapi.World.SpawnParticles(props);
        }

        // ======================= Client =======================

        long watchTickId, burrowTickId, rootTickId;
        AmbientModifier fog;
        OreXrayRenderer senseOutline;
        OreXrayRenderer blockedOutline;
        BackgroundJob<BlockOutlines> blockedJob;
        /// <summary>The walls outlined now, or null.</summary>
        BlockOutlines blockedShown;
        double goodX, goodY, goodZ;
        long clientGraceUntil;
        float senseAccum;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            blockedJob = new BackgroundJob<BlockOutlines>(api, "shinobiarts-burrow");
            // Cheap check; the fast ticks run only while burrowing or buried.
            watchTickId = api.Event.RegisterGameTickListener(WatchTick, 200);
            api.Event.LeaveWorld += StopClientTicks;
        }

        void WatchTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            bool burrowing = e != null && EarthBurrow.IsBurrowing(e);
            if (burrowing && burrowTickId == 0)
            {
                burrowTickId = capi.Event.RegisterGameTickListener(BurrowTick, 20);
                goodX = e.Pos.X; goodY = e.Pos.Y; goodZ = e.Pos.Z;
                clientGraceUntil = capi.World.ElapsedMilliseconds + 1200;
            }
            else if (!burrowing && burrowTickId != 0)
            {
                capi.Event.UnregisterGameTickListener(burrowTickId);
                burrowTickId = 0;
                capi.Ambient.CurrentModifiers.Remove(AmbientKey);
                senseOutline?.Show(null);
                HideBlocked();
            }

            bool held = e != null && EarthBurrow.IsBuried(e);
            if (held && rootTickId == 0) rootTickId = capi.Event.RegisterGameTickListener(RootTick, 16);
            else if (!held && rootTickId != 0) { capi.Event.UnregisterGameTickListener(rootTickId); rootTickId = 0; }
        }

        void BurrowTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            if (e == null) return;
            var cfg = Config;
            var ba = capi.World.BlockAccessor;

            // Keep out of rock (and anything built): step back to the last good spot.
            if (capi.World.ElapsedMilliseconds > clientGraceUntil)
            {
                EarthBurrow.Probe(cfg, ba, e, e.Pos.X, e.Pos.Y, e.Pos.Z, EarthBurrow.CanPassStone(cfg, e), out bool blocked, out _);
                if (blocked)
                {
                    e.Pos.SetPos(goodX, goodY, goodZ);
                    e.Pos.Motion.Set(0, 0, 0);
                }
                else { goodX = e.Pos.X; goodY = e.Pos.Y; goodZ = e.Pos.Z; }
            }
            else { goodX = e.Pos.X; goodY = e.Pos.Y; goodZ = e.Pos.Z; }

            // Dark, close fog: you can't see far through earth (and can't peek into caves from inside it).
            if (fog == null)
            {
                fog = new AmbientModifier
                {
                    FogColor = new WeightedFloatArray(new[] { 0.16f, 0.12f, 0.08f }, 1),
                    FogDensity = new WeightedFloat(cfg.BurrowFogDensity, 1),
                    FogMin = new WeightedFloat(cfg.BurrowFogMin, 1),
                    FogBrightness = new WeightedFloat(0.35f, 1),
                }.EnsurePopulated();
            }
            fog.FogDensity.Value = cfg.BurrowFogDensity;
            fog.FogMin.Value = cfg.BurrowFogMin;
            var mods = capi.Ambient.CurrentModifiers;
            if (!mods.ContainsKey(AmbientKey)) mods[AmbientKey] = fog;

            senseAccum += dt;
            if (senseAccum >= 0.25f) { senseAccum = 0; SenseAbove(e, cfg); ShowBlocked(e, cfg); }
        }

        void HideBlocked()
        {
            blockedJob.Cancel();
            blockedOutline?.Show(null);
            blockedShown = null;
        }

        /// <summary>
        /// Red outlines on the blocks close around you that you can't burrow through (rock before Master, anything
        /// built, the bottom of the world), so you can tell which ways are open. Only the faces of solid masses that
        /// touch passable earth are marked, not every block inside them.
        /// </summary>
        void ShowBlocked(EntityPlayer e, ShinobiConfig cfg)
        {
            blockedOutline ??= new OreXrayRenderer(capi);
            int range = cfg.BurrowBlockedRange;
            if (range <= 0) { HideBlocked(); return; }
            IBlockAccessor ba = capi.World.BlockAccessor;
            bool stone = EarthBurrow.CanPassStone(cfg, e);
            BlockPos center = e.Pos.AsBlockPos;
            BlockOutlines before = blockedShown;
            blockedJob.Start(cancelled =>
            {
                BlockOutlines walls = FindBlocked(cfg, ba, center, range, stone);
                if (walls.SameAs(before)) return before;
                walls.Build();
                return walls;
            }, walls =>
            {
                if (walls == blockedShown) return;
                blockedShown = walls;
                blockedOutline.Show(walls);
            });
        }

        /// <summary>The blocks to mark for <see cref="ShowBlocked"/>. Runs on a background thread.</summary>
        static BlockOutlines FindBlocked(ShinobiConfig cfg, IBlockAccessor ba, BlockPos center, int range, bool stone)
        {
            int cx = center.X, cy = center.Y, cz = center.Z;
            var tmp = new BlockPos(center.dimension);
            var walls = new BlockOutlines();
            int red = ColorUtil.ColorFromRgba(235, 50, 40, 170);
            bool Blocked(int x, int y, int z)
            {
                if (y < 1) return true;
                tmp.Set(x, y, z);
                return EarthBurrow.Classify(cfg, ba, tmp, stone) == EarthBurrow.Cell.Blocked;
            }
            for (int x = cx - range; x <= cx + range; x++)
                for (int y = cy - range; y <= cy + range + 1; y++)
                    for (int z = cz - range; z <= cz + range; z++)
                    {
                        if (y < 0 || !Blocked(x, y, z)) continue;
                        // Only where it borders earth you could move through (or open space).
                        if (Blocked(x + 1, y, z) && Blocked(x - 1, y, z) && Blocked(x, y + 1, z)
                            && Blocked(x, y - 1, z) && Blocked(x, y, z + 1) && Blocked(x, y, z - 1)) continue;
                        walls.Positions.Add(new BlockPos(x, y, z, center.dimension));
                        walls.Colors.Add(red);
                    }
            return walls;
        }

        /// <summary>Near the surface, outlines of whoever stands above (gold if Headhunter can reach them).</summary>
        void SenseAbove(EntityPlayer e, ShinobiConfig cfg)
        {
            senseOutline ??= new OreXrayRenderer(capi);
            var ba = capi.World.BlockAccessor;
            int depth = SurfaceDepth(e, ba, (int)Math.Ceiling(cfg.BurrowSenseDepth) + 1);
            if (depth < 0 || depth > cfg.BurrowSenseDepth) { senseOutline.Show(null); return; }

            float range = EarthBurrow.SenseRange(cfg, e);
            float reach = EarthBurrow.Reach(cfg, e);
            double headY = e.Pos.Y + (e.CollisionBox?.Y2 ?? 1.8);
            var above = new BlockOutlines();
            foreach (var v in capi.World.GetEntitiesAround(e.Pos.XYZ, range, cfg.BurrowSenseDepth + 4,
                v => v != e && v.Alive && v.IsCreature && v.Pos.Y > headY - 0.6))
            {
                double dx = v.Pos.X - e.Pos.X, dz = v.Pos.Z - e.Pos.Z;
                double d2 = dx * dx + dz * dz;
                if (d2 > range * range) continue;
                bool inReach = d2 <= reach * reach && v.Pos.Y - headY <= cfg.HeadhunterMaxDepth;
                int color = inReach ? ColorUtil.ColorFromRgba(255, 210, 60, 160) : ColorUtil.ColorFromRgba(230, 230, 230, 120);
                EarthBurrow.Body(v, v.Pos.X, v.Pos.Y, v.Pos.Z, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1);
                for (int bx = x0; bx <= x1; bx++)
                    for (int by = y0; by <= y1; by++)
                        for (int bz = z0; bz <= z1; bz++) { above.Positions.Add(new BlockPos(bx, by, bz)); above.Colors.Add(color); }
            }
            above.Build();
            senseOutline.Show(above);
        }

        /// <summary>Blocks of earth between the top of the head and open air above, or -1 beyond max.</summary>
        static int SurfaceDepth(Entity e, IBlockAccessor ba, int max)
        {
            int top = (int)Math.Floor(e.Pos.Y + (e.CollisionBox?.Y2 ?? 1.8));
            var tmp = new BlockPos((int)Math.Floor(e.Pos.X), top, (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
            for (int d = 0; d <= max; d++)
            {
                tmp.Y = top + d;
                var b = ba.GetBlock(tmp);
                if (b == null || b.Id == 0 || b.GetCollisionBoxes(ba, tmp) is not { Length: > 0 }) return d;
            }
            return -1;
        }

        void RootTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            var t = e?.WatchedAttributes.GetTreeAttribute(EarthBurrow.BuriedAttr);
            if (t == null) return;
            double x = t.GetDouble("x"), y = t.GetDouble("y"), z = t.GetDouble("z");
            e.Pos.Motion.Set(0, 0, 0);
            double ddx = e.Pos.X - x, ddy = e.Pos.Y - y, ddz = e.Pos.Z - z;
            if (ddx * ddx + ddy * ddy + ddz * ddz > 0.01) e.Pos.SetPos(x, y, z);
        }

        void StopClientTicks()
        {
            if (capi == null) return;
            if (burrowTickId != 0) capi.Event.UnregisterGameTickListener(burrowTickId);
            if (rootTickId != 0) capi.Event.UnregisterGameTickListener(rootTickId);
            burrowTickId = rootTickId = 0;
            capi.Ambient?.CurrentModifiers.Remove(AmbientKey);
            senseOutline?.Dispose();
            senseOutline = null;
            HideBlocked();
            blockedOutline?.Dispose();
            blockedOutline = null;
        }

        public override void Dispose()
        {
            if (sapi != null)
            {
                if (serverTickId != 0) sapi.Event.UnregisterGameTickListener(serverTickId);
                harmony?.UnpatchAll(HarmonyId);
                if (serverInstance == this) serverInstance = null;
                burrowers.Clear();
                buried.Clear();
            }
            if (capi != null)
            {
                if (watchTickId != 0) capi.Event.UnregisterGameTickListener(watchTickId);
                watchTickId = 0;
                StopClientTicks();
            }
        }
    }

    static class LetExt
    {
        public static void Let<T>(this object o, Action<T> a) where T : class { if (o is T t) a(t); }
    }
}
