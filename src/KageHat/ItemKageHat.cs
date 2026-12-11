using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace ShinobiArts
{
    /// <summary>
    /// The Kage hat. One item; its look lives in stack attributes:
    /// saHatColor (cloth colour), saHatMask (symbol, <see cref="KageHatArt"/> grid), and once a Kage claims it
    /// saHatV (village id), saHatSerial, saHatOwner (Kage UID), saHatOwnerName, saHatVName.
    /// </summary>
    public class ItemKageHat : Item
    {
        public const string AttrColor = "saHatColor";
        public const string AttrMask = "saHatMask";
        public const string AttrVillage = "saHatV";
        public const string AttrSerial = "saHatSerial";
        public const string AttrOwner = "saHatOwner";
        public const string AttrOwnerName = "saHatOwnerName";
        public const string AttrVName = "saHatVName";

        public static bool IsKageHat(ItemStack s) => s?.Collectible is ItemKageHat;

        public static string ColorOf(ItemStack s)
        {
            string c = s?.Attributes?.GetString(AttrColor);
            return KageHatArt.IsColor(c) ? c : KageHatArt.DefaultColor;
        }

        public static byte[] MaskOf(ItemStack s)
        {
            var m = s?.Attributes?.GetBytes(AttrMask);
            return KageHatArt.Valid(m) ? m : null;
        }

        public static bool IsBound(ItemStack s) => s?.Attributes != null && s.Attributes.GetInt(AttrVillage) != 0;

        public static string OwnerOf(ItemStack s) => s?.Attributes?.GetString(AttrOwner);

        public override string GetHeldItemName(ItemStack itemStack)
        {
            string name = base.GetHeldItemName(itemStack);
            string village = itemStack?.Attributes?.GetString(AttrVName);
            if (IsBound(itemStack) && !string.IsNullOrEmpty(village)) name = Lang.Get("shinobiarts:kagehat-name-of", village);
            return name;
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var s = inSlot?.Itemstack;
            if (s == null) return;
            dsc.AppendLine(Lang.Get("shinobiarts:kagehat-info-color", Lang.Get("shinobiarts:kagehat-color-" + ColorOf(s))));
            if (IsBound(s))
            {
                dsc.AppendLine(Lang.Get("shinobiarts:kagehat-info-owner", s.Attributes.GetString(AttrOwnerName) ?? "?", s.Attributes.GetString(AttrVName) ?? "?"));
                dsc.AppendLine(Lang.Get("shinobiarts:kagehat-info-bound"));
            }
            else dsc.AppendLine(Lang.Get("shinobiarts:kagehat-info-unbound"));
            dsc.AppendLine(Lang.Get("shinobiarts:kagehat-info-dye"));
            if (withDebugInfo) dsc.AppendLine($"Village {s.Attributes.GetInt(AttrVillage)}, hat serial {s.Attributes.GetInt(AttrSerial)}, symbol {KageHatArt.MaskKey(MaskOf(s))}");
        }

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (firstEvent && byEntity.Controls.ShiftKey)
            {
                handling = EnumHandHandling.PreventDefault;
                if (byEntity.World.Side == EnumAppSide.Server && byEntity is EntityPlayer ep && ep.Player is IServerPlayer sp)
                    byEntity.World.Api.ModLoader.GetModSystem<KageHatSystem>()?.ServerOpenPaint(sp, slot);
                return;
            }
            base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new[]
            {
                new WorldInteraction { ActionLangCode = "shinobiarts:heldhelp-kagehat-paint", HotKeyCode = "shift", MouseButton = EnumMouseButton.Right }
            }.Append(base.GetHeldInteractionHelp(inSlot));
        }

        /// <summary>
        /// Crafted from cloth: the coloured cloth sets the colour. Crafted from a hat plus one cloth: re-dyes the hat,
        /// keeping its symbol and owner.
        /// </summary>
        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe);
            var output = outputSlot?.Itemstack;
            if (output == null) return;
            ItemStack oldHat = null;
            string color = null;
            foreach (var slot in allInputSlots)
            {
                var st = slot?.Itemstack;
                if (st == null) continue;
                if (IsKageHat(st)) { oldHat = st; continue; }
                if (st.Collectible.Code?.Path?.StartsWith("cloth-") == true)
                {
                    string c = st.Collectible.Variant?["color"];
                    if (!KageHatArt.IsColor(c)) continue;
                    // a coloured cloth wins over the white body cloth
                    if (color == null || color == "white") color = c;
                }
            }
            if (oldHat != null) output.Attributes = oldHat.Attributes.Clone();
            output.Attributes.SetString(AttrColor, color ?? (oldHat != null ? ColorOf(oldHat) : "white"));
            if (oldHat != null && api?.Side == EnumAppSide.Server)
                api.ModLoader.GetModSystem<KageHatSystem>()?.OnHatDyed(output);
        }
    }
}
