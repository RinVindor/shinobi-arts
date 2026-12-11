using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Technique scroll. Blank: hold it with an ink and quill in your inventory and right-click to
    /// pick a jutsu you know to write down (/jutsu write). Written: hold it and meditate to study the jutsu
    /// (JutsuLearning.ScrollTick). The written stack carries the jutsu code, author and owning village.
    /// </summary>
    public class ItemTechniqueScroll : Item
    {
        bool Written => Variant?["state"] == "written";
        bool Sealed => Variant?["state"] == "sealed";

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent) return;
            if (byEntity.Controls.ShiftKey && blockSel != null)
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
                return;
            }
            handling = EnumHandHandling.PreventDefault;
            if (Sealed)
            {
                // The server breaks the seal and picks the jutsu; the client just waits for the new stack.
                if (byEntity.World.Api is Vintagestory.API.Server.ICoreServerAPI sapi && byEntity is EntityPlayer ep
                    && sapi.World.PlayerByUid(ep.PlayerUID) is Vintagestory.API.Server.IServerPlayer sp)
                    sapi.ModLoader.GetModSystem<JutsuLearning>()?.OpenAncientScroll(sp, slot);
                return;
            }
            if (byEntity.World.Api is not ICoreClientAPI capi) return;

            if (Written)
            {
                string code = slot.Itemstack?.Attributes.GetString("jutsu");
                capi.ShowChatMessage(code == null ? "This scroll is unreadable."
                    : $"Sit down (G) and stay still to meditate with this scroll in hand: you will study {JutsuLearning.JutsuName(code)}.");
                return;
            }
            new GuiDialogWriteScroll(capi).TryOpen();
        }

        public override string GetHeldItemName(ItemStack itemStack)
        {
            string code = itemStack?.Attributes?.GetString("jutsu");
            if (!Written || code == null) return base.GetHeldItemName(itemStack);
            return base.GetHeldItemName(itemStack) + ": " + (JutsuCatalog.Get(code)?.English ?? code);
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var st = inSlot?.Itemstack;
            string code = st?.Attributes?.GetString("jutsu");
            if (!Written || code == null) return;
            var info = JutsuCatalog.Get(code);
            var cat = JutsuCategories.Get(code);
            dsc.AppendLine();
            dsc.AppendLine($"{info?.DisplayName ?? code}");
            dsc.AppendLine($"{info?.RankLabel} {SkillSystem.Skills.FirstOrDefault(s => s.Code == info?.Skill)?.Name}, {JutsuCategories.Label(cat)}");
            if (st.Attributes.GetBool("ancient")) dsc.AppendLine("An ancient scroll, found in the ruins");
            else if (st.Attributes.GetString("author") is string author) dsc.AppendLine($"Written by {author}");
            if (st.Attributes.GetString("villagename") is string vn) dsc.AppendLine($"A secret of {vn}");
            if (world.Side == EnumAppSide.Client && (world as IClientWorldAccessor)?.Player?.Entity is EntityPlayer me)
            {
                if (JutsuLearning.Knows(me, code)) dsc.AppendLine("You already know this jutsu.");
                else
                {
                    float p = JutsuLearning.StudyProgress(me, code);
                    dsc.AppendLine(p > 0 ? $"Your progress: {p * 100:0}%" : "Meditate with it in hand to study it.");
                }
            }
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new[]
            {
                new WorldInteraction
                {
                    ActionLangCode = Sealed ? "shinobiarts:heldhelp-openscroll" : Written ? "shinobiarts:heldhelp-readscroll" : "shinobiarts:heldhelp-writescroll",
                    MouseButton = EnumMouseButton.Right
                }
            }.Concat(base.GetHeldInteractionHelp(inSlot) ?? Array.Empty<WorldInteraction>()).ToArray();
        }
    }

    /// <summary>Pick which known jutsu to write on a blank scroll. Sends /jutsu write &lt;code&gt;; the server checks the rules.</summary>
    public class GuiDialogWriteScroll : GuiDialog
    {
        public GuiDialogWriteScroll(ICoreClientAPI capi) : base(capi) { }

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;

        public override void OnGuiOpened()
        {
            Compose();
            base.OnGuiOpened();
        }

        void Compose()
        {
            var e = capi.World.Player?.Entity;
            var codes = JutsuLearning.GetKnown(e).Where(c => JutsuCatalog.Get(c) != null && !JutsuCategories.IsBasic(c))
                .OrderBy(c => JutsuCatalog.Get(c).English).ToList();

            const double colW = 250, rowH = 28;
            int perCol = 14;
            int cols = Math.Max(1, Math.Min(3, (codes.Count + perCol - 1) / perCol));
            double width = Math.Max(360, cols * (colW + 10));

            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var compo = capi.Gui.CreateCompo("shinobiarts-writescroll", dialogBounds)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBarWithBg("Write a technique scroll", () => TryClose())
                .BeginChildElements(bg);

            double y = 35;
            compo.AddStaticText(codes.Count == 0
                    ? "You know no jutsu that can be written down. Basic, clan and bloodline jutsu can't be."
                    : "Pick a jutsu you know. Writing it costs chakra; Secret jutsu stay with their village.",
                CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, width, 36));
            y += 42;
            for (int i = 0; i < codes.Count && i < perCol * 3; i++)
            {
                string code = codes[i];
                var info = JutsuCatalog.Get(code);
                int col = i / perCol, row = i % perCol;
                string label = $"{info.English} ({info.Rank})";
                compo.AddSmallButton(label, () => { capi.SendChatMessage("/jutsu write " + code); TryClose(); return true; },
                    ElementBounds.Fixed(col * (colW + 10), y + row * rowH, colW, 22).WithFixedPadding(4, 1), EnumButtonStyle.Normal, "w-" + i);
            }
            y += Math.Min(perCol, Math.Max(1, codes.Count)) * rowH + 8;
            compo.AddSmallButton("Close", () => { TryClose(); return true; },
                ElementBounds.Fixed(0, y, 90, 22).WithFixedPadding(6, 2), EnumButtonStyle.Normal, "close");
            compo.EndChildElements();
            SingleComposer = compo.Compose();
        }
    }
}
