using System;
using System.Collections.Generic;
using System.Globalization;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    public partial class FuinjutsuSystem
    {
        static string N(double v) => v.ToString(v >= 10 ? "0" : "0.#", CultureInfo.InvariantCulture);

        /// <summary>Hover tooltip lines for the starter Fūinjutsu (JutsuTooltip).</summary>
        public static void Describe(List<string> lines, ShinobiConfig c, Entity e, string code)
        {
            int tier = Tier(e, code);
            var d = FuinSeals.Get(code);
            void Add(string k, string v) { if (!string.IsNullOrEmpty(v)) lines.Add(k + ": " + v); }
            Add("Chakra", N(Cost(c, e, code)) + (code == FuinSeals.EnergyAnchor ? " plus the chakra poured into the seal" : " per cast"));
            if (d.Painted) Add("Needs", "A painted " + d.Romaji + " seal on parchment or a book page (used up). Paint it with the fude brush: hold the brush, parchment or book in your offhand, sneak + right-click in the air");
            switch (code)
            {
                case FuinSeals.LockSeal:
                    Add("Target", "The door, trapdoor, gate or chest you look at (within 4 blocks), or the book or scroll in your offhand when you look at nothing");
                    Add("Effect", "Only you can open or break it" + (tier >= 3 ? "; double doors and chests beside it of the same kind are sealed together" : "; from Adept, double doors and chest pairs too") + (tier >= 5 ? ". /seal allow <player> lets one more player through" : ""));
                    Add("Lasts", N(LockDays(tier) * JutsuMods.DurationMul(e, code)) + " in-game days");
                    break;
                case FuinSeals.LockRelease:
                    Add("Target", "A Locking Seal you look at, or on the book or scroll in your offhand");
                    Add("Effect", "Your own seals open at once. Another's: if your mastery tier is higher (or equal with at least their Fūinjutsu level) you break it after a channel of " + N(KaiSeconds(tier, tier)) + " s at an equal match, shorter the further you outrank it; otherwise it holds. Stay close; press again to stop");
                    break;
                case FuinSeals.FlowingWater:
                    Add("Target", "Yourself" + (tier >= 3 ? ", or a willing player you look at (they must accept)" : "; a willing friend from Adept"));
                    Add("Effect", $"Pick an intensity from 1 to {Math.Min(6, tier + 1)}: +{N(BodySeals.SuihadouXp(1) * 100)}% experience, -{N(BodySeals.SuihadouSpeed(1) * 100)}% walk speed and -{N(BodySeals.SuihadouChakra(1) * 100)}% max chakra at 1, up to +{N(BodySeals.SuihadouXp(tier + 1) * 100)}% / -{N(BodySeals.SuihadouSpeed(tier + 1) * 100)}% / -{N(BodySeals.SuihadouChakra(tier + 1) * 100)}% at {tier + 1}");
                    Add("Slot", "Uses 1 body seal slot (Seals tab in the Character window, C); the bearer can remove it there");
                    break;
                case FuinSeals.EnergyAnchor:
                    Add("Target", "The weapon, armor or clothing in your hand");
                    Add("Effect", $"Holds {Teiryoku.Cap(tier)} chakra: a weapon deals 3% less damage per point, worn gear slows walking 1% per point. Casting on another item ends the old seal (refund 1 per 2 stored). Cast again to top it up; sneak-cast to release it (refund 1 per 2)");
                    break;
                case FuinSeals.StorageSeal:
                    Add("Effect", $"Seals up to {StoreStacks(tier)} stacks into the painted page (not storage pages or loose liquids). Up to {StorePagesMax(tier)} storage pages of yours at once");
                    Add("Release", "Sneak-cast: everything comes out at once" + (tier >= 3 ? ", or pick one stack" : " (one stack at a time from Adept)") + $"; {N(c.StorageReleaseChakraCost)} chakra. Only someone who knows Gesōin and has the painter's Fūinjutsu level can release it");
                    break;
                case FuinSeals.Strengthening:
                    int side = StrengthSide(tier);
                    Add("Target", $"A {side}×{side} patch on the block face you look at (within 4.5 blocks)");
                    Add("Effect", $"Those blocks take {N(StrengthMul(tier))}× as long to break" + (tier >= 4 ? "; a second seal on the same spot stacks" : ""));
                    Add("Lasts", N(StrengthDays(tier)) + " in-game days");
                    break;
                case FuinSeals.ElementalSeal:
                    Add("Target", $"The newest elemental ninjutsu trace within {N(ElementalRange(tier))} blocks, left in the last {N(ReachHours(tier))} in-game hours");
                    Add("Effect", "Seals the trace into the painted page and removes it from the area. The page names the jutsu and its element" + (tier >= 4 ? " and keeps the caster's signature colour" : ""));
                    Add("Study", $"Meditate with the page in your right hand to study that jutsu, {N(StudyMul(tier))}× as fast as a technique scroll");
                    Add("Sneak-cast", $"Read the traces sealed on a Kaikken no In page you carry ({N(c.ElementalSealReadChakraCost)} chakra, no painted seal)");
                    break;
                case FuinSeals.Cancellation:
                    Add("Target", $"Every chakra trace within {N(CancelRadius(tier))} blocks, left in the last {N(ReachHours(tier))} in-game hours");
                    Add("Effect", "Seals them onto the painted page and wipes them from the area. Yōso Fūin can read them back. Destroy the page and they are gone for good");
                    break;
                case FuinSeals.MessageCarrier:
                    Add("Effect", $"Write up to {MessageWords(tier)} words for one player you pick. When that player holds the page, the seal recites the message, you are told, and it fades. Only their signature triggers it, so Transformation can't fool it");
                    Add("Lasts", N(MessageDays(tier)) + " in-game days");
                    Add("Hand seals", "None (ND20: C, M, S)");
                    break;
            }
            Add("Cooldown", N(Cooldown(c, e, code)) + " s");
            Add("Source", d.Source);
        }
    }
}
