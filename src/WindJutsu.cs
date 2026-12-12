using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Wind jutsu with their own systems (the wind bolts and cone are elemental jutsu).
    ///
    /// Fūton: Kamaitachi (Sickling Wind Blast). C-rank Ninjutsu (Wind), hand seals.
    /// Source: ND20 Redux v1.30 p.176 "Kamaitachi (Sickling Wind Blast)": Rank 5 (C), cost 6, 30 ft cone of
    /// cutting wind, 4d6 wind damage and pushes creatures back; Components C, E, H. Narutopedia
    /// https://naruto.fandom.com/wiki/Sickle_Weasel_Technique (Kamaitachi no Jutsu, C-rank): seals Snake, Dragon, Bird.
    /// Here: a wide fan of cutting wind in front of you mows down grass, flowers, ferns and reeds (what a
    /// scythe cuts, crops left alone by default) and cuts the creatures and players in it. From Adept up it
    /// also fells the trees whose trunks stand in the swath, like an axe (more trees at Expert and Master).
    ///
    /// Fūton: Ichijin no Jutsu (Gust of Wind Technique). C-rank Ninjutsu (Wind), hand seals.
    /// Source: ND20 Redux v1.30 p.166: Rank 4 (C), cost 3, 60 ft cone, a powerful gust (some 50 mph) that
    /// blows creatures back by size; Components H. Not on Narutopedia under this name.
    /// Here: aim it at a boat's raised sails (vanilla sailboat, Seaworthy ships, any boat built on the
    /// vanilla EntityBoat) and the gust drives the boat forward fast for a few seconds. Creatures caught in
    /// the gust are blown back.
    ///
    /// Fūton: Dai Tatsumaki no Jutsu (Great Tornado Technique). B-rank Ninjutsu (Wind), hand seals.
    /// Source: ND20 Redux v1.30 p.152: Rank 7 (B), cost 8, Long range, an 80 ft high, 20 ft radius cylinder of
    /// wind like a tornado, 3d6+3d4 wind damage, small creatures knocked upwards; Components C, H (no seals named,
    /// so they are assigned). Here: a tornado forms where you aim and drifts slowly onward for a few seconds. It
    /// pulls nearby creatures in, lifts and spins them, cuts everyone in it (players too) and throws the creatures
    /// out when it ends. It tears up grass and flowers under it. Players are cut but not lifted (moving a player
    /// from the server rubber-bands).
    /// </summary>
    public static class WindJutsu
    {
        public const string Kamaitachi = "kamaitachi";
        public const string Ichijin = "ichijin";
        public const string DaiTatsumaki = "daitatsumaki";
        public const int TornadoUnlockLevel = 7; // B rank (ND20 Rank 7)
        public const int UnlockLevel = 5; // C rank, like the other C elementals

        /// <summary>WatchedAttribute on a boat: extra forward drive from a gust (per physics step, scaled by dt). Absent when none.</summary>
        public const string BoatGustAttr = "shinobiarts:gust";

        public static bool Is(string code) => code == Kamaitachi || code == Ichijin || code == DaiTatsumaki;

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Kamaitachi,
                English = "Sickling Wind Blast",
                Romaji = "Fūton: Kamaitachi",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Wind
            };
            yield return new JutsuInfo
            {
                Code = Ichijin,
                English = "Gust of Wind Technique",
                Romaji = "Fūton: Ichijin no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Wind
            };
            yield return new JutsuInfo
            {
                Code = DaiTatsumaki,
                English = "Great Tornado Technique",
                Romaji = "Fūton: Dai Tatsumaki no Jutsu",
                Rank = "B",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Wind
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Kamaitachi,
                Name = "Sickling Wind Blast",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Wind
            };
            yield return new NinjaAbility
            {
                Code = Ichijin,
                Name = "Gust of Wind",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Wind
            };
            yield return new NinjaAbility
            {
                Code = DaiTatsumaki,
                Name = "Great Tornado",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = TornadoUnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Wind
            };
        }

        public static string Improves(string code) => code switch
        {
            Kamaitachi => "wider and longer swath, more damage, fells trees from Adept (more trees at Expert and Master), shorter cooldown, cheaper; seals become automatic at Adept",
            Ichijin => "stronger and longer push on sails, reaches further, shorter cooldown, cheaper; seals become automatic at Adept",
            DaiTatsumaki => "wider, longer-lasting tornado that cuts harder and reaches further, shorter cooldown, cheaper; seals become automatic at Adept",
            _ => null
        };

        /// <summary>0..1 through the proficiency tiers.</summary>
        public static float Tier01(Entity e, string code) => ProficiencySystem.GetTier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        public static float Cost(ShinobiConfig cfg, Entity e, string code)
            => (code switch { Kamaitachi => cfg.KamaitachiChakraCost, DaiTatsumaki => cfg.TornadoChakraCost, _ => cfg.IchijinChakraCost })
               * ProficiencySystem.CostMul(e, code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e, string code)
            => (code switch { Kamaitachi => cfg.KamaitachiCooldown, DaiTatsumaki => cfg.TornadoCooldown, _ => cfg.IchijinCooldown }) * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, code))
               * JutsuMods.CooldownMul(e, code);

        // ---- Kamaitachi numbers ----
        public static float CutRange(ShinobiConfig cfg, Entity e)
            => (cfg.KamaitachiRange + (cfg.KamaitachiRangeAtMaster - cfg.KamaitachiRange) * Tier01(e, Kamaitachi))
               * JutsuMods.ReachMul(e, Kamaitachi) * JutsuMods.AreaMul(e, Kamaitachi);
        public static float CutHalfAngle(ShinobiConfig cfg, Entity e)
            => cfg.KamaitachiHalfAngle + (cfg.KamaitachiHalfAngleAtMaster - cfg.KamaitachiHalfAngle) * Tier01(e, Kamaitachi);
        public static float CutDamage(ShinobiConfig cfg, Entity e) => cfg.KamaitachiDamage * ProficiencySystem.Power(e, Kamaitachi) * JutsuMods.DamageMul(e, Kamaitachi);
        /// <summary>How many trees one cast fells: 0 below Adept, then KamaitachiTreesAtAdept, +1 per tier above.</summary>
        public static int TreesPerCast(ShinobiConfig cfg, Entity e)
        {
            int tier = ProficiencySystem.GetTier(e, Kamaitachi);
            if (tier < cfg.KamaitachiFellTreesTier) return 0;
            return Math.Max(0, cfg.KamaitachiTreesAtAdept + (tier - cfg.KamaitachiFellTreesTier) * cfg.KamaitachiTreesPerTierAbove);
        }

        // ---- Ichijin numbers ----
        public static float GustRange(ShinobiConfig cfg, Entity e) => cfg.IchijinRange * (0.8f + 0.2f * ProficiencySystem.Power(e, Ichijin)) * JutsuMods.ReachMul(e, Ichijin);
        public static float GustSeconds(ShinobiConfig cfg, Entity e) => cfg.IchijinSailSeconds * ProficiencySystem.Power(e, Ichijin) * JutsuMods.DurationMul(e, Ichijin);
        /// <summary>Gust drive as multiples of a vanilla sailboat's full-sail drive.</summary>
        public static float GustSailPower(ShinobiConfig cfg, Entity e) => cfg.IchijinSailBoost * ProficiencySystem.Power(e, Ichijin);

        // ---- Dai Tatsumaki numbers ----
        public static float TornadoRange(ShinobiConfig cfg, Entity e) => cfg.TornadoRange * (0.8f + 0.2f * ProficiencySystem.Power(e, DaiTatsumaki)) * JutsuMods.ReachMul(e, DaiTatsumaki);
        public static float TornadoRadius(ShinobiConfig cfg, Entity e)
            => (cfg.TornadoRadius + (cfg.TornadoRadiusAtMaster - cfg.TornadoRadius) * Tier01(e, DaiTatsumaki)) * JutsuMods.AreaMul(e, DaiTatsumaki);
        public static float TornadoHeight(ShinobiConfig cfg, Entity e) => cfg.TornadoHeight * (0.85f + 0.15f * ProficiencySystem.Power(e, DaiTatsumaki));
        public static float TornadoSeconds(ShinobiConfig cfg, Entity e)
            => (cfg.TornadoSeconds + (cfg.TornadoSecondsAtMaster - cfg.TornadoSeconds) * Tier01(e, DaiTatsumaki)) * JutsuMods.DurationMul(e, DaiTatsumaki);
        /// <summary>Damage each second to everyone inside the funnel.</summary>
        public static float TornadoDamage(ShinobiConfig cfg, Entity e) => cfg.TornadoDamagePerSecond * ProficiencySystem.Power(e, DaiTatsumaki) * JutsuMods.DamageMul(e, DaiTatsumaki);
    }

    /// <summary>Server: casts both jutsu. Both sides: Harmony postfix that adds a gust's drive to boats.</summary>
    public class WindJutsuSystem : ModSystem
    {
        const string HarmonyId = "shinobiarts.windjutsu";
        /// <summary>Vanilla sailboat full-sail drive: SeatsToMotion gives dt * sailPosition(2) * 1.5.</summary>
        const double VanillaFullSail = 3.0;

        ICoreServerAPI sapi;
        ICoreAPI api;
        ShinobiConfig Config => api.ModLoader.GetModSystem<ChakraSystem>().Config;

        readonly Dictionary<string, long> lastCastMs = new();
        /// <summary>Boats with a gust on them: entity id -> (boat, when the gust started, when it ends, full drive).</summary>
        readonly Dictionary<long, (Entity boat, long startMs, long endMs, float drive)> gusts = new();
        long gustTickId;

        // Harmony is shared by client and server in single player: patch once, unpatch with the last one.
        static readonly object patchLock = new();
        static int patchUsers;
        static Harmony harmony;
        static Type boatType;

        public override double ExecuteOrder() => 0.25;

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            lock (patchLock)
            {
                if (patchUsers++ == 0) PatchBoats(api);
            }
        }

        static WindJutsuSystem serverInstance;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverInstance = this;
        }

        public override void Dispose()
        {
            if (sapi != null && gustTickId != 0) sapi.Event.UnregisterGameTickListener(gustTickId);
            gustTickId = 0;
            if (sapi != null && tornadoTickId != 0) sapi.Event.UnregisterGameTickListener(tornadoTickId);
            tornadoTickId = 0;
            tornadoes.Clear();
            foreach (var g in gusts.Values) g.boat?.WatchedAttributes?.RemoveAttribute(WindJutsu.BoatGustAttr);
            gusts.Clear();
            if (serverInstance == this) serverInstance = null;
            lock (patchLock)
            {
                if (patchUsers > 0 && --patchUsers == 0)
                {
                    harmony?.UnpatchAll(HarmonyId);
                    harmony = null;
                    lock (classInfo) classInfo.Clear();
                }
            }
        }

        // ================= Shared cast checks =================

        bool Prepare(IServerPlayer player, string code, string name)
        {
            var e = player.Entity;
            var cfg = Config;
            long now = sapi.World.ElapsedMilliseconds;
            bool test = TestMode.On(e);
            string key = player.PlayerUID + ":" + code;
            if (!test && lastCastMs.TryGetValue(key, out long last) && now - last < WindJutsu.Cooldown(cfg, e, code) * 1000)
            {
                player.SendIngameError("shinobiarts-cooldown", name + " is not ready yet.");
                return false;
            }
            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, WindJutsu.Cost(cfg, e, code), cfg.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return false;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, code, WindJutsu.Cooldown(cfg, e, code));
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, code, cfg.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltCastXp);
            return true;
        }

        static Vec3d AimDir(EntityPlayer e, ToggleAbilityPacket packet)
        {
            var d = packet != null ? new Vec3d(packet.DirX, packet.DirY, packet.DirZ) : null;
            if (d == null || d.Length() < 0.01) d = e.Pos.GetViewVector().ToVec3d();
            return d.Normalize();
        }

        bool CanBreak(IServerPlayer player, BlockPos pos)
            => sapi.World.Claims.TestAccess(player, pos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted;

        // ================= Fūton: Kamaitachi =================

        string[] cutPrefixes;
        string[] cutExclude;

        /// <summary>Block code prefixes the wind cuts: the vanilla scythe's list plus the config extras.</summary>
        string[] CutPrefixes()
        {
            if (cutPrefixes != null) return cutPrefixes;
            var cfg = Config;
            var list = new List<string>();
            try
            {
                // Whatever the scythe cuts (mods that patch the scythe's list are included automatically).
                var scythe = sapi.World.Items.FirstOrDefault(i => i?.Code != null && i.Code.Path.StartsWith("scythe") && i.Attributes?["codePrefixes"].Exists == true);
                var fromScythe = scythe?.Attributes["codePrefixes"].AsArray<string>();
                if (fromScythe != null) list.AddRange(fromScythe);
            }
            catch { /* no scythe: config list only */ }
            if (list.Count == 0) list.AddRange(new[] { "tallgrass", "frostedtallgrass", "tallplant-coopersreed", "tallplant-papyrus", "tallplant-tule", "flower-horsetail" });
            if (cfg.KamaitachiExtraPlantPrefixes != null) list.AddRange(cfg.KamaitachiExtraPlantPrefixes);
            if (!cfg.KamaitachiCutsCrops) list.RemoveAll(p => p == "crop" || p.StartsWith("crop-"));
            cutPrefixes = list.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().ToArray();
            cutExclude = (cfg.KamaitachiExcludePlantPrefixes ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            return cutPrefixes;
        }

        bool IsCuttablePlant(Block b)
        {
            if (b == null || b.Id == 0 || b.Code == null) return false;
            string path = b.Code.Path;
            if (path.EndsWith("snow2") || path.EndsWith("snow3")) return false; // buried in thick snow, like the scythe
            if (!Config.KamaitachiCutsCrops && path.StartsWith("crop")) return false;
            bool match = false;
            foreach (var p in CutPrefixes()) if (path.StartsWith(p)) { match = true; break; }
            if (!match) return false;
            foreach (var x in cutExclude) if (path.StartsWith(x)) return false;
            return true;
        }

        static bool IsNaturalLog(Block b)
            => b != null && b.BlockMaterial == EnumBlockMaterial.Wood
               && b.Attributes?["treeFellingGroupCode"].AsString() != null
               && (b.Attributes?["treeFellingGroupSpreadIndex"].AsInt(0) ?? 0) >= 2;

        public void CastKamaitachi(IServerPlayer player, ToggleAbilityPacket packet)
        {
            if (!Prepare(player, WindJutsu.Kamaitachi, "Sickling Wind Blast")) return;
            var e = player.Entity;
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;

            var aim = AimDir(e, packet);
            var flat = new Vec3d(aim.X, 0, aim.Z);
            if (flat.Length() < 0.05) flat = e.Pos.GetViewVector().ToVec3d().Mul(1, 0, 1);
            flat.Normalize();

            float range = Math.Max(2f, WindJutsu.CutRange(cfg, e));
            double cosHalf = Math.Cos(GameMath.Clamp(WindJutsu.CutHalfAngle(cfg, e), 5f, 89f) * GameMath.DEG2RAD);
            var feet = e.Pos.XYZ;
            int dim = e.Pos.Dimension;
            int fx = (int)Math.Floor(feet.X), fy = (int)Math.Floor(feet.Y), fz = (int)Math.Floor(feet.Z);
            int r = (int)Math.Ceiling(range);
            int down = Math.Max(0, cfg.KamaitachiDepthBelow), up = Math.Max(0, cfg.KamaitachiHeightAbove);

            // Plants by distance band (the cut sweeps outward), and natural logs to fell.
            var bands = new SortedDictionary<int, List<BlockPos>>();
            var logs = new List<(BlockPos pos, double dist)>();
            int maxTrees = WindJutsu.TreesPerCast(cfg, e);
            int denied = 0;
            var pos = new BlockPos(dim);
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    double cx = fx + dx + 0.5 - feet.X, cz = fz + dz + 0.5 - feet.Z;
                    double dist = Math.Sqrt(cx * cx + cz * cz);
                    if (dist > range) continue;
                    // The block you stand in and the ring right around you count as in front.
                    if (dist > 1.0 && (cx * flat.X + cz * flat.Z) / dist < cosHalf) continue;
                    for (int dy = -down; dy <= up; dy++)
                    {
                        pos.Set(fx + dx, fy + dy, fz + dz);
                        var b = ba.GetBlock(pos);
                        if (IsCuttablePlant(b))
                        {
                            if (!CanBreak(player, pos)) { denied++; continue; }
                            int band = (int)(dist / 2);
                            if (!bands.TryGetValue(band, out var lst)) bands[band] = lst = new List<BlockPos>();
                            lst.Add(pos.Copy());
                        }
                        else if (maxTrees > 0 && IsNaturalLog(b))
                        {
                            logs.Add((pos.Copy(), dist));
                        }
                    }
                }
            }

            // The blast itself: blades of wind slicing out (drawn by the effects renderer on each client), and a whoosh.
            var eye = e.Pos.XYZ.Add(e.LocalEyePos);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), eye.X, eye.Y, eye.Z, null, true, 32, 1f);
            var fanFrom = feet.AddCopy(0, 0.6, 0);
            JutsuFxSystem.SendCone(sapi, NatureSystem.Wind, WindJutsu.Kamaitachi, fanFrom, fanFrom + flat * range, (float)(Math.Acos(cosHalf) * GameMath.RAD2DEG));

            // Cut plants outward, a band every 50 ms.
            int delay = 0;
            foreach (var kv in bands)
            {
                var list = kv.Value;
                if (delay == 0) CutPlants(player, list);
                else sapi.Event.RegisterCallback(_ => CutPlants(player, list), delay);
                delay += 50;
            }

            // Fell the nearest trees (one per 300 ms so a big forest doesn't land in one tick).
            int felled = 0;
            if (maxTrees > 0 && logs.Count > 0)
            {
                var done = new HashSet<BlockPos>();
                int treeDelay = 150;
                foreach (var (logPos, _) in logs.OrderBy(l => l.dist))
                {
                    if (felled >= maxTrees) break;
                    if (done.Contains(logPos)) continue;
                    var tree = FindTree(logPos);
                    if (tree == null || tree.Count == 0) continue;
                    foreach (var p in tree) done.Add(p);
                    if (tree.Count > Math.Max(10, cfg.KamaitachiMaxTreeBlocks)) continue;
                    if (tree.Any(p => !CanBreak(player, p))) { denied++; continue; }
                    felled++;
                    var t = tree;
                    var at = logPos.Copy();
                    sapi.Event.RegisterCallback(_ => FellTree(player, t, at), treeDelay);
                    treeDelay += 300;
                }
            }

            // Anyone in the swath gets cut and shoved back.
            float dmg = WindJutsu.CutDamage(cfg, e);
            bool anyHit = false;
            if (dmg > 0)
            {
                var victims = sapi.World.GetEntitiesAround(feet, range + 1, up + 2, x => x != e && x.Alive && x.IsInteractable && x is not EntityElementBolt);
                foreach (var v in victims)
                {
                    var to = v.Pos.XYZ.Sub(feet);
                    to.Y = 0;
                    double d = to.Length();
                    if (d > range + 0.5 || d < 0.01) continue;
                    if ((to.X * flat.X + to.Z * flat.Z) / d < cosHalf) continue;
                    if (v.Pos.Y < feet.Y - down - 1 || v.Pos.Y > feet.Y + up + 1) continue;
                    float hit = dmg;
                    if (v is EntityPlayer && NatureSystem.Beats(NatureSystem.Wind, NatureSystem.GetPrimary(v))) hit *= 1f + cfg.PvpAdvantageBonus;
                    v.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        SourceEntity = e,
                        CauseEntity = e,
                        SourcePos = feet,
                        Type = EnumDamageType.SlashingAttack,
                        KnockbackStrength = KnockbackCompat.Strength(cfg.KamaitachiKnockback)
                    }, hit);
                    anyHit = true;
                }
            }
            if (anyHit)
            {
                sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltHitXp);
                sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, WindJutsu.Kamaitachi, cfg.ProficiencyPerBoltHit);
            }

            int cut = bands.Values.Sum(l => l.Count);
            if (denied > 0 && cut == 0 && felled == 0)
                player.SendIngameError("shinobiarts-claimed", "The wind can't cut on land claimed by someone else.");
        }

        void CutPlants(IServerPlayer player, List<BlockPos> list)
        {
            var ba = sapi.World.BlockAccessor;
            bool scytheDrops = Config.KamaitachiScytheDrops;
            foreach (var p in list)
            {
                var b = ba.GetBlock(p);
                if (!IsCuttablePlant(b)) continue; // changed since the cast
                // Drops that need a knife or scythe (dry grass from tall grass): the wind counts as a blade.
                List<ItemStack> extra = null;
                if (scytheDrops && b.Drops != null)
                {
                    var seen = new HashSet<string>();
                    foreach (var drop in b.Drops)
                    {
                        if (drop?.Tool == null || (drop.Tool != EnumTool.Scythe && drop.Tool != EnumTool.Knife)) continue;
                        string key = drop.Code?.ToString() ?? "";
                        if (!seen.Add(key)) continue; // knife and scythe entries are the same drop
                        var stack = drop.GetNextItemStack(1f);
                        if (stack != null) (extra ??= new List<ItemStack>()).Add(stack);
                    }
                }
                ba.BreakBlock(p, player);
                ba.MarkBlockDirty(p);
                if (extra != null)
                    foreach (var s in extra) sapi.World.SpawnItemEntity(s, new Vec3d(p.X + 0.5, p.Y + 0.4, p.Z + 0.5));
            }
            if (list.Count > 0)
            {
                var mid = list[list.Count / 2];
                sapi.World.SpawnParticles(new SimpleParticleProperties(6 + list.Count / 2, 10 + list.Count / 2, ColorUtil.ToRgba(200, 95, 150, 60),
                    new Vec3d(mid.X - 1, mid.Y + 0.1, mid.Z - 1), new Vec3d(mid.X + 2, mid.Y + 0.9, mid.Z + 2),
                    new Vec3f(-0.8f, 0.3f, -0.8f), new Vec3f(0.8f, 1.4f, 0.8f), 1.2f, 0.4f, 0.2f, 0.5f, EnumParticleModel.Quad));
            }
        }

        // ---- Tree felling: the vanilla axe's own tree finder ----

        static object axeItem;
        static MethodInfo findTree;
        static bool axeLooked;

        Stack<BlockPos> FindTree(BlockPos log)
        {
            if (!axeLooked)
            {
                axeLooked = true;
                try
                {
                    foreach (var item in sapi.World.Items)
                    {
                        if (item == null) continue;
                        for (var t = item.GetType(); t != null && t != typeof(object); t = t.BaseType)
                        {
                            if (t.Name != "ItemAxe") continue;
                            findTree = t.GetMethod("FindTree", BindingFlags.Public | BindingFlags.Instance, null,
                                new[] { typeof(IWorldAccessor), typeof(BlockPos), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }, null);
                            if (findTree != null) axeItem = item;
                            break;
                        }
                        if (axeItem != null) break;
                    }
                }
                catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] Kamaitachi: could not find the axe's tree finder: {0}", ex.Message); }
                if (axeItem == null) sapi.Logger.Warning("[shinobiarts] Kamaitachi: no axe with FindTree found; tree felling is off.");
            }
            if (axeItem == null) return null;
            try
            {
                var args = new object[] { sapi.World, log, 0, 0 };
                return findTree.Invoke(axeItem, args) as Stack<BlockPos>;
            }
            catch (Exception ex)
            {
                sapi.Logger.Warning("[shinobiarts] Kamaitachi: tree finder failed at {0}: {1}", log, ex.InnerException?.Message ?? ex.Message);
                return null;
            }
        }

        void FellTree(IServerPlayer player, Stack<BlockPos> tree, BlockPos at)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            // Same drop rules as the axe: leaves drop less the more of them there are.
            float leavesMul = 1, branchyMul = 0.8f;
            int broken = 0;
            while (tree.Count > 0)
            {
                var p = tree.Pop();
                var b = ba.GetBlock(p);
                if (b == null || b.Id == 0) continue;
                bool isLeaves = b.BlockMaterial == EnumBlockMaterial.Leaves;
                bool isBranchy = b.Code?.Path.Contains("branchy") == true;
                if (!isLeaves && b.BlockMaterial != EnumBlockMaterial.Wood) continue; // something else moved in since
                ba.BreakBlock(p, player, isLeaves ? leavesMul : (isBranchy ? branchyMul : 1));
                broken++;
                if (isLeaves && leavesMul > 0.03f) leavesMul *= 0.85f;
                if (isBranchy && branchyMul > 0.015f) branchyMul *= 0.7f;
            }
            if (broken > 0)
            {
                world.PlaySoundAt(new AssetLocation("game", broken > 35 ? "sounds/effect/treefell" : "sounds/block/chop2"), at.X + 0.5, at.Y + 0.5, at.Z + 0.5, null, false, 32,
                    GameMath.Clamp(broken / 100f, 0.4f, 1f));
            }
        }

        // ================= Fūton: Ichijin no Jutsu =================

        public void CastIchijin(IServerPlayer player, ToggleAbilityPacket packet)
        {
            if (!Prepare(player, WindJutsu.Ichijin, "Gust of Wind")) return;
            var e = player.Entity;
            var cfg = Config;
            var aim = AimDir(e, packet);
            var eye = e.Pos.XYZ.Add(e.LocalEyePos);
            float range = Math.Max(3f, WindJutsu.GustRange(cfg, e));
            double halfAngle = GameMath.Clamp(cfg.IchijinHalfAngle, 5f, 80f) * GameMath.DEG2RAD;
            double cosHalf = Math.Cos(halfAngle);

            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), eye.X, eye.Y, eye.Z, null, true, 32, 1.2f);
            var gustFrom = eye.AddCopy(aim.X * 0.6, -0.3, aim.Z * 0.6);
            JutsuFxSystem.SendCone(sapi, NatureSystem.Wind, WindJutsu.Ichijin, gustFrom, gustFrom + aim * range, (float)(halfAngle * 0.6 * GameMath.RAD2DEG));

            // Boats: the one whose sails the aim passes closest to (a big ship's hull reaches wide).
            Entity best = null;
            double bestScore = double.MaxValue;
            var candidates = sapi.World.GetEntitiesAround(eye, range + 12, range + 8, x => IsBoat(x));
            foreach (var boat in candidates)
            {
                var c = BoatCenter(boat);
                var to = c - eye;
                double t = to.Dot(aim);
                if (t <= 0 || t > range + BoatRadius(boat)) continue;
                double miss = (to - aim * t).Length();
                double allow = Math.Max(BoatRadius(boat), Math.Tan(halfAngle) * t);
                if (miss > allow) continue;
                double score = miss / Math.Max(0.5, allow) + t / range * 0.25;
                if (score < bestScore) { bestScore = score; best = boat; }
            }

            if (best != null)
            {
                int sails = SailState(best);
                if (sails == 0)
                    player.SendIngameError("shinobiarts-nosail", "That boat has no sail raised to catch the wind.");
                else
                {
                    long now = sapi.World.ElapsedMilliseconds;
                    float seconds = Math.Max(1f, WindJutsu.GustSeconds(cfg, e));
                    float drive = (float)(VanillaFullSail * WindJutsu.GustSailPower(cfg, e));
                    gusts[best.EntityId] = (best, now, now + (long)(seconds * 1000), drive);
                    best.WatchedAttributes.SetFloat(WindJutsu.BoatGustAttr, drive);
                    if (gustTickId == 0) gustTickId = sapi.Event.RegisterGameTickListener(GustTick, 200);
                    var c = BoatCenter(best);
                    sapi.World.SpawnParticles(new SimpleParticleProperties(40, 60, ColorUtil.ToRgba(110, 235, 240, 245),
                        c.AddCopy(-1.5, 0, -1.5), c.AddCopy(1.5, 3, 1.5),
                        new Vec3f((float)aim.X * 2 - 0.3f, -0.1f, (float)aim.Z * 2 - 0.3f), new Vec3f((float)aim.X * 4 + 0.3f, 0.3f, (float)aim.Z * 4 + 0.3f),
                        1.5f, -0.01f, 0.4f, 1.0f, EnumParticleModel.Quad)
                    { WindAffected = false });
                    sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, WindJutsu.Ichijin, cfg.ProficiencyPerBoltHit);
                    sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltHitXp);
                }
            }

            // Creatures in the gust are blown back (smaller ones further). Players are left alone:
            // pushing a player from the server rubber-bands.
            float push = cfg.IchijinCreaturePush * ProficiencySystem.Power(e, WindJutsu.Ichijin);
            if (push > 0)
            {
                foreach (var v in sapi.World.GetEntitiesAround(eye, range, range, x => x != e && x.Alive && x is EntityAgent && x is not EntityPlayer))
                {
                    var to = v.Pos.XYZ.Add(0, v.CollisionBox?.Y2 / 2 ?? 0.5, 0) - eye;
                    double d = to.Length();
                    if (d < 0.01 || d > range || to.Dot(aim) / d < cosHalf) continue;
                    double size = Math.Max(0.3, (v.CollisionBox?.XSize ?? 0.6) * (v.CollisionBox?.YSize ?? 1));
                    double k = push * (1 - d / range * 0.5) / Math.Sqrt(size);
                    v.Pos.Motion.Add(aim.X * k, 0.1 + 0.05 * k, aim.Z * k);
                }
            }
        }

        // ================= Fūton: Dai Tatsumaki no Jutsu =================

        /// <summary>A live tornado.</summary>
        sealed class Tornado
        {
            public IServerPlayer Caster;
            public Vec3d Start, End;
            public long StartMs, EndMs;
            public float Radius, Height, Damage;
            public long NextDamageMs, NextTearMs;
            public bool HitAny;
            /// <summary>Creatures caught in the funnel, to fling out at the end.</summary>
            public readonly HashSet<long> Caught = new();
        }

        readonly List<Tornado> tornadoes = new();
        long tornadoTickId;
        const int TornadoTickMs = 50;

        public void CastTornado(IServerPlayer player, ToggleAbilityPacket packet)
        {
            if (!Prepare(player, WindJutsu.DaiTatsumaki, "Great Tornado")) return;
            var e = player.Entity;
            var cfg = Config;
            var aim = AimDir(e, packet);
            var eye = e.Pos.XYZ.Add(e.LocalEyePos);
            float range = Math.Max(4f, WindJutsu.TornadoRange(cfg, e));
            var ba = sapi.World.BlockAccessor;

            // Where it forms: the first solid block along the aim, or the end of the range; then down to the ground.
            Vec3d at = eye.Clone();
            var pos = new BlockPos(0, 0, 0, 0);
            for (double d = 1; d <= range; d += 0.5)
            {
                var p = eye + aim * d;
                pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
                var b = ba.GetBlock(pos);
                var boxes = b?.GetCollisionBoxes(ba, pos);
                if (boxes != null && boxes.Length > 0) break;
                at = p;
            }
            double ground = WaterFx.GroundBelow(sapi.World, at, 12);
            if (double.IsNaN(ground))
            {
                player.SendIngameError("shinobiarts-noground", "There is no ground there for a tornado to stand on.");
                return;
            }
            var start = new Vec3d(at.X, ground, at.Z);

            // It drifts on along the aim until a wall or a drop stops it; the path is worked out now so the
            // clients can draw it without updates.
            float seconds = Math.Max(1f, WindJutsu.TornadoSeconds(cfg, e));
            var flat = new Vec3d(aim.X, 0, aim.Z);
            if (flat.Length() < 0.05) flat = new Vec3d(1, 0, 0);
            flat.Normalize();
            double travel = cfg.TornadoDriftSpeed * seconds;
            var end = start.Clone();
            for (double d = 0.5; d <= travel; d += 0.5)
            {
                var p = start + flat * d;
                double g = WaterFx.GroundBelow(sapi.World, new Vec3d(p.X, end.Y + 1.5, p.Z), 3);
                if (double.IsNaN(g) || g > end.Y + 1.1) break;
                end.Set(p.X, g, p.Z);
            }

            long now = sapi.World.ElapsedMilliseconds;
            var t = new Tornado
            {
                Caster = player,
                Start = start,
                End = end,
                StartMs = now,
                EndMs = now + (long)(seconds * 1000),
                Radius = Math.Max(1f, WindJutsu.TornadoRadius(cfg, e)),
                Height = Math.Max(3f, WindJutsu.TornadoHeight(cfg, e)),
                Damage = WindJutsu.TornadoDamage(cfg, e),
                NextDamageMs = now + 500,
                NextTearMs = now + 300
            };
            tornadoes.Add(t);
            if (tornadoTickId == 0) tornadoTickId = sapi.Event.RegisterGameTickListener(TornadoTick, TornadoTickMs);
            JutsuFxSystem.SendTornado(sapi, start, end, t.Radius, t.Height, seconds);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), start.X, start.Y + 1, start.Z, null, true, 48, 1.4f);
        }

        void TornadoTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            var cfg = Config;
            for (int i = tornadoes.Count - 1; i >= 0; i--)
            {
                var t = tornadoes[i];
                if (now >= t.EndMs || t.Caster?.Entity == null)
                {
                    FlingOut(t);
                    tornadoes.RemoveAt(i);
                    continue;
                }
                double k = (now - t.StartMs) / (double)Math.Max(1, t.EndMs - t.StartMs);
                var basePos = new Vec3d(t.Start.X + (t.End.X - t.Start.X) * k, t.Start.Y + (t.End.Y - t.Start.Y) * k, t.Start.Z + (t.End.Z - t.Start.Z) * k);
                // Grows over its first half second.
                double grow = Math.Min(1.0, (now - t.StartMs) / 500.0);
                double radius = t.Radius * (0.4 + 0.6 * grow);
                double pull = radius * Math.Max(1f, cfg.TornadoPullRange);
                bool hurt = now >= t.NextDamageMs;
                if (hurt) t.NextDamageMs = now + 1000;
                var caster = t.Caster.Entity;
                var mid = basePos.AddCopy(0, t.Height / 2, 0);
                foreach (var v in sapi.World.GetEntitiesAround(mid, (float)pull + 1, t.Height / 2 + 2, x => x != caster && x.Alive && x.IsInteractable && x is EntityAgent))
                {
                    double dx = v.Pos.X - basePos.X, dz = v.Pos.Z - basePos.Z;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    double above = v.Pos.Y - basePos.Y;
                    if (dist > pull || above < -1.5 || above > t.Height + 1) continue;
                    bool inside = dist <= radius;
                    if (inside && hurt)
                    {
                        float hit = t.Damage;
                        if (v is EntityPlayer && NatureSystem.Beats(NatureSystem.Wind, NatureSystem.GetPrimary(v))) hit *= 1f + cfg.PvpAdvantageBonus;
                        v.ReceiveDamage(new DamageSource
                        {
                            Source = EnumDamageSource.Player,
                            SourceEntity = caster,
                            CauseEntity = caster,
                            SourcePos = mid,
                            Type = EnumDamageType.SlashingAttack
                        }, hit);
                        if (!t.HitAny)
                        {
                            t.HitAny = true;
                            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, WindJutsu.DaiTatsumaki, cfg.ProficiencyPerBoltHit);
                            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(caster, SkillSystem.Ninjutsu, cfg.BoltHitXp);
                        }
                    }
                    // Players are cut but not moved: pushing a player from the server rubber-bands.
                    if (v is EntityPlayer) continue;
                    MoveInTornado(v, dx, dz, dist, above, radius, pull, t, cfg.TornadoStrength);
                    if (inside) t.Caught.Add(v.EntityId);
                }
                if (cfg.TornadoTearsPlants && now >= t.NextTearMs)
                {
                    t.NextTearMs = now + 400;
                    TearPlants(t.Caster, basePos, radius);
                }
            }
            if (tornadoes.Count == 0 && tornadoTickId != 0)
            {
                sapi.Event.UnregisterGameTickListener(tornadoTickId);
                tornadoTickId = 0;
            }
        }

        /// <summary>Pull towards the funnel, swirl around it and, inside it, lift (motion is in blocks per game tick).</summary>
        static void MoveInTornado(Entity v, double dx, double dz, double dist, double above, double radius, double pull, Tornado t, float strength)
        {
            var m = v.Pos.Motion;
            double size = Math.Max(0.3, (v.CollisionBox?.XSize ?? 0.6) * (v.CollisionBox?.YSize ?? 1));
            double s = strength / Math.Sqrt(size);
            if (dist < 0.05) { dx = 0.05; dist = 0.05; }
            double inX = -dx / dist, inZ = -dz / dist;      // towards the axis
            double tanX = -inZ, tanZ = inX;                   // around it, counter-clockwise seen from above
            if (dist > radius)
            {
                // Outside: dragged in, harder the closer you are.
                double drag = 0.05 * s * (1 - (dist - radius) / Math.Max(0.5, pull - radius));
                m.X += inX * drag + tanX * drag * 0.5;
                m.Z += inZ * drag + tanZ * drag * 0.5;
                return;
            }
            // Inside: carried round the funnel a little in from its wall, and lifted to near its top.
            double want = radius * 0.55;
            double toward = (dist - want) * 0.06;
            double swirl = 0.22 * s;
            m.X += (inX * toward + tanX * swirl - m.X) * 0.35;
            m.Z += (inZ * toward + tanZ * swirl - m.Z) * 0.35;
            double top = t.Height * 0.75;
            double lift = above < top ? 0.12 * s : 0.02;
            m.Y += (lift - m.Y) * 0.4;
        }

        /// <summary>At the end, everything still in the funnel is flung outward.</summary>
        void FlingOut(Tornado t)
        {
            if (t.Caught.Count == 0) return;
            var cfg = Config;
            foreach (long id in t.Caught)
            {
                var v = sapi.World.GetEntityById(id);
                if (v == null || !v.Alive || v is EntityPlayer) continue;
                double dx = v.Pos.X - t.End.X, dz = v.Pos.Z - t.End.Z;
                double dist = Math.Max(0.1, Math.Sqrt(dx * dx + dz * dz));
                double s = cfg.TornadoStrength * 0.6;
                v.Pos.Motion.Add(dx / dist * s, 0.15, dz / dist * s);
            }
            t.Caught.Clear();
        }

        /// <summary>Tears up grass, flowers and reeds under the funnel (a few blocks at a time).</summary>
        void TearPlants(IServerPlayer player, Vec3d basePos, double radius)
        {
            var ba = sapi.World.BlockAccessor;
            int r = (int)Math.Ceiling(radius);
            var pos = new BlockPos(0, 0, 0, 0);
            int torn = 0;
            for (int dx = -r; dx <= r && torn < 12; dx++)
            {
                for (int dz = -r; dz <= r && torn < 12; dz++)
                {
                    if (dx * dx + dz * dz > radius * radius) continue;
                    for (int dy = -1; dy <= 2; dy++)
                    {
                        pos.Set((int)Math.Floor(basePos.X) + dx, (int)Math.Floor(basePos.Y) + dy, (int)Math.Floor(basePos.Z) + dz);
                        if (!IsCuttablePlant(ba.GetBlock(pos)) || !CanBreak(player, pos)) continue;
                        ba.BreakBlock(pos, player);
                        ba.MarkBlockDirty(pos);
                        torn++;
                    }
                }
            }
        }

        void GustTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            foreach (var id in gusts.Keys.ToList())
            {
                var g = gusts[id];
                var boat = g.boat;
                if (boat == null || !boat.Alive || now >= g.endMs || SailState(boat) == 0)
                {
                    boat?.WatchedAttributes.RemoveAttribute(WindJutsu.BoatGustAttr);
                    gusts.Remove(id);
                    continue;
                }
                // Full push, easing off over the last second and a half.
                float left = (g.endMs - now) / 1500f;
                float drive = g.drive * GameMath.Clamp(left, 0, 1);
                float cur = boat.WatchedAttributes.GetFloat(WindJutsu.BoatGustAttr);
                if (Math.Abs(cur - drive) > 0.02f) boat.WatchedAttributes.SetFloat(WindJutsu.BoatGustAttr, drive);
                if (now - g.startMs < 3000 || now % 1000 < 200) SailParticles(boat);
            }
            if (gusts.Count == 0 && gustTickId != 0)
            {
                sapi.Event.UnregisterGameTickListener(gustTickId);
                gustTickId = 0;
            }
        }

        void SailParticles(Entity boat)
        {
            var c = BoatCenter(boat);
            var fwd = boat.Pos.GetViewVector().ToVec3d().Mul(-1); // a boat moves along -view
            sapi.World.SpawnParticles(new SimpleParticleProperties(8, 14, ColorUtil.ToRgba(90, 235, 240, 245),
                c.AddCopy(-1, 0.5, -1), c.AddCopy(1, 3, 1),
                new Vec3f((float)fwd.X * 3, 0, (float)fwd.Z * 3), new Vec3f((float)fwd.X * 5, 0.2f, (float)fwd.Z * 5),
                1.2f, -0.01f, 0.4f, 0.9f, EnumParticleModel.Quad)
            { WindAffected = false });
        }

        // ---- Boat helpers (by type name, so no hard dependency on the survival mod's classes) ----

        static bool IsBoat(Entity e)
        {
            if (e == null || boatType == null) return false;
            return boatType.IsInstanceOfType(e);
        }

        static double BoatRadius(Entity boat)
        {
            var box = boat.SelectionBox ?? boat.CollisionBox;
            if (box == null) return 2;
            return Math.Max(1.5, Math.Max(box.XSize, box.ZSize) / 2);
        }

        static Vec3d BoatCenter(Entity boat)
        {
            var box = boat.SelectionBox ?? boat.CollisionBox;
            double h = box == null ? 1.5 : Math.Max(1.5, box.YSize * 0.6);
            return boat.Pos.XYZ.Add(0, h, 0);
        }

        /// <summary>
        /// 0 = no sail up (or no sail at all), 1 = half, 2 = full. Vanilla keeps it in "sailPosition";
        /// Seaworthy ships report it through their own SailDrive(); any other boat configured with
        /// sails counts as sailed.
        /// </summary>
        static int SailState(Entity boat)
        {
            var info = ClassInfo(boat.GetType());
            if (info.sailDrive != null)
            {
                try { return (double)info.sailDrive.Invoke(boat, null) > 0 ? 2 : 0; }
                catch { /* fall through to the vanilla rules */ }
            }
            bool hasSails = boat.Properties?.Attributes?["unfurlSails"].AsBool(false) == true;
            if (!hasSails) return 0;
            var wa = boat.WatchedAttributes;
            if (wa.HasAttribute("sailPosition")) return GameMath.Clamp(wa.GetInt("sailPosition", 0), 0, 2);
            return 2;
        }

        /// <summary>Anchored ships (Seaworthy) stay put whatever the wind.</summary>
        static bool Anchored(Entity boat)
        {
            var p = ClassInfo(boat.GetType()).anchorDown;
            if (p == null) return false;
            try { return (bool)p.GetValue(boat); } catch { return false; }
        }

        /// <summary>Per boat class: the class whose SeatsToMotion actually runs (so an override that calls base
        /// doesn't add the gust twice), and optional modded hooks (Seaworthy's SailDrive and AnchorDown).</summary>
        static readonly Dictionary<Type, (Type mostDerived, MethodInfo sailDrive, PropertyInfo anchorDown)> classInfo = new();

        static (Type mostDerived, MethodInfo sailDrive, PropertyInfo anchorDown) ClassInfo(Type t)
        {
            lock (classInfo)
            {
                if (!classInfo.TryGetValue(t, out var info))
                {
                    const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    var drive = t.GetMethod("SailDrive", any, null, Type.EmptyTypes, null);
                    if (drive != null && drive.ReturnType != typeof(double)) drive = null;
                    var anchor = t.GetProperty("AnchorDown", any);
                    if (anchor != null && anchor.PropertyType != typeof(bool)) anchor = null;
                    info = (t.GetMethod("SeatsToMotion", BindingFlags.Public | BindingFlags.Instance)?.DeclaringType, drive, anchor);
                    classInfo[t] = info;
                }
                return info;
            }
        }

        // ---- Harmony: add the gust's drive to every boat class's SeatsToMotion ----

        static void PatchBoats(ICoreAPI api)
        {
            try
            {
                boatType = AccessTools.TypeByName("Vintagestory.GameContent.EntityBoat");
                if (boatType == null) { api.Logger.Warning("[shinobiarts] Gust of Wind: EntityBoat not found; sails can't be pushed."); return; }
                harmony = new Harmony(HarmonyId);
                var postfix = new HarmonyMethod(typeof(WindJutsuSystem), nameof(SeatsToMotionPostfix));
                int patched = 0;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
                    catch { continue; }
                    foreach (var t in types)
                    {
                        if (t == null || !boatType.IsAssignableFrom(t)) continue;
                        var m = t.GetMethod("SeatsToMotion", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        if (m == null || m.IsAbstract) continue;
                        try { harmony.Patch(m, postfix: postfix); patched++; }
                        catch (Exception ex) { api.Logger.Warning("[shinobiarts] Gust of Wind: could not patch {0}.SeatsToMotion: {1}", t.FullName, ex.Message); }
                    }
                }
                api.Logger.Notification("[shinobiarts] Gust of Wind: patched {0} boat class(es).", patched);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Gust of Wind: boat patch failed: {0}", ex.Message);
            }
        }

        /// <summary>Adds the gust's drive (set on the boat by the server) to the forward motion the boat wants this step.</summary>
        public static void SeatsToMotionPostfix(Entity __instance, float __0, Vec2d __result, MethodBase __originalMethod)
        {
            if (__result == null || __instance == null) return;
            float drive = __instance.WatchedAttributes.GetFloat(WindJutsu.BoatGustAttr, 0);
            if (drive <= 0) return;
            if (__instance.World?.Side == EnumAppSide.Server && (serverInstance == null || !serverInstance.gusts.ContainsKey(__instance.EntityId)))
            {
                // A gust left over from before a restart: nothing is timing it, so drop it.
                __instance.WatchedAttributes.RemoveAttribute(WindJutsu.BoatGustAttr);
                return;
            }
            if (__originalMethod?.DeclaringType != ClassInfo(__instance.GetType()).mostDerived) return; // base call from an override: only once
            if (Anchored(__instance)) return;
            __result.X += __0 * drive;
        }
    }
}
