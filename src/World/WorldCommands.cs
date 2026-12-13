using System.Globalization;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// /shinobi world (alias /sa world): admin tests for how jutsu change the world, run on the block you look at.
    ///   info                 what the block is: metal temperature, farmland moisture and nutrients, tree size
    ///   heat [degrees]       heat the metal there (default 200 °C, up to 1100 °C, Gout of Fire's Master limit)
    ///   water                water jutsu splash: douse, quench hot metal, water farmland
    ///   melt [radius]        fire jutsu melting snow and lake ice (default 2)
    ///   till [radius]        Land Cultivation tilling (default 1); 'restore' adds Master's nutrients too
    ///   restore [radius]     tilling plus the Master nutrient top-up
    ///   bellows              one Ichijin gust into a forge
    ///   fell                 Kazegama's cut: fell the tree there, at the Master size limit
    ///   switches             show the world-interaction config switches
    /// </summary>
    public static class WorldCommands
    {
        public static void Register(ICoreServerAPI api)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi world is unavailable.");
                return;
            }
            var p = api.ChatCommands.Parsers;
            root.BeginSubCommand("world")
                .WithDescription("Test jutsu effects on the block you look at: world info | heat [degrees] | water | melt [radius] | till [radius] | restore [radius] | bellows | fell | switches")
                .WithArgs(p.Word("info|heat|water|melt|till|restore|bellows|fell|switches"), p.OptionalWord("amount"))
                .HandleWith(a => Handle(api, a))
            .EndSubCommand();
        }

        static string Arg(TextCommandCallingArgs a, int i) => i < a.ArgCount ? (a[i] as string)?.Trim() : null;

        static TextCommandResult Handle(ICoreServerAPI api, TextCommandCallingArgs a)
        {
            var cfg = api.ModLoader.GetModSystem<ChakraSystem>()?.Config;
            if (cfg == null) return TextCommandResult.Error("Shinobi Arts config not loaded.");
            string mode = Arg(a, 0)?.ToLowerInvariant();
            string amount = Arg(a, 1);
            if (mode == "switches") return Switches(cfg);

            var player = a.Caller?.Player as IServerPlayer;
            if (player?.Entity == null) return TextCommandResult.Error("Run this in game.");
            var sel = WorldJutsuSystem.LookedBlock(api, player.Entity, 8f);
            if (sel?.Position == null) return TextCommandResult.Error("Look at a block first.");
            var pos = sel.Position.Copy();
            var world = api.World;
            var centre = new Vec3d(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5);

            switch (mode)
            {
                case "info":
                    return Info(api, pos);
                case "heat":
                    {
                        float degrees = 200f;
                        if (!string.IsNullOrEmpty(amount) && !float.TryParse(amount, NumberStyles.Float, CultureInfo.InvariantCulture, out degrees))
                            return TextCommandResult.Error("Degrees must be a number.");
                        int n = MetalHeat.HeatAt(world, pos, degrees, 1100f);
                        float? t = MetalHeat.HottestAt(world, pos);
                        return n > 0
                            ? TextCommandResult.Success($"Heated {n} metal stack(s); hottest now {t:0} °C.")
                            : TextCommandResult.Error("No metal there (anvil, forge, ground storage or dropped item), or it is already at 1100 °C.");
                    }
                case "water":
                    {
                        int n = WaterDouse.Around(world, centre, 1.5f, player);
                        return TextCommandResult.Success($"Water splash: {n} block(s) doused, quenched or watered.");
                    }
                case "melt":
                    {
                        float r = ParseRadius(amount, 2);
                        int n = SnowMelt.Around(world, centre, r, player);
                        return TextCommandResult.Success($"Melted {n} snow or ice block(s) within {r:0.#}.");
                    }
                case "till":
                case "restore":
                    {
                        int r = (int)ParseRadius(amount, 1);
                        var res = SoilTilling.Around(world, player, pos, r, mode == "restore" ? cfg.KaikonMasterNutrientRestore : 0f);
                        return TextCommandResult.Success($"Tilled {res.Tilled}, nutrients restored on {res.Restored}, claims refused {res.Denied}.");
                    }
                case "bellows":
                    {
                        var e = player.Entity;
                        Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
                        Vec3d dir = centre - eye;
                        double len = dir.Length();
                        dir = dir / System.Math.Max(0.001, len);
                        return ForgeBellows.BlowAlong(world, player, eye, dir, (float)len + 1f, cfg.IchijinBellowsAir)
                            ? TextCommandResult.Success($"Gust blew {cfg.IchijinBellowsAir:0.##} air (a bellows stroke is {ForgeBellows.VanillaStroke}).")
                            : TextCommandResult.Error("Nothing there takes air (look at a forge).");
                    }
                case "fell":
                    {
                        if (!PlantCutting.IsNaturalLog(world.BlockAccessor.GetBlock(pos))) return TextCommandResult.Error("Look at the log of a grown tree.");
                        int n = PlantCutting.TryFell(api, player, pos, cfg.KazegamaTreeBlocksAtMaster);
                        return n > 0
                            ? TextCommandResult.Success($"Felled {n} blocks.")
                            : TextCommandResult.Error($"Not felled: bigger than {cfg.KazegamaTreeBlocksAtMaster} blocks, or a claim is in the way.");
                    }
                default:
                    return TextCommandResult.Error("world info | heat [degrees] | water | melt [radius] | till [radius] | restore [radius] | bellows | fell | switches");
            }
        }

        static float ParseRadius(string s, float fallback)
        {
            if (string.IsNullOrEmpty(s) || !float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float r)) return fallback;
            return GameMath.Clamp(r, 0f, 8f);
        }

        static TextCommandResult Info(ICoreServerAPI api, BlockPos pos)
        {
            var world = api.World;
            var block = world.BlockAccessor.GetBlock(pos);
            var sb = new StringBuilder();
            sb.Append(block?.Code?.ToString() ?? "unknown block");
            float? t = MetalHeat.HottestAt(world, pos);
            if (t != null) sb.Append($"\nHottest metal: {t:0} °C");
            if (world.BlockAccessor.GetBlockEntity(pos) is Vintagestory.GameContent.BlockEntityFarmland land)
            {
                sb.Append($"\nFarmland moisture {land.MoistureLevel:0.00}, nutrients N {land.Nutrients[0]:0}/{land.OriginalFertility[0]}, P {land.Nutrients[1]:0}/{land.OriginalFertility[1]}, K {land.Nutrients[2]:0}/{land.OriginalFertility[2]}");
            }
            if (PlantCutting.IsNaturalLog(block))
            {
                var tree = PlantCutting.FindTree(api, pos);
                sb.Append($"\nTree: {tree?.Count ?? 0} blocks");
            }
            return TextCommandResult.Success(sb.ToString());
        }

        static TextCommandResult Switches(ShinobiConfig c) => TextCommandResult.Success(
            "World interaction switches (shinobiarts.json):\n" +
            $"FireJutsuLightsFires {c.FireJutsuLightsFires}, FireJutsuIgnitesBlocks {c.FireJutsuIgnitesBlocks}, FireJutsuMeltsSnow {c.FireJutsuMeltsSnow}, Tsuufuuka HeatsMetal {c.TsuufuukaHeatsMetal}\n" +
            $"WaterJutsuQuenches {c.WaterJutsuQuenches}, WaterJutsuWatersFarmland {c.WaterJutsuWatersFarmland}, WaterWaveUproots {c.WaterWaveUproots}\n" +
            $"KamaitachiCutsCrops {c.KamaitachiCutsCrops}, KamaitachiCutsBushes {c.KamaitachiCutsBushes}, KazegamaFellsTrees {c.KazegamaFellsTrees}, IchijinBellowsAir {c.IchijinBellowsAir}");
    }
}
