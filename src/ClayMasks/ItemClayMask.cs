using System;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace ShinobiArts
{
    /// <summary>
    /// Clay mask (replaces the old ANBU masks). Code shinobiarts:claymask-{raw|fired}-{style}.
    /// Raw masks come out of clay forming (pick "Faceless mask", then the shape) and are fired in a pit kiln
    /// into a blank white mask. A fired mask is face gear; sneak + right-click it in hand with a fude brush and a
    /// filled pigment palette in your inventory to paint it (saPaint, see <see cref="ClayMaskData"/>).
    /// </summary>
    public class ItemClayMask : Item
    {
        public static bool IsMask(ItemStack s) => s?.Collectible is ItemClayMask;
        public static bool IsFired(ItemStack s) => IsMask(s) && s.Collectible.Variant?["state"] == "fired";
        public static string StyleOf(ItemStack s) => s?.Collectible?.Variant?["style"];

        public static byte[] PaintOf(ItemStack s)
        {
            var p = s?.Attributes?.GetBytes(ClayMaskData.AttrPaint);
            return ClayMaskData.Valid(p) ? p : null;
        }

        public static string EyesOf(ItemStack s)
        {
            string e = s?.Attributes?.GetString(ClayMaskData.AttrEyes);
            return ClayMaskData.IsEye(e) ? e : null;
        }

        public static string SideOf(ItemStack s) => ClayMaskData.NormSide(s?.Attributes?.GetString(ClayMaskData.AttrEyeSide));

        /// <summary>Cells cut out by the mask's eye holes, or null.</summary>
        public static bool[] HolesOf(ItemStack s) => IsMask(s) ? ClayMaskData.Holes(EyesOf(s), SideOf(s)) : null;

        /// <summary>saEyes value of a mask whose maker chose "No eye holes".</summary>
        public const string NoEyes = "none";

        /// <summary>
        /// True once the eye holes of this mask were chosen (a template or "No eye holes"). Then sneak + right-click no
        /// longer opens the eye picker on a raw mask, so it can be put on the ground / into a pit kiln like any clay item.
        /// </summary>
        public static bool EyesChosen(ItemStack s) => s?.Attributes?.HasAttribute(ClayMaskData.AttrEyes) == true;

        /// <param name="chosen">With no valid template: true = the player chose "No eye holes" (remembered as
        /// <see cref="NoEyes"/>), false = clear the choice entirely.</param>
        public static void SetEyes(ItemStack s, string eyes, string side, bool chosen = true)
        {
            if (s == null) return;
            if (!ClayMaskData.IsEye(eyes))
            {
                if (chosen) s.Attributes.SetString(ClayMaskData.AttrEyes, NoEyes);
                else s.Attributes.RemoveAttribute(ClayMaskData.AttrEyes);
                s.Attributes.RemoveAttribute(ClayMaskData.AttrEyeSide);
                return;
            }
            s.Attributes.SetString(ClayMaskData.AttrEyes, eyes);
            s.Attributes.SetString(ClayMaskData.AttrEyeSide, ClayMaskData.NormSide(side));
        }

        /// <summary>True when the mask stores where it sits on the face.</summary>
        public static bool HasOffset(ItemStack s) => s?.Attributes?.HasAttribute(ClayMaskData.AttrOffsetX) == true || s?.Attributes?.HasAttribute(ClayMaskData.AttrOffsetY) == true;

        /// <summary>
        /// Where the mask sits on the face in canvas cells (x = towards the viewer's right, y = up). Masks made before
        /// 0.71.0 (no stored offset) sit where their eye holes line up with the seraph's eyes.
        /// </summary>
        public static (int x, int y) OffsetOf(ItemStack s)
        {
            if (!IsMask(s)) return (0, 0);
            if (!HasOffset(s)) return (0, ClayMaskData.AutoOffset(EyesOf(s), SideOf(s)));
            return (ClayMaskData.ClampX(s.Attributes.GetInt(ClayMaskData.AttrOffsetX)), ClayMaskData.ClampY(s.Attributes.GetInt(ClayMaskData.AttrOffsetY)));
        }

        public static void SetOffset(ItemStack s, int x, int y)
        {
            if (s == null) return;
            s.Attributes.SetInt(ClayMaskData.AttrOffsetX, ClayMaskData.ClampX(x));
            s.Attributes.SetInt(ClayMaskData.AttrOffsetY, ClayMaskData.ClampY(y));
        }

        public static void ClearOffset(ItemStack s)
        {
            s?.Attributes?.RemoveAttribute(ClayMaskData.AttrOffsetX);
            s?.Attributes?.RemoveAttribute(ClayMaskData.AttrOffsetY);
        }

        /// <summary>"centred", "2 up, 1 right" (the viewer's right as you face the wearer).</summary>
        public static string OffsetText(int x, int y)
        {
            if (x == 0 && y == 0) return Lang.Get("shinobiarts:maskeyes-offset-none");
            var parts = new System.Collections.Generic.List<string>();
            if (y != 0) parts.Add(Lang.Get(y > 0 ? "shinobiarts:maskeyes-offset-up" : "shinobiarts:maskeyes-offset-down", Math.Abs(y)));
            if (x != 0) parts.Add(Lang.Get(x > 0 ? "shinobiarts:maskeyes-offset-right" : "shinobiarts:maskeyes-offset-left", Math.Abs(x)));
            return string.Join(", ", parts);
        }

        /// <summary>
        /// Firing: vanilla replaces the raw mask with a fresh copy of its smelted stack, dropping every
        /// attribute. Copy the mask's own data (the eye holes and where it sits on the face) from the raw
        /// mask onto the fired one. Nothing else is carried over (temperature etc. are the kiln's business; raw masks
        /// have no paint).
        /// </summary>
        public static bool CarryOverFiring(ItemStack raw, ItemStack fired)
        {
            if (!HasFiringData(raw) || !IsFired(fired) || raw == fired) return false;
            string eyes = EyesOf(raw);
            if (eyes != null) SetEyes(fired, eyes, SideOf(raw));
            if (HasOffset(raw)) { var o = OffsetOf(raw); SetOffset(fired, o.x, o.y); }
            return true;
        }

        /// <summary>A raw mask with something to keep through firing (eye holes or a chosen offset).</summary>
        public static bool HasFiringData(ItemStack s) => IsMask(s) && !IsFired(s) && (EyesOf(s) != null || HasOffset(s));

        public override void DoSmelt(IWorldAccessor world, ISlotProvider cookingSlotsProvider, ItemSlot inputSlot, ItemSlot outputSlot)
        {
            // firepit and anything else that smelts through CollectibleObject.DoSmelt (open fire firing must be on)
            var raw = inputSlot?.Itemstack;
            var before = outputSlot?.Itemstack;
            base.DoSmelt(world, cookingSlotsProvider, inputSlot, outputSlot);
            var fired = outputSlot?.Itemstack;
            if (fired != null && fired != before && CarryOverFiring(raw, fired)) outputSlot.MarkDirty();
        }

        public static string EyesText(ItemStack s)
        {
            string e = EyesOf(s);
            string eyesLine = e == null ? Lang.Get("shinobiarts:claymask-info-noeyes")
                : Lang.Get("shinobiarts:claymask-info-eyes", Lang.Get("shinobiarts:maskeyes-long-" + e), Lang.Get("shinobiarts:maskeyes-side-" + SideOf(s)));
            if (HasOffset(s)) { var o = OffsetOf(s); eyesLine += " " + Lang.Get("shinobiarts:claymask-info-offset", OffsetText(o.x, o.y)); }
            return eyesLine;
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var s = inSlot?.Itemstack;
            if (s == null) return;
            dsc.AppendLine(EyesText(s));
            if (!IsFired(s)) { dsc.AppendLine(Lang.Get("shinobiarts:claymask-info-raw")); return; }
            int n = ClayMaskData.Painted(PaintOf(s));
            dsc.AppendLine(n == 0 ? Lang.Get("shinobiarts:claymask-info-blank") : Lang.Get("shinobiarts:claymask-info-painted", n));
            dsc.AppendLine(Lang.Get("shinobiarts:claymask-info-howto"));
            if (withDebugInfo) dsc.AppendLine("Paint key " + ClayMaskData.Key(PaintOf(s)));
        }

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            // Fired: paint window. Raw: eye picker only until the holes are chosen; after that fall through to
            // base so the behaviors run (GroundStorable: place on the ground, build a pit kiln).
            var held = slot?.Itemstack;
            bool wantsDialog = IsFired(held) || (IsMask(held) && !EyesChosen(held));
            if (firstEvent && byEntity.Controls.ShiftKey && wantsDialog)
            {
                handling = EnumHandHandling.PreventDefault;
                if (byEntity.World.Side == EnumAppSide.Client)
                {
                    var sys = byEntity.World.Api.ModLoader.GetModSystem<ClayMaskSystem>();
                    if (IsFired(slot.Itemstack)) sys?.ClientOpenPaint(slot);
                    else sys?.ClientOpenEyes(slot);
                }
                return;
            }
            base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            var baseHelp = base.GetHeldInteractionHelp(inSlot);
            if (!IsMask(inSlot?.Itemstack)) return baseHelp;
            if (!IsFired(inSlot.Itemstack) && EyesChosen(inSlot.Itemstack)) return baseHelp;
            return new[]
            {
                new WorldInteraction
                {
                    ActionLangCode = IsFired(inSlot.Itemstack) ? "shinobiarts:heldhelp-claymask-paint" : "shinobiarts:heldhelp-claymask-eyes",
                    HotKeyCode = "shift", MouseButton = EnumMouseButton.Right
                }
            }.Append(baseHelp);
        }

        // ---------- rendering raw masks with eye holes (fired ones go through the wearable hooks) ----------

        public override void OnBeforeRender(ICoreClientAPI capi, ItemStack itemstack, EnumItemRenderTarget target, ref ItemRenderInfo renderinfo)
        {
            base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
            if (IsFired(itemstack) || EyesOf(itemstack) == null) return;
            var mref = capi.ModLoader.GetModSystem<ClayMaskSystem>()?.RawMeshRef(itemstack);
            if (mref != null) renderinfo.ModelRef = mref;
        }

    }
}
