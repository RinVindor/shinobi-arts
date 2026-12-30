using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    // The Team and Ally tabs of the Village Hall window.
    public partial class VillageHallClient
    {
        const int TeamTab = 3, AllyTab = 4;
        const string NameSearchKey = "namesearch";

        /// <summary>Most open requests listed at once.</summary>
        const int MaxRequestRows = 5;

        string nameSearch = "";
        bool nameSearchFocused;
        string selTeammate, selAlly;

        /// <summary>" (2)" behind a tab's name while two requests there wait for an answer.</summary>
        string WaitingMark(int tabIndex)
        {
            List<HallPending> requests = tabIndex == TeamTab ? Snap?.TeamRequests : tabIndex == AllyTab ? Snap?.AllyRequests : null;
            int waiting = requests?.Count(r => r.Kind == "request") ?? 0;
            return waiting > 0 ? $" ({waiting})" : "";
        }

        void ComposeTeam(GuiComposer c)
        {
            string command = "/" + Snap.TeamCmd;
            List<HallMember> team = Snap.Team;
            bool full = team.Count >= Snap.MaxTeamSize;
            double y = NameSearch(c, "Add to your team", "Ask to join", command, !full, $"Your team is full ({Snap.MaxTeamSize} players).", team);
            y = RequestRows(c, Snap.TeamRequests, y, command, "asks you to join their team", team.Count > 0);

            c.AddStaticText(team.Count == 0 ? "Your team" : $"Your team ({team.Count} of {Snap.MaxTeamSize})", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
            y += 22;
            var rows = team.Select(m => new[] { m.Name, m.RankName, m.LastSeen }).ToList();
            y = Roster(c, "team", y, ActionY - y - 34, new[] { "Name", "Role", "Last seen" }, new[] { 24.0, 220, 380 }, rows, team.Select(m => m.Online).ToList(),
                team.FindIndex(m => m.Uid == selTeammate), i => selTeammate = team[i].Uid, "You are not on a team. Type a player's name above to start one.");
            c.AddStaticText("Your genjutsu passes over friends. Fire, blades and other damage still hurt them.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y + 2, W, 18));
            if (team.Count == 0) return;

            HallMember picked = team.FirstOrDefault(m => m.Uid == selTeammate);
            bool self = picked?.Uid == capi.World.Player?.PlayerUID;
            double x = Button(c, "tremove", picked == null || self ? "Remove from team" : $"Remove {picked.Name}", 0, ActionY, Snap.LeadsTeam && picked != null && !self,
                !Snap.LeadsTeam ? "Only the team leader removes members." : "Click another member first.", () => Run($"{command} remove {picked.Name}"), 1, true);
            x = Button(c, "tleave", "Leave team", x, ActionY, true, null, () => Run($"{command} leave"), 1, true);

            var display = capi.ModLoader.GetModSystem<TeamHudSystem>();
            x = Button(c, "tdisplay", display.Enabled ? "Hide team display" : "Show team display", x, ActionY, true, null, () => { display.ToggleEnabled(); Recompose(); });
            Button(c, "tnumbers", display.ShowsNumbers ? "Show words" : "Show numbers", x, ActionY, display.Enabled, "The team display is hidden.", () => { display.ToggleNumbers(); Recompose(); });
        }

        void ComposeAllies(GuiComposer c)
        {
            string command = "/" + Snap.AllyCmd;
            List<HallMember> allies = Snap.Allies;
            double y = NameSearch(c, "Add an ally", "Ask to be allies", command, true, null, allies);
            y = RequestRows(c, Snap.AllyRequests, y, command, "asks to be your ally", false);

            c.AddStaticText("Personal allies", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
            y += 22;
            var rows = allies.Select(m => new[] { m.Name, m.LastSeen }).ToList();
            y = Roster(c, "allies", y, ActionY - y - 34, new[] { "Name", "Last seen" }, new[] { 24.0, 380 }, rows, allies.Select(m => m.Online).ToList(),
                allies.FindIndex(m => m.Uid == selAlly), i => selAlly = allies[i].Uid, "No personal allies. Allies who are on your team show on the Team tab.");
            c.AddStaticText("Your own clan and village are friends without being added here.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y + 2, W, 18));

            HallMember picked = allies.FirstOrDefault(m => m.Uid == selAlly);
            Button(c, "aremove", picked == null ? "End alliance" : $"End alliance with {picked.Name}", 0, ActionY, picked != null, "Click an ally first.", () => Run($"{command} remove {picked.Name}"), 1, true);
        }

        // ================= Name search =================

        List<string> NameMatches(List<HallMember> already) => Snap.OnlineOthers
            .Where(n => n.StartsWith(nameSearch.Trim(), StringComparison.OrdinalIgnoreCase) && already.All(m => m.Name != n)).ToList();

        /// <summary>A field for a player's name with the matching online players below it. Returns the y below both.</summary>
        double NameSearch(GuiComposer c, string title, string action, string command, bool enabled, string why, List<HallMember> already)
        {
            c.AddStaticText(title, CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, 0, W, 20));
            List<string> shown = NameMatches(already);
            c.AddTextInput(ElementBounds.Fixed(0, 24, 260, 28), typed =>
            {
                nameSearch = typed ?? "";
                // Only a different list of matches needs a redraw, so typing stays smooth.
                if (!NameMatches(already).SequenceEqual(shown)) Recompose();
            }, CairoFont.TextInput(), NameSearchKey);
            Button(c, "asearch", action, 268, 27, enabled, why, () =>
            {
                string name = nameSearch.Trim();
                if (name.Length == 0) return;
                nameSearch = "";
                Run($"{command} add {name}");
            }, 2);

            double x = 0;
            foreach (string name in shown)
            {
                if (x + ChipWidth(name) > W) break;
                x = Chip(c, name, nameSearch == name, x, 58, "match" + name, () => nameSearch = name);
            }
            if (shown.Count == 0) c.AddStaticText("No matching player is online. A full name also works for players who are offline.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, 60, W, 18));
            return 90;
        }

        /// <summary>Remembers whether the player is typing a name, because a redraw replaces the field.</summary>
        internal void BeforeCompose(GuiComposer c)
        {
            GuiElementTextInput input = c?.GetTextInput(NameSearchKey);
            if (input != null) nameSearchFocused = input.HasFocus;
        }

        void RestoreNameSearch(GuiComposer c)
        {
            GuiElementTextInput input = c.GetTextInput(NameSearchKey);
            if (input == null) return;
            TextInputCompat.Set(input, nameSearch);
            if (nameSearchFocused) c.FocusElement(input.TabIndex);
        }

        // ================= Requests =================

        /// <summary>Open requests with their buttons, those waiting for the viewer first. Returns the y below them.</summary>
        double RequestRows(GuiComposer c, List<HallPending> requests, double y, string command, string asks, bool onTeam)
        {
            if (requests.Count == 0) return y;
            c.AddStaticText("Requests", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
            y += 24;
            foreach (HallPending request in requests.Take(MaxRequestRows))
            {
                string name = request.Name;
                bool received = request.Kind == "request";
                c.AddStaticText(received ? $"{name} {asks} ({request.When})" : $"You asked {name} ({request.When})", CairoFont.WhiteDetailText(), ElementBounds.Fixed(6, y + 3, 400, 18));
                double x = 410;
                if (received)
                {
                    if (onTeam) x = Button(c, "racc" + name, "Leave and join", x, y, true, null, () => Run($"{command} accept {name} confirm"), 2);
                    else x = Button(c, "racc" + name, "Accept", x, y, true, null, () => Run($"{command} accept {name}"), 2);
                    Button(c, "rdec" + name, "Decline", x, y, true, null, () => Run($"{command} decline {name}"));
                }
                else Button(c, "rwith" + name, "Withdraw", x, y, true, null, () => Run($"{command} withdraw {name}"));
                y += 26;
            }
            if (requests.Count > MaxRequestRows)
            {
                c.AddStaticText($"…and {requests.Count - MaxRequestRows} more. They show as you answer these.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(6, y, W, 18));
                y += 20;
            }
            return y + 8;
        }
    }
}
