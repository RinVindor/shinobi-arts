using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>Client-side Ninja Arts window (hotkey K): Overview, Skills (with perk trees), Jutsu proficiency and the jutsu hotbar.</summary>
    public class NinjaArtsMenu : ModSystem
    {
        /// <summary>A scrollbar that sets its heights and restores a saved scroll position each time the window is recomposed.</summary>
        private class RestoringScrollbar : GuiElementScrollbar
        {
            private readonly float visible;

            private readonly float total;

            private readonly float start;
            public RestoringScrollbar(ICoreClientAPI capi, Action<float> onNewValue, ElementBounds bounds, float visible, float total, float start)
                : base(capi, onNewValue, bounds)
            {
                this.visible = visible; this.total = Math.Max(total, 1); this.start = start;
            }

            public override void ComposeElements(Context ctxStatic, ImageSurface surface)
            {
                base.ComposeElements(ctxStatic, surface);
                // Heights are in unscaled units on both sides, so the callback gets an unscaled offset.
                SetHeights(visible, total);
                float max = Math.Max(0, total - visible);
                CurrentYPosition = Math.Clamp(start, 0, max);
                TriggerChanged();
            }
        }

        private const double Width = 540.0;

        private const double ContentH = 560.0;

        public const string HotkeyCode = "shinobiarts-ninjaarts";

        private const int TabOverview = 0;

        private const int TabSkills = 1;

        private const int TabJutsu = 2;

        private const int TabHotbar = 3;

        private static readonly string[] TabNames = new string[4] { "Overview", "Skills", "Jutsu", "Hotbar" };

        private ICoreClientAPI capi;

        private ShinobiConfig config;

        private GuiDialogNinjaArts dlg;

        private int curTab;

        private string openSkill;

        private string openBranch;

        private static readonly double[] ChakraColor = new double[4] { 0.1, 0.22, 0.78, 1.0 };

        private static readonly double[] Grey = new double[4] { 0.75, 0.75, 0.75, 1.0 };

        private const double JutsuListBottom = 554.0;

        private string jutsuCategory = CatAll;

        private float jutsuScroll;

        private string jutsuNature;

        private static readonly Dictionary<string, string[]> SubTags = new Dictionary<string, string[]>
        {
            [SkillSystem.Ninjutsu] = new string[7] { "fire", "water", "earth", "wind", "lightning", JutsuTags.Medical, JutsuTags.Doujutsu },
            [SkillSystem.Taijutsu] = new string[4] { JutsuTags.Strike, JutsuTags.Stance, JutsuTags.Mobility, JutsuTags.Shurikenjutsu },
            [SkillSystem.Genjutsu] = new string[4] { JutsuTags.Compulsion, JutsuTags.Doujutsu, JutsuTags.Phantasm, JutsuTags.Universal },
            [SkillSystem.ChakraControl] = new string[3] { JutsuTags.Body, JutsuTags.Spirit, JutsuTags.Mobility }
        };

        private const string ClanPrefix = "#clan:";

        private static readonly double[] ClanColor = new double[4] { 0.78, 0.68, 0.95, 1.0 };

        private const double RankBarW = 120.0;

        private const double RankBarGap = 2.0;

        private const int RankSegments = 5;

        private const double JutsuRowH = 34.0;
        private const double DrillButtonW = 16.0;
        private const double DrillTierW = 76.0; // width DrawJutsuRow gives the rank name

        private const double IconSize = 28.0;

        private const double HbSlot = 34.0;

        private const double HbGap = 4.5;

        private int selectedSlot = 1;

        private static readonly CairoFont RankFont = CairoFont.WhiteDetailText().WithFontSize(11f).WithColor(new double[4] { 0.93, 0.76, 0.32, 1.0 });

        private static readonly CairoFont RomajiFont = CairoFont.WhiteDetailText().WithFontSize(11f).WithColor(new double[4] { 0.7, 0.72, 0.78, 1.0 });

        private const double HbListBottom = 526.0;

        private const double HbScrollW = 14.0;

        private const double ChipH = 20.0;

        private const double ChipGap = 5.0;

        private const string CatAll = "#all";

        private const string NatGeneral = "#general";

        private string hbCategory = CatAll;

        private string hbNature;

        private float hotbarScroll;

        private static readonly (string code, string label)[] HbCategories = new (string, string)[5]
        {
            (SkillSystem.Ninjutsu, "Ninjutsu"),
            (SkillSystem.Taijutsu, "Taijutsu"),
            (SkillSystem.Genjutsu, "Genjutsu"),
            (SkillSystem.ChakraControl, "Chakra Control"),
            (SkillSystem.Fuinjutsu, "Fūinjutsu")
        };

        private static readonly TextDrawUtil TextUtil = new TextDrawUtil();

        private const double NodeHalf = 17.0;

        private static readonly double[] Gold = new double[4] { 0.93, 0.76, 0.32, 1.0 };

        private static readonly double[] Blue = new double[4] { 0.16, 0.36, 0.92, 1.0 };

        private static readonly double[] BlueDark = new double[4] { 0.07, 0.15, 0.45, 1.0 };

        private static readonly double[] Dim = new double[4] { 0.45, 0.45, 0.45, 1.0 };

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            dlg = new GuiDialogNinjaArts(api, this);

            api.Input.RegisterHotKey(HotkeyCode, "Open Ninja Arts", GlKeys.K, HotkeyType.GUIOrOtherControls);
            api.Input.SetHotKeyHandler(HotkeyCode, _ =>
            {
                if (dlg.IsOpened()) dlg.TryClose();
                else dlg.TryOpen();
                return true;
            });
            api.Event.PlayerEntitySpawn += OnPlayerEntitySpawn;
        }

        /// <summary>Redraws the Overview tab when a level-up offer arrives or is answered, so its Decide button appears or goes.</summary>
        void OnPlayerEntitySpawn(IClientPlayer player)
        {
            if (player?.Entity == null || player.PlayerUID != capi.World.Player?.PlayerUID) return;
            var e = player.Entity;
            string shownOffer = string.Join(",", JutsuLearning.GetOffer(e));
            e.WatchedAttributes.RegisterModifiedListener(JutsuLearning.AttrKey, () =>
            {
                string offer = string.Join(",", JutsuLearning.GetOffer(e));
                if (offer == shownOffer) return;
                shownOffer = offer;
                if (curTab == TabOverview) Recompose();
            });
        }

        public override void Dispose()
        {
            dlg?.TryClose();
            dlg?.Dispose();
            dlg = null;
        }

        /// <summary>Redraws the window (after a click changed what we show).</summary>
        void Recompose()
        {
            capi.Event.RegisterCallback(_ =>
            {
                if (dlg?.IsOpened() != true) return;
                dlg.Compose();
            }, 1);
        }

        /// <summary>Builds the whole window for the current tab.</summary>
        internal GuiComposer BuildComposer()
        {
            var e = capi.World.Player?.Entity;

            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            // Invisible spacer: fixes the window size so tabs don't make it jump around.
            bg.WithChildren(ElementBounds.Fixed(0, 0, Width, ContentH));

            var tabs = TabNames.Select((n, i) => new GuiTab { Name = n, DataInt = i }).ToArray();
            CairoFont tabFont = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold);
            CairoFont tabSel = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold).WithColor(GuiStyle.ActiveButtonTextColor);

            var compo = capi.Gui.CreateCompo("shinobiarts-ninjaarts", dialogBounds)
                .AddShadedDialogBG(bg, true)
                .AddDialogTitleBar("Ninja Arts", () => dlg.TryClose())
                .AddHorizontalTabs(tabs, ElementBounds.Fixed(0, -24, Width + 40, 25), OnTabClicked, tabFont, tabSel, "tabs")
                .BeginChildElements(bg);

            switch (curTab)
            {
                case TabOverview: ComposeOverview(compo, e); break;
                case TabSkills:
                    if (openSkill == null) ComposeSkillList(compo, e);
                    else ComposePerkTree(compo, e, openSkill);
                    break;
                case TabJutsu: ComposeJutsuList(compo, e); break;
                default: ComposeHotbar(compo, e); break;
            }

            compo.EndChildElements();
            return compo;
        }

        /// <summary>Marks the current tab as active and fills in the live Overview values.</summary>
        internal void AfterCompose(GuiComposer compo)
        {
            var tabs = compo.GetHorizontalTabs("tabs");
            if (tabs != null) tabs.activeElement = curTab;
            shownProgress = ProgressSignature(capi.World.Player?.Entity);
            lastComposeMs = capi.ElapsedMilliseconds;
            UpdateLive();
        }

        /// <summary>What the open tab was drawn from (skills, mastery, perks, learning, natures), to notice changes.</summary>
        private ulong shownProgress;

        private long lastComposeMs;

        /// <summary>Shortest time between two redraws caused by progress changing while the window is open.</summary>
        private const long LiveRedrawMs = 1500;

        /// <summary>
        /// A hash of the player data the window shows apart from chakra (skill XP, levels, points, jutsu mastery and perks,
        /// learning progress, nature attunement). Chakra and meditation are updated in place by <see cref="UpdateLive"/>.
        /// </summary>
        private static ulong ProgressSignature(Entity e)
        {
            if (e == null) return 0;
            ulong h = 14695981039346656037UL;
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                foreach (string key in new[] { SkillSystem.AttrKey, JutsuLearning.AttrKey, NatureSystem.AttrKey })
                {
                    w.Write(key);
                    e.WatchedAttributes.GetTreeAttribute(key)?.ToBytes(w);
                }
            }
            foreach (byte b in ms.GetBuffer().AsSpan(0, (int)ms.Length)) { h ^= b; h *= 1099511628211UL; }
            return h;
        }

        void OnTabClicked(int tab)
        {
            curTab = tab;
            openSkill = null; // switching tabs returns to the skill list
            Recompose();
        }

        /// <summary>Tooltip line listing a jutsu's hand seals ("assigned" when the sequence is not canon).</summary>
        static string SealLine(string code)
        {
            var info = JutsuCatalog.Get(code);
            if (info == null || !info.NeedsSeals) return "\nNo hand seals needed.";
            return "\nHand seals: " + string.Join(" → ", info.Seals) + (info.CanonSeals == null ? " (assigned)" : "");
        }

        /// <summary>Overview tab: chakra, natures, bloodline, clan, jutsu in development, studies and unspent points.</summary>
        private void ComposeOverview(GuiComposer compo, Entity e)
        {
            CairoFont headingFont = CairoFont.WhiteSmallishText();
            CairoFont detailFont = CairoFont.WhiteDetailText();
            CairoFont regenFont = CairoFont.WhiteDetailText().WithFontSize(12f).WithColor(Grey);
            double y = 25.0;
            compo.AddStaticText("Chakra", headingFont, ElementBounds.Fixed(0.0, y, Width, 25.0));
            y += 28.0;
            compo.AddStatbar(ElementBounds.Fixed(0.0, y, Width, 12.0), ChakraColor, "ov-chakra");
            y += 18.0;
            // The chakra and regen texts are filled in by UpdateLive.
            compo.AddDynamicText("", detailFont, ElementBounds.Fixed(0.0, y, Width, 18.0), "ov-chakratext");
            y += 20.0;
            compo.AddDynamicText("", regenFont, ElementBounds.Fixed(0.0, y, Width, 16.0), "ov-regentext");
            y += 30.0;

            NatureSystem natureSystem = capi.ModLoader.GetModSystem<NatureSystem>();
            List<string> known = NatureSystem.GetKnown(e);
            int allowed = natureSystem?.AllowedCount(e) ?? 1;
            compo.AddStaticText("Natures", headingFont, ElementBounds.Fixed(0.0, y, 200.0, 25.0));
            compo.AddStaticText($"{known.Count} of {allowed} known", CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right), ElementBounds.Fixed(380.0, y + 5.0, 160.0, 18.0));
            y += 28.0;
            foreach (NatureDef nature in NatureSystem.Natures)
            {
                bool isKnown = known.Contains(nature.Code);
                float attunement = NatureSystem.GetAttunement(e, nature.Code);
                float attunedPercent = 100f * attunement / Math.Max(1f, config.AttunementSecondsToLearn);
                string status;
                if (isKnown)
                {
                    status = "Known";
                }
                else
                {
                    status = (attunement > 0f) ? $"Attuning {attunedPercent:0}%" : "Not learned";
                }
                ElementBounds rowBounds = ElementBounds.Fixed(0.0, y, Width, 26.0);
                compo.AddStaticCustomDraw(rowBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawRowBackground(ctx, b);
                });
                // Natures the player has started on are drawn in their colour, the rest dimmed.
                CairoFont nameFont = CairoFont.WhiteSmallText().WithColor((isKnown || attunement > 0f) ? nature.Color : Dim);
                string natCode = nature.Code;
                double natAlpha = (isKnown || attunement > 0f) ? 1.0 : 0.4;
                compo.AddStaticCustomDraw(ElementBounds.Fixed(6.0, y + 2.0, 22.0, 22.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    JutsuIcons.DrawNature(capi, ctx, natCode, b.drawX, b.drawY, b.InnerWidth, natAlpha);
                });
                compo.AddStaticText(nature.Name, nameFont, ElementBounds.Fixed(34.0, y + 4.0, 86.0, 20.0));
                CairoFont rightFont = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right);
                double[] statusColor;
                if (isKnown)
                {
                    statusColor = Gold;
                }
                else
                {
                    statusColor = (!isKnown) ? Grey : new double[4] { 1.0, 1.0, 1.0, 1.0 };
                }
                CairoFont statusFont = rightFont.WithColor(statusColor);
                compo.AddStaticText(status, statusFont, ElementBounds.Fixed(390.0, y + 5.0, 140.0, 18.0));
                if (!isKnown && attunement > 0f)
                {
                    float frac = GameMath.Clamp(attunement / Math.Max(1f, config.AttunementSecondsToLearn), 0f, 1f);
                    compo.AddStaticCustomDraw(ElementBounds.Fixed(120.0, y + 9.0, 110.0, 8.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                    {
                        DrawSegmentedBar(ctx, b, frac, 5);
                    });
                }
                string beatsName = NatureSystem.Get(nature.Beats)?.Name;
                compo.AddHoverText($"{nature.Name} ({nature.BoltName})\n{nature.Description}" + ((beatsName != null) ? ("\nBeats " + beatsName + ".") : "") + (isKnown ? "" : ("\n\nTo attune: meditate " + nature.AttuneHint + " once you have a free nature slot.")), CairoFont.WhiteDetailText(), 260, rowBounds.FlatCopy(), "ov-nat-" + nature.Code);
                y += 30.0;
            }
            y += 12.0;

            List<string> bloodlines = KekkeiGenkai.GetKnown(e);
            compo.AddStaticText("Bloodline", headingFont, ElementBounds.Fixed(0.0, y, 200.0, 25.0));
            // Bloodlines that are elemental releases get their release icon next to the heading.
            List<string> releaseIcons = bloodlines.Where(NatureIcons.Has).ToList();
            if (releaseIcons.Count > 0)
            {
                compo.AddStaticCustomDraw(ElementBounds.Fixed(90.0, y, 24.0 * releaseIcons.Count, 22.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    for (int i = 0; i < releaseIcons.Count; i++)
                    {
                        JutsuIcons.DrawNature(capi, ctx, releaseIcons[i], b.drawX + GuiElement.scaled(24.0 * i), b.drawY, GuiElement.scaled(22.0));
                    }
                });
            }
            compo.AddStaticText((bloodlines.Count == 0) ? "None" : string.Join(", ", bloodlines.Select(KekkeiGenkai.NameOf)), CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right).WithColor((bloodlines.Count == 0) ? Grey : Gold), ElementBounds.Fixed(340.0, y + 3.0, 200.0, 20.0));
            y += 36.0;

            string clan = ClanHooks.GetClan(e);
            if (clan != null)
            {
                compo.AddStaticText("Clan", headingFont, ElementBounds.Fixed(0.0, y, 200.0, 25.0));
                compo.AddStaticText(ClanHooks.NameOf(clan), CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right).WithColor(Gold), ElementBounds.Fixed(340.0, y + 3.0, 200.0, 20.0));
                y += 36.0;
            }

            // Every jutsu in development from level-up offers. Hover a bar for its exact points.
            var devs = JutsuLearning.GetDevelopmentPoints(e);
            if (devs.Count > 0)
            {
                compo.AddStaticText("Developing", headingFont, ElementBounds.Fixed(0.0, y, 200.0, 25.0));
                int devIndex = 0;
                foreach (var (devCode, got, need) in devs)
                {
                    float frac2 = need <= 0f ? 0f : Math.Clamp(got / need, 0f, 1f);
                    string devName = JutsuCatalog.Get(devCode)?.English ?? AbilitySystem.Get(devCode)?.Name ?? devCode;
                    string devSkill = AbilitySystem.Get(devCode)?.Skill;
                    string skillName = SkillSystem.Skills.FirstOrDefault(s => s.Code == devSkill)?.Name ?? devSkill ?? "its skill line";
                    compo.AddStaticText($"{devName}  {frac2 * 100f:0}%", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right).WithColor(Gold), ElementBounds.Fixed(240.0, y + 3.0, 300.0, 20.0));
                    compo.AddStaticCustomDraw(ElementBounds.Fixed(0.0, y + 28.0, Width, 8.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                    {
                        DrawSegmentedBar(ctx, b, frac2, 10);
                    });
                    compo.AddHoverText($"{devName} (rank {JutsuRanks.RankOf(devCode)} {skillName})\n{got:0} / {need:0} points, {Math.Max(0f, need - got):0} to go."
                        + $"\n\nEvery point of chakra you spend on {skillName} jutsu gives 1 point. Chakra you regain while meditating is given to every jutsu you are developing when you stand up.",
                        CairoFont.WhiteDetailText(), 300, ElementBounds.Fixed(0.0, y + 2.0, Width, 38.0), "ov-dev-" + devIndex++);
                    y += 44.0;
                }
                // Filled in by UpdateLive: chakra regained so far in this meditation.
                compo.AddDynamicText("", regenFont, ElementBounds.Fixed(0.0, y - 4.0, Width, 16.0), "ov-medtext");
                y += 18.0;
            }

            // At most two studies are listed, plus any lesson being taken or given.
            List<(string, float)> studies = JutsuLearning.GetStudies(e).Take(2).ToList();
            string lessonCode = JutsuLearning.LessonCode(e);
            string teachingCode = JutsuLearning.TeachingCode(e);
            if (studies.Count > 0 || lessonCode != null || teachingCode != null)
            {
                compo.AddStaticText("Studying", headingFont, ElementBounds.Fixed(0.0, y, 200.0, 25.0));
                y += 26.0;
                if (lessonCode != null)
                {
                    compo.AddStaticText("In a lesson with " + JutsuLearning.LessonWith(e), CairoFont.WhiteDetailText().WithColor(Gold), ElementBounds.Fixed(0.0, y, Width, 18.0));
                    y += 20.0;
                }
                if (teachingCode != null)
                {
                    compo.AddStaticText("Teaching " + JutsuLearning.TeachingWho(e) + ": " + (JutsuCatalog.Get(teachingCode)?.English ?? teachingCode), CairoFont.WhiteDetailText().WithColor(Gold), ElementBounds.Fixed(0.0, y, Width, 18.0));
                    y += 20.0;
                }
                foreach (var study in studies)
                {
                    string studyCode = study.Item1;
                    float studyFrac = study.Item2;
                    string route;
                    if (studyCode == lessonCode)
                    {
                        route = "lesson";
                    }
                    else
                    {
                        route = JutsuLearning.CanSelfStudy(e, studyCode) ? "seen it used: earn XP" : "lessons or a scroll";
                    }
                    float frac3 = studyFrac;
                    compo.AddStaticText((JutsuCatalog.Get(studyCode)?.English ?? studyCode) + "  (" + route + ")", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0.0, y, 480.0, 18.0));
                    compo.AddStaticText($"{frac3 * 100f:0}%", CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right).WithColor(Gold), ElementBounds.Fixed(480.0, y, 60.0, 18.0));
                    compo.AddStaticCustomDraw(ElementBounds.Fixed(0.0, y + 20.0, Width, 6.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                    {
                        DrawSegmentedBar(ctx, b, frac3, 10);
                    });
                    y += 32.0;
                }
                y += 6.0;
            }

            List<string> unspent = (from s in SkillSystem.Skills
                                    where SkillSystem.GetPoints(e, s.Code) > 0
                                    select $"{s.Name} ({SkillSystem.GetPoints(e, s.Code)})").ToList();
            if (unspent.Count > 0)
            {
                compo.AddStaticText("Points to spend: " + string.Join(", ", unspent) + ". See the Skills tab.", CairoFont.WhiteDetailText().WithColor(Gold), ElementBounds.Fixed(0.0, y, Width, 36.0));
                y += 40.0;
            }

            ComposePendingOffer(compo, e, y);
        }

        /// <summary>
        /// A level-up offer waits here instead of opening a window mid-play. Decide opens the offer window;
        /// closing that window or choosing Decide later leaves the offer here.
        /// </summary>
        private void ComposePendingOffer(GuiComposer compo, Entity e, double y)
        {
            List<string> offer = JutsuLearning.GetOffer(e);
            if (offer.Count == 0) return;

            compo.AddStaticText("New technique", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0.0, y, 300.0, 25.0));
            compo.AddStaticText("Waiting for your decision", CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right).WithColor(Grey), ElementBounds.Fixed(240.0, y + 5.0, 300.0, 18.0));
            y += 30.0;

            string skillCode = JutsuLearning.GetOfferSkill(e);
            string skillName = SkillSystem.Skills.FirstOrDefault(s => s.Code == skillCode)?.Name ?? skillCode;
            string names = string.Join(" or ", offer.Select(code => JutsuCatalog.Get(code)?.English ?? AbilitySystem.Get(code)?.Name ?? code));
            bool secret = offer.Any(JutsuCategories.IsSecret);
            string sub = "Glimpsed while training " + skillName + (secret ? ". Secret: only one player on the server can discover it." : ".");

            compo.AddStaticText(names, CairoFont.WhiteSmallText().WithColor(Gold), ElementBounds.Fixed(0.0, y, 420.0, 20.0));
            compo.AddStaticText(sub, CairoFont.WhiteDetailText().WithFontSize(12f).WithColor(Grey), ElementBounds.Fixed(0.0, y + 22.0, 420.0, 18.0));
            compo.AddSmallButton("Decide", () =>
            {
                capi.ModLoader.GetModSystem<JutsuLearning>().RequestOfferWindow();
                return true;
            }, ElementBounds.Fixed(Width - 100.0, y + 6.0, 90.0, 24.0).WithFixedPadding(6.0, 2.0), EnumButtonStyle.Normal, "ov-offer");
        }

        /// <summary>Refreshes the chakra bar and text on the Overview tab (twice a second while it is open).</summary>
        internal void UpdateLive()
        {
            if (dlg?.SingleComposer == null) return;
            var e = capi.World.Player?.Entity;
            if (e == null) return;
            // Progress shown in the open tab changed (XP, mastery, development, points): redraw it, at most every
            // LiveRedrawMs and never while a mouse button is held (dragging a scrollbar). Scroll positions are kept.
            if (capi.ElapsedMilliseconds - lastComposeMs >= LiveRedrawMs && !capi.Input.MouseButton.Left
                && ProgressSignature(e) != shownProgress)
            {
                lastComposeMs = capi.ElapsedMilliseconds;
                Recompose();
                return;
            }
            if (curTab != TabOverview) return;
            var compo = dlg.SingleComposer;

            float cur = ChakraSystem.GetCurrent(e), max = ChakraSystem.GetMax(e);
            bool med = ChakraSystem.IsMeditating(e);
            float regen = capi.ModLoader.GetModSystem<ChakraSystem>().RegenRate(e, med);

            var bar = compo.GetStatbar("ov-chakra");
            if (bar != null && max > 0)
            {
                bar.SetLineInterval(max <= 30 ? 1 : max <= 100 ? 5 : 10);
                bar.SetValues(cur, 0, max);
            }
            compo.GetDynamicText("ov-chakratext")?.SetNewText($"{cur:0.#} / {max:0.##}");
            compo.GetDynamicText("ov-regentext")?.SetNewText($"Regen +{regen:0.###}/s{(med ? "  (meditating)" : "")}. Pauses for a while after you spend chakra or take a hit.");
            float medGain = ChakraSystem.MeditationGain(e);
            compo.GetDynamicText("ov-medtext")?.SetNewText(med
                ? $"Meditating: +{medGain:0.#} points for each jutsu above when you stand up."
                : "Meditate to develop all of them at once.");
        }

        /// <summary>The nature a jutsu belongs to: the element of a "bolt-" code, else the ability's or elemental strike's nature.</summary>
        private static string NatureOf(string jutsuCode)
        {
            if (jutsuCode != null)
            {
                if (!jutsuCode.StartsWith("bolt-")) return AbilitySystem.Get(jutsuCode)?.Nature ?? ElementalBeatdown.Get(jutsuCode)?.Nature;
                return jutsuCode.Substring(5); // after "bolt-"
            }
            return null;
        }

        /// <summary>Filter key for a clan chip ("#clan:" plus the clan code).</summary>
        private static string ClanFilter(string clan)
        {
            return ClanPrefix + clan;
        }

        /// <summary>Whether a jutsu falls under a sub-filter: a clan filter, a jutsu tag, or its nature.</summary>
        private static bool HasSub(string code, string tag)
        {
            return tag.StartsWith(ClanPrefix)
                ? ClanHooks.ClanOfJutsu(code) == tag.Substring(ClanPrefix.Length)
                : JutsuTags.Has(code, tag) || NatureOf(code) == tag;
        }

        /// <summary>The distinct clans of the given jutsu codes, in clan sort order.</summary>
        private static List<string> ClansIn(IEnumerable<string> codes)
        {
            return (from c in codes.Select(ClanHooks.ClanOfJutsu)
                    where c != null
                    select c).Distinct().OrderBy(ClanHooks.SortKey).ThenBy((string c) => c)
                .ToList();
        }

        private static string ClanChipLabel(string clan)
        {
            return ClanHooks.NameOf(clan);
        }

        /// <summary>A "General" jutsu has no clan and matches none of its skill's sub-filters.</summary>
        private static bool IsGeneral(JutsuDef j)
        {
            return ClanHooks.ClanOfJutsu(j.Code) == null
                && (!SubTags.TryGetValue(j.Skill ?? "", out var tags) || !tags.Any((string t) => HasSub(j.Code, t)));
        }

        bool PassesJutsuFilter(JutsuDef j)
        {
            if (jutsuCategory == CatAll) return true;
            if (j.Skill != jutsuCategory) return false;
            if (jutsuNature == null) return true;
            return jutsuNature == NatGeneral ? IsGeneral(j) : HasSub(j.Code, jutsuNature);
        }

        /// <summary>Jutsu tab: category and sub-filter chips, then a scrolling list of known jutsu with their mastery.</summary>
        private void ComposeJutsuList(GuiComposer compo, Entity e)
        {
            CairoFont emptyFont = CairoFont.WhiteDetailText().WithFontSize(12f).WithColor(Grey);
            compo.AddStaticText("Jutsu proficiency", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0.0, 25.0, 220.0, 25.0));
            List<JutsuDef> all = ProficiencySystem.KnownJutsu(e).ToList();
            compo.AddStaticText($"{all.Count} known", CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right), ElementBounds.Fixed(420.0, 30.0, 120.0, 18.0));
            double y = 56.0;

            // Category chips: only skills the player knows a jutsu in. A category that has emptied falls back to All.
            List<(string, string)> categories = HbCategories.Where(((string code, string label) c) => all.Any((JutsuDef j) => j.Skill == c.code)).ToList();
            if (jutsuCategory != CatAll && !categories.Any(((string code, string label) c) => c.code == jutsuCategory))
            {
                jutsuCategory = CatAll;
                jutsuNature = null;
            }
            double x = 0.0;
            x = AddChip(compo, "All", jutsuCategory == CatAll, x, y, "jcat-all", null, () =>
            {
                jutsuCategory = CatAll;
                jutsuNature = null;
                jutsuScroll = 0f;
            });
            foreach (var category in categories)
            {
                string code = category.Item1;
                x = AddChip(compo, category.Item2, jutsuCategory == code, x, y, "jcat-" + code, null, () =>
                {
                    jutsuCategory = code;
                    jutsuNature = null;
                    jutsuScroll = 0f;
                });
            }
            y += 26.0;

            // Sub-filter chips for the chosen category: its tags that some known jutsu has, then its clans.
            if (jutsuCategory != CatAll)
            {
                string[] skillTags = SubTags.TryGetValue(jutsuCategory, out var tags) ? tags : Array.Empty<string>();
                List<JutsuDef> inSkill = all.Where((JutsuDef j) => j.Skill == jutsuCategory).ToList();
                List<string> subFilters = skillTags.Where((string t) => inSkill.Any((JutsuDef j) => HasSub(j.Code, t))).Concat(ClansIn(inSkill.Select((JutsuDef j) => j.Code)).Select(ClanFilter)).ToList();
                bool hasGeneral = inSkill.Any(IsGeneral);
                if (subFilters.Count > 0)
                {
                    if (jutsuNature != null && jutsuNature != NatGeneral && !subFilters.Contains(jutsuNature))
                    {
                        jutsuNature = null;
                    }
                    x = 12.0;
                    x = AddChip(compo, "All", jutsuNature == null, x, y, "jnat-all", null, () =>
                    {
                        jutsuNature = null;
                        jutsuScroll = 0f;
                    });
                    if (hasGeneral)
                    {
                        x = AddChip(compo, "General", jutsuNature == NatGeneral, x, y, "jnat-general", null, () =>
                        {
                            jutsuNature = NatGeneral;
                            jutsuScroll = 0f;
                        });
                    }
                    foreach (string subFilter in subFilters)
                    {
                        string tag = subFilter;
                        bool isClan = tag.StartsWith(ClanPrefix);
                        string label = isClan ? ClanChipLabel(tag.Substring(ClanPrefix.Length)) : JutsuTags.Name(tag);
                        double[] color = isClan ? ClanColor : NatureSystem.Get(tag)?.Color;
                        // Wrap to a new chip line when this chip would run past the window edge.
                        if (x + ChipW(label, "jnat-" + tag) > Width)
                        {
                            x = 12.0;
                            y += 24.0;
                        }
                        x = AddChip(compo, label, jutsuNature == tag, x, y, "jnat-" + tag, color, () =>
                        {
                            jutsuNature = tag;
                            jutsuScroll = 0f;
                        });
                    }
                    y += 26.0;
                }
                else
                {
                    jutsuNature = null;
                }
            }
            y += 2.0;

            // The list: a clipped container of rows, scrolled by moving its bounds.
            List<JutsuDef> shown = all.Where(PassesJutsuFilter).ToList();
            double listTop = y;
            double listH = JutsuListBottom - listTop;
            double listW = 520.0;
            ElementBounds clipBounds = ElementBounds.Fixed(0.0, listTop, listW, listH);
            ElementBounds listBounds = ElementBounds.Fixed(0.0, 0.0, listW, 0.0);
            compo.AddStaticCustomDraw(ElementBounds.Fixed(0.0, listTop, listW, listH), (Context ctx, ImageSurface surface, ElementBounds b) =>
            {
                DrawListWell(ctx, b);
            });
            compo.BeginClip(clipBounds);
            GuiElementContainer container = new GuiElementContainer(capi, listBounds);
            compo.AddInteractiveElement(container, "jlist");
            compo.EndClip();
            // Rank bar geometry, matching DrawJutsuRow: one hover cell per rank segment.
            double rankBarX = listW - RankBarW - 6.0;
            double rankCellW = (RankBarW - (RankSegments - 1) * RankBarGap) / RankSegments;
            double rowY = 0.0;
            foreach (JutsuDef jutsu in shown)
            {
                float points = ProficiencySystem.GetPoints(e, jutsu.Code);
                int tier = ProficiencySystem.TierForPoints(jutsu.Code, points);
                float nextThreshold = ProficiencySystem.NextThreshold(jutsu.Code, tier);
                float progress = ProficiencySystem.MasteryFraction(e, jutsu.Code);
                JutsuInfo info = JutsuCatalog.Get(jutsu.Code);
                string icon = jutsu.Code;
                string english = info?.English ?? jutsu.Name;
                string sub = (info == null) ? "" : (((info.Romaji != null) ? (info.Romaji + "  ·  ") : "") + info.RankLabel);
                CairoFont subFont = (info != null && info.Romaji != null) ? RomajiFont : RankFont;
                string tierName = ProficiencySystem.TierNames[tier];
                // Drill: a spare ability point of the jutsu's skill buys a quarter tier of mastery.
                bool drillable = PerkSystem.DrillBlocked(e, jutsu.Code) == null;
                ElementBounds rowBounds = ElementBounds.Fixed(0.0, rowY, listW, JutsuRowH);
                container.Add(new GuiElementCustomDraw(capi, rowBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawJutsuRow(ctx, b, icon, english, sub, subFont, tierName, progress, drillable);
                }));
                // A negative threshold means there is no next tier.
                string nextLine = (nextThreshold < 0f) ? "Mastered." : $"{points:0} / {nextThreshold:0} to {ProficiencySystem.TierNames[tier + 1]}.";
                string description = JutsuDescriptions.Get(jutsu.Code);
                if (jutsu.Code == ChakraLeaping.Code)
                {
                    string leapLine = ChakraLeaping.SafeFallLine(config, e);
                    if (leapLine != null) description = ((description != null) ? (description + "\n\n") : "") + leapLine;
                }
                double drillX = rankBarX - DrillTierW - DrillButtonW - 12.0;
                container.Add(new GuiElementHoverText(capi, $"{jutsu.Name}: {tierName} ({100f * progress:0}% mastery)\n{nextLine}" + ((description != null) ? ("\n\n" + description) : "") + SealLine(jutsu.Code), CairoFont.WhiteDetailText(), 280, ElementBounds.Fixed(0.0, rowY, (drillable ? drillX : rankBarX) - 4.0, JutsuRowH)));
                if (drillable)
                {
                    string drillCode = jutsu.Code;
                    ElementBounds drillBounds = ElementBounds.Fixed(drillX, rowY + (JutsuRowH - DrillButtonW) / 2.0, DrillButtonW, DrillButtonW);
                    container.Add(new ClickRegion(capi, drillBounds, () => OnDrillClicked(drillCode)));
                    container.Add(new GuiElementHoverText(capi, $"Drill: spend 1 spare ability point for {PerkSystem.DrillPoints(drillCode):0} mastery points (a quarter of a rank).", CairoFont.WhiteDetailText(), 240, drillBounds.FlatCopy()));
                }
                for (int i = 0; i < RankSegments; i++)
                {
                    int rank = i + 1;
                    container.Add(new GuiElementHoverText(capi, RankTooltip(e, jutsu, rank, tier, points), CairoFont.WhiteDetailText(), 300, ElementBounds.Fixed(rankBarX + i * (rankCellW + RankBarGap) - 1.0, rowY, rankCellW + RankBarGap, JutsuRowH)));
                }
                rowY += JutsuRowH + 4.0;
            }
            if (shown.Count == 0)
            {
                compo.AddStaticText("No jutsu here yet.", emptyFont, ElementBounds.Fixed(10.0, listTop + 10.0, listW - 20.0, 16.0));
            }
            double contentH = Math.Max(0.0, rowY - 4.0);
            compo.AddInteractiveElement(new RestoringScrollbar(capi, (float v) =>
            {
                jutsuScroll = v;
                listBounds.fixedY = 0f - v;
                listBounds.CalcWorldBounds();
            }, ElementBounds.Fixed(Width - HbScrollW, listTop, HbScrollW, listH), (float)listH, (float)contentH, jutsuScroll), "jscroll");
        }

        /// <summary>Asks the server to drill the jutsu with one spare ability point, then redraws.</summary>
        void OnDrillClicked(string code)
        {
            capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new DrillPacket { Jutsu = code });
            capi.Event.RegisterCallback(_ => Recompose(), 300);
        }

        /// <summary>What one mastery rank of a jutsu gives, worked out as if the player were at that rank now.</summary>
        string RankTooltip(Entity e, JutsuDef j, int rank, int tierNow, float pts)
        {
            string rankName = ProficiencySystem.TierNames[rank];
            float need = ProficiencySystem.Threshold(j.Code, rank);
            var sb = new System.Text.StringBuilder();
            sb.Append($"{rankName} ({rank} of {RankSegments})");
            if (rank == tierNow) sb.Append(": your current rank");
            else if (rank < tierNow) sb.Append(": reached");
            sb.Append('\n');
            if (rank > tierNow) sb.Append($"Needs {need:0} points (you have {pts:0}).\n");

            string stats;
            float power, cost;
            using (ProficiencySystem.PreviewTier(j.Code, rank))
            {
                power = ProficiencySystem.Power(e, j.Code);
                cost = ProficiencySystem.CostMul(e, j.Code);
                stats = JutsuTooltip.DescribeJutsu(config, e, j.Code);
            }
            float powerNow = ProficiencySystem.Power(e, j.Code), costNow = ProficiencySystem.CostMul(e, j.Code);

            sb.Append($"\nPower {100 * power:0}%, chakra cost {100 * cost:0}%");
            if (rank != tierNow) sb.Append($"  (now {100 * powerNow:0}%, {100 * costNow:0}%)");

            var info = JutsuCatalog.Get(j.Code);
            if (info?.NeedsSeals == true)
            {
                int auto = JutsuMods.AutoSealTier(config, e);
                if (rank == auto) sb.Append("\nHand seals become automatic at this rank.");
                else if (rank > auto) sb.Append("\nHand seals are automatic.");
                else sb.Append($"\nHand seals still needed (automatic at {ProficiencySystem.TierNames[Math.Clamp(auto, 0, ProficiencySystem.TierNames.Length - 1)]}).");
            }

            if (!string.IsNullOrEmpty(stats)) sb.Append("\n\nAt this rank:\n").Append(stats);
            return sb.ToString();
        }

        /// <summary>One proficiency row drawn in one go: icon, names, tier and mastery bar.</summary>
        void DrawJutsuRow(Context ctx, ElementBounds b, string icon, string english, string sub, CairoFont subFont, string tierName, float progress, bool drillable)
        {
            DrawIconRow(ctx, b, icon, 1);
            double s = GuiElement.scaled(1);
            double barW = RankBarW * s, barX = b.drawX + b.InnerWidth - barW - 6 * s;
            double tierW = DrillTierW * s, tierX = barX - tierW - 6 * s;

            var tierFont = CairoFont.WhiteDetailText().WithColor(Gold);
            tierFont.SetupContext(ctx);
            TextUtil.DrawTextLine(ctx, tierFont, tierName, tierX, b.drawY + 9 * s);
            DrawSegmentedBar(ctx, barX, b.drawY + 11 * s, barW, 12 * s, progress, RankSegments);

            double textX = b.drawX + 38 * s, textW = tierX - textX - 6 * s;
            if (drillable)
            {
                // A small "+" box left of the rank name: the Drill button (its click region is added by the list).
                double box = DrillButtonW * s, boxX = tierX - box - 6 * s, boxY = b.drawY + (b.InnerHeight - box) / 2;
                ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 0.9);
                ctx.LineWidth = s;
                ctx.Rectangle(boxX + 0.5, boxY + 0.5, box - 1, box - 1);
                ctx.Stroke();
                ctx.MoveTo(boxX + box / 2, boxY + 3 * s);
                ctx.LineTo(boxX + box / 2, boxY + box - 3 * s);
                ctx.MoveTo(boxX + 3 * s, boxY + box / 2);
                ctx.LineTo(boxX + box - 3 * s, boxY + box / 2);
                ctx.Stroke();
                textW -= box + 6 * s;
            }
            ctx.Save();
            ctx.Rectangle(textX, b.drawY, Math.Max(0, textW), b.InnerHeight);
            ctx.Clip();
            var nameFont = CairoFont.WhiteDetailText();
            nameFont.SetupContext(ctx);
            TextUtil.DrawTextLine(ctx, nameFont, english, textX, b.drawY + 2 * s);
            if (!string.IsNullOrEmpty(sub))
            {
                subFont.SetupContext(ctx);
                TextUtil.DrawTextLine(ctx, subFont, sub, textX, b.drawY + 17 * s);
            }
            ctx.Restore();
        }

        /// <summary>English name on top; romaji and rank underneath.</summary>
        void AddJutsuNames(GuiComposer compo, JutsuInfo info, string fallback, double y, double x = 38, double w = 205)
        {
            string english = info?.English ?? fallback;
            string sub = info == null ? "" : (info.Romaji != null ? info.Romaji + "  ·  " : "") + info.RankLabel;
            compo.AddStaticText(english, CairoFont.WhiteDetailText(), ElementBounds.Fixed(x, y + 2, w, 16));
            compo.AddStaticText(sub, info?.Romaji != null ? RomajiFont : RankFont, ElementBounds.Fixed(x, y + 17, w, 14));
        }

        /// <summary>Hotbar tab: the ten slots, filter chips, and a scrolling list of jutsu to put on the selected slot.</summary>
        private void ComposeHotbar(GuiComposer compo, Entity e)
        {
            CairoFont headingFont = CairoFont.WhiteSmallishText();
            CairoFont hintFont = CairoFont.WhiteDetailText().WithFontSize(11f).WithColor(new double[4] { 0.75, 0.75, 0.75, 1.0 });
            CairoFont keyFont = CairoFont.WhiteDetailText().WithFontSize(11f).WithStroke(new double[4] { 0.0, 0.0, 0.0, 1.0 }, 2.0);
            CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Right);
            compo.AddStaticText("Jutsu hotbar", headingFont, ElementBounds.Fixed(0.0, 25.0, 200.0, 25.0));
            compo.AddStaticText("Click a slot, then a jutsu to put it on Shift+" + JutsuIcons.KeyLabel(selectedSlot) + ".", hintFont, ElementBounds.Fixed(0.0, 54.0, Width, 16.0));
            double slotY = 76.0;
            for (int i = 1; i <= 10; i++)
            {
                int slot = i;
                // Ten slots centred in the window.
                double slotX = (Width - (10 * HbSlot + 9 * HbGap)) / 2 + (i - 1) * (HbSlot + HbGap);
                ElementBounds slotBounds = ElementBounds.Fixed(slotX, slotY, HbSlot, HbSlot);
                string icon = JutsuIcons.IconFor(JutsuLoadout.InSlot(slot), e);
                bool sel = slot == selectedSlot;
                compo.AddStaticCustomDraw(slotBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawSlot(ctx, b, icon, sel);
                });
                compo.AddInteractiveElement(new ClickRegion(capi, slotBounds.FlatCopy(), () =>
                {
                    selectedSlot = slot;
                    Recompose();
                }), "hbslot-" + slot);
                compo.AddStaticText(JutsuIcons.KeyLabel(slot), keyFont, ElementBounds.Fixed(slotX + 3.0, slotY + 1.0, 12.0, 13.0));
                NinjaAbility inSlot = JutsuLoadout.InSlot(slot);
                if (inSlot != null)
                {
                    compo.AddHoverText("Shift+" + JutsuIcons.KeyLabel(slot) + ": " + JutsuIcons.Names(inSlot, e).english, CairoFont.WhiteDetailText(), 200, slotBounds.FlatCopy(), "hbslothover-" + slot);
                }
            }

            // Abilities of the player's natures that the player has at least seen.
            List<NinjaAbility> available = AbilitySystem.Abilities.Where((NinjaAbility x) => AbilitySystem.HasNature(e, x) && JutsuLearning.Visible(e, x.Code)).ToList();
            double y = slotY + HbSlot + 8.0;
            y = AddHotbarFilters(compo, available, y);
            List<NinjaAbility> shown = available.Where(PassesHotbarFilter).ToList();

            // The list: a clipped container of rows, scrolled by moving its bounds.
            double listTop = y;
            double listH = HbListBottom - listTop;
            double listW = 520.0;
            ElementBounds clipBounds = ElementBounds.Fixed(0.0, listTop, listW, listH);
            ElementBounds listBounds = ElementBounds.Fixed(0.0, 0.0, listW, 0.0);
            compo.AddStaticCustomDraw(ElementBounds.Fixed(0.0, listTop, listW, listH), (Context ctx, ImageSurface surface, ElementBounds b) =>
            {
                DrawListWell(ctx, b);
            });
            compo.BeginClip(clipBounds);
            GuiElementContainer container = new GuiElementContainer(capi, listBounds);
            compo.AddInteractiveElement(container, "hblist");
            compo.EndClip();
            double rowY = 0.0;
            foreach (NinjaAbility ability in shown)
            {
                NinjaAbility a = ability;
                bool unlocked = AbilitySystem.IsUnlocked(e, a);
                int assignedSlot = JutsuLoadout.SlotOf(a.Code);
                JutsuInfo info = JutsuCatalog.Get(AbilitySystem.JutsuCodeFor(a, e));
                string icon2 = JutsuIcons.IconFor(a, e);
                string english = info?.English ?? a.Name;
                string sub = (info == null) ? "" : (((info.Romaji != null) ? (info.Romaji + "  ·  ") : "") + info.RankLabel);
                CairoFont subFont = (info != null && info.Romaji != null) ? RomajiFont : RankFont;
                string where = (assignedSlot > 0) ? ("Shift+" + JutsuIcons.KeyLabel(assignedSlot)) : "—";
                ElementBounds rowBounds = ElementBounds.Fixed(0.0, rowY, listW, HbSlot);
                // Locked abilities are drawn faded but can still be put on a slot.
                container.Add(new GuiElementCustomDraw(capi, rowBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawHotbarRow(ctx, b, icon2, unlocked ? 1.0 : 0.35, english, sub, subFont, where);
                }));
                container.Add(new ClickRegion(capi, rowBounds.FlatCopy(), () =>
                {
                    JutsuLoadout.Assign(selectedSlot, a.Code);
                    Recompose();
                }));
                string lockLine = unlocked ? "" : ("\n" + AbilitySystem.LockReason(e, a));
                string extraLine = "";
                string stats = JutsuTooltip.Describe(config, e, a);
                string sealLine = (info != null) ? SealLine(AbilitySystem.JutsuCodeFor(a, e)) : "";
                container.Add(new GuiElementHoverText(capi, (info?.DisplayName ?? a.Name) + ((info != null) ? (" [" + info.RankLabel + "]") : "") + extraLine + lockLine + ((stats.Length > 0) ? ("\n\n" + stats) : "") + sealLine + "\n\nClick to put it on Shift+" + JutsuIcons.KeyLabel(selectedSlot) + ".", CairoFont.WhiteDetailText(), 300, rowBounds.FlatCopy()));
                rowY += HbSlot + 4.0;
            }
            if (shown.Count == 0)
            {
                compo.AddStaticText("No jutsu in this category yet.", hintFont, ElementBounds.Fixed(10.0, listTop + 10.0, listW - 20.0, 16.0));
            }
            double contentH = Math.Max(0.0, rowY - 4.0);
            compo.AddInteractiveElement(new RestoringScrollbar(capi, (float v) =>
            {
                hotbarScroll = v;
                listBounds.fixedY = 0f - v;
                listBounds.CalcWorldBounds();
            }, ElementBounds.Fixed(Width - HbScrollW, listTop, HbScrollW, listH), (float)listH, (float)contentH, hotbarScroll), "hbscroll");

            y = HbListBottom;
            compo.AddSmallButton("Clear slot", () =>
            {
                JutsuLoadout.Assign(selectedSlot, null);
                Recompose();
                return true;
            }, ElementBounds.Fixed(0.0, y + 6.0, 80.0, 20.0).WithFixedPadding(6.0, 2.0), EnumButtonStyle.Normal, "hbclear");
            compo.AddSmallButton("Reset to default", () =>
            {
                JutsuLoadout.Reset();
                Recompose();
                return true;
            }, ElementBounds.Fixed(410.0, y + 6.0, 120.0, 20.0).WithFixedPadding(6.0, 2.0), EnumButtonStyle.Normal, "hbreset");
        }

        /// <summary>Whether an ability passes the hotbar's category and nature/clan/General chips.</summary>
        private bool PassesHotbarFilter(NinjaAbility a)
        {
            if (hbCategory == CatAll) return true;
            if (a.Skill != hbCategory) return false;
            if (hbNature == null) return true;
            string clan = ClanHooks.ClanOfJutsu(a.Code);
            if (hbNature.StartsWith(ClanPrefix)) return clan == hbNature.Substring(ClanPrefix.Length);
            if (hbNature is not NatGeneral) return a.Nature == hbNature;
            // General: no nature and no clan.
            return a.Nature == null && clan == null;
        }

        /// <summary>Adds the hotbar's category chips and, for a chosen category, its nature and clan chips; returns the y below them.</summary>
        private double AddHotbarFilters(GuiComposer compo, List<NinjaAbility> abilities, double y)
        {
            // Category chips: only skills with an available ability. A category that has emptied falls back to All.
            List<(string, string)> categories = HbCategories.Where(((string code, string label) c) => abilities.Any((NinjaAbility a) => a.Skill == c.code)).ToList();
            if (hbCategory != CatAll && !categories.Any(((string code, string label) c) => c.code == hbCategory))
            {
                hbCategory = CatAll;
                hbNature = null;
            }
            double x = 0.0;
            x = AddChip(compo, "All", hbCategory == CatAll, x, y, "hbcat-all", null, () =>
            {
                hbCategory = CatAll;
                hbNature = null;
            });
            foreach (var category in categories)
            {
                string code = category.Item1;
                x = AddChip(compo, category.Item2, hbCategory == code, x, y, "hbcat-" + code, null, () =>
                {
                    hbCategory = code;
                    hbNature = null;
                });
            }
            y += 26.0;
            if (hbCategory != CatAll)
            {
                // Nature chips (Ninjutsu only) and clan chips for the abilities in the chosen category.
                List<NinjaAbility> inSkill = abilities.Where((NinjaAbility a) => a.Skill == hbCategory).ToList();
                List<NatureDef> natures = (hbCategory == SkillSystem.Ninjutsu) ? NatureSystem.Natures.Where((NatureDef n) => inSkill.Any((NinjaAbility a) => a.Nature == n.Code)).ToList() : new List<NatureDef>();
                List<string> clans = ClansIn(inSkill.Select((NinjaAbility a) => a.Code));
                if (natures.Count + clans.Count > 0)
                {
                    // Drop a nature or clan filter that no longer has a chip.
                    if (hbNature != null && hbNature is not NatGeneral && !natures.Any((NatureDef n) => n.Code == hbNature) && (!hbNature.StartsWith(ClanPrefix) || !clans.Contains(hbNature.Substring(ClanPrefix.Length))))
                    {
                        hbNature = null;
                    }
                    x = 12.0;
                    x = AddChip(compo, "All", hbNature == null, x, y, "hbnat-all", null, () =>
                    {
                        hbNature = null;
                    });
                    if (inSkill.Any((NinjaAbility a) => a.Nature == null && ClanHooks.ClanOfJutsu(a.Code) == null))
                    {
                        x = AddChip(compo, "General", hbNature == NatGeneral, x, y, "hbnat-general", null, () =>
                        {
                            hbNature = NatGeneral;
                        });
                    }
                    foreach (NatureDef nature in natures)
                    {
                        string code2 = nature.Code;
                        // Wrap to a new chip line when this chip would run past the window edge.
                        if (x + ChipW(nature.Name, "hbnat-" + nature.Code) > Width)
                        {
                            x = 12.0;
                            y += 24.0;
                        }
                        x = AddChip(compo, nature.Name, hbNature == code2, x, y, "hbnat-" + code2, nature.Color, () =>
                        {
                            hbNature = code2;
                        });
                    }
                    foreach (string clan in clans)
                    {
                        string f = ClanFilter(clan);
                        if (x + ChipW(ClanChipLabel(clan)) > Width)
                        {
                            x = 12.0;
                            y += 24.0;
                        }
                        x = AddChip(compo, ClanChipLabel(clan), hbNature == f, x, y, "hbnat-" + f, ClanColor, () =>
                        {
                            hbNature = f;
                        });
                    }
                    y += 26.0;
                }
                else
                {
                    hbNature = null;
                }
            }
            return y;
        }

        /// <summary>Width a chip will take, including the gap after it (must match AddChip).</summary>
        private static double ChipW(string label, string key = null)
        {
            return ((ChipIcon(key) != null) ? 16.0 : 0.0) + Math.Ceiling(CairoFont.WhiteDetailText().WithFontSize(12f).GetTextExtents(label)
                .Width / GuiElement.scaled(1.0)) + 16.0 + ChipGap;
        }

        /// <summary>Adds one filter chip (with a nature icon when the key names one) and returns the x for the next chip.</summary>
        private double AddChip(GuiComposer compo, string label, bool selected, double x, double y, string key, double[] color, Action select)
        {
            CairoFont font = CairoFont.WhiteDetailText().WithFontSize(12f).WithOrientation(EnumTextOrientation.Center);
            if (selected)
            {
                font = font.WithColor(Gold);
            }
            else if (color != null)
            {
                font = font.WithColor(color);
            }
            // Width is measured in unscaled units: the text plus 8 on each side.
            double chipW = Math.Ceiling(font.GetTextExtents(label).Width / GuiElement.scaled(1.0)) + 16.0;
            string chipIcon = ChipIcon(key);
            double iconW = (chipIcon != null) ? 16.0 : 0.0;
            chipW += iconW;
            ElementBounds chipBounds = ElementBounds.Fixed(x, y, chipW, ChipH);
            compo.AddStaticCustomDraw(chipBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
            {
                DrawChip(ctx, b, selected);
                if (chipIcon != null)
                {
                    JutsuIcons.DrawNature(capi, ctx, chipIcon, b.drawX + GuiElement.scaled(4.0), b.drawY + GuiElement.scaled(2.0), GuiElement.scaled(16.0));
                }
            });
            compo.AddStaticText(label, font, ElementBounds.Fixed(x + iconW, y + 3.0, chipW - iconW, 16.0));
            compo.AddInteractiveElement(new ClickRegion(capi, chipBounds.FlatCopy(), () =>
            {
                select();
                hotbarScroll = 0f;
                Recompose();
            }), key);
            return x + chipW + ChipGap;
        }

        /// <summary>Nature/release code for a "jnat-fire" / "hbnat-ice" chip key, else null.</summary>
        private static string ChipIcon(string key)
        {
            int dash = key?.IndexOf('-') ?? -1;
            string code = (dash >= 0) ? key.Substring(dash + 1) : null;
            if (!NatureIcons.Has(code))
            {
                return null;
            }
            return code;
        }

        /// <summary>Chip background: a rounded box, gold-edged when selected.</summary>
        static void DrawChip(Context ctx, ElementBounds b, bool selected)
        {
            double s1 = GuiElement.scaled(1);
            GuiElement.RoundRectangle(ctx, b.drawX, b.drawY, b.InnerWidth, b.InnerHeight, 3 * s1);
            ctx.SetSourceRGBA(0, 0, 0, selected ? 0.45 : 0.25);
            ctx.FillPreserve();
            if (selected) { ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 1); ctx.LineWidth = 1.5 * s1; }
            else { ctx.SetSourceRGBA(1, 1, 1, 0.15); ctx.LineWidth = s1; }
            ctx.Stroke();
        }

        /// <summary>The dark rounded well behind a scrolling list.</summary>
        static void DrawListWell(Context ctx, ElementBounds b)
        {
            GuiElement.RoundRectangle(ctx, b.drawX, b.drawY, b.InnerWidth, b.InnerHeight, GuiElement.scaled(2));
            ctx.SetSourceRGBA(0, 0, 0, 0.15);
            ctx.Fill();
        }

        /// <summary>One picker row drawn in one go (text inside a scrolling container must be drawn by hand).</summary>
        void DrawHotbarRow(Context ctx, ElementBounds b, string icon, double alpha, string english, string sub, CairoFont subFont, string where)
        {
            DrawIconRow(ctx, b, icon, alpha);
            double s = GuiElement.scaled(1);
            var nameFont = CairoFont.WhiteDetailText();
            var rightFont = CairoFont.WhiteDetailText();
            double whereW = 0;
            if (!string.IsNullOrEmpty(where))
            {
                rightFont.SetupContext(ctx);
                whereW = ctx.TextExtents(where).Width;
                TextUtil.DrawTextLine(ctx, rightFont, where, b.drawX + b.InnerWidth - 8 * s - whereW, b.drawY + 9 * s);
            }
            double textX = b.drawX + 38 * s, textW = b.InnerWidth - 38 * s - whereW - 16 * s;
            ctx.Save();
            ctx.Rectangle(textX, b.drawY, Math.Max(0, textW), b.InnerHeight);
            ctx.Clip();
            nameFont.SetupContext(ctx);
            TextUtil.DrawTextLine(ctx, nameFont, english, textX, b.drawY + 2 * s);
            if (!string.IsNullOrEmpty(sub))
            {
                subFont.SetupContext(ctx);
                TextUtil.DrawTextLine(ctx, subFont, sub, textX, b.drawY + 17 * s);
            }
            ctx.Restore();
        }

        /// <summary>Row background plus a jutsu icon at its left.</summary>
        void DrawIconRow(Context ctx, ElementBounds b, string icon, double alpha)
        {
            DrawRowBackground(ctx, b);
            double pad = (b.InnerHeight - GuiElement.scaled(IconSize)) / 2;
            JutsuIcons.Draw(capi, ctx, icon, b.drawX + pad, b.drawY + pad, GuiElement.scaled(IconSize), alpha);
        }

        /// <summary>A hotbar-style slot well, gold-edged when selected.</summary>
        void DrawSlot(Context ctx, ElementBounds b, string icon, bool selected)
        {
            double x = b.drawX, y = b.drawY, w = b.InnerWidth, h = b.InnerHeight, s1 = GuiElement.scaled(1);
            GuiElement.RoundRectangle(ctx, x, y, w, h, GuiElement.scaled(2));
            ctx.SetSourceRGBA(GuiStyle.DialogSlotBackColor[0], GuiStyle.DialogSlotBackColor[1], GuiStyle.DialogSlotBackColor[2], GuiStyle.DialogSlotBackColor[3]);
            ctx.Fill();
            ctx.LineWidth = 2 * s1;
            ctx.SetSourceRGBA(0, 0, 0, 0.45);
            ctx.MoveTo(x + s1, y + h - s1); ctx.LineTo(x + s1, y + s1); ctx.LineTo(x + w - s1, y + s1);
            ctx.Stroke();
            ctx.SetSourceRGBA(1, 1, 1, 0.12);
            ctx.MoveTo(x + w - s1, y + s1); ctx.LineTo(x + w - s1, y + h - s1); ctx.LineTo(x + s1, y + h - s1);
            ctx.Stroke();
            if (icon != null) JutsuIcons.Draw(capi, ctx, icon, x + 3 * s1, y + 3 * s1, w - 6 * s1);
            if (selected)
            {
                GuiElement.RoundRectangle(ctx, x, y, w, h, GuiElement.scaled(2));
                ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 1);
                ctx.LineWidth = 3 * s1;
                ctx.Stroke();
            }
        }

        /// <summary>Skills tab: one row per skill with its level, progress to the next level and unspent points.</summary>
        private void ComposeSkillList(GuiComposer compo, Entity e)
        {
            CairoFont headingFont = CairoFont.WhiteSmallishText();
            CairoFont nameFont = CairoFont.WhiteSmallText();
            CairoFont levelFont = CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right);
            CairoFont hintFont = CairoFont.WhiteDetailText().WithColor(new double[4] { 0.75, 0.75, 0.75, 1.0 });
            compo.AddStaticText("Skills", headingFont, ElementBounds.Fixed(0.0, 25.0, Width, 25.0));
            double y = 60.0;
            foreach (NinjaSkill skill in SkillSystem.Skills)
            {
                string code = skill.Code;
                int level = SkillSystem.GetLevel(e, code);
                float progress = LevelProgress(e, code, level);
                int points = SkillSystem.GetPoints(e, code);
                ElementBounds rowBounds = ElementBounds.Fixed(0.0, y, Width, 32.0);
                compo.AddStaticCustomDraw(rowBounds, (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawRowBackground(ctx, b);
                });
                // Clicking a row opens that skill's perk tree.
                compo.AddInteractiveElement(new ClickRegion(capi, rowBounds.FlatCopy(), () =>
                {
                    openSkill = code;
                    Recompose();
                }), "skillrow-" + code);
                compo.AddStaticText(skill.Name + ((points > 0) ? "  •" : ""), nameFont, ElementBounds.Fixed(10.0, y + 6.0, 160.0, 20.0));
                compo.AddStaticText(level.ToString(), levelFont, ElementBounds.Fixed(160.0, y + 6.0, 30.0, 20.0));
                compo.AddStaticCustomDraw(ElementBounds.Fixed(205.0, y + 10.0, 170.0, 12.0), (Context ctx, ImageSurface surface, ElementBounds b) =>
                {
                    DrawSegmentedBar(ctx, b, progress, 10);
                });
                compo.AddHoverText($"{skill.Name} level {level}\n{SkillSystem.GetXp(e, code):0.#} / {SkillSystem.XpForLevel(e, config, code, level + 1):0} XP\n{points} ability point(s) to spend\n\n{skill.Description}", CairoFont.WhiteDetailText(), 260, rowBounds.FlatCopy(), "skillhover-" + code);
                y += 38.0;
            }
            compo.AddStaticText("Click a skill to see its perks.  • = points to spend", hintFont, ElementBounds.Fixed(0.0, y + 4.0, Width, 18.0));
            compo.AddStaticText($"You have earned +{MaxHealthSystem.Shown(e):0.#} max health. Taijutsu levels give the most.", hintFont, ElementBounds.Fixed(0.0, y + 24.0, Width, 18.0));
        }

        /// <summary>Fraction of the way from the current skill level to the next (1 at the maximum level).</summary>
        private float LevelProgress(Entity e, string code, int lvl)
        {
            if (lvl >= config.SkillMaxLevel)
            {
                return 1f;
            }
            float xp = SkillSystem.GetXp(e, code);
            float levelStartXp = SkillSystem.XpForLevel(e, config, code, lvl);
            float nextLevelXp = SkillSystem.XpForLevel(e, config, code, lvl + 1);
            return GameMath.Clamp((xp - levelStartXp) / Math.Max(1f, nextLevelXp - levelStartXp), 0f, 1f);
        }


        // ---------------- Tree view ----------------

        /// <summary>Centre of a perk's node in the tree, in unscaled units: five columns around the middle, rows 60 apart.</summary>
        static double NodeX(NinjaPerk p) => Width / 2 + (p.Col - 2) * 80;
        static double NodeY(NinjaPerk p) => 100 + treeShift + p.Row * 60;

        /// <summary>How far the tree moves down when the branch tabs need a second row.</summary>
        static double treeShift;
        private const double TabRowHeight = 22.0;

        /// <summary>Skills tab, one skill open: branch tabs, the perk tree of the open branch, and a node per perk to click.</summary>
        private void ComposePerkTree(GuiComposer compo, Entity e, string skillCode)
        {
            NinjaSkill skill = SkillSystem.Skills.First((NinjaSkill s) => s.Code == skillCode);
            (string, string)[] branches = PerkSystem.Branches(e, skillCode).ToArray();
            // A branch from another skill (or one no longer offered) falls back to the general branch.
            if (!branches.Any(((string code, string name) tuple2) => tuple2.code == openBranch))
            {
                openBranch = null;
            }
            NinjaPerk[] perks = PerkSystem.Perks.Where((NinjaPerk p) => p.Skill == skillCode && p.Branch == openBranch).ToArray();
            if (perks.Length == 0)
            {
                compo.AddStaticText("No perks for this skill yet.", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0.0, 100.0, Width, 20.0));
            }
            CairoFont titleFont = CairoFont.WhiteSmallishText();
            CairoFont pointsFont = CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right);
            CairoFont rankFont = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center);
            compo.AddSmallButton("Back", () =>
            {
                openSkill = null;
                Recompose();
                return true;
            }, ElementBounds.Fixed(0.0, 25.0, 50.0, 20.0).WithFixedPadding(6.0, 2.0), EnumButtonStyle.Normal, "perkback");
            compo.AddStaticText($"{skill.Name}  {SkillSystem.GetLevel(e, skillCode)}", titleFont, ElementBounds.Fixed(80.0, 25.0, 200.0, 25.0));
            compo.AddStaticText($"Points: {SkillSystem.GetPoints(e, skillCode)}", pointsFont, ElementBounds.Fixed(420.0, 29.0, 120.0, 20.0));
            treeShift = 0.0;
            if (branches.Length > 1)
            {
                // Size each tab to its measured label (room reserved for the "> " marker so tabs
                // don't shift when one is selected), with side padding and a clear gap between tabs.
                CairoFont tabFont = CairoFont.SmallButtonText(EnumButtonStyle.Small);
                double tabPad = 10.0;
                double tabGap = 12.0;
                double[] tabW = branches.Select(((string code, string name) t) => Math.Ceiling(tabFont.GetTextExtents("> " + t.name).Width / GuiElement.scaled(1.0)) + 2.0 * tabPad).ToArray();
                // Tabs that don't fit on one line wrap onto a second row; the tree moves down to make room.
                double tabX = 0.0;
                double tabY = 56.0;
                int tabIndex = 0;
                foreach ((string, string) entry in branches)
                {
                    (string code, string name) b = entry;
                    string label = ((openBranch == b.code) ? "> " : "") + b.name;
                    double w = tabW[tabIndex++];
                    // The button padding adds 3 on each side of every tab.
                    if (tabX > 0.0 && tabX + w + 6.0 > Width)
                    {
                        tabX = 0.0;
                        tabY += TabRowHeight;
                    }
                    compo.AddSmallButton(label, () =>
                    {
                        openBranch = b.code;
                        Recompose();
                        return true;
                    }, ElementBounds.Fixed(tabX, tabY, w, 18.0).WithFixedPadding(3.0, 1.0), EnumButtonStyle.Small, "branch-" + (b.code ?? "general"));
                    tabX += w + 6.0 + tabGap;
                }
                treeShift = tabY - 56.0;
            }
            Dictionary<string, PerkSystem.PerkState> states = perks.ToDictionary((NinjaPerk p) => p.Code, (NinjaPerk p) => PerkSystem.GetState(e, p));
            Dictionary<string, int> ranks = perks.ToDictionary((NinjaPerk p) => p.Code, (NinjaPerk p) => PerkSystem.GetRank(e, p.Code));
            compo.AddStaticCustomDraw(ElementBounds.Fixed(0.0, 0.0, Width, 320.0 + treeShift), (Context ctx, ImageSurface surface, ElementBounds b2) =>
            {
                DrawTree(ctx, b2, perks, states, ranks);
            });
            // Per node: a click target over the diamond, its rank underneath, and a tooltip.
            foreach (NinjaPerk node in perks)
            {
                NinjaPerk perk = node;
                ElementBounds nodeBounds = ElementBounds.Fixed(NodeX(node) - NodeHalf, NodeY(node) - NodeHalf, 2 * NodeHalf, 2 * NodeHalf);
                compo.AddInteractiveElement(new ClickRegion(capi, nodeBounds, () =>
                {
                    OnPerkClicked(perk);
                }, highlight: false), "perknode-" + node.Code);
                compo.AddStaticText(node.Placeholder ? "" : $"{ranks[node.Code]}/{node.MaxRank}", rankFont, ElementBounds.Fixed(NodeX(node) - 30.0, NodeY(node) + NodeHalf + 2.0, 60.0, 16.0));
                compo.AddHoverText(PerkTooltip(e, node, states[node.Code], ranks[node.Code]), CairoFont.WhiteDetailText(), 240, nodeBounds.FlatCopy(), "perkhover-" + node.Code);
            }
        }

        /// <summary>Hover text for a perk node: name, rank, description, requirements and what clicking it does.</summary>
        string PerkTooltip(Entity e, NinjaPerk p, PerkSystem.PerkState state, int rankNow)
        {
            if (p.Placeholder) return $"{p.Name}\n{p.Description}";

            string req = p.Requires.Length == 0 ? "" :
                "\nRequires: " + string.Join(", ", p.Requires.Select(r => PerkSystem.Get(r)?.Name ?? r));

            string status = state switch
            {
                PerkSystem.PerkState.Available => "Click to learn (costs 1 point).",
                PerkSystem.PerkState.Maxed => "Fully learned.",
                PerkSystem.PerkState.NeedsPoints => "Needs an ability point.",
                PerkSystem.PerkState.Locked => "Learn the perks above it first.",
                PerkSystem.PerkState.Owned => NextRankBlock(e, p, rankNow),
                PerkSystem.PerkState.NeedsLevel => $"Opens at {SkillName(p.Skill)} level {p.LevelFor(rankNow + 1)}.",
                PerkSystem.PerkState.NeedsClan => "Needs a clan.",
                _ => ""
            };

            return $"{p.Name}  ({rankNow}/{p.MaxRank})\n{p.Description}{req}\n\n{status}";
        }

        /// <summary>Why an owned perk can't rank up yet: a level gate, a missing clan, or the perks above it.</summary>
        static string NextRankBlock(Entity e, NinjaPerk p, int rankNow)
        {
            int level = p.LevelFor(rankNow + 1);
            if (SkillSystem.GetLevel(e, p.Skill) < level) return $"Next rank opens at {SkillName(p.Skill)} level {level}.";
            if (p.Code == PerkSystem.ClanHeritage(p.Skill) && ClanHooks.GetClan(e) == null) return "Needs a clan to rank up.";
            if (SkillSystem.GetPoints(e, p.Skill) <= 0) return "Needs an ability point to rank up.";
            return "Learn the perks above it to rank up.";
        }

        static string SkillName(string code) => SkillSystem.Skills.FirstOrDefault(s => s.Code == code)?.Name ?? code;

        /// <summary>Asks the server to buy a rank of the perk, if it can be learned now.</summary>
        void OnPerkClicked(NinjaPerk p)
        {
            var e = capi.World.Player?.Entity;
            if (PerkSystem.GetState(e, p) != PerkSystem.PerkState.Available) return;

            capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new BuyPerkPacket { Perk = p.Code });
            // Give the server a moment to apply it, then redraw.
            capi.Event.RegisterCallback(_ => Recompose(), 300);
        }

        /// <summary>A dark row with a faint outline.</summary>
        static void DrawRowBackground(Context ctx, ElementBounds b)
        {
            ctx.SetSourceRGBA(0, 0, 0, 0.25);
            ctx.Rectangle(b.drawX, b.drawY, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            ctx.SetSourceRGBA(1, 1, 1, 0.12);
            ctx.LineWidth = 1;
            ctx.Rectangle(b.drawX + 0.5, b.drawY + 0.5, b.InnerWidth - 1, b.InnerHeight - 1);
            ctx.Stroke();
        }

        /// <summary>A bar split into `segments` cells, filled up to `fraction`.</summary>
        static void DrawSegmentedBar(Context ctx, ElementBounds b, float fraction, int segments)
            => DrawSegmentedBar(ctx, b.drawX, b.drawY, b.InnerWidth, b.InnerHeight, fraction, segments);

        static void DrawSegmentedBar(Context ctx, double x, double y, double w, double h, float fraction, int segments)
        {
            double gap = GuiElement.scaled(2);
            double cellW = (w - gap * (segments - 1)) / segments;
            double filled = fraction * segments;

            for (int i = 0; i < segments; i++)
            {
                double cx = x + i * (cellW + gap);

                ctx.SetSourceRGBA(0, 0, 0, 0.5);
                ctx.Rectangle(cx, y, cellW, h);
                ctx.Fill();

                double part = GameMath.Clamp(filled - i, 0, 1);
                if (part > 0)
                {
                    ctx.SetSourceRGBA(Blue[0], Blue[1], Blue[2], 1);
                    ctx.Rectangle(cx, y, cellW * part, h);
                    ctx.Fill();
                    // light top edge for a bit of shine
                    ctx.SetSourceRGBA(1, 1, 1, 0.25);
                    ctx.Rectangle(cx, y, cellW * part, h * 0.3);
                    ctx.Fill();
                }
            }
        }

        /// <summary>Draws the perk tree: gold lines from ranked requirements, then a diamond per perk with an inner diamond showing its rank.</summary>
        private static void DrawTree(Context ctx, ElementBounds b, NinjaPerk[] perks, Dictionary<string, PerkSystem.PerkState> states, Dictionary<string, int> ranks)
        {
            double drawX = b.drawX;
            double drawY = b.drawY;
            ctx.LineWidth = S(3.0);
            foreach (NinjaPerk perk in perks)
            {
                foreach (string reqCode in perk.Requires)
                {
                    NinjaPerk required = perks.FirstOrDefault((NinjaPerk q) => q.Code == reqCode);
                    if (required != null)
                    {
                        double[] lineColor = (ranks[required.Code] > 0) ? Gold : Dim;
                        ctx.SetSourceRGBA(lineColor[0], lineColor[1], lineColor[2], 0.8);
                        ctx.MoveTo(drawX + S(NodeX(required)), drawY + S(NodeY(required)));
                        ctx.LineTo(drawX + S(NodeX(perk)), drawY + S(NodeY(perk)));
                        ctx.Stroke();
                    }
                }
            }
            foreach (NinjaPerk perk in perks)
            {
                double cx = drawX + S(NodeX(perk));
                double cy = drawY + S(NodeY(perk));
                double r = S(NodeHalf);
                PerkSystem.PerkState state = states[perk.Code];
                bool ranked = ranks[perk.Code] > 0;
                double[] fill;
                if (state == PerkSystem.PerkState.Maxed)
                {
                    fill = Blue;
                }
                else
                {
                    fill = ranked ? BlueDark : new double[4] { 0.12, 0.12, 0.14, 1.0 };
                }
                double[] edge = state switch
                {
                    PerkSystem.PerkState.Available => Gold,
                    PerkSystem.PerkState.Maxed => Gold,
                    PerkSystem.PerkState.Owned => Blue,
                    PerkSystem.PerkState.NeedsPoints => new double[4] { 0.8, 0.8, 0.8, 1.0 },
                    _ => Dim,
                };
                Diamond(ctx, cx, cy, r);
                ctx.SetSourceRGBA(fill[0], fill[1], fill[2], fill[3]);
                ctx.FillPreserve();
                ctx.LineWidth = S((state == PerkSystem.PerkState.Available) ? 3 : 2);
                ctx.SetSourceRGBA(edge[0], edge[1], edge[2], edge[3]);
                ctx.Stroke();
                // Placeholder perks get a small grey dot instead of a rank diamond.
                if (perk.Placeholder)
                {
                    ctx.SetSourceRGBA(Dim[0], Dim[1], Dim[2], 1.0);
                    ctx.Arc(cx, cy, r * 0.18, 0.0, Math.PI * 2.0);
                    ctx.Fill();
                    continue;
                }
                // The inner diamond grows more opaque gold with each rank.
                double rankFrac = (perk.MaxRank > 0) ? ((double)ranks[perk.Code] / perk.MaxRank) : 0.0;
                Diamond(ctx, cx, cy, r * 0.45);
                if (rankFrac > 0.0)
                {
                    ctx.SetSourceRGBA(Gold[0], Gold[1], Gold[2], 0.35 + 0.65 * rankFrac);
                }
                else
                {
                    ctx.SetSourceRGBA(1.0, 1.0, 1.0, 0.12);
                }
                ctx.Fill();
            }
            static double S(double v)
            {
                return GuiElement.scaled(v);
            }
        }

        /// <summary>Starts a new path: a diamond centred on (cx, cy) with corner distance r.</summary>
        static void Diamond(Context ctx, double cx, double cy, double r)
        {
            ctx.NewPath();
            ctx.MoveTo(cx, cy - r);
            ctx.LineTo(cx + r, cy);
            ctx.LineTo(cx, cy + r);
            ctx.LineTo(cx - r, cy);
            ctx.ClosePath();
        }
    }

    /// <summary>The dialog that hosts the Ninja Arts window; its contents are built by <see cref="NinjaArtsMenu"/>.</summary>
    public class GuiDialogNinjaArts : GuiDialog
    {
        private readonly NinjaArtsMenu menu;

        private long liveTick;

        // Toggling is done by NinjaArtsMenu's own hotkey handler.
        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;

        public GuiDialogNinjaArts(ICoreClientAPI capi, NinjaArtsMenu menu) : base(capi)
        {
            this.menu = menu;
        }

        /// <summary>Rebuilds the window from the menu's current state.</summary>
        public void Compose()
        {
            SingleComposer?.Dispose();
            SingleComposer = menu.BuildComposer().Compose();
            menu.AfterCompose(SingleComposer);
        }

        public override void OnGuiOpened()
        {
            Compose();
            base.OnGuiOpened();
            // Only while open: keeps the Overview chakra bar current.
            if (liveTick == 0) liveTick = capi.Event.RegisterGameTickListener(_ => menu.UpdateLive(), 500);
        }

        public override void OnGuiClosed()
        {
            base.OnGuiClosed();
            if (liveTick != 0) { capi.Event.UnregisterGameTickListener(liveTick); liveTick = 0; }
        }
    }

    /// <summary>An invisible clickable area that runs an action, optionally highlighted while hovered.</summary>
    public class ClickRegion : GuiElement

    {
        private readonly Action onClick;

        private readonly bool highlight;

        public ClickRegion(ICoreClientAPI capi, ElementBounds bounds, Action onClick, bool highlight = true) : base(capi, bounds)
        {
            this.onClick = onClick;
            this.highlight = highlight;
        }

        public override void RenderInteractiveElements(float deltaTime)
        {
            if (!highlight || !IsPositionInside(api.Input.MouseX, api.Input.MouseY)) return;
            api.Render.RenderRectangle((float)Bounds.renderX, (float)Bounds.renderY, 50,
                (float)Bounds.OuterWidth, (float)Bounds.OuterHeight, ColorUtil.ToRgba(35, 120, 160, 255));
        }

        public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args)
        {
            args.Handled = true;
            api.Gui.PlaySound("menubutton_press");
            onClick?.Invoke();
        }
    }
}
