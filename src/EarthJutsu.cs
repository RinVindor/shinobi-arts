using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Two utility Earth jutsu (names and ranks from the ND20 Redux jutsu section):
    ///
    /// Ninpō: Chisendō Tanchi (Ninja Art: Tremorsense), C-rank, hand seals.
    ///   While on, ore within range glows for you only, outlined through solid rock. Range grows with proficiency
    ///   (4 blocks at Beginner to 12 at Master by default).
    ///
    /// Doton: Ishi Nanka no Jutsu (Soften Stone Technique), C-rank, hand seals. Code "dochuuengyou" (kept from
    ///   when this toggle was called Underground Displacement, so mastery and hotbar slots carry over; the real
    ///   burrowing Underground Displacement is EarthBurrowJutsu.cs).
    ///   Source: ND20 Redux v1.30 p.171 (Ishi Nanka no Jutsu, Ninjutsu (Doton), Rank 5 (C), components C, H:
    ///   turns stone to sand by touch). While on, your bare hands break stone and ore like a copper pickaxe, and dig soil, sand and gravel like a copper shovel (speed and
    ///   tool tier read from the game's copper tools). Speed grows with proficiency.
    ///
    /// Both are toggles that drain chakra while on, like Water Walking.
    /// </summary>
    public static class EarthJutsu
    {
        public const string OreSense = "chisendoutanchi";
        public const string StoneMining = "dochuuengyou";

        /// <summary>Same unlock level as the other C-rank elemental jutsu.</summary>
        public const int UnlockLevel = 5;

        public static bool Is(string code) => code == OreSense || code == StoneMining;

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = OreSense,
                English = "Ninja Art: Tremorsense",
                Romaji = "Ninpō: Chisendō Tanchi",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
            yield return new JutsuInfo
            {
                Code = StoneMining,
                English = "Soften Stone Technique",
                Romaji = "Doton: Ishi Nanka no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = OreSense,
                Name = "Tremorsense",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
            yield return new NinjaAbility
            {
                Code = StoneMining,
                Name = "Soften Stone",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
        }

        public static string Improves(string code) => code switch
        {
            OreSense => "senses ore further away, lower chakra drain; seals become automatic at Adept",
            StoneMining => "digs stone and soil faster (up to a tier better than copper at Master), lower chakra drain; seals become automatic at Adept",
            _ => null
        };

        /// <summary>0..1 progress through the proficiency tiers.</summary>
        static float TierFraction(Entity e, string code) => ProficiencySystem.GetTier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        public static float SenseRange(ShinobiConfig cfg, Entity e)
            => (cfg.OreSenseRangeAtBeginner + (cfg.OreSenseRangeAtMaster - cfg.OreSenseRangeAtBeginner) * TierFraction(e, OreSense)) * JutsuMods.ReachMul(e, OreSense);

        public static float MiningSpeedMul(ShinobiConfig cfg, Entity e)
            => 1f + (cfg.StoneMiningSpeedAtMaster - 1f) * TierFraction(e, StoneMining);

        public static int MiningTierBonus(ShinobiConfig cfg, Entity e)
            => ProficiencySystem.GetTier(e, StoneMining) >= ProficiencySystem.TierNames.Length - 1 ? cfg.StoneMiningTierBonusAtMaster : 0;
    }

    /// <summary>
    /// Server: per-block chakra cost, XP and proficiency for bare-hand mining.
    /// Client: the ore glow (rescanned once a second, only while Tremorsense is on, drawn
    /// with the game's own block highlights: no render hook of ours) and the mining speed patch.
    /// </summary>
    public class EarthJutsuSystem : ModSystem
    {
        const int HighlightSlot = 7341;
        const string HarmonyId = "shinobiarts.earthmining";
        static bool patched;

        static ShinobiConfig cfg;
        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        Harmony harmony;

        public override double ExecuteOrder() => 0.08;

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.DidBreakBlock += OnDidBreakBlock;

            // The server refuses any break whose tool tier is below the block's required tier,
            // and an empty hand counts as tier 0, so stone broken by hand popped back. While the
            // server handles a break from a player using this jutsu bare-handed, stone and ore
            // the jutsu can break report a required tier of 0.
            if (!serverPatched)
            {
                var tryModify = AccessTools.Method("Vintagestory.Server.ServerSystemBlockSimulation:TryModifyBlockInWorld");
                var reqTier = AccessTools.Method(typeof(Block), nameof(Block.GetRequiredMiningTier), new[] { typeof(IWorldAccessor), typeof(BlockPos) });
                if (tryModify == null || reqTier == null)
                    api.Logger.Error("[shinobiarts] Could not find the server's block break check; bare-hand stone mining will be undone by the server.");
                else
                {
                    serverHarmony = new Harmony(HarmonyId + ".server");
                    serverHarmony.Patch(tryModify,
                        prefix: new HarmonyMethod(typeof(EarthJutsuSystem), nameof(ServerBreakPrefix)),
                        finalizer: new HarmonyMethod(typeof(EarthJutsuSystem), nameof(ServerBreakFinalizer)));
                    serverHarmony.Patch(reqTier, postfix: new HarmonyMethod(typeof(EarthJutsuSystem), nameof(RequiredTierPostfix)));
                    serverPatched = true;
                }
            }
        }

        static bool serverPatched;
        Harmony serverHarmony;

        /// <summary>Tool tier the bare-handed jutsu user may break during the current server break, or -1.</summary>
        [ThreadStatic] static int bareHandTier;
        [ThreadStatic] static bool bareHandSet;

        static void ServerBreakPrefix(object player)
        {
            bareHandSet = false;
            try
            {
                var e = (player as IPlayer)?.Entity;
                if (e == null || cfg == null || !e.Alive) return;
                if (((IPlayer)player).InventoryManager?.ActiveHotbarSlot?.Empty != true) return;
                if (!AbilitySystem.IsActive(e, EarthJutsu.StoneMining)) return;
                bareHandTier = (Pickaxe(e.Api)?.ToolTier ?? 2) + EarthJutsu.MiningTierBonus(cfg, e);
                bareHandSet = true;
            }
            catch { bareHandSet = false; }
        }

        static System.Exception ServerBreakFinalizer(System.Exception __exception)
        {
            bareHandSet = false;
            return __exception;
        }

        static void RequiredTierPostfix(Block __instance, IWorldAccessor world, BlockPos pos, ref int __result)
        {
            if (!bareHandSet || __result <= 0 || __result > bareHandTier) return;
            try
            {
                var mat = __instance.GetBlockMaterial(world.BlockAccessor, pos);
                if (mat == EnumBlockMaterial.Stone || mat == EnumBlockMaterial.Ore) __result = 0;
            }
            catch { }
        }

        void OnDidBreakBlock(IServerPlayer player, int oldBlockId, BlockSelection blockSel)
        {
            var e = player?.Entity;
            if (e == null || !AbilitySystem.IsActive(e, EarthJutsu.StoneMining)) return;
            if (player.WorldData.CurrentGameMode == EnumGameMode.Creative) return;
            if (player.InventoryManager.ActiveHotbarSlot?.Empty == false) return;
            var block = sapi.World.GetBlock(oldBlockId);
            if (block == null) return;
            bool stone = block.BlockMaterial == EnumBlockMaterial.Stone || block.BlockMaterial == EnumBlockMaterial.Ore;
            if (!stone && !ShovelDigs(sapi, block.BlockMaterial)) return;

            float cost = cfg.StoneMiningChakraPerBlock * ProficiencySystem.CostMul(e, EarthJutsu.StoneMining)
                * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
            using (ChakraSenseSystem.Scope(EarthJutsu.StoneMining)) sapi.ModLoader.GetModSystem<ChakraSystem>().Spend(e, cost, 0f);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.StoneMiningXpPerBlock);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, EarthJutsu.StoneMining, cfg.StoneMiningProficiencyPerBlock);
        }

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(OreSenseTick, Math.Max(250, (int)(cfg.OreSenseScanSeconds * 1000)));

            // Breaking progress is worked out on the client, so the speed patch lives here.
            if (!patched)
            {
                var method = AccessTools.Method(typeof(Block), nameof(Block.OnGettingBroken));
                if (method == null) api.Logger.Error("[shinobiarts] Could not find block breaking code; bare-hand mining won't work.");
                else
                {
                    harmony = new Harmony(HarmonyId);
                    harmony.Patch(method, postfix: new HarmonyMethod(typeof(EarthJutsuSystem), nameof(BreakingPostfix)));
                    patched = true;
                }
            }
        }


        // ---- Bare-hand mining ----

        static Item pickaxe;
        static bool pickaxeLooked;

        /// <summary>The tool whose speed and tier bare hands copy (copper pickaxe by default).</summary>
        static Item Pickaxe(ICoreAPI api)
        {
            if (!pickaxeLooked)
            {
                pickaxeLooked = true;
                pickaxe = api.World.GetItem(new AssetLocation(cfg.StoneMiningSpeedOf ?? "game:pickaxe-copper"));
                if (pickaxe == null) api.Logger.Warning("[shinobiarts] {0} not found; bare-hand mining uses built-in copper pickaxe values.", cfg.StoneMiningSpeedOf);
            }
            return pickaxe;
        }

        static Item shovel;
        static bool shovelLooked;

        /// <summary>The tool whose digging speed bare hands copy for soil, sand, gravel etc. (copper shovel by default).</summary>
        static Item Shovel(ICoreAPI api)
        {
            if (!shovelLooked)
            {
                shovelLooked = true;
                if (!string.IsNullOrEmpty(cfg.StoneMiningDigSpeedOf))
                {
                    shovel = api.World.GetItem(new AssetLocation(cfg.StoneMiningDigSpeedOf));
                    if (shovel == null) api.Logger.Warning("[shinobiarts] {0} not found; bare-hand digging is off.", cfg.StoneMiningDigSpeedOf);
                }
            }
            return shovel;
        }

        /// <summary>Whether the shovel digs this material (stone and ore are left to the pickaxe).</summary>
        static bool ShovelDigs(ICoreAPI api, EnumBlockMaterial mat)
            => mat != EnumBlockMaterial.Stone && mat != EnumBlockMaterial.Ore
               && Shovel(api)?.MiningSpeed is { } speeds && speeds.TryGetValue(mat, out float v) && v > 0f;

        static void BreakingPostfix(Block __instance, IPlayer player, BlockSelection blockSel, float remainingResistance, float dt, ref float __result)
        {
            try
            {
                var e = player?.Entity;
                if (e == null || dt <= 0 || blockSel?.Position == null || cfg == null) return;
                if (player.InventoryManager?.ActiveHotbarSlot?.Empty != true) return; // bare hands only
                if (!AbilitySystem.IsActive(e, EarthJutsu.StoneMining)) return;

                var api = e.Api;
                var mat = __instance.GetBlockMaterial(api.World.BlockAccessor, blockSel.Position);
                if (mat != EnumBlockMaterial.Stone && mat != EnumBlockMaterial.Ore)
                {
                    // Digging: soil, sand, gravel and the like, at the shovel's speed and tier.
                    var sh = Shovel(api);
                    if (sh?.MiningSpeed == null || !sh.MiningSpeed.TryGetValue(mat, out float digSpeed) || digSpeed <= 0f) return;
                    if (__instance.GetRequiredMiningTier(api.World, blockSel.Position) > sh.ToolTier + EarthJutsu.MiningTierBonus(cfg, e)) return;
                    float dig = remainingResistance - digSpeed * GlobalConstants.ToolMiningSpeedModifier * EarthJutsu.MiningSpeedMul(cfg, e) * dt;
                    if (dig < __result) __result = dig;
                    ToggleUseSystem.LastDigMs = Environment.TickCount64;
                    return;
                }

                var tool = Pickaxe(api);
                int tier = (tool?.ToolTier ?? 2) + EarthJutsu.MiningTierBonus(cfg, e);
                if (__instance.GetRequiredMiningTier(api.World, blockSel.Position) > tier) return;

                float baseSpeed = 0f;
                if (tool?.MiningSpeed != null) tool.MiningSpeed.TryGetValue(mat, out baseSpeed);
                if (baseSpeed <= 0f) baseSpeed = mat == EnumBlockMaterial.Ore ? cfg.StoneMiningFallbackOreSpeed : cfg.StoneMiningFallbackStoneSpeed;

                float speed = baseSpeed * GlobalConstants.ToolMiningSpeedModifier
                    * e.Stats.GetBlended("miningSpeedMul") * EarthJutsu.MiningSpeedMul(cfg, e);
                float wanted = remainingResistance - speed * dt;
                if (wanted < __result) __result = wanted;
                ToggleUseSystem.LastDigMs = Environment.TickCount64;
            }
            catch
            {
                // Never break block breaking itself.
            }
        }

        // ---- Ore glow ----

        bool highlighting;
        readonly HashSet<long> shown = new();

        void OreSenseTick(float dt)
        {
            var player = capi.World.Player;
            var e = player?.Entity;
            if (e == null) return;

            if (!e.Alive || !AbilitySystem.IsActive(e, EarthJutsu.OreSense))
            {
                if (highlighting) Clear(player);
                return;
            }

            xray ??= new OreXrayRenderer(capi);
            int r = (int)Math.Round(EarthJutsu.SenseRange(cfg, e));
            var ba = capi.World.BlockAccessor;
            var center = e.Pos.AsBlockPos;
            var tmp = center.Copy();
            var positions = new List<BlockPos>();
            var colors = new List<int>();
            var found = new HashSet<long>();
            int r2 = r * r;

            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (dx * dx + dy * dy + dz * dz > r2) continue;
                        tmp.Set(center.X + dx, center.Y + dy, center.Z + dz);
                        var block = ba.GetBlock(tmp);
                        if (block == null || block.Id == 0) continue;
                        int color = OreColorOf(block);
                        if (color == NotOre) continue;
                        positions.Add(tmp.Copy());
                        colors.Add(color);
                        found.Add(((long)tmp.X << 36) ^ ((long)tmp.Y << 18) ^ tmp.Z);
                    }

            ToggleUseSystem.OreShowing = found.Count > 0;
            // Only rebuild when what's in range changed.
            if (highlighting && found.SetEquals(shown)) return;
            shown.Clear();
            shown.UnionWith(found);
            // The game's highlight tints ore you can see; the outlines below show it through rock.
            capi.World.HighlightBlocks(player, HighlightSlot, positions, colors, EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Arbitrary);
            xray.SetOres(positions, colors);
            highlighting = true;
        }

        OreXrayRenderer xray;

        // Per block id: its glow colour, or NotOre. A Tremorsense scan reads thousands of blocks;
        // this saves a text comparison on each (the old check compared block names one by one).
        const int NotOre = 0;
        int[] oreColorById;
        bool[] oreKnownById;

        int OreColorOf(Block block)
        {
            int id = block.Id;
            if (id < 0) return NotOre;
            if (oreColorById == null || id >= oreColorById.Length)
            {
                int n = Math.Max(id + 1, capi.World.Blocks.Count);
                Array.Resize(ref oreColorById, n);
                Array.Resize(ref oreKnownById, n);
            }
            if (!oreKnownById[id])
            {
                bool ore = block.BlockMaterial == EnumBlockMaterial.Ore || block.Code?.Path.StartsWith("ore-") == true;
                int c = ore ? OreColor(block.Code?.Path ?? "") : NotOre;
                if (ore && c == NotOre) c = 1; // keep an ore with a fully clear colour from reading as "not ore"
                oreColorById[id] = c;
                oreKnownById[id] = true;
            }
            return oreColorById[id];
        }

        void Clear(IPlayer player)
        {
            capi.World.HighlightBlocks(player, HighlightSlot, new List<BlockPos>(), new List<int>(), EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Arbitrary);
            xray?.SetOres(null, null);
            shown.Clear();
            highlighting = false;
            ToggleUseSystem.OreShowing = false;
        }

        public override void Dispose()
        {
            if (harmony != null) { harmony.UnpatchAll(HarmonyId); patched = false; }
            if (serverHarmony != null) { serverHarmony.UnpatchAll(HarmonyId + ".server"); serverPatched = false; }
            xray?.Dispose();
            xray = null;
        }

        /// <summary>A glow colour that hints at what the ore is.</summary>
        static int OreColor(string path)
        {
            (int r, int g, int b) c =
                path.Contains("copper") || path.Contains("malachite") ? (240, 130, 50) :
                path.Contains("cassiterite") ? (200, 200, 210) :
                path.Contains("gold") ? (255, 215, 40) :
                path.Contains("silver") ? (235, 240, 255) :
                path.Contains("galena") ? (110, 120, 150) :
                path.Contains("sphalerite") ? (90, 200, 180) :
                path.Contains("bismuthinite") ? (230, 140, 200) :
                path.Contains("hematite") || path.Contains("limonite") || path.Contains("magnetite") ? (200, 60, 50) :
                path.Contains("pentlandite") ? (180, 220, 80) :
                path.Contains("lignite") || path.Contains("bituminous") || path.Contains("anthracite") || path.Contains("coal") ? (70, 70, 70) :
                path.Contains("quartz") ? (220, 240, 255) :
                path.Contains("sulfur") ? (240, 240, 80) :
                path.Contains("cinnabar") ? (230, 30, 60) :
                path.Contains("lapis") ? (40, 80, 230) :
                path.Contains("olivine") ? (120, 200, 60) :
                (255, 170, 60);
            return ColorUtil.ColorFromRgba(c.r, c.g, c.b, cfg?.OreSenseGlowAlpha ?? 110);
        }
    }

    /// <summary>
    /// Tremorsense outlines: a coloured wireframe box around each sensed ore block, drawn
    /// with the depth test off so it shows through stone. One mesh per ore colour, rebuilt
    /// only when the ore in range changes (at most once a scan). The renderer is registered
    /// only while there is ore to show, so it costs nothing while Tremorsense is off.
    /// </summary>
    public class OreXrayRenderer : IRenderer
    {
        readonly ICoreClientAPI capi;
        readonly List<(MeshRef mesh, Vec4f color)> groups = new();
        readonly Matrixf mvMat = new Matrixf();
        BlockPos origin;
        bool registered;

        public OreXrayRenderer(ICoreClientAPI capi) { this.capi = capi; }

        public double RenderOrder => 0.9;
        public int RenderRange => 99;

        public void SetOres(List<BlockPos> positions, List<int> colors)
        {
            DisposeMeshes();
            if (positions != null && positions.Count > 0)
            {
                origin = positions[0].Copy();
                var byColor = new Dictionary<int, MeshData>();
                for (int i = 0; i < positions.Count; i++)
                {
                    int c = colors[i];
                    if (!byColor.TryGetValue(c, out var m))
                    {
                        m = new MeshData(64, 96, false, false, true, true);
                        m.SetMode(EnumDrawMode.Lines);
                        byColor[c] = m;
                    }
                    var p = positions[i];
                    AddBox(m, p.X - origin.X, p.Y - origin.Y, p.Z - origin.Z);
                }
                foreach (var kv in byColor)
                {
                    var m = kv.Value;
                    m.Flags = new int[m.VerticesCount];
                    for (int i = 0; i < m.Flags.Length; i++) m.Flags[i] = 1 << 8;
                    int c = kv.Key;
                    var color = new Vec4f(ColorUtil.ColorR(c) / 255f, ColorUtil.ColorG(c) / 255f, ColorUtil.ColorB(c) / 255f, 1f);
                    groups.Add((capi.Render.UploadMesh(m), color));
                }
            }

            bool want = groups.Count > 0;
            if (want && !registered) { capi.Event.RegisterRenderer(this, EnumRenderStage.AfterFinalComposition, "shinobiarts-tremorsense"); registered = true; }
            else if (!want && registered) { capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterFinalComposition); registered = false; }
        }

        /// <summary>The 12 edges of a box slightly inside block (x, y, z), white (tinted by the shader colour).</summary>
        static void AddBox(MeshData m, float x, float y, float z)
        {
            const float a = 0.03f, b = 0.97f;
            int start = m.VerticesCount;
            for (int i = 0; i < 8; i++)
            {
                m.AddVertexSkipTex(x + ((i & 1) == 0 ? a : b), y + ((i & 2) == 0 ? a : b), z + ((i & 4) == 0 ? a : b), -1);
            }
            int[] edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
            foreach (int k in edges) m.AddIndex(start + k);
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            if (groups.Count == 0 || origin == null) return;
            var eplr = capi.World.Player?.Entity;
            if (eplr == null) return;

            var prog = capi.Shader.GetProgram((int)EnumShaderProgram.Wireframe);
            if (prog == null) return;
            prog.Use();
            capi.Render.LineWidth = 2.5f;
            capi.Render.GLDisableDepthTest();   // see through rock
            capi.Render.GLDepthMask(false);
            capi.Render.GlToggleBlend(true);

            mvMat.Identity().Set(capi.Render.CameraMatrixOrigin)
                .Translate(origin.X - eplr.CameraPos.X, origin.Y - eplr.CameraPos.Y, origin.Z - eplr.CameraPos.Z);
            prog.Uniform("origin", 0f, 0f, 0f);
            prog.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
            prog.UniformMatrix("modelViewMatrix", mvMat.Values);
            foreach (var g in groups)
            {
                prog.Uniform("colorIn", g.color);
                capi.Render.RenderMesh(g.mesh);
            }
            prog.Stop();

            capi.Render.LineWidth = 1.6f;
            capi.Render.GLEnableDepthTest();
            capi.Render.GLDepthMask(true);
        }

        void DisposeMeshes()
        {
            foreach (var g in groups) g.mesh?.Dispose();
            groups.Clear();
        }

        public void Dispose()
        {
            DisposeMeshes();
            if (registered) { capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterFinalComposition); registered = false; }
        }
    }
}
