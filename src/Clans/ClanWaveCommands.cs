// Admin/test commands for the heritage clans (Yuki, Hyūga finish, Hoshigaki).
using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    public class ClanWaveCommands : ModSystem
    {
        ICoreServerAPI sapi;
        ChakraSystem chakra;

        ShinobiConfig Config => chakra.Config;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override double ExecuteOrder() => 0.3;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            IChatCommand root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi tenketsu, keiketsu, prereqs and snowfields are unavailable.");
                return;
            }
            var parsers = api.ChatCommands.Parsers;
            root.BeginSubCommand("tenketsu")
                .WithDescription("tenketsu <player|looked> [amount]: show or set the tenketsu damage Igeki Hissatsu reads (Sixty-Four Palms adds 64, 128 Palms 128). 'looked' = the creature or player you look at.")
                .WithArgs(parsers.Word("player|looked"), parsers.OptionalInt("amount", -1))
                .HandleWith(OnTenketsu)
                .EndSubCommand();
            root.BeginSubCommand("keiketsu")
                .WithDescription("keiketsu <player>: seconds of Needle Point Relief left on a player (faster chakra while meditating).")
                .WithArgs(parsers.Word("player"))
                .HandleWith(a =>
                {
                    var p = Find(a[0] as string);
                    if (p == null) return TextCommandResult.Error($"No online player named {a[0]}.");
                    float left = TaijutsuSystem.KeiketsuSecondsLeft(p.Entity);
                    return TextCommandResult.Success(left <= 0f ? $"{p.PlayerName} has no Needle Point Relief." : $"{p.PlayerName}: Needle Point Relief for {left:0} more seconds (meditation regen x{TaijutsuSystem.KeiketsuRegenMul(p.Entity, true):0.##}).");
                })
                .EndSubCommand();
            root.BeginSubCommand("prereqs")
                .WithDescription("prereqs <player> [jutsu]: ND20 technique/mastery requirements (e.g. Nidan Dachi needs Jūken at Apprentice) and whether the player meets them.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("jutsu"))
                .HandleWith(OnPrereqs)
                .EndSubCommand();
            root.BeginSubCommand("snowfields")
                .WithDescription("snowfields clear: stop the slow and cold of every Avalanche Wave snow field now (the snow blocks melt with /shinobi tempblocks restore).")
                .WithArgs(parsers.OptionalWord("clear"))
                .HandleWith(a =>
                {
                    int n = sapi.ModLoader.GetModSystem<ClanNinjutsuSystem>().ClearSnowFields();
                    return TextCommandResult.Success($"Cleared {n} snow field(s).");
                })
                .EndSubCommand();
        }

        IServerPlayer Find(string name)
        {
            name = name?.Trim();
            foreach (IPlayer pl in sapi.World.AllOnlinePlayers)
                if (string.Equals(pl.PlayerName, name, StringComparison.OrdinalIgnoreCase)) return pl as IServerPlayer;
            return null;
        }

        TextCommandResult OnTenketsu(TextCommandCallingArgs a)
        {
            string who = (a[0] as string)?.Trim();
            Entity target;
            if (string.Equals(who, "looked", StringComparison.OrdinalIgnoreCase))
            {
                var caller = a.Caller.Player?.Entity;
                if (caller == null) return TextCommandResult.Error("Only a player can use 'looked'.");
                target = sapi.World.GetEntitiesAround(caller.Pos.XYZ, 12, 6, x => x != caller && x.Alive && x is EntityAgent)
                    .OrderByDescending(x =>
                    {
                        Vec3d to = x.Pos.XYZ - caller.Pos.XYZ;
                        double l = to.Length();
                        var v = caller.Pos.GetViewVector();
                        return l < 0.01 ? -1 : (to.X * v.X + to.Y * v.Y + to.Z * v.Z) / l;
                    }).FirstOrDefault();
                if (target == null) return TextCommandResult.Error("Nothing in front of you within 12 blocks.");
            }
            else
            {
                target = Find(who)?.Entity;
                if (target == null) return TextCommandResult.Error($"No online player named {who}.");
            }
            var tai = sapi.ModLoader.GetModSystem<TaijutsuSystem>();
            int amount = (int)a[1];
            string name = (target as EntityPlayer)?.Player?.PlayerName ?? target.GetName();
            if (amount >= 0)
            {
                tai.SetTenketsu(target, amount);
            }
            float now = tai.Tenketsu(target);
            var row = TaijutsuSystem.IgekiRow(now);
            return TextCommandResult.Success($"{name}: {now:0} tenketsu damage (heals after {Config.TenketsuHealSeconds:0} s). Igeki Hissatsu now: ND20 cost {row.Cost:0} ({row.Cost * 1.5f:0.#} chakra before mastery), {row.Dice}d6 = {row.Dice * 3.5f * 0.7f:0.#} damage{(row.Nonlethal ? " (never kills)" : $", {row.Coils:0.#} chakra coils damage")}.");
        }

        TextCommandResult OnPrereqs(TextCommandCallingArgs a)
        {
            var p = Find(a[0] as string);
            if (p == null) return TextCommandResult.Error($"No online player named {a[0]}.");
            string one = (a[1] as string)?.Trim().ToLowerInvariant();
            var codes = string.IsNullOrEmpty(one) ? AbilitySystem.Abilities.Select(x => x.Code).Where(c => JutsuPrereqs.For(c).Length > 0) : new[] { JutsuLearning.ResolveJutsu(one) ?? one };
            var sb = new StringBuilder($"Technique requirements for {p.PlayerName}:");
            foreach (string c in codes)
            {
                if (JutsuPrereqs.For(c).Length == 0) { sb.Append($"\n{c}: none"); continue; }
                string miss = JutsuPrereqs.Missing(p.Entity, c);
                sb.Append($"\n{JutsuCatalog.Get(c)?.Romaji ?? c}: {JutsuPrereqs.Text(c)} -> {(miss == null ? "met" : miss)}");
            }
            return TextCommandResult.Success(sb.ToString());
        }
    }
}
