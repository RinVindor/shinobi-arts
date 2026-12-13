using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// What an NPC shinobi looks like, wears, carries and knows, picked once when it first appears,
    /// and what it leaves behind when it falls.
    ///
    /// Rogue ninja (missing-nin) are shinobi who left their village; they wear their old headband slashed
    /// through. Concept: https://naruto.fandom.com/wiki/Missing-nin
    ///
    /// Jutsu NPCs use (all already in the mod, with their sources):
    /// * Katon: Kaen Shuriken (fire, D), ND20 Redux v1.30 p.175
    /// * Suiton: Mizudama no Jutsu (water, D), ND20 Redux v1.30 p.184
    /// * Futon: Kazegama no Jutsu (wind, D), ND20 Redux v1.30 p.179
    /// * Raiton: Raishuriken no Jutsu (lightning, D), ND20 Redux v1.30 p.190
    /// * Magen: Narakumi no Jutsu (Hell Viewing), Chunin only, ND20 Redux v1.30 p.136
    /// * Kawarimi no Jutsu (Substitution), ND20 Redux v1.30 p.178
    /// </summary>
    public static class NpcLoadout
    {
        public const string Genin = "genin", Chunin = "chunin";

        /// <summary>Natures NPCs are given; each has a D rank projectile jutsu NPCs can cast.</summary>
        static readonly string[] Natures = { NatureSystem.Fire, NatureSystem.Water, NatureSystem.Wind, NatureSystem.Lightning };

        /// <summary>The D rank projectile jutsu an NPC of this nature casts.</summary>
        public static string BoltJutsuOf(string nature) => nature switch
        {
            NatureSystem.Fire => "kaenshuriken",
            NatureSystem.Water => "mizudama",
            NatureSystem.Wind => "kazegama",
            NatureSystem.Lightning => "raishuriken",
            _ => null
        };

        public static string RandomNature(Random rand) => Natures[rand.Next(Natures.Length)];

        public static bool IsNature(string code) => Array.IndexOf(Natures, code) >= 0;

        static readonly string[] Metals = { "copper", "tinbronze", "bismuthbronze", "iron" };
        static readonly string[] HeadbandCloth = { "blue", "black", "red" };
        static readonly string[] ShirtStyles = { "shinobi", "mesh", "jumpsuit" };
        static readonly string[] PantsStyles = { "shinobi", "jumpsuit" };
        static readonly string[] MaskStyles = { "navy", "black", "wraps" };
        static readonly string[] WrapColors = { "white", "black" };

        /// <summary>Server: random skin, hair and eyes, from the skin parts the game offers players.</summary>
        public static void RandomLook(EntityAgent npc, Random rand)
        {
            var skin = npc.GetBehavior<EntityBehaviorExtraSkinnable>();
            if (skin?.AvailableSkinParts == null) return;
            foreach (var part in skin.AvailableSkinParts)
            {
                if (part?.Variants == null || part.Variants.Length == 0) continue;
                var variant = part.Variants[rand.Next(part.Variants.Length)];
                try
                {
                    skin.selectSkinPart(part.Code, variant.Code, false, false);
                }
                catch (Exception ex)
                {
                    npc.World.Logger.Warning("[shinobiarts] NPC look: skin part {0}={1} failed: {2}", part.Code, variant.Code, ex.Message);
                }
            }
        }

        /// <summary>Server: dresses the NPC for its rank and gives it a weapon and its ninja tools.</summary>
        public static void Dress(EntityShinobiNpc npc, Random rand)
        {
            var world = npc.World;
            bool chunin = npc.Rank == Chunin;
            string metal = chunin ? "iron" : Metals[rand.Next(Metals.Length)];

            Wear(npc, "shinobiarts:hitaiate-" + HeadbandCloth[rand.Next(HeadbandCloth.Length)] + "-slashed");
            Wear(npc, "shinobiarts:shinobishirt-" + ShirtStyles[rand.Next(ShirtStyles.Length)]);
            Wear(npc, "shinobiarts:shinobipants-" + PantsStyles[rand.Next(PantsStyles.Length)]);
            Wear(npc, "shinobiarts:ninjasandals-black");
            if (rand.NextDouble() < 0.5) Wear(npc, "shinobiarts:armwraps-" + WrapColors[rand.Next(WrapColors.Length)]);
            if (rand.NextDouble() < (chunin ? 0.6 : 0.3)) Wear(npc, "shinobiarts:shinobimask-" + MaskStyles[rand.Next(MaskStyles.Length)]);
            if (chunin) Wear(npc, "shinobiarts:flakjacket-" + (rand.NextDouble() < 0.5 ? "black" : "gray"));
            npc.GetBehavior<EntityBehaviorSeraphInventory>()?.storeInv();

            var weapon = Stack(world, "shinobiarts:kunai-" + metal, 1);
            if (weapon != null && npc.RightHandItemSlot != null)
            {
                npc.RightHandItemSlot.Itemstack = weapon;
                npc.RightHandItemSlot.MarkDirty();
            }

            npc.Kunai = chunin ? 6 : 3 + rand.Next(3);
            npc.Shuriken = chunin ? 8 : rand.Next(6);
            npc.SmokeBombs = 1;
            npc.ToolMetal = metal;
        }

        /// <summary>Puts a worn item in the slot its kind belongs to; items that don't exist in this game are skipped.</summary>
        static void Wear(EntityShinobiNpc npc, string code)
        {
            var stack = Stack(npc.World, code, 1);
            var inv = npc.GetBehavior<EntityBehaviorSeraphInventory>()?.Inventory;
            if (stack == null || inv == null) return;
            int slot = (int)DressTypeOf(stack);
            if (slot < 0 || slot >= inv.Count) return;
            inv[slot].Itemstack = stack;
            inv[slot].MarkDirty();
        }

        /// <summary>The body slot a worn item goes in, from its "clothescategory" attribute.</summary>
        static EnumCharacterDressType DressTypeOf(ItemStack stack)
        {
            var attributes = stack.Collectible.Attributes;
            string category = attributes?["clothescategory"].AsString() ?? attributes?["clothesCategory"].AsString();
            if (category != null && Enum.TryParse(category, true, out EnumCharacterDressType parsed)) return parsed;
            return EnumCharacterDressType.Unknown;
        }

        public static ItemStack Stack(IWorldAccessor world, string code, int size)
        {
            var loc = new AssetLocation(code);
            CollectibleObject collectible = world.GetItem(loc) ?? (CollectibleObject)world.GetBlock(loc);
            return collectible == null ? null : new ItemStack(collectible, size);
        }

        /// <summary>
        /// Server: what a fallen NPC leaves behind. Worn clothes stay on the body and are not dropped (camp members
        /// come back, and a full outfit every time would make them a clothing farm); the headband sometimes is.
        /// </summary>
        public static void DropLoot(EntityShinobiNpc npc, Random rand, NpcConfig cfg)
        {
            var world = npc.World;
            var at = npc.Pos.XYZ.AddCopy(0, 0.5, 0);
            var drops = new List<ItemStack>();
            string metal = npc.ToolMetal ?? "copper";
            if (npc.Kunai > 0) drops.Add(Stack(world, "shinobiarts:kunai-" + metal, 1 + rand.Next(Math.Min(3, npc.Kunai))));
            if (npc.Shuriken > 0) drops.Add(Stack(world, "shinobiarts:shuriken-" + metal, 1 + rand.Next(Math.Min(4, npc.Shuriken))));
            if (npc.SmokeBombs > 0 && rand.NextDouble() < 0.5) drops.Add(Stack(world, "shinobiarts:smokebomb", 1));
            if (rand.NextDouble() < 0.15)
            {
                var head = npc.GetBehavior<EntityBehaviorSeraphInventory>()?.Inventory?[(int)EnumCharacterDressType.Head]?.Itemstack;
                if (head != null) drops.Add(head.Clone());
            }
            if (npc.IsLeader && rand.NextDouble() < cfg.LeaderScrollChance)
            {
                drops.Add(Stack(world, "shinobiarts:" + JutsuLearning.SealedScroll, 1));
            }
            foreach (var stack in drops)
            {
                if (stack != null) world.SpawnItemEntity(stack, at, new Vec3d(rand.NextDouble() * 0.2 - 0.1, 0.15, rand.NextDouble() * 0.2 - 0.1));
            }
        }
    }
}
