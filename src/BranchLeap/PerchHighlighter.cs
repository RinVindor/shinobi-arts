using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client test command .branchleap: colours the places in nearby trees a player could land on and says how well the
    /// trees connect. Nothing runs until the command is used.
    /// </summary>
    public class PerchHighlighter : ModSystem
    {
        const string CommandName = "branchleap";
        const int HighlightSlot = 7361;
        const int DefaultRadius = 40;
        const int MinRadius = 20;
        const int MaxRadius = 64;
        const int WatchRadius = 24;
        const int ScanBelow = 80;
        const int ScanAbove = 80;
        /// <summary>Most milliseconds of one tick spent scanning, so a scan does not cause a hitch.</summary>
        const int ScanBudgetMs = 4;
        const int TickMs = 20;
        /// <summary>Pause between two scans while watching.</summary>
        const int WatchPauseMs = 1000;
        /// <summary>Most spots coloured at once; the closest are kept.</summary>
        const int MaxHighlights = 4000;
        const int HighlightAlpha = 110;

        static readonly int LogColor = ColorUtil.ColorFromRgba(60, 230, 90, HighlightAlpha);
        static readonly int BranchyColor = ColorUtil.ColorFromRgba(255, 215, 50, HighlightAlpha);
        static readonly int TrunkColor = ColorUtil.ColorFromRgba(70, 150, 255, HighlightAlpha);

        ICoreClientAPI capi;
        PerchFinder scan;
        BlockPos scanCentre;
        int scanRadius;
        bool watching;
        long nextWatchScanMs;
        long tickListener;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.ChatCommands.Create(CommandName)
                .WithDescription($"Shinobi Arts test: .{CommandName} [radius {MinRadius}-{MaxRadius}] colours the places in nearby trees you could land on (green logs and slim branches, yellow branchy leaves, blue trunk sides) and counts how many trees connect; .{CommandName} watch keeps the colours around you as you move; .{CommandName} off clears them; .{CommandName} status shows your reach, chakra per leap, the marked limb and how the last leap ended.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("mode"))
                .HandleWith(OnCommand);
        }

        TextCommandResult OnCommand(TextCommandCallingArgs args)
        {
            string mode = (args.ArgCount > 0 ? args[0] as string : null)?.ToLowerInvariant();
            if (mode == "off")
            {
                Stop();
                Highlight(new List<PerchFinder.Perch>());
                return TextCommandResult.Success("Landing spots hidden.");
            }
            if (mode == "watch")
            {
                Start(WatchRadius, true);
                return TextCommandResult.Success($"Showing landing spots within {WatchRadius} blocks as you move. .{CommandName} off stops it.");
            }
            if (mode == "status") return TextCommandResult.Success(capi.ModLoader.GetModSystem<BranchLeapSystem>().DescribeStatus());
            int radius = DefaultRadius;
            if (!string.IsNullOrEmpty(mode) && (!int.TryParse(mode, out radius) || radius < MinRadius || radius > MaxRadius))
            {
                return TextCommandResult.Error($"Use .{CommandName} [radius {MinRadius}-{MaxRadius}], .{CommandName} watch, .{CommandName} status or .{CommandName} off.");
            }
            Start(radius, false);
            return TextCommandResult.Success($"Looking for landing spots within {radius} blocks...");
        }

        void Start(int radius, bool watch)
        {
            Stop();
            watching = watch;
            scanRadius = radius;
            BeginScan();
            tickListener = capi.Event.RegisterGameTickListener(OnTick, TickMs);
        }

        void Stop()
        {
            if (tickListener != 0) capi.Event.UnregisterGameTickListener(tickListener);
            tickListener = 0;
            scan = null;
            watching = false;
        }

        void BeginScan()
        {
            scanCentre = capi.World.Player.Entity.Pos.AsBlockPos;
            scan = new PerchFinder(capi.World.BlockAccessor, scanCentre, scanRadius, ScanBelow, ScanAbove);
        }

        void OnTick(float dt)
        {
            if (scan == null)
            {
                if (capi.World.ElapsedMilliseconds >= nextWatchScanMs) BeginScan();
                return;
            }

            var spent = Stopwatch.StartNew();
            while (!scan.Done && spent.ElapsedMilliseconds < ScanBudgetMs) scan.Step();
            if (!scan.Done) return;

            PerchFinder finished = scan;
            Highlight(finished.Perches);
            if (watching)
            {
                scan = null;
                nextWatchScanMs = capi.World.ElapsedMilliseconds + WatchPauseMs;
                return;
            }
            Stop();
            ShinobiConfig cfg = capi.ModLoader.GetModSystem<ChakraSystem>().Config;
            capi.ShowChatMessage(PerchReport.Describe(finished, scanCentre, scanRadius, BranchLeapRules.ReachAt(cfg, 0), BranchLeapRules.ReachAt(cfg, ProficiencySystem.MaxTier)));
        }

        void Highlight(List<PerchFinder.Perch> perches)
        {
            // One colour per block: a log that is both a place to stand and a trunk keeps the first.
            var shown = perches.DistinctBy(p => p.Block);
            if (perches.Count > MaxHighlights) shown = shown.OrderBy(p => p.Block.DistanceTo(scanCentre)).Take(MaxHighlights);
            var positions = new List<BlockPos>();
            var colors = new List<int>();
            foreach (PerchFinder.Perch perch in shown)
            {
                positions.Add(perch.Block);
                colors.Add(perch.Kind switch
                {
                    PerchFinder.PerchKind.Log => LogColor,
                    PerchFinder.PerchKind.Branchy => BranchyColor,
                    _ => TrunkColor
                });
            }
            capi.World.HighlightBlocks(capi.World.Player, HighlightSlot, positions, colors, EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Arbitrary);
        }

        public override void Dispose()
        {
            if (capi != null) Stop();
        }
    }
}
