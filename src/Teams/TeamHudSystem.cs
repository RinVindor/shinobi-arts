using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The team display. The server reads every stat in <see cref="TeamStatsApi"/> about once a second and sends each
    /// player the condition of their teammates when it changed, because a client knows nothing about players far away.
    /// Test: /hvadmin teamstats (server), .teamhud and .teamhud testface (client).
    /// </summary>
    public class TeamHudSystem : ModSystem
    {
        const string ChannelName = "shinobiarts-teamhud";
        const string CommandName = "teamhud";
        const int ReadMs = 1000;

        /// <summary>Seconds a test player keeps the same made-up values.</summary>
        const int TestValueSeconds = 10;

        ICoreServerAPI sapi;
        VillageSystem villages;
        TeamSystem teams;
        /// <summary>What each player's client last received, to send only changes.</summary>
        readonly Dictionary<string, string> sent = new Dictionary<string, string>();

        ICoreClientAPI capi;
        TeamHud hud;
        TeamHudConfig config;

        /// <summary>After TeamSystem (0.31).</summary>
        public override double ExecuteOrder() => 0.32;

        public override void Start(ICoreAPI api) => api.Network.RegisterChannel(ChannelName).RegisterMessageType<TeamHudPacket>();

        // ================= Server =================

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            villages = api.ModLoader.GetModSystem<VillageSystem>();
            teams = api.ModLoader.GetModSystem<TeamSystem>();
            RegisterOwnStats();
            api.Event.PlayerNowPlaying += player => sent.Remove(player.PlayerUID);
            api.Event.PlayerDisconnect += player => sent.Remove(player.PlayerUID);
            api.Event.RegisterGameTickListener(_ => SendAll(), ReadMs);

            api.ChatCommands.Get("hvadmin")
                .BeginSubCommand("teamstats")
                    .WithDescription("What the team display shows about a player, in words and numbers: teamstats <player>")
                    .WithArgs(api.ChatCommands.Parsers.Word("player"))
                    .HandleWith(OnTeamStats)
                .EndSubCommand();
        }

        static void RegisterOwnStats()
        {
            TeamStatsApi.Register(new TeamStat
            {
                Code = "shinobiarts:health",
                Name = "Health",
                Order = 0,
                Read = player => FromTree(player.Entity, "health", "currenthealth", "maxhealth"),
                Words = new[] { (0.9f, "Good"), (0.65f, "Lightly Injured"), (0.4f, "Injured"), (0.15f, "Severely Injured"), (0f, "Critical") }
            });
            TeamStatsApi.Register(new TeamStat
            {
                Code = "shinobiarts:chakra",
                Name = "Chakra Pool",
                Order = 10,
                Read = player => ShinobiClass.IsLocked(player.Entity) ? null : (ChakraSystem.GetCurrent(player.Entity), ChakraSystem.GetMax(player.Entity))
            });
            TeamStatsApi.Register(new TeamStat
            {
                Code = "shinobiarts:satiety",
                Name = "Satiety",
                Order = 20,
                Read = player => FromTree(player.Entity, "hunger", "currentsaturation", "maxsaturation"),
                Words = new[] { (0.85f, "Full"), (0.6f, "Satisfied"), (0.35f, "Peckish"), (0.1f, "Hungry"), (0f, "Starving") }
            });
        }

        static (float current, float max)? FromTree(Entity entity, string treeName, string current, string max)
        {
            ITreeAttribute tree = entity.WatchedAttributes.GetTreeAttribute(treeName);
            return tree == null ? null : (tree.GetFloat(current), tree.GetFloat(max));
        }

        void SendAll()
        {
            var conditions = new Dictionary<string, TeamHudMember>();
            foreach (IServerPlayer player in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>())
            {
                if (player.ConnectionState != EnumClientState.Playing) continue;
                var packet = new TeamHudPacket();
                Team team = teams.TeamOf(player.PlayerUID);
                if (team != null)
                {
                    foreach (TeamMember mate in team.Members.Where(m => m.Uid != player.PlayerUID))
                    {
                        if (!conditions.TryGetValue(mate.Uid, out TeamHudMember condition)) conditions[mate.Uid] = condition = Condition(mate.Uid, mate.Name);
                        packet.Members.Add(condition);
                    }
                }
                else if (!sent.ContainsKey(player.PlayerUID)) continue;

                string content = JsonConvert.SerializeObject(packet);
                if (sent.TryGetValue(player.PlayerUID, out string before) && before == content) continue;
                sent[player.PlayerUID] = content;
                sapi.Network.GetChannel(ChannelName).SendPacket(packet, player);
            }
        }

        TeamHudMember Condition(string uid, string name)
        {
            var member = new TeamHudMember { Uid = uid, Name = name, State = TeammateState.Offline };
            if (!villages.IsOnline(uid)) return member;
            bool isTest = villages.IsTestPlayer(uid);
            IServerPlayer player = isTest ? null : villages.OnlinePlayer(uid);
            if (!isTest && player?.Entity == null) return member;
            if (player?.Entity.Alive == false)
            {
                member.State = TeammateState.Dead;
                return member;
            }

            member.State = TeammateState.Present;
            foreach (TeamStat stat in TeamStatsApi.All)
            {
                var reading = isTest ? TestValue(uid, stat) : TeamStatsApi.Read(stat, player, sapi.Logger);
                if (reading is not var (current, max)) continue;
                member.Stats.Add(new TeamHudStat
                {
                    Name = stat.Name,
                    Word = TeamStatsApi.WordFor(stat, current / max),
                    Current = Rounded(current, max),
                    Max = Rounded(max, max)
                });
            }
            return member;
        }

        /// <summary>One decimal for small pools, whole numbers for large ones, so slow regeneration does not send a packet every second.</summary>
        static float Rounded(float value, float max) => MathF.Round(value, max < 100 ? 1 : 0);

        /// <summary>Made-up values for a test player, which move through every word over time.</summary>
        (float current, float max)? TestValue(string uid, TeamStat stat)
        {
            long step = sapi.World.ElapsedMilliseconds / (TestValueSeconds * 1000);
            int start = Math.Abs(uid.Length * 7 + stat.Code.Length * 13 + uid[^1]);
            return ((start + step * 7) % 101, 100);
        }

        TextCommandResult OnTeamStats(TextCommandCallingArgs args)
        {
            var (uid, name) = villages.FindPlayer(args[0] as string);
            if (uid == null) return TextCommandResult.Error($"No player named {args[0]} has played on this server.");
            TeamHudMember condition = Condition(uid, name);
            string failed = string.Join(", ", TeamStatsApi.All.Where(s => TeamStatsApi.HasFailed(s.Code)).Select(s => s.Code));
            return TextCommandResult.Success(name + ": " + (condition.State == TeammateState.Present
                    ? string.Join(", ", condition.Stats.Select(s => $"{s.Name} {s.Word} ({TeamHud.Numbers(s)})"))
                    : condition.State.ToString())
                + (failed.Length > 0 ? "\nSwitched off after an error: " + failed : ""));
        }

        // ================= Client =================

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            config = TeamHudConfig.Load(api);
            hud = new TeamHud(api, config);
            api.Event.LeaveWorld += hud.SavePictures;
            api.Network.GetChannel(ChannelName).SetMessageHandler<TeamHudPacket>(packet => hud.Show(packet.Members));

            api.ChatCommands.Create(CommandName)
                .WithDescription("Your teammates' condition on the right of the screen. Only you see the change.")
                .HandleWith(_ => TextCommandResult.Success(Describe()))
                .BeginSubCommand("on").WithDescription("Show the team display.").HandleWith(_ => Change(() => config.Enabled = true)).EndSubCommand()
                .BeginSubCommand("off").WithDescription("Hide the team display.").HandleWith(_ => Change(() => config.Enabled = false)).EndSubCommand()
                .BeginSubCommand("words").WithDescription("Show conditions as words, such as Injured.").HandleWith(_ => Change(() => config.Numbers = false)).EndSubCommand()
                .BeginSubCommand("numbers").WithDescription("Show conditions as numbers, such as 6 / 15.").HandleWith(_ => Change(() => config.Numbers = true)).EndSubCommand()
                .BeginSubCommand("faces").WithDescription("Show or hide the face pictures: faces <on|off>").WithArgs(api.ChatCommands.Parsers.WordRange("on|off", "on", "off"))
                    .HandleWith(args => Change(() => config.Faces = (string)args[0] == "on")).EndSubCommand()
                .BeginSubCommand("testface").WithDescription("Test: take a picture of the creature or player you look at, or of yourself, and show it for a while.")
                    .HandleWith(_ => TextCommandResult.Success(hud.TestFace())).EndSubCommand()
                .BeginSubCommand("move").WithDescription("Move the display from its usual place: move <right> <down>, negative for left and up. 0 0 puts it back.")
                    .WithArgs(api.ChatCommands.Parsers.Int("right"), api.ChatCommands.Parsers.Int("down"))
                    .HandleWith(args => Change(() => { config.OffsetX = (int)args[0]; config.OffsetY = (int)args[1]; })).EndSubCommand();
        }

        /// <summary>Client: whether this player reads numbers instead of words.</summary>
        internal bool ShowsNumbers => config.Numbers;

        /// <summary>Client: whether the display is switched on.</summary>
        internal bool Enabled => config.Enabled;

        internal void ToggleNumbers() => Change(() => config.Numbers = !config.Numbers);

        internal void ToggleEnabled() => Change(() => config.Enabled = !config.Enabled);

        /// <summary>Client: how far below the middle of the screen the display ends, 0 while it is hidden.</summary>
        internal double BottomBelowMiddle => hud?.BottomBelowMiddle ?? 0;

        TextCommandResult Change(Action change)
        {
            change();
            config.Save(capi);
            hud.Redraw();
            return TextCommandResult.Success(Describe());
        }

        string Describe() => config.Enabled
            ? $"The team display is on and shows {(config.Numbers ? "numbers" : "words")}, {(config.Faces ? "with" : "without")} face pictures.{hud.PictureProblem} Change it with .{CommandName} off, words, numbers, faces <on|off> or move <right> <down>."
            : $"The team display is off. .{CommandName} on shows it.";

        public override void Dispose()
        {
            hud?.Dispose();
            hud = null;
            // Drop other mods' stats left over from this world. In single player only the server's copy does this.
            if (sapi != null) TeamStatsApi.Reset();
        }
    }
}
