using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// /shinobi tempblocks (alias /sa tempblocks): admin test for the shared temporary-blocks system.
    ///   wall [width] [seconds] [block]   wall 3 high in front of you (blocks the way you face)
    ///   dome [radius] [seconds] [block]  hollow dome around you (Earth Prison)
    ///   pit [radius] [seconds]           pit 3 deep, a few blocks in front of you
    ///   water [size] [seconds]           still water in the air in front of you (fluid layer test)
    ///   drain [radius]                   remove leftover rapid water (the wave's water) around you, default 8 (also removes natural rapids in range)
    ///   list | restore &lt;id|all&gt;
    /// Block defaults to the block you stand on (stone if that isn't solid). Seconds defaults to the config value.
    /// </summary>
    public static class TempBlocksCommands
    {
        public static void Register(ICoreServerAPI api, TemporaryBlocks tb)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi tempblocks is unavailable.");
                return;
            }
            var p = api.ChatCommands.Parsers;
            root.BeginSubCommand("tempblocks")
                .WithAlias("tb")
                .WithDescription("Test temporary terrain: tempblocks wall|dome|pit [size] [seconds] [block] | water [size] [seconds] | drain [radius] | list | restore <id|all>")
                .WithArgs(p.Word("wall|dome|pit|water|drain|list|restore"), p.OptionalWord("size|id"), p.OptionalWord("seconds"), p.OptionalWord("block"))
                .HandleWith(a => Handle(api, tb, a))
            .EndSubCommand();
        }

        static string Arg(TextCommandCallingArgs a, int i) => i < a.ArgCount ? (a[i] as string)?.Trim() : null;

        static TextCommandResult Handle(ICoreServerAPI api, TemporaryBlocks tb, TextCommandCallingArgs a)
        {
            string mode = Arg(a, 0)?.ToLowerInvariant();
            string sizeArg = Arg(a, 1), secArg = Arg(a, 2), blockArg = Arg(a, 3);

            if (mode == "list") return List(api, tb);
            if (mode == "restore")
            {
                if (string.Equals(sizeArg, "all", StringComparison.OrdinalIgnoreCase))
                    return TextCommandResult.Success($"Restoring {tb.RestoreAll()} jobs.");
                if (!int.TryParse(sizeArg, out int id)) return TextCommandResult.Error("restore <id|all> (ids from /sa tempblocks list)");
                return tb.RestoreNow(id) ? TextCommandResult.Success($"Restoring job {id}.") : TextCommandResult.Error($"No active job {id}.");
            }

            var player = a.Caller?.Player as IServerPlayer;
            var e = player?.Entity;
            if (e == null) return TextCommandResult.Error("Run this in game.");

            int size = -1;
            if (!string.IsNullOrEmpty(sizeArg) && (!int.TryParse(sizeArg, out size) || size < 1 || size > 32))
                return TextCommandResult.Error("Size must be a whole number from 1 to 32.");
            float? seconds = null;
            if (!string.IsNullOrEmpty(secArg))
            {
                if (!float.TryParse(secArg, NumberStyles.Float, CultureInfo.InvariantCulture, out float s)) return TextCommandResult.Error("Seconds must be a number (0 = permanent).");
                seconds = s;
            }

            var ba = api.World.BlockAccessor;
            var feet = e.Pos.AsBlockPos;

            if (mode == "drain")
            {
                int radius = size > 0 ? size : 8;
                int drained = tb.DrainAround(feet, radius, "game:rapidwater");
                api.Logger.Audit("[shinobiarts] {0} drained {1} rapid water blocks within {2} of {3}.", player.PlayerName, drained, radius, feet);
                return TextCommandResult.Success($"Drained {drained} rapid water blocks within {radius} blocks. Normal water is not touched, but river rapids in range are.");
            }
            var facing = TempShapes.LookFacing(e);

            Block block = null;
            if (!string.IsNullOrEmpty(blockArg))
            {
                block = api.World.GetBlock(new AssetLocation(blockArg));
                if (block == null || block.Id == 0) return TextCommandResult.Error($"No block '{blockArg}'.");
            }
            if (block == null && mode != "pit" && mode != "water")
            {
                var under = ba.GetBlock(feet.DownCopy());
                block = under != null && under.Id != 0 && under.SideSolid.All && under.EntityClass == null
                    ? under
                    : api.World.GetBlock(new AssetLocation("game:rock-granite"));
            }
            if (block?.EntityClass != null) return TextCommandResult.Error("Blocks with a block entity can't be temporary.");

            var b = tb.Begin("admin-" + mode, player, seconds);
            TemporaryBlocks.LiquidGuard guard = null;
            switch (mode)
            {
                case "wall":
                    b.Solid(TempShapes.Wall(feet.AddCopy(facing, 3), facing, size > 0 ? size : 5, 3, 1), block);
                    break;
                case "dome":
                    b.Solid(TempShapes.Dome(feet, size > 0 ? size : 3, true), block);
                    break;
                case "pit":
                    int r = size > 0 ? size : 2;
                    b.Remove(TempShapes.Pit(feet.AddCopy(facing, r + 2).DownCopy(), r, 3));
                    break;
                case "water":
                    var water = api.World.GetBlock(new AssetLocation("game:water-still-7"));
                    if (water == null) return TextCommandResult.Error("game:water-still-7 not found.");
                    int n = size > 0 ? size : 2;
                    var c = feet.AddCopy(facing, n + 2);
                    b.Fluid(TempShapes.Box(c.AddCopy(-n / 2, 0, -n / 2), c.AddCopy(n - 1 - n / 2, n - 1, n - 1 - n / 2)), water);
                    // Drain any water that flows out of the box once it's gone.
                    guard = tb.GuardLiquids(c.AddCopy(-n - 6, -8, -n - 6), c.AddCopy(n + 6, n + 2, n + 6), water.LiquidCode ?? "water");
                    break;
                default:
                    return TextCommandResult.Error("tempblocks wall|dome|pit|water|drain|list|restore");
            }

            var job = b.Commit(out string error);
            if (job == null) return TextCommandResult.Error("Refused: " + error);
            if (guard != null)
            {
                float d = job.Permanent ? 0f : job.DurationSeconds + b.Count / (float)Math.Max(1, tb.Config.BlocksPerTick) * tb.Config.TickIntervalMs / 1000f;
                if (job.Permanent) tb.DropGuard(guard); // permanent water is meant to stay
                else tb.SweepLiquids(guard, d + 2f, d + 6f, d + 15f, d + 30f);
            }
            api.Logger.Audit("[shinobiarts] {0} made temporary {1} (job {2}, {3} blocks).", player.PlayerName, mode, job.Id, b.Count);
            string time = job.Permanent ? "permanent" : $"{job.DurationSeconds:0.#} s after placing";
            return TextCommandResult.Success($"Job {job.Id}: {b.Count} blocks queued ({time}). Skipped blocks show in /sa tempblocks list.");
        }

        static TextCommandResult List(ICoreServerAPI api, TemporaryBlocks tb)
        {
            if (tb.Jobs.Count == 0) return TextCommandResult.Success($"No temporary blocks. ({tb.ActiveBlocks} tracked)");
            long now = api.World.ElapsedMilliseconds;
            var sb = new StringBuilder($"{tb.ActiveBlocks} temporary blocks in {tb.Jobs.Count} jobs:");
            foreach (var j in tb.Jobs)
            {
                string state = j.State switch
                {
                    TempJobState.Placing => $"placing, {j.PendingCount} to go",
                    TempJobState.Waiting => $"restores in {Math.Max(0, (j.ExpireAtMs - now) / 1000)} s",
                    TempJobState.Restoring => "restoring",
                    _ => "done"
                };
                sb.Append($"\n#{j.Id} {j.Source} by {j.OwnerName ?? "?"}: {j.PlacedCount} placed, {j.SkippedCount} skipped, {state}");
            }
            return TextCommandResult.Success(sb.ToString());
        }
    }
}
