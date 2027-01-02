using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client: while the player is in a tree, leaves close to them turn see-through on their own screen. Trunks, branches
    /// and the twigs in branchy leaves stay solid. The graphics card does the work in the game's own chunk shader; this
    /// class only tells it when, so nothing is drawn or rebuilt extra.
    /// </summary>
    public class LeafViewSystem : ModSystem
    {
        const string CommandName = "leafview";
        const int TickMs = 30;
        /// <summary>How often the blocks around the player are looked at.</summary>
        const int LookMs = 90;
        const float FadeSeconds = 0.35f;
        /// <summary>Leaves stay see-through this long after stepping off a tree onto the ground.</summary>
        const int GroundLingerMs = 600;
        /// <summary>The same in mid-air: long enough for a leap or a fall from one tree to the next.</summary>
        const int AirLingerMs = 5000;
        /// <summary>How far from the body a trunk counts as being climbed.</summary>
        const double ClimbReach = 0.6;

        ICoreClientAPI capi;
        LeafViewConfig config;
        bool patched;
        bool worldReady;
        int seasonsLow;
        int seasonsHigh;

        /// <summary>0 = leaves as usual, 1 = fully see-through as configured.</summary>
        float shown;
        bool inTree;
        long lastInTreeMs = -AirLingerMs;
        long nextLookMs;

        /// <summary>The program the values below were sent to; the game makes a new one when graphics settings change.</summary>
        IShaderProgram sentTo;
        float sentGap;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            LoadConfig();
            api.Event.LevelFinalize += OnWorldReady;
            api.Event.RegisterGameTickListener(OnTick, TickMs);
            RegisterCommand();
        }

        void OnWorldReady()
        {
            worldReady = true;
            if (config.Enabled) PrepareShader();
            CollectSeasons();
        }

        // ---------------- Shader ----------------

        IShaderProgram Program => capi.Shader.GetProgram((int)LeafShaderPatch.Program);

        static bool IsPrepared(IShaderProgram program) => program != null && !program.Disposed && program.HasUniform(LeafShaderText.GapUniform);

        /// <summary>
        /// The game loads its shaders before any mod starts, so they are loaded once more with the change in place, as
        /// happens when a graphics setting is changed.
        /// </summary>
        void PrepareShader()
        {
            if (patched) return;
            patched = LeafShaderPatch.Apply(capi);
            if (!patched)
            {
                capi.Logger.Warning("[shinobiarts] Could not find the game's shader loading; leaves will not turn see-through.");
                return;
            }
            if (IsPrepared(Program) || capi.Shader.ReloadShaders()) return;

            // Without the chunk shader no blocks would be drawn, so go back to the game's own.
            capi.Logger.Error("[shinobiarts] The game's shaders did not load with see-through leaves, so they are switched off (see the shader error above).");
            LeafShaderPatch.Remove();
            capi.Shader.ReloadShaders();
        }

        /// <summary>
        /// Finds the season colours leaves are drawn with. The shader knows leaves by them, also those of other mods.
        /// </summary>
        void CollectSeasons()
        {
            seasonsLow = 0;
            seasonsHigh = 0;
            foreach (Block block in capi.World.Blocks)
            {
                if (!PlantCutting.IsNaturalLeaves(block)) continue;
                MeshData mesh = capi.TesselatorManager.GetDefaultBlockMesh(block);
                if (mesh?.SeasonColorMapIds == null) continue;
                for (int i = 0; i < mesh.ColorMapIdsCount && i < mesh.SeasonColorMapIds.Length; i++)
                {
                    int season = mesh.SeasonColorMapIds[i] & LeafShaderText.SeasonMapBits;
                    if (season == 0) continue;
                    if (season < 32) seasonsLow |= 1 << season;
                    else seasonsHigh |= 1 << (season - 32);
                }
            }
        }

        void Send()
        {
            float gap = shown * (1 - config.OpacityPercent / 100f);
            IShaderProgram program = Program;
            if (program == sentTo && gap == sentGap) return;
            if (!IsPrepared(program) || capi.Render.CurrentActiveShader != null) return;
            program.Use();
            program.Uniform(LeafShaderText.GapUniform, gap);
            program.Uniform(LeafShaderText.RangeUniform, (float)config.Range);
            program.Uniform(LeafShaderText.SeasonsLowUniform, seasonsLow);
            program.Uniform(LeafShaderText.SeasonsHighUniform, seasonsHigh);
            program.Stop();
            sentTo = program;
            sentGap = gap;
        }

        // ---------------- When ----------------

        void OnTick(float dt)
        {
            EntityPlayer ep = capi.World.Player?.Entity;
            if (ep == null || !worldReady) return;
            long now = capi.World.ElapsedMilliseconds;
            if (now >= nextLookMs)
            {
                nextLookMs = now + LookMs;
                if (config.Enabled && IsInTree(ep)) lastInTreeMs = now;
                inTree = config.Enabled && now - lastInTreeMs < (ep.OnGround ? GroundLingerMs : AirLingerMs);
            }
            float step = dt / FadeSeconds;
            shown = inTree ? Math.Min(1, shown + step) : Math.Max(0, shown - step);
            Send();
        }

        /// <summary>Standing on a tree, inside its leaves, climbing its trunk or leaping between branches.</summary>
        bool IsInTree(EntityPlayer ep)
        {
            IBlockAccessor blocks = capi.World.BlockAccessor;
            Vec3d feet = ep.Pos.XYZ;
            int dimension = ep.Pos.Dimension;
            if (BranchLeapSystem.IsLeaping(ep) || LimbShape.IsUnderFeet(blocks, feet, dimension)) return true;

            var at = new BlockPos(dimension);
            foreach (double height in new[] { 0.1, ep.LocalEyePos.Y })
            {
                at.Set((int)Math.Floor(feet.X), (int)Math.Floor(feet.Y + height), (int)Math.Floor(feet.Z));
                if (PlantCutting.IsNaturalLeaves(blocks.GetBlock(at)) && !ep.OnGround) return true;
            }
            if (!WallRunSystem.IsOnWall(ep) && (ep.OnGround || !ep.Controls.IsClimbing)) return false;
            foreach (BlockFacing side in BlockFacing.HORIZONTALS)
            {
                at.Set((int)Math.Floor(feet.X + side.Normali.X * ClimbReach), (int)Math.Floor(feet.Y + 0.5), (int)Math.Floor(feet.Z + side.Normali.Z * ClimbReach));
                if (LimbShape.IsNatural(blocks.GetBlock(at))) return true;
            }
            return false;
        }

        // ---------------- Command and settings ----------------

        void RegisterCommand()
        {
            var parsers = capi.ChatCommands.Parsers;
            capi.ChatCommands.Create(CommandName)
                .WithDescription("See-through leaves near you while you are in a tree. Only you see it.")
                .HandleWith(_ => TextCommandResult.Success(Describe()))
                .BeginSubCommand("on").WithDescription("Switch see-through leaves on.").HandleWith(_ => SetEnabled(true)).EndSubCommand()
                .BeginSubCommand("off").WithDescription("Switch see-through leaves off.").HandleWith(_ => SetEnabled(false)).EndSubCommand()
                .BeginSubCommand("range").WithDescription($"How far around you, {LeafViewConfig.MinRange} to {LeafViewConfig.MaxRange} blocks.")
                    .WithArgs(parsers.IntRange("blocks", LeafViewConfig.MinRange, LeafViewConfig.MaxRange))
                    .HandleWith(args => Change(() => config.Range = (int)args[0])).EndSubCommand()
                .BeginSubCommand("opacity").WithDescription("How solid nearby leaves stay, 0 (hidden) to 100 (as usual).")
                    .WithArgs(parsers.IntRange("percent", 0, LeafViewConfig.MaxOpacity))
                    .HandleWith(args => Change(() => config.OpacityPercent = (int)args[0])).EndSubCommand();
        }

        TextCommandResult SetEnabled(bool on)
        {
            TextCommandResult result = Change(() => config.Enabled = on);
            if (on && worldReady) PrepareShader();
            return on ? TextCommandResult.Success(Describe()) : result;
        }

        TextCommandResult Change(Action change)
        {
            change();
            config.Clamp();
            SaveConfig();
            sentGap = -1;
            return TextCommandResult.Success(Describe());
        }

        string Describe()
        {
            if (!config.Enabled) return $"See-through leaves are off. .{CommandName} on switches them on.";
            string problem = IsPrepared(Program) ? "" : " They do not work on this game: the shader could not be changed (see the client log).";
            return $"See-through leaves are on: within {config.Range} blocks, {config.OpacityPercent}% solid.{problem}"
                + $"\nIn a tree now: {(inTree ? "yes" : "no")}."
                + $"\nChange it with .{CommandName} off, .{CommandName} range <blocks> or .{CommandName} opacity <percent>.";
        }

        void LoadConfig()
        {
            try { config = capi.LoadModConfig<LeafViewConfig>(LeafViewConfig.FileName); }
            catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", LeafViewConfig.FileName, ex.Message); }
            config ??= new LeafViewConfig();
            config.Clamp();
        }

        void SaveConfig()
        {
            try { capi.StoreModConfig(config, LeafViewConfig.FileName); }
            catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Could not save {0}: {1}", LeafViewConfig.FileName, ex.Message); }
        }

        public override void Dispose()
        {
            // The changed shader stays loaded after leaving a world. That does no harm: the next world sends its own values.
            LeafShaderPatch.Remove();
        }
    }
}
