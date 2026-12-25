using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// /shinobi npc (alias /sa npc): admin tests for NPC shinobi and rogue camps.
    ///   spawn [genin|chunin] [fire|water|wind|lightning]   a rogue 4 blocks in front of you (belongs to no camp)
    ///   clear [radius]                                    removes NPC shinobi around you (default 32 blocks)
    ///   camp place                                        builds a camp 10 blocks in front of you, with its roster
    ///   camp list                                         known camps, nearest first
    ///   camp revive                                       brings the nearest camp's fallen members back now
    ///   camp remove                                       forgets the nearest camp and removes its members (buildings stay)
    ///   camp thin                                         does the same to every camp closer than CampMinSpacing to an older one
    /// </summary>
    public static class NpcCommands
    {
        public static void Register(ICoreServerAPI api, NpcSystem system)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi npc is unavailable.");
                return;
            }
            var p = api.ChatCommands.Parsers;
            root.BeginSubCommand("npc")
                .WithDescription("NPC shinobi tests: npc spawn [genin|chunin] [nature] | clear [radius] | camp place|list|revive|remove|thin")
                .WithArgs(p.Word("spawn|clear|camp"), p.OptionalWord("arg1"), p.OptionalWord("arg2"))
                .HandleWith(a => Handle(api, system, a))
            .EndSubCommand();
        }

        static string Arg(TextCommandCallingArgs a, int i) => i < a.ArgCount ? (a[i] as string)?.Trim().ToLowerInvariant() : null;

        static TextCommandResult Handle(ICoreServerAPI api, NpcSystem system, TextCommandCallingArgs a)
        {
            var player = a.Caller?.Player as IServerPlayer;
            if (player?.Entity == null) return TextCommandResult.Error("Run this in game.");
            var e = player.Entity;
            switch (Arg(a, 0))
            {
                case "spawn":
                    {
                        string rank = Arg(a, 1) ?? NpcLoadout.Genin;
                        if (rank != NpcLoadout.Genin && rank != NpcLoadout.Chunin) return TextCommandResult.Error("Rank must be genin or chunin.");
                        string nature = Arg(a, 2);
                        if (nature != null && !NpcLoadout.IsNature(nature)) return TextCommandResult.Error("Nature must be fire, water, wind or lightning.");
                        var npc = system.SpawnNpc(rank, Ahead(api, e, 4), nature, -1, false);
                        return npc == null
                            ? TextCommandResult.Error("Could not create the NPC (see the server log).")
                            : TextCommandResult.Success($"Spawned a rogue {rank} ({npc.Nature}). It attacks players in survival mode; switch to creative to watch it safely.");
                    }
                case "clear":
                    {
                        float radius = 32;
                        string r = Arg(a, 1);
                        if (r != null && !float.TryParse(r, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out radius))
                            return TextCommandResult.Error("Radius must be a number.");
                        var found = api.World.GetEntitiesAround(e.Pos.XYZ, radius, radius, x => x is EntityShinobiNpc && x.Alive);
                        foreach (var npc in found) npc.Die(EnumDespawnReason.Removed);
                        return TextCommandResult.Success($"Removed {found.Length} NPC shinobi. Camp members come back after their revive time; use camp remove to stop that.");
                    }
                case "camp":
                    return Camp(api, system, e, Arg(a, 1));
                default:
                    return TextCommandResult.Error("Use npc spawn | clear | camp.");
            }
        }

        static TextCommandResult Camp(ICoreServerAPI api, NpcSystem system, Vintagestory.API.Common.EntityPlayer e, string mode)
        {
            var camps = system.Camps;
            switch (mode)
            {
                case "place":
                    {
                        var at = Ahead(api, e, 10);
                        var camp = camps.AddSite((int)Math.Floor(at.X), (int)Math.Floor(at.Y), (int)Math.Floor(at.Z), e.Pos.Dimension, mustBeSpaced: false);
                        string why = camps.TryBuild(camp);
                        return why == null
                            ? TextCommandResult.Success($"Rogue camp {camp.Id} built at {camp.X}, {camp.Y}, {camp.Z} with {camp.Members.Count} members.")
                            : TextCommandResult.Error("No camp here: " + why + ".");
                    }
                case "list":
                    {
                        var all = camps.Snapshot().OrderBy(c => e.Pos.XYZ.SquareDistanceTo(c.X, c.Y, c.Z)).ToList();
                        if (all.Count == 0) return TextCommandResult.Success("No rogue camps yet. They appear in newly generated land, or use /sa npc camp place.");
                        var sb = new StringBuilder();
                        sb.AppendLine($"{all.Count} rogue camp(s), nearest first:");
                        foreach (var c in all.Take(10))
                        {
                            int dist = (int)Math.Sqrt(e.Pos.XYZ.SquareDistanceTo(c.X, c.Y, c.Z));
                            string state = c.Built ? $"{camps.AliveCount(c)}/{c.Members.Count} alive" : "not built yet (area not loaded)";
                            sb.AppendLine($"  #{c.Id} at {c.X}, {c.Y}, {c.Z} ({dist} blocks): {state}");
                        }
                        return TextCommandResult.Success(sb.ToString().TrimEnd());
                    }
                case "thin":
                    {
                        int gone = camps.Thin();
                        return TextCommandResult.Success($"{gone} camp(s) closer than {NpcSystem.Config.CampMinSpacing} blocks to an older one forgotten; {camps.Snapshot().Count} left. Their buildings and chests stay.");
                    }
                case "revive":
                case "remove":
                    {
                        var camp = camps.Nearest(e.Pos.XYZ, e.Pos.Dimension);
                        if (camp == null) return TextCommandResult.Error("No rogue camp known.");
                        if (mode == "revive")
                        {
                            if (!camp.Built) return TextCommandResult.Error($"Camp {camp.Id} is not built yet.");
                            return TextCommandResult.Success($"Camp {camp.Id}: {camps.ReviveAll(camp)} member(s) back.");
                        }
                        return TextCommandResult.Success($"Camp {camp.Id} forgotten; {camps.Remove(camp)} member(s) removed. Its buildings stay.");
                    }
                default:
                    return TextCommandResult.Error("Use npc camp place | list | revive | remove | thin.");
            }
        }

        /// <summary>A spot on the ground <paramref name="dist"/> blocks in front of the player.</summary>
        static Vec3d Ahead(ICoreServerAPI api, Vintagestory.API.Common.EntityPlayer e, double dist)
        {
            var view = e.Pos.GetViewVector();
            double len = Math.Sqrt(view.X * view.X + view.Z * view.Z);
            double fx = len < 0.01 ? 0 : view.X / len, fz = len < 0.01 ? 1 : view.Z / len;
            var pos = new BlockPos((int)Math.Floor(e.Pos.X + fx * dist), 0, (int)Math.Floor(e.Pos.Z + fz * dist), e.Pos.Dimension);
            pos.Y = api.World.BlockAccessor.GetTerrainMapheightAt(pos) + 1;
            return new Vec3d(pos.X + 0.5, pos.Y, pos.Z + 0.5);
        }
    }
}
