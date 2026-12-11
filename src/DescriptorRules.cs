// Rules carried by ND20 descriptors (ND20 Redux v1.30 p105).
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    public static class DescriptorRules
    {
        /// <summary>Armed techniques that pull their own weapons from the inventory, so the hand may be empty.</summary>
        static readonly HashSet<string> drawsOwnWeapons = new HashSet<string> { "renken" };

        static bool Empty(ItemSlot slot) => slot?.Empty != false;

        /// <summary>
        /// Server and client: null when the descriptors allow the technique now, otherwise the reason it can't be used.
        /// Checked when a jutsu is started (not when a toggle is switched off).
        /// </summary>
        public static string BlockedReason(ShinobiConfig cfg, Entity e, string code)
        {
            if (cfg != null && !cfg.EnforceDescriptorRules) return null;
            var j = JutsuCatalog.Get(code);
            if (j == null || j.Descriptors.Length == 0 || e is not EntityAgent agent) return null;
            string name = j.DisplayName;
            foreach (string d in j.Descriptors)
            {
                switch (d)
                {
                    case Descriptors.Armed:
                        if (!drawsOwnWeapons.Contains(code) && Empty(agent.RightHandItemSlot))
                            return name + " [Armed] needs a weapon in your hand.";
                        break;
                    case Descriptors.Punch:
                        if (!Empty(agent.RightHandItemSlot))
                            return name + " [Punch] needs empty hands.";
                        break;
                    case Descriptors.Grapple:
                        if (!Empty(agent.RightHandItemSlot) && !Empty(agent.LeftHandItemSlot))
                            return name + " [Grapple] needs a free hand.";
                        break;
                    case Descriptors.Kick:
                        if (ShadowPossession.IsHeld(e))
                            return name + " [Kick] can't be used while your legs are held.";
                        break;
                }
            }
            return null;
        }

        /// <summary>Other Armor techniques that must end when this one starts (only one Armor at a time).</summary>
        public static IEnumerable<string> ArmorToEnd(Entity e, string code)
        {
            if (!JutsuTags.HasDescriptor(code, Descriptors.Armor)) return Enumerable.Empty<string>();
            return AbilitySystem.Abilities.Where(a => a.Code != code && a.Kind == AbilityKind.Continuous
                && JutsuTags.HasDescriptor(a.Code, Descriptors.Armor) && AbilitySystem.IsActive(e, a.Code)).Select(a => a.Code).ToList();
        }

        /// <summary>Jutsu codes carrying a descriptor.</summary>
        public static IEnumerable<JutsuInfo> With(string descriptor) => JutsuCatalog.All.Where(j => j.Descriptors.Contains(descriptor));
    }
}
