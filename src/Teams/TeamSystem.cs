using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Server: teams and personal allies, their chat commands and their part of the Village Hall window, and
    /// the question every player-cast genjutsu asks before it takes hold: is this one of the caster's friends?
    /// </summary>
    public class TeamSystem : ModSystem
    {
        public const string ConfigFile = "shinobiarts-teams.json";
        const string SaveKey = "shinobiarts-teams";

        static TeamSystem instance;

        ICoreServerAPI sapi;
        VillageSystem villages;
        TeamConfig config;
        TeamBook book;

        /// <summary>Command names; they change when another mod already owns the short ones.</summary>
        public string TeamCommand { get; private set; } = "team";
        public string AllyCommand { get; private set; } = "ally";

        static long Now => DateTime.UtcNow.Ticks;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        /// <summary>After VillageSystem (0.3), whose /hvadmin command this adds to.</summary>
        public override double ExecuteOrder() => 0.31;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            villages = api.ModLoader.GetModSystem<VillageSystem>();
            config = TeamConfig.Load(api, ConfigFile);
            book = NewBook(new TeamSaveData());
            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.PlayerNowPlaying += OnPlayerJoin;
            api.Event.RegisterGameTickListener(_ => { if (book.Expire(Now)) villages.RefreshHall(); }, 30000);
            RegisterCommands(api);
        }

        public override void Dispose()
        {
            if (instance == this) instance = null;
        }

        // ================= Friends =================

        /// <summary>Server: whether caster's genjutsu passes over target because the two are friends.</summary>
        public static bool IsFriend(Entity caster, Entity target)
            => instance != null && caster is EntityPlayer from && target is EntityPlayer to && instance.FriendReason(from.PlayerUID, to.PlayerUID) != null;

        /// <summary>Why the first player's genjutsu spares the second ("on the same team" ...), or null when it does not.</summary>
        string FriendReason(string uid, string other)
        {
            if (config.ProtectTeamFromGenjutsu && book.SameTeam(uid, other)) return "on the same team";
            if (config.ProtectAlliesFromGenjutsu && book.AreAllies(uid, other)) return "allies";
            if (config.ProtectClanFromGenjutsu && villages.GetClanOf(uid)?.Members.ContainsKey(other) == true) return "in the same clan";
            if (config.ProtectVillageFromGenjutsu && villages.GetVillageOf(uid)?.Members.ContainsKey(other) == true) return "in the same village";
            return null;
        }

        /// <summary>The team this player is on, or null.</summary>
        internal Team TeamOf(string uid) => book.TeamOf(uid);

        // ================= Save / load =================

        TeamBook NewBook(TeamSaveData data) => new TeamBook(data, config, villages.IsOnline, (uid, message) => VillageSystem.Tell(villages.OnlinePlayer(uid), message));

        void Load()
        {
            TeamSaveData data = null;
            try
            {
                byte[] bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null && bytes.Length > 0) data = JsonConvert.DeserializeObject<TeamSaveData>(Encoding.UTF8.GetString(bytes));
            }
            catch (Exception e)
            {
                sapi.Logger.Error("[shinobiarts] Could not read team data: {0}", e.Message);
            }
            book = NewBook(data ?? new TeamSaveData());
        }

        void Save() => sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(book.Data)));

        void OnPlayerJoin(IServerPlayer player)
        {
            foreach (string news in book.Login(player.PlayerUID, player.PlayerName)) VillageSystem.Tell(player, "While you were away: " + news);
            int waiting = book.Data.Requests.Count(r => r.ToUid == player.PlayerUID);
            if (waiting > 0) VillageSystem.Tell(player, $"You have {waiting} team or ally request{(waiting == 1 ? "" : "s")} waiting in the Village Hall.");
            villages.RefreshHall();
        }

        /// <summary>Puts a test player on this player's team, as if they had been asked and said yes.</summary>
        internal BondResult AddTestPlayer(IPlayer player, string uid, string name)
        {
            if (book.SameTeam(player.PlayerUID, uid)) return new BondResult(true, $"{name} is on your team.");
            bool asked = book.RequestsFrom(player.PlayerUID, BondKind.Team).Any(r => r.ToUid == uid);
            if (!asked)
            {
                BondResult request = book.Ask(BondKind.Team, player.PlayerUID, player.PlayerName, uid, name, Now);
                if (!request.Ok) return request;
            }
            BondResult joined = book.Accept(BondKind.Team, uid, name, player.PlayerUID, player.PlayerName, true, Now);
            return joined.Ok ? new BondResult(true, $"{name} is on your team.") : joined;
        }

        /// <summary>Removes a test player from teams, allies and requests.</summary>
        internal void Forget(string uid) => book.Forget(uid);

        internal bool Owns(string command) => command == TeamCommand || command == AllyCommand;

        // ================= Commands =================

        void RegisterCommands(ICoreServerAPI api)
        {
            if (api.ChatCommands.Get(TeamCommand) != null) TeamCommand = "hvteam";
            if (api.ChatCommands.Get(AllyCommand) != null) AllyCommand = "hvally";
            var parsers = api.ChatCommands.Parsers;

            api.ChatCommands.Create(TeamCommand)
                .WithDescription("Your team: add players, answer requests, leave. Also on the Team tab of the Village Hall.")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .HandleWith(OnTeamList)
                .BeginSubCommand("list").WithDescription("Show your team and open requests.").HandleWith(OnTeamList).EndSubCommand()
                .BeginSubCommand("add").WithDescription("Ask a player to join your team: add <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnAsk(BondKind.Team, args)).EndSubCommand()
                .BeginSubCommand("accept").WithDescription("Join a player's team: accept <player> [confirm]. Confirm leaves the team you are on.").WithArgs(parsers.Word("player"), parsers.OptionalWord("confirm"))
                    .HandleWith(args => OnAccept(BondKind.Team, args, args[1] as string == "confirm")).EndSubCommand()
                .BeginSubCommand("decline").WithDescription("Refuse a request: decline <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnDecline(BondKind.Team, args)).EndSubCommand()
                .BeginSubCommand("withdraw").WithDescription("Take back a request you sent: withdraw <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnWithdraw(BondKind.Team, args)).EndSubCommand()
                .BeginSubCommand("remove").WithDescription("Remove a member (team leader only): remove <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => WithOther(args, (me, uid, name) => book.Kick(me.PlayerUID, uid, name))).EndSubCommand()
                .BeginSubCommand("leave").WithDescription("Leave your team.")
                    .HandleWith(args => Report(book.Leave(villages.Caller(args).PlayerUID, villages.Caller(args).PlayerName))).EndSubCommand();

            api.ChatCommands.Create(AllyCommand)
                .WithDescription("Your personal allies: add players, answer requests. Also on the Ally tab of the Village Hall.")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .HandleWith(OnAllyList)
                .BeginSubCommand("list").WithDescription("Show your allies and open requests.").HandleWith(OnAllyList).EndSubCommand()
                .BeginSubCommand("add").WithDescription("Ask a player to be your ally: add <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnAsk(BondKind.Ally, args)).EndSubCommand()
                .BeginSubCommand("accept").WithDescription("Accept a request: accept <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnAccept(BondKind.Ally, args, false)).EndSubCommand()
                .BeginSubCommand("decline").WithDescription("Refuse a request: decline <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnDecline(BondKind.Ally, args)).EndSubCommand()
                .BeginSubCommand("withdraw").WithDescription("Take back a request you sent: withdraw <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => OnWithdraw(BondKind.Ally, args)).EndSubCommand()
                .BeginSubCommand("remove").WithDescription("End an alliance, for both of you: remove <player>").WithArgs(parsers.Word("player"))
                    .HandleWith(args => WithOther(args, (me, uid, name) => book.EndAlliance(me.PlayerUID, me.PlayerName, uid, name))).EndSubCommand();

            api.ChatCommands.Get("hvadmin")
                .BeginSubCommand("friends")
                    .WithDescription("Whether one player's genjutsu spares another, and why: friends <player> <player>")
                    .WithArgs(parsers.Word("player"), parsers.Word("other"))
                    .HandleWith(OnFriends)
                .EndSubCommand();
        }

        TextCommandResult Report(BondResult result)
        {
            villages.RefreshHall();
            return result.Ok ? TextCommandResult.Success(result.Message) : TextCommandResult.Error(result.Message);
        }

        /// <summary>Runs an action on the player named in the first argument, online or not.</summary>
        TextCommandResult WithOther(TextCommandCallingArgs args, System.Func<IServerPlayer, string, string, BondResult> action)
        {
            var (uid, name) = villages.FindPlayer(args[0] as string);
            if (uid == null) return TextCommandResult.Error($"No player named {args[0]} has played on this server.");
            return Report(action(villages.Caller(args), uid, name));
        }

        TextCommandResult OnAsk(BondKind kind, TextCommandCallingArgs args)
            => WithOther(args, (me, uid, name) => book.Ask(kind, me.PlayerUID, me.PlayerName, uid, name, Now));

        TextCommandResult OnAccept(BondKind kind, TextCommandCallingArgs args, bool leaveTeam)
            => WithOther(args, (me, uid, name) => book.Accept(kind, me.PlayerUID, me.PlayerName, uid, name, leaveTeam, Now));

        TextCommandResult OnDecline(BondKind kind, TextCommandCallingArgs args)
            => WithOther(args, (me, uid, name) => book.Decline(kind, me.PlayerUID, uid, name, Now));

        TextCommandResult OnWithdraw(BondKind kind, TextCommandCallingArgs args)
            => WithOther(args, (me, uid, name) => book.Withdraw(kind, me.PlayerUID, uid, name));

        TextCommandResult OnTeamList(TextCommandCallingArgs args)
        {
            string me = villages.Caller(args).PlayerUID;
            Team team = book.TeamOf(me);
            string summary = team == null
                ? $"You are not on a team. Start one with /{TeamCommand} add <player>."
                : $"Your team ({team.Members.Count} of {config.MaxTeamSize}): " + string.Join(", ", team.Members.Select(m => m.Name + (m.Uid == team.LeaderUid ? " (leader)" : "") + (villages.IsOnline(m.Uid) ? "" : " (offline)")));
            return TextCommandResult.Success(summary + RequestLines(me, BondKind.Team));
        }

        TextCommandResult OnAllyList(TextCommandCallingArgs args)
        {
            string me = villages.Caller(args).PlayerUID;
            var names = book.AlliesOf(me).Select(a => a.OtherName(me)).OrderBy(n => n).ToList();
            string summary = names.Count == 0 ? $"You have no personal allies. Ask someone with /{AllyCommand} add <player>." : "Your allies: " + string.Join(", ", names);
            return TextCommandResult.Success(summary + RequestLines(me, BondKind.Ally));
        }

        string RequestLines(string uid, BondKind kind)
        {
            var received = book.RequestsTo(uid, kind).Select(r => r.FromName).ToList();
            var sent = book.RequestsFrom(uid, kind).Select(r => r.ToName).ToList();
            return (received.Count > 0 ? "\nWaiting for your answer: " + string.Join(", ", received) : "") + (sent.Count > 0 ? "\nYou asked: " + string.Join(", ", sent) : "");
        }

        TextCommandResult OnFriends(TextCommandCallingArgs args)
        {
            var (uid, name) = villages.FindPlayer(args[0] as string);
            var (otherUid, otherName) = villages.FindPlayer(args[1] as string);
            if (uid == null || otherUid == null) return TextCommandResult.Error($"No player named {(uid == null ? args[0] : args[1])} has played on this server.");
            string reason = FriendReason(uid, otherUid);
            return TextCommandResult.Success(reason == null
                ? $"{name}'s genjutsu can catch {otherName}."
                : $"{name}'s genjutsu passes over {otherName}: they are {reason}.");
        }

        // ================= Village Hall window =================

        /// <summary>Adds the Team and Ally tabs' contents to a player's Village Hall snapshot.</summary>
        internal void FillSnapshot(string uid, HallSnapshot snap)
        {
            snap.TeamCmd = TeamCommand;
            snap.AllyCmd = AllyCommand;
            snap.MaxTeamSize = config.MaxTeamSize;
            snap.OnlineOthers = villages.OnlineNames(uid);

            Team team = book.TeamOf(uid);
            if (team != null)
            {
                snap.LeadsTeam = team.LeaderUid == uid;
                foreach (TeamMember member in team.Members)
                    snap.Team.Add(Row(member.Uid, member.Name, member.Uid == team.LeaderUid ? "Leader" : "Member"));
            }
            foreach (AllyBond ally in book.AlliesOf(uid).Where(a => team?.Find(a.OtherUid(uid)) == null).OrderBy(a => a.OtherName(uid)))
                snap.Allies.Add(Row(ally.OtherUid(uid), ally.OtherName(uid), ""));

            snap.TeamRequests = Requests(uid, BondKind.Team);
            snap.AllyRequests = Requests(uid, BondKind.Ally);
        }

        HallMember Row(string uid, string name, string rankName) => new HallMember
        {
            Uid = uid,
            Name = name,
            RankName = rankName,
            Online = villages.IsOnline(uid),
            LastSeen = villages.LastSeenText(uid)
        };

        /// <summary>Requests to and from this player; those waiting for their answer come first.</summary>
        List<HallPending> Requests(string uid, BondKind kind)
        {
            HallPending Pending(BondRequest request, string name, string direction)
                => new HallPending { Name = name, Kind = direction, When = VillageSystem.AgoText(Now - request.SentUtcTicks) };

            return book.RequestsTo(uid, kind).Select(r => Pending(r, r.FromName, "request"))
                .Concat(book.RequestsFrom(uid, kind).Select(r => Pending(r, r.ToName, "invite"))).ToList();
        }
    }
}
