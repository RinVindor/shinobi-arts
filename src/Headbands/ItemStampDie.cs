using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>Village stamp die: blank (smithed) or bound to a village emblem.</summary>
    public class ItemStampDie : Item
    {
        public override string GetHeldItemName(ItemStack itemStack)
        {
            string name = base.GetHeldItemName(itemStack);
            if (HeadbandSystem.IsBoundDie(itemStack) && HeadbandSystem.TryGetEmblem(itemStack, out int v, out _))
            {
                string village = HeadbandSystem.Client?.NameOf(v) ?? itemStack.Attributes.GetString(HeadbandSystem.AttrVName);
                if (!string.IsNullOrEmpty(village)) name += " (" + village + ")";
            }
            return name;
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var s = inSlot?.Itemstack;
            if (s == null) return;
            if (HeadbandSystem.IsBlankDie(s))
            {
                dsc.AppendLine("Put it on an engraver's block. With a chisel in hand and a hammer in your off hand, the Kage, Advisors and Issuers carve or bind their village's emblem into it.");
                return;
            }
            if (HeadbandSystem.TryGetEmblem(s, out int v, out int rev))
            {
                string village = HeadbandSystem.Client?.NameOf(v) ?? s.Attributes.GetString(HeadbandSystem.AttrVName);
                dsc.AppendLine($"Carries the emblem of {village ?? "a hidden village"}.");
                dsc.AppendLine("Strike plain headbands on an engraver's block with it, hammer in your off hand.");
                if (world.Side == EnumAppSide.Client && HeadbandSystem.Client?.ClientVerdict(s) is string verdict) dsc.AppendLine(verdict);
                if (withDebugInfo) dsc.AppendLine($"Village {v}, emblem v{rev}, die {s.Attributes.GetInt(HeadbandSystem.AttrDieNo)}");
            }
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new[]
            {
                new WorldInteraction { ActionLangCode = HeadbandSystem.IsBoundDie(inSlot?.Itemstack) ? "shinobiarts:heldhelp-die-stamp" : "shinobiarts:heldhelp-die-place", MouseButton = EnumMouseButton.Right }
            };
        }
    }
}
