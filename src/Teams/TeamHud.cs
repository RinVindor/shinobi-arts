using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>The teammates' names, faces and stats on the right of the screen.</summary>
    public class TeamHud : HudElement
    {
        const double TextWidth = 204, Pad = 8, FaceSize = 44, FaceGap = 7, NameHeight = 19, RowHeight = 16, Gap = 7, EdgeMargin = 12;

        /// <summary>Most teammates listed, so a server with larger teams does not fill the whole edge of the screen.</summary>
        const int MaxShown = 8;

        /// <summary>Stands for the picture taken by .teamhud testface.</summary>
        const string TestUid = "test";
        const int TestSeconds = 20;

        static readonly double[] White = { 1, 1, 1, 1 };
        static readonly double[] Dim = { 1, 1, 1, 0.45 };
        static readonly double[] Label = { 1, 1, 1, 0.7 };
        static readonly double[] Fine = { 0.62, 0.86, 0.56, 1 };
        static readonly double[] Worn = { 0.95, 0.82, 0.42, 1 };
        static readonly double[] Bad = { 0.95, 0.45, 0.38, 1 };

        static readonly Vec4f FaceTint = new Vec4f(1, 1, 1, 1);
        static readonly Vec4f FaintFaceTint = new Vec4f(0.5f, 0.5f, 0.5f, 0.6f);

        readonly TeamHudConfig config;
        readonly FacePictures pictures;
        List<TeamHudMember> teammates = new List<TeamHudMember>();

        /// <summary>Everyone listed now: the teammates, and the test picture while there is one.</summary>
        List<TeamHudMember> members = new List<TeamHudMember>();

        /// <summary>Whom to take the test picture of, the next time the display is drawn.</summary>
        Entity testSubject;
        long testListener;

        /// <summary>Names and rows now on screen. While these stay the same, only the values are written again.</summary>
        string layout;

        public TeamHud(ICoreClientAPI capi, TeamHudConfig config) : base(capi)
        {
            this.config = config;
            pictures = new FacePictures(capi);
        }

        double TextLeft => config.Faces ? Pad + FaceSize + FaceGap : Pad;

        double Width => TextLeft + TextWidth + Pad;

        /// <summary>A sentence for the player when pictures do not work here, or nothing.</summary>
        internal string PictureProblem => pictures.Problem == null ? "" : " The pictures do not work on this game (see the client log).";

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;

        /// <summary>How far below the middle of the screen the display ends, 0 while it is hidden.</summary>
        public double BottomBelowMiddle => IsOpened() ? Math.Max(0, Height / 2 + config.OffsetY) : 0;

        double Height => 2 * Pad + members.Sum(MemberHeight) + Gap * (members.Count - 1);

        double MemberHeight(TeamHudMember member) => Math.Max(config.Faces ? FaceSize : 0, NameHeight + RowHeight * member.Stats.Count);

        /// <summary>"6.5 / 15", the same in every language.</summary>
        internal static string Numbers(TeamHudStat stat)
            => stat.Current.ToString("0.#", CultureInfo.InvariantCulture) + " / " + stat.Max.ToString("0.#", CultureInfo.InvariantCulture);

        public void Show(List<TeamHudMember> received)
        {
            teammates = received?.Take(MaxShown).ToList() ?? new List<TeamHudMember>();
            Redraw();
        }

        /// <summary>Takes a picture of the creature the player looks at, or of the player, and lists it for a while.</summary>
        internal string TestFace()
        {
            if (!config.Enabled || !config.Faces) return "Switch the team display and its face pictures on first.";
            if (pictures.Problem != null) return PictureProblem.Trim();
            testSubject = capi.World.Player.CurrentEntitySelection?.Entity ?? capi.World.Player.Entity;
            capi.Event.UnregisterCallback(testListener);
            testListener = capi.Event.RegisterCallback(_ => EndTest(), TestSeconds * 1000);
            string name = testSubject.GetName();
            Redraw();
            return $"Taking a picture of {name}. It shows in the team display for {TestSeconds} seconds.";
        }

        void EndTest()
        {
            testListener = 0;
            testSubject = null;
            pictures.Drop(TestUid);
            Redraw();
        }

        internal void SavePictures() => pictures.SaveAll();

        public void Redraw()
        {
            members = new List<TeamHudMember>(teammates);
            if (testListener != 0) members.Add(new TeamHudMember { Uid = TestUid, Name = "Test picture" });
            if (!config.Enabled || members.Count == 0)
            {
                layout = null;
                if (IsOpened()) TryClose();
                return;
            }

            string wanted = $"{config.OffsetX} {config.OffsetY} {config.Faces}\n" + string.Join("\n", members.Select(m => $"{m.Name}\t{m.State}\t{string.Join("\t", m.Stats.Select(s => s.Name))}"));
            if (wanted != layout)
            {
                layout = wanted;
                Compose();
            }
            WriteValues();
            if (!IsOpened()) TryOpen();
        }

        void Compose()
        {
            SingleComposer?.Dispose();
            ElementBounds dialog = ElementBounds.Fixed(EnumDialogArea.RightMiddle, config.OffsetX - EdgeMargin, config.OffsetY, Width, Height);
            ElementBounds area = ElementBounds.Fixed(0, 0, Width, Height);
            dialog.WithChild(area);
            GuiComposer composer = capi.Gui.CreateCompo("shinobiarts-teamhud", dialog).AddStaticCustomDraw(area, DrawBackground);

            double left = TextLeft;
            double y = Pad;
            for (int i = 0; i < members.Count; i++)
            {
                TeamHudMember member = members[i];
                bool present = member.State == TeammateState.Present;
                CairoFont nameFont = CairoFont.WhiteSmallText().WithFontSize(14).WithWeight(FontWeight.Bold).WithColor(present ? White : Dim);
                composer.AddStaticText(member.Name, nameFont, ElementBounds.Fixed(left, y, present ? TextWidth : TextWidth - 64, NameHeight));
                if (!present)
                {
                    composer.AddStaticText(member.State.ToString(), CairoFont.WhiteDetailText().WithFontSize(13).WithColor(Dim).WithOrientation(EnumTextOrientation.Right),
                        ElementBounds.Fixed(Width - Pad - 60, y + 1, 60, NameHeight));
                }
                double rowY = y + NameHeight;
                for (int row = 0; row < member.Stats.Count; row++)
                {
                    composer.AddStaticText(member.Stats[row].Name, CairoFont.WhiteDetailText().WithFontSize(13).WithColor(Label), ElementBounds.Fixed(left, rowY, 80, RowHeight));
                    composer.AddDynamicText("", CairoFont.WhiteDetailText().WithFontSize(13).WithOrientation(EnumTextOrientation.Right), ElementBounds.Fixed(left + 84, rowY, TextWidth - 84, RowHeight), Key(i, row));
                    rowY += RowHeight;
                }
                y += MemberHeight(member) + Gap;
            }
            SingleComposer = composer.Compose();
        }

        static string Key(int member, int row) => member + "-" + row;

        void WriteValues()
        {
            for (int i = 0; i < members.Count; i++)
            {
                for (int row = 0; row < members[i].Stats.Count; row++)
                {
                    TeamHudStat stat = members[i].Stats[row];
                    GuiElementDynamicText shown = SingleComposer.GetDynamicText(Key(i, row));
                    float share = stat.Current / stat.Max;
                    double[] color = share >= 0.65f ? Fine : share >= 0.35f ? Worn : Bad;
                    bool recolored = shown.Font.Color != color;
                    shown.Font.Color = color;
                    shown.SetNewText(config.Numbers ? Numbers(stat) : stat.Word, forceRedraw: recolored);
                }
            }
        }

        public override void OnRenderGUI(float deltaTime)
        {
            if (config.Faces) TakePictures();
            base.OnRenderGUI(deltaTime);
            if (config.Faces) DrawPictures();
        }

        void TakePictures()
        {
            if (testSubject != null)
            {
                pictures.Take(TestUid, testSubject);
                testSubject = null;
            }
            pictures.Update(teammates.Select(m => m.Uid));
        }

        void DrawPictures()
        {
            if (SingleComposer == null) return;
            double size = GuiElement.scaled(FaceSize);
            double x = SingleComposer.Bounds.renderX + GuiElement.scaled(Pad);
            double y = SingleComposer.Bounds.renderY + GuiElement.scaled(Pad);
            foreach (TeamHudMember member in members)
            {
                int texture = pictures.TextureOf(member.Uid);
                if (texture != 0) capi.Render.Render2DTexture(texture, (float)x, (float)y, (float)size, (float)size, 50f, member.State == TeammateState.Present ? FaceTint : FaintFaceTint);
                y += GuiElement.scaled(MemberHeight(member) + Gap);
            }
        }

        public override void Dispose()
        {
            pictures.Dispose();
            base.Dispose();
        }

        /// <summary>A plain head and shoulders, for a teammate this player has not seen yet.</summary>
        static void DrawSilhouette(Context ctx, double x, double y, double size)
        {
            ctx.Save();
            GuiElement.RoundRectangle(ctx, x, y, size, size, GuiElement.scaled(2));
            ctx.SetSourceRGBA(0.16, 0.14, 0.12, 1);
            ctx.FillPreserve();
            ctx.Clip();
            ctx.SetSourceRGBA(0.42, 0.38, 0.34, 1);
            ctx.Arc(x + size / 2, y + size * 0.4, size * 0.2, 0, 2 * Math.PI);
            ctx.Fill();
            ctx.Arc(x + size / 2, y + size * 1.02, size * 0.36, 0, 2 * Math.PI);
            ctx.Fill();
            ctx.Restore();
        }

        void DrawBackground(Context ctx, ImageSurface surface, ElementBounds bounds)
        {
            GuiElement.RoundRectangle(ctx, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, GuiElement.scaled(4));
            ctx.SetSourceRGBA(0.08, 0.06, 0.05, 0.55);
            ctx.Fill();
            if (!config.Faces) return;
            double y = bounds.drawY + GuiElement.scaled(Pad);
            foreach (TeamHudMember member in members)
            {
                DrawSilhouette(ctx, bounds.drawX + GuiElement.scaled(Pad), y, GuiElement.scaled(FaceSize));
                y += GuiElement.scaled(MemberHeight(member) + Gap);
            }
        }
    }
}
