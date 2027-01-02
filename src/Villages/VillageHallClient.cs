using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Village Hall, client side: a window (hotkey L) with Village, Clan, Home, Team and Ally tabs. It shows what the
    /// server sends while it is open and turns every button into the chat command a player could type.
    /// Also owns the "Show land" outlines, which draw village, clan and home borders in the world while switched on.
    /// </summary>
    public partial class VillageHallClient : ModSystem
    {
        public const string HotkeyCode = "shinobiarts-villagehall";
        internal const double W = 620, H = 560;
        const double ActionY = H - 92;
        const double TopPad = 34;   // below the title bar

        ICoreClientAPI capi;
        IClientNetworkChannel channel;
        GuiDialogVillageHall dlg;
        internal HallSnapshot Snap;
        string snapHash;
        BackgroundJob<string> comparing;
        bool pendingRecompose;

        string status = "";
        bool statusOk = true;
        int tab;
        readonly int[] sub = new int[3];
        static readonly string[] Tabs = { "Village", "Clan", "Home", "Team", "Ally" };
        static readonly string[][] Subs =
        {
            new[] { "Overview", "Members", "Clans", "Votes", "Rules" },
            new[] { "Overview", "Members", "Land", "Votes", "Rules" },
            new[] { "Overview", "Household", "Access" }
        };

        string selVillageMember, selClanMember, selHousehold;
        int selParcel, selClan, homeIdx;
        int? freeX, freeZ;   // free land picked on a map (world coords)
        readonly Dictionary<string, float> scrolls = new();
        string confirmKey;

        // Inline panels in the action area
        string promptTitle, promptValue = "", promptHint;
        List<string> promptSuggest;
        Action<string> promptOk;
        string panel;

        // Show land
        public bool ShowVillage, ShowClan, ShowHome;
        int showHomeId;
        LandOutlineRenderer outlines;

        static readonly double[] Gold = { 0.93, 0.76, 0.32, 1 };
        static readonly double[] Grey = { 0.72, 0.68, 0.6, 1 };
        static readonly double[] Green = { 0.42, 0.78, 0.42, 1 };
        static readonly double[] Red = { 0.85, 0.38, 0.29, 1 };
        static readonly double[] CommunalBlue = { 0.35, 0.66, 0.9, 1 };
        static readonly double[] HomeGreen = { 0.42, 0.85, 0.45, 1 };
        static readonly double[][] ClanPalette =
        {
            new[] { 0.88, 0.70, 0.35, 1.0 }, new[] { 0.78, 0.49, 1.0, 1.0 }, new[] { 0.95, 0.45, 0.45, 1.0 }, new[] { 0.40, 0.85, 0.80, 1.0 },
            new[] { 0.95, 0.60, 0.25, 1.0 }, new[] { 0.65, 0.80, 0.35, 1.0 }, new[] { 0.95, 0.55, 0.75, 1.0 }, new[] { 0.60, 0.60, 0.95, 1.0 }
        };
        static readonly TextDrawUtil TextUtil = new TextDrawUtil();

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            channel = api.Network.RegisterChannel(VillageSystem.HallChannel)
                .RegisterMessageType<HallOpenPacket>()
                .RegisterMessageType<HallActionPacket>()
                .RegisterMessageType<HallResultPacket>()
                .RegisterMessageType<HallSnapshot>()
                .SetMessageHandler<HallResultPacket>(OnResult)
                .SetMessageHandler<HallSnapshot>(OnSnapshot);
            comparing = new BackgroundJob<string>(api, "shinobiarts-villagehall");
            dlg = new GuiDialogVillageHall(api, this);
            outlines = new LandOutlineRenderer(api);
            api.Input.RegisterHotKey(HotkeyCode, "Open Village Hall", GlKeys.L, HotkeyType.GUIOrOtherControls);
            api.Input.SetHotKeyHandler(HotkeyCode, _ =>
            {
                if (dlg.IsOpened()) dlg.TryClose(); else dlg.TryOpen();
                return true;
            });
        }

        public override void Dispose()
        {
            comparing?.Cancel();
            dlg?.TryClose();
            dlg?.Dispose();
            dlg = null;
            outlines?.Dispose();
            outlines = null;
        }

        internal void SendOpen(bool open)
        {
            if (channel?.Connected == true) channel.SendPacket(new HallOpenPacket { Open = open });
        }

        void Run(string cmd)
        {
            confirmKey = null;
            if (channel?.Connected != true) { status = "Not connected to the server."; statusOk = false; Recompose(); return; }
            status = "…";
            statusOk = true;
            channel.SendPacket(new HallActionPacket { Command = cmd });
            Recompose();
        }

        string HV => "/hiddenvillage";
        string CC => "/" + (Snap?.ClanCmd ?? "clan");
        string PC => "/" + (Snap?.ParcelCmd ?? "parcel");

        void OnResult(HallResultPacket p)
        {
            status = (p.Message ?? "").Replace("\n", "  ");
            statusOk = p.Ok;
            Recompose();
        }

        void OnSnapshot(HallSnapshot s)
        {
            comparing.Start(_ => JsonConvert.SerializeObject(s), hash => ShowSnapshot(s, hash));
        }

        void ShowSnapshot(HallSnapshot s, string hash)
        {
            bool changed = hash != snapHash;
            Snap = s;
            snapHash = hash;
            UpdateOutlines();
            if (!changed) return;
            if (promptTitle != null) { pendingRecompose = true; return; }
            Recompose();
        }

        internal void Recompose()
        {
            capi.Event.EnqueueMainThreadTask(() =>
            {
                if (dlg != null && dlg.IsOpened()) dlg.Compose();
            }, "shinobiarts-villagehall");
        }

        // ================= Compose =================

        readonly HashSet<string> usedKeys = new();

        /// <summary>Element keys must be unique in a composer; a repeated key gets a counter instead of crashing.</summary>
        string K(string key)
        {
            string k = key;
            for (int i = 2; !usedKeys.Add(k); i++) k = key + "#" + i;
            return k;
        }

        internal GuiComposer Build()
        {
            usedKeys.Clear();
            var dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            // Everything is laid out from (0,0) inside 'content', which sits below the title bar.
            var content = ElementBounds.Fixed(0, TopPad, W, H);
            bg.WithChildren(content);
            var tabs = Tabs.Select((n, i) => new GuiTab { Name = n + WaitingMark(i), DataInt = i }).ToArray();
            var font = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold);
            var sfont = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold).WithColor(GuiStyle.ActiveButtonTextColor);
            var c = capi.Gui.CreateCompo("shinobiarts-villagehall", dialogBounds)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar("Village Hall", () => dlg.TryClose())
                .AddHorizontalTabs(tabs, ElementBounds.Fixed(0, -24, W, 25), t => { tab = t; ResetTransient(); Recompose(); }, font, sfont, "tabs")
                .BeginChildElements(bg)
                .BeginChildElements(content);

            if (Snap == null)
            {
                c.AddStaticText("Asking the server…", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, W, 20));
            }
            else
            {
                switch (tab)
                {
                    case 0: ComposeVillage(c); break;
                    case 1: ComposeClan(c); break;
                    case 2: ComposeHome(c); break;
                    case TeamTab: ComposeTeam(c); break;
                    default: ComposeAllies(c); break;
                }
            }
            c.AddDynamicText(status ?? "", CairoFont.WhiteDetailText().WithColor(statusOk ? Grey : Red), ElementBounds.Fixed(0, H - 18, W, 18), "status");
            c.EndChildElements();
            c.EndChildElements();
            return c;
        }

        internal void AfterCompose(GuiComposer c)
        {
            var t = c.GetHorizontalTabs("tabs");
            if (t != null) t.activeElement = tab;
            if (promptTitle != null)
            {
                var ti = c.GetTextInput("prompt");
                if (ti != null)
                {
                    TextInputCompat.Set(ti, promptValue);
                    c.FocusElement(ti.TabIndex);
                }
            }
            RestoreNameSearch(c);
        }

        void ResetTransient()
        {
            confirmKey = null;
            panel = null;
            nameSearch = "";
            nameSearchFocused = false;
            ClosePrompt();
            selParcel = 0;
            freeX = freeZ = null;
        }

        void ClosePrompt()
        {
            promptTitle = null;
            promptOk = null;
            promptSuggest = null;
            promptHint = null;
            promptValue = "";
            if (pendingRecompose) { pendingRecompose = false; Recompose(); }
        }

        void Prompt(string title, string hint, List<string> suggest, Action<string> ok, string start = "")
        {
            promptTitle = title;
            promptHint = hint;
            promptSuggest = suggest?.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            promptOk = ok;
            promptValue = start ?? "";
            panel = null;
            confirmKey = null;
            Recompose();
        }

        double SubChips(GuiComposer c)
        {
            double x = 0;
            for (int i = 0; i < Subs[tab].Length; i++)
            {
                int idx = i;
                x = Chip(c, Subs[tab][i], sub[tab] == i, x, 0, "sub" + i, () => { sub[tab] = idx; ResetTransient(); });
            }
            // Show-land toggle on the right of the chip row
            bool on = tab == 0 ? ShowVillage : tab == 1 ? ShowClan : ShowHome;
            bool can = tab == 0 ? Snap.Village != null : tab == 1 ? Snap.Clan != null : CurrentHome() != null;
            string label = tab == 0 ? "Show village land" : tab == 1 ? "Show clan land" : "Show home";
            double bw = BtnWidth(label + ": off");
            Button(c, "showland", label + (on ? ": on" : ": off"), W - bw, 0, can, "Nothing to show.", () =>
            {
                if (tab == 0) ShowVillage = !ShowVillage;
                else if (tab == 1) ShowClan = !ShowClan;
                else { ShowHome = !ShowHome; showHomeId = CurrentHome()?.ParcelId ?? 0; }
                UpdateOutlines();
            }, on ? 2 : 0);
            return 30;
        }

        // ================= Village =================

        void ComposeVillage(GuiComposer c)
        {
            var v = Snap.Village;
            if (v == null) { ComposeNoVillage(c); return; }
            double y = SubChips(c);
            switch (sub[0])
            {
                case 0: VillageOverview(c, v, y); break;
                case 1: VillageMembers(c, v, y); break;
                case 2: VillageClans(c, v, y); break;
                case 3: Votes(c, y, v.Succession, v.Motions, false, v.Members.Where(m => m.Rank < 2).Select(m => m.Name).ToList(), v.MyRank >= 1 || v.ClanHead); break;
                default: VillageRules(c, v, y); break;
            }
        }

        void ComposeNoVillage(GuiComposer c)
        {
            var big = CairoFont.WhiteSmallishText();
            c.AddStaticText("You are not in a hidden village.", big, ElementBounds.Fixed(0, 0, W, 24));
            c.AddStaticText("Ask to join one below, answer an invite, or found your own. Founding claims a square of land centred on where you stand.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, 26, W, 34));
            double y = 64;
            var rows = Snap.Villages.Select(x => new[] { x.Name, x.Kage, $"{x.Members} ({x.Online} online)", x.InvitedMe ? "invited you" : x.AskedByMe ? "you asked" : x.Approved ? "" : "waiting for approval" }).ToList();
            int sel = Snap.Villages.FindIndex(x => x.Name == selVillageMember);
            y = Roster(c, "villages", y, 220, new[] { "Village", "Kage", "Members", "" }, new[] { 10.0, 230, 370, 490 }, rows, null, sel, i => selVillageMember = Snap.Villages[i].Name, "No villages yet. Be the first to found one.");
            var pick = Snap.Villages.FirstOrDefault(x => x.Name == selVillageMember);
            double x0 = 0;
            if (pick != null)
            {
                if (pick.InvitedMe)
                {
                    x0 = Button(c, "acc", $"Accept invite from {pick.Name}", x0, y, true, null, () => Run($"{HV} accept {pick.Name}"), 2);
                    x0 = Button(c, "dec", "Decline", x0, y, true, null, () => Run($"{HV} decline {pick.Name}"));
                }
                else if (pick.AskedByMe) x0 = Button(c, "unask", "Withdraw request", x0, y, true, null, () => Run($"{HV} unask {pick.Name}"));
                else x0 = Button(c, "ask", $"Ask to join {pick.Name}", x0, y, pick.Approved, "This village is waiting for approval.", () => Run($"{HV} ask {pick.Name}"), 2);
            }
            else c.AddStaticText("Click a village to ask to join it.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y + 4, W, 18));
            y += 40;
            c.AddStaticText("Found a village", big, ElementBounds.Fixed(0, y, W, 22));
            y += 26;
            x0 = 0;
            x0 = Button(c, "pv", $"Preview {Snap.DefaultVillageSize} x {Snap.DefaultVillageSize} here", x0, y, true, null, () => Run($"{HV} preview"));
            x0 = Button(c, "pvs", "Preview another size…", x0, y, true, null, () => Prompt("Village size in blocks", $"{Snap.MinVillageSize} to {Snap.MaxVillageSize}", null, s => Run($"{HV} preview {s.Trim()}")));
            x0 = Button(c, "pvoff", "Clear preview", x0, y, true, null, () => Run($"{HV} preview off"));
            x0 = Button(c, "found", "Found village…", x0, y, true, null, () => Prompt("Name of your village", "You become its first Kage.", null, s => Run($"{HV} found {s.Trim()}")), 2);
            ActionArea(c);
        }

        void VillageOverview(GuiComposer c, HallVillage v, double y)
        {
            var label = CairoFont.WhiteDetailText().WithColor(Grey);
            var valueFont = CairoFont.WhiteDetailText();
            string[,] kv =
            {
                { "Village", v.Name + (v.Approved ? "" : " (waiting for approval)") },
                { "Kage", v.Kage },
                { "Your rank", RankName(0, v.MyRank) },
                { "Members", $"{v.Members.Count} ({v.Members.Count(m => m.Online)} online)" },
                { "Clans", v.Clans.Count.ToString() },
                { "Land", $"{v.MaxX - v.MinX} x {v.MaxZ - v.MinZ}, centre {v.Centre}" },
                { "Founded", v.Founded }
            };
            KeyValues(c, kv, 0, y, 330);
            OnlineNow(c, v.Members, 350, y);
            y += 7 * 20 + 14;
            y = LogBox(c, v.Log, y);
            double x = 0;
            x = Button(c, "leave", "Leave village", x, ActionY, v.MyRank < 2, "As Kage, hand over the title first (Members > Make Kage) or disband (Rules).", () => Run($"{HV} leave confirm"), 1, true);
            ActionArea(c);
        }

        void VillageMembers(GuiComposer c, HallVillage v, double y)
        {
            var rows = v.Members.Select(m => new[] { m.Name, m.RankName, m.Extra, m.LastSeen }).ToList();
            int sel = v.Members.FindIndex(m => m.Uid == selVillageMember);
            double listH = v.MyRank >= 1 && v.Pending.Count > 0 ? 220 : 330;
            y = Roster(c, "vroster", y, listH, new[] { "Name", "Rank", "Clan", "Last seen" }, new[] { 24.0, 200, 320, 460 }, rows, v.Members.Select(m => m.Online).ToList(), sel, i => selVillageMember = v.Members[i].Uid);
            if (v.MyRank >= 1 && v.Pending.Count > 0) y = PendingList(c, v.Pending, y, false);

            if (promptTitle == null && panel == null)
            {
                var m = v.Members.FirstOrDefault(x => x.Uid == selVillageMember);
                bool officer = v.MyRank >= 1, kage = v.MyRank == 2;
                double x = 0, by = ActionY;
                x = Button(c, "inv", "Invite…", x, by, officer, "Only the Kage and Advisors can invite.", () => Prompt("Invite a player", "Players online who are not in the village are listed; you can also type an offline player's name.", Snap.OnlineOutsiders, s => Run($"{HV} invite {s.Trim()}")), 2);
                if (m == null) { c.AddStaticText("Click a member to promote, demote or remove them.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x + 6, by + 4, W - x, 18)); }
                else
                {
                    bool self = m.Uid == capi.World.Player?.PlayerUID;
                    x = Button(c, "pro", "Promote to Advisor", x, by, kage && m.Rank == 0, kage ? "Only regular members can be promoted." : "Only the Kage appoints Advisors.", () => Run($"{HV} promote {m.Name}"));
                    x = Button(c, "dem", "Demote", x, by, kage && m.Rank == 1, kage ? "Only Advisors can be demoted." : "Only the Kage demotes Advisors.", () => Run($"{HV} demote {m.Name}"));
                    x = Button(c, "kick", "Remove", x, by, officer && !self && m.Rank < v.MyRank, self ? "Use Leave village on the Overview." : "Only the Kage removes Advisors; Advisors remove regular members.", () => Run($"{HV} kick {m.Name}"), 1, true);
                    x = Button(c, "kage", "Make Kage", x, by, kage && !self, "Only the Kage can hand over the title.", () => Run($"{HV} transfer {m.Name} confirm"), 1, true);
                }
            }
            ActionArea(c);
        }

        double PendingList(GuiComposer c, List<HallPending> pending, double y, bool clan)
        {
            y += 4;
            c.AddStaticText("Invites and requests", CairoFont.WhiteDetailText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 18));
            y += 20;
            foreach (var p in pending.Take(4))
            {
                var pp = p;
                c.AddStaticText($"{p.Name}: {(p.Kind == "request" ? "asks to join" : "invite sent")} ({p.When})", CairoFont.WhiteDetailText(), ElementBounds.Fixed(6, y + 3, 330, 18));
                double x = 340;
                if (p.Kind == "request")
                {
                    x = Button(c, "racc" + p.Name, "Accept", x, y, true, null, () => Run($"{HV} requests accept {pp.Name}"), 2);
                    x = Button(c, "rdec" + p.Name, "Decline", x, y, true, null, () => Run($"{HV} requests decline {pp.Name}"));
                }
                else x = Button(c, "unin" + p.Name, "Withdraw", x, y, true, null, () => Run($"{(clan ? CC : HV)} uninvite {pp.Name}"));
                y += 25;
            }
            if (pending.Count > 4) c.AddStaticText($"…and {pending.Count - 4} more.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(6, y, W, 18));
            return y;
        }

        void VillageClans(GuiComposer c, HallVillage v, double y)
        {
            var colors = new Dictionary<int, double[]>();
            for (int i = 0; i < v.Clans.Count; i++) colors[v.Clans[i].Id] = ClanPalette[i % ClanPalette.Length];
            double mapH = 170;
            Map(c, "vmap", y, mapH, v.MinX, v.MinZ, v.MaxX, v.MaxZ, v.Parcels, colors, true);
            y += mapH + 4;
            y = ParcelInfoLine(c, v.Parcels, y);

            var rows = v.Clans.Select(k => new[] { k.Name + (k.Heritage != null ? $" ({k.Heritage})" : ""), k.Head, $"{k.Members} ({k.Online} online)", $"{k.LandParcels} land, {k.Homes} homes" }).ToList();
            int sel = v.Clans.FindIndex(k => k.Id == selClan);
            y = Roster(c, "vclans", y, ActionY - y - 8, new[] { "Clan", "Head", "Members", "Land" }, new[] { 24.0, 220, 340, 460 }, rows, null, sel, i => { selClan = v.Clans[i].Id; selParcel = 0; }, "No clans yet. Members found clans with Found a clan.", v.Clans.Select(k => colors[k.Id]).ToList());

            if (promptTitle == null && panel == null)
            {
                var p = v.Parcels.FirstOrDefault(x => x.Id == selParcel);
                if (p != null) ParcelActions(c, p);
                else
                {
                    bool officer = v.MyRank >= 1;
                    var clan = v.Clans.FirstOrDefault(k => k.Id == selClan);
                    double x = 0, by = ActionY;
                    x = Button(c, "found", "Found a clan…", x, by, Snap.Clan == null, "You are in a clan already.", () => Prompt("Name of your clan", "You become its head.", null, s => Run($"{CC} found {s.Trim()}")), 2);
                    x = SelectionButtons(c, x, by);
                    x = Button(c, "grant", clan != null ? $"Grant selection to {clan.Name}" : "Grant selection to clan", x, by, officer && clan != null && Snap.HasSelection,
                        !officer ? "Only the Kage and Advisors grant clan land." : clan == null ? "Click a clan in the list first." : "Select land first with the corner buttons.", () => Run($"{PC} grantclan {clan.Name}"), 2);
                    x = Button(c, "comm", "Make communal building…", x, by + 26, Snap.HasSelection, "Select land first with the corner buttons.", () => Prompt("Name of the building", "Village communal buildings: Kage and Advisors. On clan land: its head and elders.", null, s => Run($"{PC} communal {s.Trim()}")));
                    if (Snap.HasSelection) c.AddStaticText("Selection: " + Snap.SelectionText, CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x + 6, by + 30, W - x, 18));
                }
            }
            ActionArea(c);
        }

        double SelectionButtons(GuiComposer c, double x, double y)
        {
            x = Button(c, "c1", "Corner 1 here", x, y, true, null, () => Run($"{PC} corner1"));
            x = Button(c, "c2", "Corner 2 here", x, y, true, null, () => Run($"{PC} corner2"));
            x = Button(c, "csq", "Square…", x, y, true, null, () => Prompt("Square centred on you", "Side length in blocks", null, s => Run($"{PC} square {s.Trim()}")));
            if (Snap.HasSelection) x = Button(c, "cclr", "Clear", x, y, true, null, () => Run($"{PC} clear"));
            return x;
        }

        double ParcelInfoLine(GuiComposer c, List<HallParcel> parcels, double y)
        {
            var p = parcels.FirstOrDefault(x => x.Id == selParcel);
            if (p == null && freeX != null && freeZ != null)
            {
                int fx = freeX.Value, fz = freeZ.Value;
                c.AddStaticText("Free land. Select a square around it:", CairoFont.WhiteDetailText().WithColor(Gold), ElementBounds.Fixed(0, y + 2, 230, 18));
                double bx = 232;
                foreach (int size in new[] { 16, 32, 64 })
                {
                    int sz = size;
                    bx = Button(c, "free" + size, $"{size} x {size}", bx, y - 2, true, null, () => Run($"{PC} selectat {fx} {fz} {sz}"));
                }
                bx = Button(c, "freen", "Other size…", bx, y - 2, true, null, () => Prompt("Square size in blocks", "Centred on the point you clicked.", null, v => Run($"{PC} selectat {fx} {fz} {v.Trim()}")));
                return y + 24;
            }
            string info = p == null ? "Click a plot on the map to manage it, or free land to select some." :
                $"#{p.Id} {p.Label}: {p.MaxX - p.MinX} x {p.MaxZ - p.MinZ}{(p.GrantedBy != null ? ", granted by " + p.GrantedBy : "")}{(p.Kind != 0 ? (p.DoorsOpen ? ", doors open to all" : "") : "")}";
            c.AddStaticText(info, CairoFont.WhiteDetailText().WithColor(p == null ? Grey : Gold), ElementBounds.Fixed(0, y, W, 18));
            return y + 22;
        }

        void ParcelActions(GuiComposer c, HallParcel p)
        {
            double x = 0, by = ActionY;
            x = Button(c, "pshow", "Show in world", x, by, true, null, () => Run($"{PC} show {p.Id}"));
            string kindName = p.Kind == 0 ? "clan land" : p.Kind == 1 ? "home" : "building";
            x = Button(c, "prev", "Take back " + kindName, x, by, p.CanRevoke, p.Kind == 0 ? "Only the Kage and Advisors take back clan land." : p.Kind == 1 ? "Only the owner or clan head takes back a home." : "Only its managers take back a communal building.", () => Run($"{PC} at {p.Id} revoke confirm"), 1, true);
            if (p.Kind == 2)
            {
                x = Button(c, "pren", "Rename…", x, by, p.CanManage, "You can't manage this building.", () => Prompt("New name for the building", null, null, s => Run($"{PC} at {p.Id} rename {s.Trim()}"), p.Label));
                x = Button(c, "pdoor", p.DoorsOpen ? "Close doors to outsiders" : "Open doors to all", x, by, p.CanManage, "You can't manage this building.", () => Run($"{PC} at {p.Id} doors {(p.DoorsOpen ? "off" : "on")}"));
                double x2 = 0;
                x2 = Button(c, "ppass", "Write permit pass", x2, by + 26, p.CanManage, "You can't issue passes for this building.", () => Run($"{PC} at {p.Id} pass"));
                x2 = Button(c, "ppassd", "Write pass for days…", x2, by + 26, p.CanManage, "You can't issue passes for this building.", () => Prompt("Pass valid for how many days?", "Hold a blank permit pass, with ink and quill in your inventory.", null, s => Run($"{PC} at {p.Id} pass {s.Trim()}")));
                x2 = Button(c, "prevp", "Cancel all passes", x2, by + 26, p.CanManage, "You can't cancel passes for this building.", () => Run($"{PC} at {p.Id} revokepasses"), 1, true);
            }
            if (p.Kind == 0 && Snap.Clan != null && p.ClanId == Snap.Clan.Id)
                x = Button(c, "popen", "Open my clan", x, by, true, null, () => { tab = 1; sub[1] = 2; ResetTransient(); Recompose(); });
            x = Button(c, "pdesel", "Deselect", x, by, true, null, () => { selParcel = 0; freeX = freeZ = null; Recompose(); });
        }

        void VillageRules(GuiComposer c, HallVillage v, double y)
        {
            bool kage = v.MyRank == 2;
            string why = "Only the Kage changes rules. Others can start a motion in Votes.";
            y = Toggle(c, "rbuild", "Members build anywhere in the village", v.MembersCanBuild, y, kage, why, on => Run($"{HV} set build {(on ? "on" : "off")}"));
            y = Toggle(c, "rdoors", "Outsiders open doors, gates and trapdoors", v.OutsidersUseDoors, y, kage && v.KageSetsOutsiderAccess, v.KageSetsOutsiderAccess ? why : "Outsider access is set by the server admins.", on => Run($"{HV} set doors {(on ? "on" : "off")}"));
            y = Toggle(c, "rblocks", "Outsiders use chests, stations and levers", v.OutsidersUseBlocks, y, kage && v.KageSetsOutsiderAccess, v.KageSetsOutsiderAccess ? why : "Outsider access is set by the server admins.", on => Run($"{HV} set blocks {(on ? "on" : "off")}"));
            y += 14;
            c.AddStaticText("Headband Issuers", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
            y += 22;
            c.AddStaticText(v.Issuers.Count == 0 ? "None." : string.Join(", ", v.Issuers) + "  (the Kage and Advisors always issue)", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, W, 34));
            y += 36;
            double x = 0;
            x = Button(c, "iadd", "Add Issuer…", x, y, v.CanAppointIssuers, "Only the Kage and Advisors appoint Issuers.", () => Prompt("Make a member an Issuer", "Issuers stamp genuine headbands with the village die.", v.Members.Where(m => !v.Issuers.Contains(m.Name)).Select(m => m.Name).ToList(), s => Run($"{HV} issuer add {s.Trim()}")));
            x = Button(c, "irem", "Remove Issuer…", x, y, v.CanAppointIssuers, "Only the Kage and Advisors appoint Issuers.", () => Prompt("Remove an Issuer", null, v.Issuers.ToList(), s => Run($"{HV} issuer remove {s.Trim()}")));

            if (promptTitle == null && panel == null)
            {
                double bx = 0;
                bx = Button(c, "vren", "Rename village…", bx, ActionY, kage, "Only the Kage renames the village.", () => Prompt("New name for the village", null, null, s => Run($"{HV} rename {s.Trim()}"), v.Name));
                bx = Button(c, "vdis", "Disband village", bx, ActionY, kage, "Only the Kage can disband the village.", () => Run($"{HV} disband confirm"), 1, true);
            }
            ActionArea(c);
        }

        // ================= Votes (village and clan) =================

        void Votes(GuiComposer c, double y, HallSuccession s, List<HallMotion> motions, bool clan, List<string> candidates, bool canStart)
        {
            string cmd = clan ? CC : HV;
            string leader = clan ? "clan head" : "Kage";
            var bold = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold);
            var det = CairoFont.WhiteDetailText();
            var grey = CairoFont.WhiteDetailText().WithColor(Grey);

            c.AddStaticText($"{(clan ? "Clan head" : "Kage")} vote", bold, ElementBounds.Fixed(0, y, W, 20));
            y += 22;
            if (!s.Open)
            {
                c.AddStaticText("No vote is open. " + s.Info, grey, ElementBounds.Fixed(0, y, W, 34));
                y += 38;
            }
            else
            {
                c.AddStaticText($"{(s.Forced ? "Called by a motion of no confidence. " : "")}Voters: {s.VoterText} ({s.Voters}). {Cap(s.Closes)}. A candidate with more than half the votes wins at once.", det, ElementBounds.Fixed(0, y, W, 34));
                y += 36;
                foreach (var t in s.Tally.Take(4))
                {
                    TallyBar(c, t.Name, t.Votes, Math.Max(1, s.Voters), y);
                    y += 22;
                }
                double x = 0;
                x = Button(c, "svote", s.MyVote != null ? $"Change vote (now {s.MyVote})…" : "Vote for…", x, y, s.CanVote, $"Only {s.VoterText} vote.", () => Prompt($"Vote for a new {leader}", null, candidates, n => Run($"{cmd} vote {n.Trim()}")), 2);
                y += 30;
            }

            c.AddStaticText("Motions", bold, ElementBounds.Fixed(0, y, W, 20));
            y += 22;
            if (motions.Count == 0) { c.AddStaticText("No motions are open.", grey, ElementBounds.Fixed(0, y, W, 18)); y += 22; }
            foreach (var m in motions.Take(3))
            {
                var mm = m;
                c.AddStaticText($"#{m.Id} {m.Title}", det.Clone().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 18));
                c.AddStaticText($"by {m.ByName} · {m.Closes} · {m.Voters} voters", grey, ElementBounds.Fixed(0, y + 17, W, 16));
                y += 36;
                TallyBar(c, "Yes", m.Yes, Math.Max(1, m.Voters), y);
                TallyBar(c, "No", m.No, Math.Max(1, m.Voters), y + 20);
                double x = 330;
                x = Button(c, "my" + m.Id, m.MyVote == 1 ? "Voted yes" : "Vote yes", x, y - 2, m.CanVote && m.MyVote != 1, m.CanVote ? "You voted yes." : (clan ? "The clan head doesn't vote." : "Only the voters listed above vote."), () => Run($"{cmd} motion vote {mm.Id} yes"), 2);
                x = Button(c, "mn" + m.Id, m.MyVote == 2 ? "Voted no" : "Vote no", x, y - 2, m.CanVote && m.MyVote != 2, m.CanVote ? "You voted no." : (clan ? "The clan head doesn't vote." : "Only the voters listed above vote."), () => Run($"{cmd} motion vote {mm.Id} no"));
                if (m.CanCancel) Button(c, "mc" + m.Id, "Cancel", 330, y + 22, true, null, () => Run($"{cmd} motion cancel {mm.Id}"), 1, true);
                y += 48;
            }
            if (motions.Count > 3) c.AddStaticText($"…and {motions.Count - 3} more (see /{(clan ? Snap.ClanCmd : "hv")} motion).", grey, ElementBounds.Fixed(0, y, W, 18));

            if (promptTitle == null)
            {
                if (panel == "motion")
                {
                    double x = 0;
                    c.AddStaticText("Start a motion:", det, ElementBounds.Fixed(0, ActionY - 22, W, 18));
                    x = Button(c, "mk1", $"No confidence in the {leader}", x, ActionY, true, null, () => Run($"{cmd} motion start noconfidence"), 1, true);
                    x = Button(c, "mk2", "Exile a member…", x, ActionY, true, null, () => Prompt("Exile which member?", "Passing removes them and keeps them out for a while.", candidates, n => Run($"{cmd} motion start exile {n.Trim()}")));
                    x = Button(c, "mk3", "Change a rule…", x, ActionY, true, null, () => { panel = "rule"; Recompose(); });
                    x = Button(c, "mkx", "Cancel", x, ActionY, true, null, () => { panel = null; Recompose(); });
                }
                else if (panel == "rule")
                {
                    double x = 0, ry = ActionY - 26;
                    foreach (var (code, name) in new[] { ("build", "Members build"), ("doors", clan ? "Villagers open doors" : "Outsiders open doors"), ("blocks", clan ? "Villagers use blocks" : "Outsiders use blocks") })
                    {
                        string cd = code;
                        x = Button(c, "r" + code + "1", name + ": on", x, ry, true, null, () => { panel = null; Run($"{cmd} motion start rule {cd} on"); });
                        x = Button(c, "r" + code + "0", "off", x, ry, true, null, () => { panel = null; Run($"{cmd} motion start rule {cd} off"); });
                        x += 8;
                    }
                    Button(c, "rx", "Cancel", 0, ActionY + 2, true, null, () => { panel = null; Recompose(); });
                }
                else Button(c, "mstart", "Start a motion…", 0, ActionY, canStart && motions.Count < 20, clan ? "Only the clan head and elders start motions." : "Only the Kage, Advisors and clan heads start motions.", () => { panel = "motion"; Recompose(); }, 2);
            }
            ActionArea(c);
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void TallyBar(GuiComposer c, string name, int votes, int of, double y)
        {
            c.AddStaticText(name, CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, 110, 18));
            double frac = Math.Clamp(votes / (double)of, 0, 1);
            c.AddStaticCustomDraw(ElementBounds.Fixed(112, y + 4, 170, 11), (ctx, surface, b) =>
            {
                ctx.SetSourceRGBA(0, 0, 0, 0.35);
                ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth, b.InnerHeight);
                ctx.Fill();
                ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 0.95);
                ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth * frac, b.InnerHeight);
                ctx.Fill();
            });
            c.AddStaticText($"{votes} of {of}", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(290, y, 40, 18));
        }

        // ================= Clan =================

        void ComposeClan(GuiComposer c)
        {
            var k = Snap.Clan;
            if (k == null) { ComposeNoClan(c); return; }
            double y = SubChips(c);
            switch (sub[1])
            {
                case 0: ClanOverview(c, k, y); break;
                case 1: ClanMembers(c, k, y); break;
                case 2: ClanLand(c, k, y); break;
                case 3: Votes(c, y, k.Succession, k.Motions, true, k.Members.Where(m => m.Rank < 2).Select(m => m.Name).ToList(), k.MyRank >= 1); break;
                default: ClanRules(c, k, y); break;
            }
        }

        string Bloodline()
        {
            var e = capi.World.Player?.Entity;
            string code = e == null ? null : ClanHooks.GetClan(e);
            return code == null ? null : ClanHooks.NameOf(code);
        }

        void ComposeNoClan(GuiComposer c)
        {
            var big = CairoFont.WhiteSmallishText();
            c.AddStaticText("You are not in a clan.", big, ElementBounds.Fixed(0, 0, W, 24));
            string blood = Bloodline();
            c.AddStaticText((blood != null ? $"Your bloodline: {blood}. " : "") + "Bloodlines come from your heritage. Player clans are founded inside a village and hold land and homes there.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, 26, W, 34));
            double y = 66;
            if (Snap.ClanInvites.Count > 0)
            {
                c.AddStaticText("Clan invites", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
                y += 24;
                foreach (var name in Snap.ClanInvites.Take(5))
                {
                    string n = name;
                    c.AddStaticText($"The {name} clan invites you.", CairoFont.WhiteDetailText(), ElementBounds.Fixed(6, y + 3, 300, 18));
                    double x = 320;
                    x = Button(c, "ca" + name, "Accept", x, y, true, null, () => Run($"{CC} accept {n}"), 2);
                    x = Button(c, "cd" + name, "Decline", x, y, true, null, () => Run($"{CC} decline {n}"));
                    y += 26;
                }
                y += 8;
            }
            if (Snap.Village != null)
            {
                c.AddStaticText($"Clans of {Snap.Village.Name}", CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 20));
                y += 22;
                var rows = Snap.Village.Clans.Select(k => new[] { k.Name, k.Head, $"{k.Members} ({k.Online} online)" }).ToList();
                y = Roster(c, "noclan", y, Math.Min(200, ActionY - y - 10), new[] { "Clan", "Head", "Members" }, new[] { 10.0, 240, 400 }, rows, null, -1, _ => { }, "No clans in your village yet.");
                Button(c, "found", "Found a clan…", 0, ActionY, true, null, () => Prompt("Name of your clan", "You become its head.", null, s => Run($"{CC} found {s.Trim()}")), 2);
            }
            else c.AddStaticText("Join a village first: clans live inside villages.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y, W, 18));
            ActionArea(c);
        }

        void ClanOverview(GuiComposer c, HallClan k, double y)
        {
            string blood = Bloodline();
            string[,] kv =
            {
                { "Clan", k.Name },
                { "Head", k.Head },
                { "Your rank", RankName(1, k.MyRank) },
                { "Members", $"{k.Members.Count} ({k.Members.Count(m => m.Online)} online)" },
                { "Heritage", k.Heritage ?? "none linked" },
                { "Your bloodline", blood ?? "none" },
                { "Founded", k.Founded }
            };
            KeyValues(c, kv, 0, y, 330);
            OnlineNow(c, k.Members, 350, y);
            y += 7 * 20 + 14;
            LogBox(c, k.Log, y);
            Button(c, "cleave", "Leave clan", 0, ActionY, true, null, () => Run($"{CC} leave confirm"), 1, true);
            ActionArea(c);
        }

        void ClanMembers(GuiComposer c, HallClan k, double y)
        {
            var rows = k.Members.Select(m => new[] { m.Name, m.RankName, m.Extra, m.LastSeen }).ToList();
            int sel = k.Members.FindIndex(m => m.Uid == selClanMember);
            double listH = k.MyRank >= 1 && k.Pending.Count > 0 ? 220 : 330;
            y = Roster(c, "croster", y, listH, new[] { "Name", "Rank", "Home", "Last seen" }, new[] { 24.0, 200, 320, 460 }, rows, k.Members.Select(m => m.Online).ToList(), sel, i => selClanMember = k.Members[i].Uid);
            if (k.MyRank >= 1 && k.Pending.Count > 0) PendingList(c, k.Pending, y, true);
            if (promptTitle == null && panel == null)
            {
                var m = k.Members.FirstOrDefault(x => x.Uid == selClanMember);
                bool officer = k.MyRank >= 1, head = k.MyRank == 2;
                double x = 0, by = ActionY;
                x = Button(c, "cinv", "Invite…", x, by, officer, "Only the clan head and elders invite.", () => Prompt("Invite a player to the clan", "Online villagers without a clan are listed. Players from other villages move to yours when they accept.", Snap.OnlineVillagersNoClan, s => Run($"{CC} invite {s.Trim()}")), 2);
                if (m == null) c.AddStaticText("Click a member to manage them.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x + 6, by + 4, W - x, 18));
                else
                {
                    bool self = m.Uid == capi.World.Player?.PlayerUID;
                    x = Button(c, "cpro", "Promote to Elder", x, by, head && m.Rank == 0, head ? "Only regular members can be promoted." : "Only the clan head appoints elders.", () => Run($"{CC} promote {m.Name}"));
                    x = Button(c, "cdem", "Demote", x, by, head && m.Rank == 1, head ? "Only elders can be demoted." : "Only the clan head demotes elders.", () => Run($"{CC} demote {m.Name}"));
                    x = Button(c, "ckick", "Remove", x, by, officer && !self && m.Rank < k.MyRank, self ? "Use Leave clan on the Overview." : "Only the head removes elders; elders remove regular members.", () => Run($"{CC} kick {m.Name}"), 1, true);
                    x = Button(c, "chead", "Make head", x, by, head && !self, "Only the clan head hands over leadership.", () => Run($"{CC} transfer {m.Name} confirm"), 1, true);
                    Button(c, "chome", $"Grant selection as {m.Name}'s home", 0, by + 26, head && Snap.HasSelection, !head ? "Only the clan head grants homes." : "Select land on your clan land first (Land tab).", () => Run($"{PC} granthome {m.Name}"), 2);
                }
            }
            ActionArea(c);
        }

        void ClanLand(GuiComposer c, HallClan k, double y)
        {
            var parcels = Snap.Village?.Parcels.Where(p => p.ClanId == k.Id).ToList() ?? new List<HallParcel>();
            var land = parcels.Where(p => p.Kind == 0).ToList();
            double mapH = 190;
            if (land.Count == 0)
            {
                c.AddStaticText("Your clan holds no land yet. The Kage or an Advisor grants clan land from Village > Clans.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y, W, 34));
                y += 40;
            }
            else
            {
                int minX = land.Min(p => p.MinX) - 4, minZ = land.Min(p => p.MinZ) - 4, maxX = land.Max(p => p.MaxX) + 4, maxZ = land.Max(p => p.MaxZ) + 4;
                var colors = new Dictionary<int, double[]> { [k.Id] = Gold };
                Map(c, "cmap", y, mapH, minX, minZ, maxX, maxZ, parcels, colors, false);
                y += mapH + 4;
                y = ParcelInfoLine(c, parcels, y);
                var rows = parcels.OrderBy(p => p.Kind == 0 ? p.Id : p.ParentId).ThenBy(p => p.Kind).Select(p => new[] { $"#{p.Id}", p.Label, $"{p.MaxX - p.MinX} x {p.MaxZ - p.MinZ}" }).ToList();
                var ordered = parcels.OrderBy(p => p.Kind == 0 ? p.Id : p.ParentId).ThenBy(p => p.Kind).ToList();
                Roster(c, "cland", y, ActionY - y - 34, new[] { "#", "Plot", "Size" }, new[] { 10.0, 60, 440 }, rows, null, ordered.FindIndex(p => p.Id == selParcel), i => selParcel = ordered[i].Id, null);
            }
            if (promptTitle == null && panel == null)
            {
                var p = parcels.FirstOrDefault(x => x.Id == selParcel);
                if (p != null) ParcelActions(c, p);
                else
                {
                    bool head = k.MyRank == 2, officer = k.MyRank >= 1;
                    double x = SelectionButtons(c, 0, ActionY);
                    x = Button(c, "ghome", "Grant selection as home…", x, ActionY, head && Snap.HasSelection, !head ? "Only the clan head grants homes." : "Select land first with the corner buttons.", () => Prompt("Whose home?", "Clan members", k.Members.Select(m => m.Name).ToList(), s => Run($"{PC} granthome {s.Trim()}")), 2);
                    double x2 = Button(c, "cbld", "Make clan building…", 0, ActionY + 26, officer && Snap.HasSelection, !officer ? "Only the clan head and elders make clan buildings." : "Select land first with the corner buttons.", () => Prompt("Name of the building", null, null, s => Run($"{PC} communal {s.Trim()}")));
                    if (Snap.HasSelection) c.AddStaticText("Selection: " + Snap.SelectionText, CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x2 + 6, ActionY + 30, W - x2, 18));
                }
            }
            ActionArea(c);
        }

        void ClanRules(GuiComposer c, HallClan k, double y)
        {
            bool head = k.MyRank == 2;
            string why = "Only the clan head changes rules. Elders can start a motion in Votes.";
            y = Toggle(c, "cbuild", "Every member builds anywhere on clan land", k.MembersCanBuild, y, head, why, on => Run($"{CC} set build {(on ? "on" : "off")}"));
            y = Toggle(c, "cdoors", "Villagers open doors on clan land", k.VillagersUseDoors, y, head, why, on => Run($"{CC} set doors {(on ? "on" : "off")}"));
            y = Toggle(c, "cblocks", "Villagers use chests and stations on clan land", k.VillagersUseBlocks, y, head, why, on => Run($"{CC} set blocks {(on ? "on" : "off")}"));
            if (promptTitle == null && panel == null)
            {
                double x = 0;
                x = Button(c, "cren", "Rename clan…", x, ActionY, head, "Only the clan head renames the clan.", () => Prompt("New name for the clan", null, null, s => Run($"{CC} rename {s.Trim()}"), k.Name));
                x = Button(c, "cdis", "Disband clan", x, ActionY, head, "Only the clan head can disband the clan.", () => Run($"{CC} disband confirm"), 1, true);
            }
            ActionArea(c);
        }

        // ================= Home =================

        HallHome CurrentHome()
        {
            if (Snap == null || Snap.Homes.Count == 0) return null;
            homeIdx = Math.Clamp(homeIdx, 0, Snap.Homes.Count - 1);
            return Snap.Homes[homeIdx];
        }

        void ComposeHome(GuiComposer c)
        {
            var h = CurrentHome();
            if (h == null)
            {
                c.AddStaticText("You have no home yet.", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0, 0, W, 24));
                c.AddStaticText("Your clan head grants homes on clan land. If someone adds you to their household, their home shows here too.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, 28, W, 34));
                ActionArea(c);
                return;
            }
            double y = SubChips(c);
            if (Snap.Homes.Count > 1)
            {
                double x = 0;
                for (int i = 0; i < Snap.Homes.Count; i++)
                {
                    int idx = i;
                    x = Chip(c, Snap.Homes[i].Label, homeIdx == i, x, y, "home" + i, () => { homeIdx = idx; selHousehold = null; });
                }
                y += 26;
            }
            switch (sub[2])
            {
                case 0: HomeOverview(c, h, y); break;
                case 1: HomeHousehold(c, h, y); break;
                default: HomeAccess(c, h, y); break;
            }
        }

        void HomeOverview(GuiComposer c, HallHome h, double y)
        {
            string[,] kv =
            {
                { "Home", $"#{h.ParcelId}{(h.ClanName != null ? " on " + h.ClanName + " clan land" : "")}" },
                { "Owner", h.OwnerName },
                { "Your rank", RankName(2, h.MyRank) },
                { "Size", $"{h.MaxX - h.MinX} x {h.MaxZ - h.MinZ}" },
                { "Granted", $"{h.Granted}{(h.GrantedBy != null ? " by " + h.GrantedBy : "")}" },
                { "Household", $"{h.Household.Count} ({h.Household.Count(m => m.Online)} online)" }
            };
            KeyValues(c, kv, 0, y, 330);
            OnlineNow(c, h.Household, 350, y);
            double x = 0;
            x = Button(c, "hshow", "Show in world", x, ActionY, true, null, () => Run($"{PC} show {h.ParcelId}"));
            if (h.MyRank == 3) x = Button(c, "hgive", "Give up home", x, ActionY, true, null, () => Run($"{PC} at {h.ParcelId} revoke confirm"), 1, true);
            else x = Button(c, "hleave", "Leave household", x, ActionY, true, null, () => Run($"{PC} household {h.ParcelId} remove {capi.World.Player.PlayerName}"), 1, true);
            ActionArea(c);
        }

        void HomeHousehold(GuiComposer c, HallHome h, double y)
        {
            var rows = h.Household.Select(m => new[] { m.Name, m.RankName, m.LastSeen }).ToList();
            int sel = h.Household.FindIndex(m => m.Uid == selHousehold);
            y = Roster(c, "hroster", y, 300, new[] { "Name", "Rank", "Last seen" }, new[] { 24.0, 220, 380 }, rows, h.Household.Select(m => m.Online).ToList(), sel, i => selHousehold = h.Household[i].Uid);
            c.AddStaticText("Visitor: opens doors and uses blocks. Resident: also builds. Co-owner: also manages the household.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y + 4, W, 18));
            if (promptTitle == null && panel == null)
            {
                var m = h.Household.FirstOrDefault(x => x.Uid == selHousehold);
                bool owner = h.MyRank == 3, manager = h.MyRank >= 2;
                double x = 0, by = ActionY;
                x = Button(c, "hadd", "Add…", x, by, manager, "Only the owner and co-owners manage the household.", () => Prompt("Add to the household", "They join as a visitor; promote them to let them build.", Snap.OnlineOutsiders.Concat(Snap.Village?.Members.Select(v => v.Name) ?? Enumerable.Empty<string>()).Distinct().Where(n => !h.Household.Any(hh => hh.Name == n)).ToList(), s => Run($"{PC} household {h.ParcelId} add {s.Trim()}")), 2);
                if (m == null) c.AddStaticText("Click someone to change their rank.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x + 6, by + 4, W - x, 18));
                else if (m.Rank < 3)
                {
                    string up = m.Rank == 0 ? "resident" : "coowner", down = m.Rank == 2 ? "resident" : "visitor";
                    bool canUp = m.Rank == 0 ? manager : m.Rank == 1 && owner;
                    bool canDown = m.Rank == 1 ? manager : m.Rank == 2 && owner;
                    x = Button(c, "hpro", m.Rank == 0 ? "Make resident" : "Make co-owner", x, by, canUp && m.Rank < 2, m.Rank >= 2 ? "Co-owner is the highest rank." : "Only the owner makes co-owners.", () => Run($"{PC} household {h.ParcelId} rank {m.Name} {up}"));
                    x = Button(c, "hdem", m.Rank == 2 ? "Make resident" : "Make visitor", x, by, canDown && m.Rank > 0, m.Rank == 0 ? "Visitor is the lowest rank." : "Only the owner demotes co-owners.", () => Run($"{PC} household {h.ParcelId} rank {m.Name} {down}"));
                    x = Button(c, "hrem", "Remove", x, by, manager && (owner || m.Rank < 2), "Only the owner removes co-owners.", () => Run($"{PC} household {h.ParcelId} remove {m.Name}"), 1, true);
                }
            }
            ActionArea(c);
        }

        void HomeAccess(GuiComposer c, HallHome h, double y)
        {
            bool owner = h.MyRank == 3;
            string why = "Only the owner changes who may use the home.";
            y = Toggle(c, "hdoors", "Anyone may open doors here", h.DoorsOpen, y, owner, why, on => Run($"{PC} homeaccess {h.ParcelId} doors {(on ? "on" : "off")}"));
            y = Toggle(c, "hcdoors", "Clan members may open doors here", h.ClanDoors, y, owner, why, on => Run($"{PC} homeaccess {h.ParcelId} clandoors {(on ? "on" : "off")}"));
            y = Toggle(c, "hcblocks", "Clan members may use chests and stations here", h.ClanBlocks, y, owner, why, on => Run($"{PC} homeaccess {h.ParcelId} clanblocks {(on ? "on" : "off")}"));
            c.AddStaticText("Only you and your household build here. The clan head may take a home back.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y + 10, W, 18));
            ActionArea(c);
        }

        // ================= Shared widgets =================

        static string RankName(int kind, int rank) => kind switch
        {
            0 => rank switch { 2 => "Kage", 1 => "Advisor", 0 => "Member", _ => "?" },
            1 => rank switch { 2 => "Clan head", 1 => "Elder", 0 => "Member", _ => "?" },
            _ => rank switch { 3 => "Owner", 2 => "Co-owner", 1 => "Resident", 0 => "Visitor", _ => "?" }
        };

        void KeyValues(GuiComposer c, string[,] kv, double x, double y, double w)
        {
            var label = CairoFont.WhiteDetailText().WithColor(Grey);
            var valueFont = CairoFont.WhiteDetailText();
            for (int i = 0; i < kv.GetLength(0); i++)
            {
                c.AddStaticText(kv[i, 0], label, ElementBounds.Fixed(x, y + i * 20, 100, 18));
                c.AddStaticText(kv[i, 1] ?? "", valueFont, ElementBounds.Fixed(x + 104, y + i * 20, w - 104, 18));
            }
        }

        void OnlineNow(GuiComposer c, List<HallMember> members, double x, double y)
        {
            c.AddStaticText("Online now", CairoFont.WhiteDetailText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(x, y, W - x, 18));
            var on = members.Where(m => m.Online).ToList();
            if (on.Count == 0) { c.AddStaticText("Nobody else.", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x, y + 20, W - x, 18)); return; }
            int i = 0;
            foreach (var m in on.Take(7))
            {
                double yy = y + 20 + i * 18;
                c.AddStaticCustomDraw(ElementBounds.Fixed(x, yy + 4, 9, 9), (ctx, s, b) => Dot(ctx, b, true));
                c.AddStaticText($"{m.Name}  ·  {m.RankName}", CairoFont.WhiteDetailText(), ElementBounds.Fixed(x + 14, yy, W - x - 14, 18));
                i++;
            }
            if (on.Count > 7) c.AddStaticText($"+{on.Count - 7} more", CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(x, y + 20 + 7 * 18, W - x, 18));
        }

        double LogBox(GuiComposer c, List<string> log, double y)
        {
            c.AddStaticText("Recent activity", CairoFont.WhiteDetailText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(0, y, W, 18));
            y += 20;
            double h = ActionY - y - 10;
            c.AddStaticCustomDraw(ElementBounds.Fixed(0, y, W, h), (ctx, s, b) => Well(ctx, b));
            var lines = log.Count == 0 ? new List<string> { "Nothing yet." } : log;
            int max = (int)(h / 17);
            string logText = string.Join("\n", lines.Take(max).Select(l => l.Length > 96 ? l.Substring(0, 95) + "…" : l));
            c.AddStaticText(logText, CairoFont.WhiteDetailText().WithFontSize(12f).WithColor(log.Count == 0 ? Grey : new double[] { 0.9, 0.86, 0.78, 1 }), ElementBounds.Fixed(6, y + 4, W - 12, h - 6));
            return y + h;
        }

        double Toggle(GuiComposer c, string key, string label, bool on, double y, bool enabled, string why, Action<bool> set)
        {
            c.AddStaticText(label, CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 3, W - 110, 20));
            Button(c, key, on ? "On" : "Off", W - 70, y, enabled, why, () => set(!on), on ? 2 : 0);
            c.AddStaticCustomDraw(ElementBounds.Fixed(0, y + 27, W, 1), (ctx, s, b) => { ctx.SetSourceRGBA(1, 1, 1, 0.08); ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth, Math.Max(1, b.InnerHeight)); ctx.Fill(); });
            return y + 32;
        }

        /// <summary>A text prompt or nothing, drawn over the action area. Must be called last in a view.</summary>
        void ActionArea(GuiComposer c)
        {
            if (promptTitle == null) return;
            double y = ActionY - 44;
            c.AddStaticCustomDraw(ElementBounds.Fixed(0, y - 6, W, H - 22 - (y - 6)), (ctx, s, b) =>
            {
                GuiElement.RoundRectangle(ctx, b.drawX, b.drawY, b.InnerWidth, b.InnerHeight, GuiElement.scaled(3));
                ctx.SetSourceRGBA(0.12, 0.09, 0.06, 0.97);
                ctx.FillPreserve();
                ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 0.8);
                ctx.LineWidth = GuiElement.scaled(1.5);
                ctx.Stroke();
            });
            c.AddStaticText(promptTitle, CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold), ElementBounds.Fixed(8, y, W - 16, 20));
            if (!string.IsNullOrEmpty(promptHint)) c.AddStaticText(promptHint, CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(8, y + 20, W - 16, 18));
            c.AddTextInput(ElementBounds.Fixed(8, y + 42, 300, 28), s => promptValue = s, CairoFont.TextInput(), "prompt");
            double x = 316;
            x = Button(c, "pok", "OK", x, y + 44, true, null, () =>
            {
                string v = promptValue?.Trim();
                var ok = promptOk;
                ClosePrompt();
                if (!string.IsNullOrEmpty(v)) ok?.Invoke(v); else Recompose();
            }, 2);
            x = Button(c, "pcancel", "Cancel", x, y + 44, true, null, () => { ClosePrompt(); Recompose(); });
            if (promptSuggest != null && promptSuggest.Count > 0)
            {
                double cx = 8, cy = y + 76;
                foreach (var s in promptSuggest.Take(24))
                {
                    string ss = s;
                    double w = ChipWidth(s);
                    if (cx + w > W - 8) { cx = 8; cy += 24; }
                    if (cy > H - 44) break;
                    cx = Chip(c, s, promptValue == s, cx, cy, "sug" + s, () => { promptValue = ss; });
                }
            }
        }

        double BtnWidth(string label) => Math.Ceiling(CairoFont.WhiteDetailText().GetTextExtents(label).Width / GuiElement.scaled(1)) + 18;

        /// <summary>Draws a button. style 0 normal, 1 danger, 2 go. With confirm, the first click arms it and the second runs it.</summary>
        double Button(GuiComposer c, string key, string label, double x, double y, bool enabled, string why, Action act, int style = 0, bool confirm = false)
        {
            bool armed = confirm && confirmKey == key;
            string caption = armed ? "Click again to confirm" : label;
            double w = BtnWidth(caption);
            var b = ElementBounds.Fixed(x, y, w, 22);
            c.AddStaticCustomDraw(b, (ctx, s, bb) =>
            {
                GuiElement.RoundRectangle(ctx, bb.drawX, bb.drawY, bb.InnerWidth, bb.InnerHeight, GuiElement.scaled(3));
                double a = enabled ? 1 : 0.35;
                if (armed || style == 1) ctx.SetSourceRGBA(0.45, 0.17, 0.12, 0.9 * a);
                else if (style == 2) ctx.SetSourceRGBA(0.22, 0.34, 0.15, 0.9 * a);
                else ctx.SetSourceRGBA(0.35, 0.26, 0.18, 0.9 * a);
                ctx.FillPreserve();
                ctx.SetSourceRGBA(0, 0, 0, 0.6 * a);
                ctx.LineWidth = GuiElement.scaled(1);
                ctx.Stroke();
            });
            var font = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center);
            if (!enabled) font = font.WithColor(new double[] { 0.6, 0.58, 0.55, 0.6 });
            c.AddStaticText(caption, font, ElementBounds.Fixed(x, y + 3, w, 18));
            if (enabled)
            {
                c.AddInteractiveElement(new ClickRegion(capi, b.FlatCopy(), () =>
                {
                    if (confirm && !armed) { confirmKey = key; Recompose(); return; }
                    act();
                    if (!confirm) Recompose();
                }), K("btn-" + key));
            }
            else if (!string.IsNullOrEmpty(why))
            {
                c.AddHoverText(why, CairoFont.WhiteDetailText(), 260, b.FlatCopy(), K("why-" + key));
            }
            return x + w + 5;
        }

        double ChipWidth(string label) => Math.Ceiling(CairoFont.WhiteDetailText().WithFontSize(12f).GetTextExtents(label).Width / GuiElement.scaled(1)) + 16;

        double Chip(GuiComposer c, string label, bool selected, double x, double y, string key, Action select)
        {
            var font = CairoFont.WhiteDetailText().WithFontSize(12f).WithOrientation(EnumTextOrientation.Center);
            if (selected) font = font.WithColor(Gold);
            double w = ChipWidth(label);
            var b = ElementBounds.Fixed(x, y, w, 20);
            c.AddStaticCustomDraw(b, (ctx, s, bb) =>
            {
                double u = GuiElement.scaled(1);
                GuiElement.RoundRectangle(ctx, bb.drawX, bb.drawY, bb.InnerWidth, bb.InnerHeight, 3 * u);
                ctx.SetSourceRGBA(0, 0, 0, selected ? 0.45 : 0.25);
                ctx.FillPreserve();
                if (selected) { ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 1); ctx.LineWidth = 1.5 * u; }
                else { ctx.SetSourceRGBA(1, 1, 1, 0.15); ctx.LineWidth = u; }
                ctx.Stroke();
            });
            c.AddStaticText(label, font, ElementBounds.Fixed(x, y + 3, w, 16));
            c.AddInteractiveElement(new ClickRegion(capi, b.FlatCopy(), () =>
            {
                select();
                if (promptTitle != null && key.StartsWith("sug"))
                {
                    TextInputCompat.Set(dlg?.SingleComposer?.GetTextInput("prompt"), promptValue);
                    return;
                }
                Recompose();
            }), K(key));
            return x + w + 5;
        }

        static void Well(Context ctx, ElementBounds b)
        {
            GuiElement.RoundRectangle(ctx, b.drawX, b.drawY, b.InnerWidth, b.InnerHeight, GuiElement.scaled(2));
            ctx.SetSourceRGBA(0, 0, 0, 0.2);
            ctx.Fill();
        }

        static void Dot(Context ctx, ElementBounds b, bool on)
        {
            ctx.Arc(b.drawX + b.InnerWidth / 2, b.drawY + b.InnerHeight / 2, b.InnerWidth / 2, 0, Math.PI * 2);
            if (on) ctx.SetSourceRGBA(Green[0], Green[1], Green[2], 1); else ctx.SetSourceRGBA(0.45, 0.4, 0.35, 1);
            ctx.Fill();
        }

        /// <summary>A scrolling list of rows with column headers. Returns the y below it.</summary>
        double Roster(GuiComposer c, string key, double y, double h, string[] headers, double[] cols, List<string[]> rows, List<bool> online, int selected, Action<int> onSelect, string empty = null, List<double[]> swatches = null)
        {
            var head = CairoFont.WhiteDetailText().WithColor(Grey);
            for (int i = 0; i < headers.Length; i++)
                c.AddStaticText(headers[i], head, ElementBounds.Fixed(cols[i], y, (i + 1 < cols.Length ? cols[i + 1] : W) - cols[i] - 4, 18));
            y += 20;
            h = Math.Max(40, h - 20);
            double listW = W - 18;
            c.AddStaticCustomDraw(ElementBounds.Fixed(0, y, listW, h), (ctx, s, b) => Well(ctx, b));
            if (rows.Count == 0 && empty != null) c.AddStaticText(empty, CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(10, y + 8, listW - 20, 18));
            var listBounds = ElementBounds.Fixed(0, 0, listW, 0);
            c.BeginClip(ElementBounds.Fixed(0, y, listW, h));
            var container = new GuiElementContainer(capi, listBounds);
            c.AddInteractiveElement(container, key);
            c.EndClip();
            const double rowH = 22;
            var font = CairoFont.WhiteDetailText();
            for (int r = 0; r < rows.Count; r++)
            {
                int idx = r;
                var row = rows[r];
                bool sel = r == selected;
                bool? on = online != null && r < online.Count ? online[r] : null;
                double[] sw = swatches != null && r < swatches.Count ? swatches[r] : null;
                var rb = ElementBounds.Fixed(0, r * rowH, listW, rowH);
                container.Add(new GuiElementCustomDraw(capi, rb, (ctx, s, b) =>
                {
                    double u = GuiElement.scaled(1);
                    if (sel) { ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 0.22); ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth, b.InnerHeight); ctx.Fill(); }
                    ctx.SetSourceRGBA(1, 1, 1, 0.05);
                    ctx.Rectangle(b.drawX, b.drawY + b.InnerHeight - u, b.InnerWidth, u);
                    ctx.Fill();
                    if (on != null)
                    {
                        ctx.Arc(b.drawX + 12 * u, b.drawY + b.InnerHeight / 2, 4.5 * u, 0, Math.PI * 2);
                        if (on.Value) ctx.SetSourceRGBA(Green[0], Green[1], Green[2], 1); else ctx.SetSourceRGBA(0.45, 0.4, 0.35, 1);
                        ctx.Fill();
                    }
                    if (sw != null)
                    {
                        ctx.SetSourceRGBA(sw[0], sw[1], sw[2], 1);
                        ctx.Rectangle(b.drawX + 7 * u, b.drawY + 6 * u, 10 * u, 10 * u);
                        ctx.Fill();
                    }
                    font.SetupContext(ctx);
                    for (int i = 0; i < row.Length && i < cols.Length; i++)
                    {
                        double cx = b.drawX + cols[i] * u;
                        double cw = ((i + 1 < cols.Length ? cols[i + 1] : listW) - cols[i] - 6) * u;
                        ctx.Save();
                        ctx.Rectangle(cx, b.drawY, Math.Max(0, cw), b.InnerHeight);
                        ctx.Clip();
                        TextUtil.DrawTextLine(ctx, font, row[i] ?? "", cx, b.drawY + 3 * u);
                        ctx.Restore();
                    }
                }));
                container.Add(new ClickRegion(capi, rb.FlatCopy(), () => { onSelect(idx); confirmKey = null; Recompose(); }, false));
            }
            float total = (float)(rows.Count * rowH);
            scrolls.TryGetValue(key, out float start);
            c.AddInteractiveElement(new HallScrollbar(capi, v => { scrolls[key] = v; listBounds.fixedY = -v; listBounds.CalcWorldBounds(); }, ElementBounds.Fixed(W - 14, y, 14, h), (float)h, total, start), key + "-scroll");
            return y + h + 4;
        }

        /// <summary>A top-down plan of land parcels. Click a plot to select it.</summary>
        void Map(GuiComposer c, string key, double y, double h, int minX, int minZ, int maxX, int maxZ, List<HallParcel> parcels, Dictionary<int, double[]> clanColors, bool villageBorder)
        {
            double w = W;
            double sx = w / Math.Max(1, maxX - minX), sz = h / Math.Max(1, maxZ - minZ);
            double s = Math.Min(sx, sz);
            double ox = (w - (maxX - minX) * s) / 2, oz = (h - (maxZ - minZ) * s) / 2;
            int selId = selParcel;
            var order = parcels.OrderBy(p => p.ParentId == 0 ? 0 : 1).ToList();
            c.AddStaticCustomDraw(ElementBounds.Fixed(0, y, w, h), (ctx, surf, b) =>
            {
                double u = GuiElement.scaled(1);
                ctx.SetSourceRGBA(0.16, 0.22, 0.13, 0.85);
                ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth, b.InnerHeight);
                ctx.Fill();
                double bx = b.drawX + ox * u, bz = b.drawY + oz * u;
                if (villageBorder)
                {
                    ctx.SetSourceRGBA(0.92, 0.88, 0.8, 0.9);
                    ctx.LineWidth = 2 * u;
                    ctx.Rectangle(bx, bz, (maxX - minX) * s * u, (maxZ - minZ) * s * u);
                    ctx.Stroke();
                }
                var me = capi.World.Player?.Entity?.Pos;
                foreach (var p in order)
                {
                    double[] col = p.Kind == 2 ? CommunalBlue : p.Kind == 1 ? HomeGreen : clanColors.TryGetValue(p.ClanId, out var cc) ? cc : Gold;
                    double px = bx + (p.MinX - minX) * s * u, pz = bz + (p.MinZ - minZ) * s * u;
                    double pw = Math.Max(2 * u, (p.MaxX - p.MinX) * s * u), ph = Math.Max(2 * u, (p.MaxZ - p.MinZ) * s * u);
                    ctx.SetSourceRGBA(col[0], col[1], col[2], p.Id == selId ? 0.45 : 0.2);
                    ctx.Rectangle(px, pz, pw, ph);
                    ctx.Fill();
                    ctx.SetSourceRGBA(col[0], col[1], col[2], 1);
                    ctx.LineWidth = (p.Id == selId ? 3 : 1.5) * u;
                    ctx.Rectangle(px, pz, pw, ph);
                    ctx.Stroke();
                }
                if (freeX != null && freeZ != null)
                {
                    double fx = bx + (freeX.Value - minX) * s * u, fz = bz + (freeZ.Value - minZ) * s * u;
                    ctx.SetSourceRGBA(1, 1, 1, 0.9);
                    ctx.LineWidth = 1.5 * u;
                    ctx.MoveTo(fx - 6 * u, fz); ctx.LineTo(fx + 6 * u, fz);
                    ctx.MoveTo(fx, fz - 6 * u); ctx.LineTo(fx, fz + 6 * u);
                    ctx.Stroke();
                }
                if (me != null && me.X >= minX && me.X <= maxX && me.Z >= minZ && me.Z <= maxZ)
                {
                    ctx.Arc(bx + (me.X - minX) * s * u, bz + (me.Z - minZ) * s * u, 4 * u, 0, Math.PI * 2);
                    ctx.SetSourceRGBA(1, 1, 1, 1);
                    ctx.FillPreserve();
                    ctx.SetSourceRGBA(0, 0, 0, 1);
                    ctx.LineWidth = u;
                    ctx.Stroke();
                }
            });
            c.AddInteractiveElement(new MapClickElement(capi, ElementBounds.Fixed(0, y, w, h), (lx, lz) =>
            {
                double wx = minX + (lx - ox) / s, wz = minZ + (lz - oz) / s;
                var hit = order.LastOrDefault(p => wx >= p.MinX && wx < p.MaxX && wz >= p.MinZ && wz < p.MaxZ);
                selParcel = hit?.Id ?? 0;
                if (hit != null && hit.ClanId != 0) selClan = hit.ClanId;
                bool inside = wx >= minX && wx < maxX && wz >= minZ && wz < maxZ;
                if (hit == null && inside) { freeX = (int)Math.Floor(wx); freeZ = (int)Math.Floor(wz); }
                else { freeX = null; freeZ = null; }
                confirmKey = null;
                Recompose();
            }), key);
            c.AddStaticText("North is up. You are the white dot.", CairoFont.WhiteDetailText().WithFontSize(11f).WithColor(Grey), ElementBounds.Fixed(6, y + h - 16, 300, 14));
        }

        // ================= Show land =================

        void UpdateOutlines()
        {
            if (outlines == null) return;
            var rects = new List<(int, int, int, int, int)>();
            var s = Snap;
            if (s != null)
            {
                var v = s.Village;
                if (ShowVillage && v != null)
                {
                    rects.Add((v.MinX, v.MinZ, v.MaxX, v.MaxZ, ColorUtil.ToRgba(255, 235, 225, 205)));
                    for (int i = 0; i < v.Clans.Count; i++)
                    {
                        var col = ClanPalette[i % ClanPalette.Length];
                        int rgba = ColorUtil.ToRgba(255, (int)(col[0] * 255), (int)(col[1] * 255), (int)(col[2] * 255));
                        foreach (var p in v.Parcels.Where(p => p.Kind == 0 && p.ClanId == v.Clans[i].Id)) rects.Add((p.MinX, p.MinZ, p.MaxX, p.MaxZ, rgba));
                    }
                    foreach (var p in v.Parcels.Where(p => p.Kind == 2)) rects.Add((p.MinX, p.MinZ, p.MaxX, p.MaxZ, ColorUtil.ToRgba(255, 90, 170, 230)));
                }
                if (ShowClan && s.Clan != null && v != null)
                {
                    foreach (var p in v.Parcels.Where(p => p.ClanId == s.Clan.Id))
                        rects.Add((p.MinX, p.MinZ, p.MaxX, p.MaxZ, p.Kind == 0 ? ColorUtil.ToRgba(255, 237, 194, 82) : p.Kind == 1 ? ColorUtil.ToRgba(255, 107, 217, 115) : ColorUtil.ToRgba(255, 90, 170, 230)));
                }
                if (ShowHome)
                {
                    var h = s.Homes.FirstOrDefault(x => x.ParcelId == showHomeId) ?? s.Homes.FirstOrDefault();
                    if (h != null) rects.Add((h.MinX, h.MinZ, h.MaxX, h.MaxZ, ColorUtil.ToRgba(255, 107, 217, 115)));
                }
            }
            outlines.SetRects(rects);
        }
    }

    /// <summary>Clickable area that reports where it was clicked, in unscaled GUI units relative to its corner.</summary>
    public class MapClickElement : GuiElement
    {
        readonly System.Action<double, double> onClick;
        public MapClickElement(ICoreClientAPI capi, ElementBounds bounds, System.Action<double, double> onClick) : base(capi, bounds) { this.onClick = onClick; }

        public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args)
        {
            args.Handled = true;
            double u = scaled(1);
            onClick?.Invoke((args.X - Bounds.absX) / u, (args.Y - Bounds.absY) / u);
        }
    }

    /// <summary>A scrollbar that keeps its position across recomposes.</summary>
    public class HallScrollbar : GuiElementScrollbar
    {
        readonly float visible, total, start;

        public HallScrollbar(ICoreClientAPI capi, System.Action<float> onNewValue, ElementBounds bounds, float visible, float total, float start) : base(capi, onNewValue, bounds)
        {
            this.visible = visible;
            this.total = Math.Max(total, 1f);
            this.start = start;
        }

        public override void ComposeElements(Context ctxStatic, ImageSurface surface)
        {
            base.ComposeElements(ctxStatic, surface);
            SetHeights(visible, total);
            CurrentYPosition = Math.Clamp(start, 0f, Math.Max(0f, total - visible));
            TriggerChanged();
        }
    }

    public class GuiDialogVillageHall : GuiDialog
    {
        readonly VillageHallClient sys;
        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;

        public GuiDialogVillageHall(ICoreClientAPI capi, VillageHallClient sys) : base(capi) { this.sys = sys; }

        public void Compose()
        {
            sys.BeforeCompose(SingleComposer);
            SingleComposer?.Dispose();
            SingleComposer = sys.Build().Compose();
            sys.AfterCompose(SingleComposer);
        }

        public override void OnGuiOpened()
        {
            sys.SendOpen(true);
            Compose();
            base.OnGuiOpened();
        }

        public override void OnGuiClosed()
        {
            base.OnGuiClosed();
            sys.SendOpen(false);
        }
    }

    /// <summary>
    /// Draws land borders as a low fence of lines around the player: three rails and a post every 8 blocks,
    /// seen through terrain. Registered only while at least one Show land toggle is on.
    /// </summary>
    public class LandOutlineRenderer : IRenderer
    {
        readonly ICoreClientAPI capi;
        readonly List<(MeshRef mesh, Vec4f color)> groups = new();
        readonly Matrixf mvMat = new Matrixf();
        List<(int minX, int minZ, int maxX, int maxZ, int color)> rects = new();
        double builtY = double.NaN, originX, originY, originZ;
        bool registered;

        public LandOutlineRenderer(ICoreClientAPI capi) { this.capi = capi; }

        public double RenderOrder => 0.91;
        public int RenderRange => 999;

        public void SetRects(List<(int, int, int, int, int)> list)
        {
            list ??= new();
            if (list.SequenceEqual(rects) && (registered || list.Count == 0)) return;
            rects = list;
            builtY = double.NaN;
            bool want = rects.Count > 0;
            if (want && !registered) { capi.Event.RegisterRenderer(this, EnumRenderStage.AfterFinalComposition, "shinobiarts-landoutline"); registered = true; }
            else if (!want && registered) { capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterFinalComposition); registered = false; DisposeMeshes(); }
        }

        void Build(double y)
        {
            DisposeMeshes();
            var e = capi.World.Player?.Entity;
            if (e == null) return;
            originX = Math.Floor(e.Pos.X);
            originY = Math.Floor(y);
            originZ = Math.Floor(e.Pos.Z);
            builtY = y;
            var byColor = new Dictionary<int, MeshData>();
            foreach (var r in rects)
            {
                if (!byColor.TryGetValue(r.color, out var m))
                {
                    m = new MeshData(256, 512, false, false, true, true);
                    m.SetMode(EnumDrawMode.Lines);
                    byColor[r.color] = m;
                }
                float x0 = (float)(r.minX - originX), x1 = (float)(r.maxX - originX), z0 = (float)(r.minZ - originZ), z1 = (float)(r.maxZ - originZ);
                foreach (float h in new[] { -0.9f, 0.6f, 2.1f })
                {
                    Line(m, x0, h, z0, x1, h, z0);
                    Line(m, x1, h, z0, x1, h, z1);
                    Line(m, x1, h, z1, x0, h, z1);
                    Line(m, x0, h, z1, x0, h, z0);
                }
                for (float x = x0; x <= x1; x += 8) { Line(m, x, -1.5f, z0, x, 2.6f, z0); Line(m, x, -1.5f, z1, x, 2.6f, z1); }
                for (float z = z0; z <= z1; z += 8) { Line(m, x0, -1.5f, z, x0, 2.6f, z); Line(m, x1, -1.5f, z, x1, 2.6f, z); }
                Line(m, x1, -1.5f, z1, x1, 2.6f, z1);
            }
            foreach (var kv in byColor)
            {
                var m = kv.Value;
                m.Flags = new int[m.VerticesCount];
                for (int i = 0; i < m.Flags.Length; i++) m.Flags[i] = 1 << 8;
                int c = kv.Key;
                groups.Add((capi.Render.UploadMesh(m), new Vec4f(ColorUtil.ColorR(c) / 255f, ColorUtil.ColorG(c) / 255f, ColorUtil.ColorB(c) / 255f, 0.85f)));
            }
        }

        static void Line(MeshData m, float ax, float ay, float az, float bx, float by, float bz)
        {
            int start = m.VerticesCount;
            m.AddVertexSkipTex(ax, ay, az, -1);
            m.AddVertexSkipTex(bx, by, bz, -1);
            m.AddIndex(start);
            m.AddIndex(start + 1);
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            var eplr = capi.World.Player?.Entity;
            if (eplr == null || rects.Count == 0) return;
            if (double.IsNaN(builtY) || Math.Abs(eplr.Pos.Y - builtY) > 2.5) Build(eplr.Pos.Y);
            if (groups.Count == 0) return;
            var prog = capi.Shader.GetProgram((int)EnumShaderProgram.Wireframe);
            if (prog == null) return;
            prog.Use();
            capi.Render.LineWidth = 2f;
            capi.Render.GLDisableDepthTest();
            capi.Render.GLDepthMask(false);
            capi.Render.GlToggleBlend(true);
            mvMat.Identity().Set(capi.Render.CameraMatrixOrigin)
                .Translate(originX - eplr.CameraPos.X, originY - eplr.CameraPos.Y, originZ - eplr.CameraPos.Z);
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
