using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Shared painting kit: the pigments a <c>fude brush</c> can lay down, the pigment palette that holds
    /// them, and the server checks that charge pigment and wear the brush. Clay masks use it now; the planned
    /// Fūinjutsu calligraphy (Advanced Seals) is meant to use the same brush, palette and <see cref="PaintKit"/>
    /// calls, so a scribe and a mask painter carry the same tools.
    ///
    /// Pigments are the 11 vanilla liquid dyes (dye-&lt;colour&gt;, made in a barrel from flowers, berries and
    /// minerals). 1 litre poured into a palette = <see cref="PerLitre"/> charges; one painted cell costs 1 charge.
    /// Ids are saved in painted items: never reorder this list, only append.
    /// </summary>
    public static class Pigments
    {
        public static readonly string[] Codes = { "blue", "red", "yellow", "purple", "woad", "green", "orange", "black", "gray", "pink", "white" };

        /// <summary>ARGB of each pigment as painted (close to the vanilla dye liquid colours, woad made a little lighter than blue so the two can be told apart).</summary>
        static readonly int[] Rgb =
        {
            Argb(56, 76, 150),   // blue
            Argb(181, 38, 52),   // red
            Argb(214, 186, 40),  // yellow
            Argb(96, 56, 136),   // purple
            Argb(70, 110, 150),  // woad
            Argb(66, 136, 56),   // green
            Argb(206, 98, 36),   // orange
            Argb(26, 26, 28),    // black
            Argb(110, 110, 112), // gray
            Argb(214, 96, 150),  // pink
            Argb(250, 250, 248), // white
        };

        public const int PerLitre = 100;
        public const int MaxPerPigment = 1000;
        /// <summary>Painted cells per point of brush wear.</summary>
        public const int CellsPerBrushWear = 10;

        public static int Count => Codes.Length;
        static int Argb(int r, int g, int b) => (255 << 24) | (r << 16) | (g << 8) | b;

        /// <summary>1-based id of a pigment code, 0 if unknown.</summary>
        public static int IdOf(string code) { int i = Array.IndexOf(Codes, code); return i < 0 ? 0 : i + 1; }
        public static string CodeOf(int id) => id >= 1 && id <= Codes.Length ? Codes[id - 1] : null;
        public static int ColorOf(int id) => id >= 1 && id <= Rgb.Length ? Rgb[id - 1] : 0;
        public static string NameOf(int id) => id >= 1 && id <= Codes.Length ? Lang.Get("shinobiarts:pigment-" + Codes[id - 1]) : "?";
    }

    /// <summary>
    /// Finding and using the painting tools in a player's inventories (hotbar, backpack, offhand). Same on both sides
    /// for reading; charging is server side only.
    /// </summary>
    public static class PaintKit
    {
        public const string BrushCode = "fudebrush";
        public static bool IsBrush(ItemStack s) => s?.Collectible?.Code?.Domain == "shinobiarts" && s.Collectible.Code.Path == BrushCode;

        static IEnumerable<ItemSlot> Slots(IPlayer player)
        {
            var mgr = player?.InventoryManager;
            if (mgr == null) yield break;
            foreach (var key in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
            {
                var inv = mgr.GetOwnInventory(key);
                if (inv == null) continue;
                for (int i = 0; i < inv.Count; i++)
                {
                    var slot = inv[i];
                    if (slot?.Itemstack != null) yield return slot;
                }
            }
            var off = mgr.OffhandHotbarSlot;
            if (off?.Itemstack != null) yield return off;
        }

        public static List<ItemSlot> Brushes(IPlayer p) => Slots(p).Where(s => IsBrush(s.Itemstack)).Distinct().ToList();
        public static List<ItemSlot> Palettes(IPlayer p) => Slots(p).Where(s => ItemPaintPalette.IsPalette(s.Itemstack)).Distinct().ToList();

        /// <summary>Charges per pigment id (index 1..Count) summed over every palette the player carries.</summary>
        public static int[] Available(IPlayer p)
        {
            var have = new int[Pigments.Count + 1];
            foreach (var slot in Palettes(p))
                for (int id = 1; id <= Pigments.Count; id++) have[id] += ItemPaintPalette.Charges(slot.Itemstack, id);
            return have;
        }

        /// <summary>
        /// Server: takes <paramref name="cost"/> (charges per pigment id) from the player's palettes and wears the brush
        /// by one point per <see cref="Pigments.CellsPerBrushWear"/> cells (at least one when anything is painted).
        /// Test mode pays nothing. Returns null on success, else the reason it failed (nothing is taken then).
        /// </summary>
        public static string TryCharge(IServerPlayer player, int[] cost)
        {
            int total = cost.Sum();
            if (total <= 0) return null;
            var brushes = Brushes(player);
            if (brushes.Count == 0) return Lang.Get("shinobiarts:paint-err-nobrush");
            if (TestMode.On(player.Entity)) return null;
            var have = Available(player);
            for (int id = 1; id < cost.Length && id <= Pigments.Count; id++)
                if (cost[id] > have[id])
                    return Lang.Get("shinobiarts:paint-err-pigment", Pigments.NameOf(id), cost[id], have[id]);
            var left = (int[])cost.Clone();
            foreach (var slot in Palettes(player))
            {
                bool changed = false;
                for (int id = 1; id < left.Length && id <= Pigments.Count; id++)
                {
                    if (left[id] <= 0) continue;
                    int c = ItemPaintPalette.Charges(slot.Itemstack, id);
                    int take = Math.Min(c, left[id]);
                    if (take <= 0) continue;
                    ItemPaintPalette.SetCharges(slot.Itemstack, id, c - take);
                    left[id] -= take;
                    changed = true;
                }
                if (changed) slot.MarkDirty();
            }
            int wear = Math.Max(1, (total + Pigments.CellsPerBrushWear - 1) / Pigments.CellsPerBrushWear);
            var b = brushes[0];
            b.Itemstack.Collectible.DamageItem(player.Entity.World, player.Entity, b, wear);
            b.MarkDirty();
            return null;
        }
    }

    /// <summary>
    /// Pigment palette (fired clay, six wells). Holds pigment charges in the stack attribute tree saPigments
    /// (int per pigment code). Fill it in the crafting grid: palette + a bowl or bucket of dye takes 1 litre and adds
    /// <see cref="Pigments.PerLitre"/> charges of that colour (recipe attribute saPigment), up to
    /// <see cref="Pigments.MaxPerPigment"/>.
    /// </summary>
    public class ItemPaintPalette : Item
    {
        public const string AttrTree = "saPigments";

        public static bool IsPalette(ItemStack s) => s?.Collectible is ItemPaintPalette && s.Collectible.Variant?["state"] != "raw";

        public static int Charges(ItemStack s, int id)
        {
            string code = Pigments.CodeOf(id);
            var t = s?.Attributes?.GetTreeAttribute(AttrTree);
            return code == null || t == null ? 0 : t.GetInt(code);
        }

        public static void SetCharges(ItemStack s, int id, int value)
        {
            string code = Pigments.CodeOf(id);
            if (code == null || s == null) return;
            var t = s.Attributes.GetOrAddTreeAttribute(AttrTree);
            if (value <= 0) t.RemoveAttribute(code); else t.SetInt(code, Math.Min(value, Pigments.MaxPerPigment));
        }

        static string RecipePigment(IRecipeBase recipe) => (recipe as GridRecipe)?.Attributes?["saPigment"]?.AsString();

        public override bool MatchesForCrafting(ItemStack inputStack, IRecipeBase recipe, IRecipeIngredient ingredient)
        {
            string pig = RecipePigment(recipe);
            if (pig != null && IsPalette(inputStack) && Charges(inputStack, Pigments.IdOf(pig)) + Pigments.PerLitre > Pigments.MaxPerPigment)
                return false;   // that well is full
            return base.MatchesForCrafting(inputStack, recipe, ingredient);
        }

        public override void OnCreatedByCrafting(ItemSlot[] allInputSlots, ItemSlot outputSlot, IRecipeBase byRecipe)
        {
            base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe);
            var output = outputSlot?.Itemstack;
            if (output == null) return;
            var old = allInputSlots.FirstOrDefault(s => IsPalette(s?.Itemstack))?.Itemstack;
            if (old != null) output.Attributes = old.Attributes.Clone();
            string pig = RecipePigment(byRecipe);
            int id = Pigments.IdOf(pig);
            if (id > 0) SetCharges(output, id, Charges(output, id) + Pigments.PerLitre);
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, System.Text.StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var s = inSlot?.Itemstack;
            if (!IsPalette(s)) return;
            var parts = new List<string>();
            for (int id = 1; id <= Pigments.Count; id++)
            {
                int c = Charges(s, id);
                if (c > 0) parts.Add($"{Pigments.NameOf(id)} {c}");
            }
            dsc.AppendLine(parts.Count == 0 ? Lang.Get("shinobiarts:palette-empty") : Lang.Get("shinobiarts:palette-holds", string.Join(", ", parts)));
            dsc.AppendLine(Lang.Get("shinobiarts:palette-howto", Pigments.PerLitre, Pigments.MaxPerPigment));
        }
    }
}
