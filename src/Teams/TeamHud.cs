using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>The teammates' names and stats on the right of the screen.</summary>
    public class TeamHud : HudElement
    {
        const double Width = 220, Pad = 8, NameHeight = 19, RowHeight = 16, Gap = 7, EdgeMargin = 12;

        /// <summary>Most teammates listed, so a server with larger teams does not fill the whole edge of the screen.</summary>
        const int MaxShown = 8;

        static readonly double[] White = { 1, 1, 1, 1 };
        static readonly double[] Dim = { 1, 1, 1, 0.45 };
        static readonly double[] Label = { 1, 1, 1, 0.7 };
        static readonly double[] Fine = { 0.62, 0.86, 0.56, 1 };
        static readonly double[] Worn = { 0.95, 0.82, 0.42, 1 };
        static readonly double[] Bad = { 0.95, 0.45, 0.38, 1 };

        readonly TeamHudConfig config;
        List<TeamHudMember> members = new List<TeamHudMember>();

        /// <summary>Names and rows now on screen. While these stay the same, only the values are written again.</summary>
        string layout;

        public TeamHud(ICoreClientAPI capi, TeamHudConfig config) : base(capi)
        {
            this.config = config;
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;

        /// <summary>How far below the middle of the screen the display ends, 0 while it is hidden.</summary>
        public double BottomBelowMiddle => IsOpened() ? Math.Max(0, Height / 2 + config.OffsetY) : 0;

        double Height => 2 * Pad + members.Sum(MemberHeight) + Gap * (members.Count - 1);

        static double MemberHeight(TeamHudMember member) => NameHeight + RowHeight * member.Stats.Count;

        /// <summary>"6.5 / 15", the same in every language.</summary>
        internal static string Numbers(TeamHudStat stat)
            => stat.Current.ToString("0.#", CultureInfo.InvariantCulture) + " / " + stat.Max.ToString("0.#", CultureInfo.InvariantCulture);

        public void Show(List<TeamHudMember> teammates)
        {
            members = teammates?.Take(MaxShown).ToList() ?? new List<TeamHudMember>();
            Redraw();
        }

        public void Redraw()
        {
            if (!config.Enabled || members.Count == 0)
            {
                layout = null;
                if (IsOpened()) TryClose();
                return;
            }

            string wanted = $"{config.OffsetX} {config.OffsetY}\n" + string.Join("\n", members.Select(m => $"{m.Name}\t{m.State}\t{string.Join("\t", m.Stats.Select(s => s.Name))}"));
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

            double y = Pad;
            for (int i = 0; i < members.Count; i++)
            {
                TeamHudMember member = members[i];
                bool present = member.State == TeammateState.Present;
                CairoFont nameFont = CairoFont.WhiteSmallText().WithFontSize(14).WithWeight(FontWeight.Bold).WithColor(present ? White : Dim);
                composer.AddStaticText(member.Name, nameFont, ElementBounds.Fixed(Pad, y, present ? Width - 2 * Pad : 140, NameHeight));
                if (!present)
                {
                    composer.AddStaticText(member.State.ToString(), CairoFont.WhiteDetailText().WithFontSize(13).WithColor(Dim).WithOrientation(EnumTextOrientation.Right),
                        ElementBounds.Fixed(Width - Pad - 60, y + 1, 60, NameHeight));
                }
                y += NameHeight;
                for (int row = 0; row < member.Stats.Count; row++)
                {
                    composer.AddStaticText(member.Stats[row].Name, CairoFont.WhiteDetailText().WithFontSize(13).WithColor(Label), ElementBounds.Fixed(Pad + 4, y, 80, RowHeight));
                    composer.AddDynamicText("", CairoFont.WhiteDetailText().WithFontSize(13).WithOrientation(EnumTextOrientation.Right), ElementBounds.Fixed(Pad + 84, y, Width - 2 * Pad - 84, RowHeight), Key(i, row));
                    y += RowHeight;
                }
                y += Gap;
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

        static void DrawBackground(Context ctx, ImageSurface surface, ElementBounds bounds)
        {
            GuiElement.RoundRectangle(ctx, bounds.drawX, bounds.drawY, bounds.InnerWidth, bounds.InnerHeight, GuiElement.scaled(4));
            ctx.SetSourceRGBA(0.08, 0.06, 0.05, 0.55);
            ctx.Fill();
        }
    }
}
