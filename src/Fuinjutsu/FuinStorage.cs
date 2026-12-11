using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Gesōin (Minor Storage Seal, ND20 p.123): a painted page becomes item storage.</summary>
    public partial class FuinjutsuSystem
    {
        public static int StoreStacks(int tier) => 2 + tier;
        public static int StorePagesMax(int tier) => 5 + tier;

        static bool HoldsStorage(ItemStack s)
        {
            var t = FuinSeals.Tree(s, false);
            if (t == null) return false;
            return t.Select(kv => kv.Key).Any(k => k.StartsWith("data"));
        }

        static bool Storable(ItemStack s, out string why)
        {
            why = null;
            if (HoldsStorage(s)) { why = Lang.Get("shinobiarts:fuin-store-nested"); return false; }
            if (s.Collectible.MatterState == EnumMatterState.Liquid) { why = Lang.Get("shinobiarts:fuin-store-liquid"); return false; }
            return true;
        }

        static string Ref(ItemSlot s) => s.Inventory.InventoryID + "|" + s.Inventory.GetSlotId(s);

        ItemSlot SlotByRef(IServerPlayer player, string r)
        {
            var parts = r?.Split('|');
            if (parts == null || parts.Length != 2 || !int.TryParse(parts[1], out int id)) return null;
            var inv = player.InventoryManager.GetInventory(parts[0]);
            if (inv == null || id < 0 || id >= inv.Count) return null;
            // only the player's own hotbar / backpack / offhand
            return FuinSeals.PlayerSlots(player).FirstOrDefault(s => s.Inventory == inv && inv.GetSlotId(s) == id);
        }

        void CastStorage(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.StorageSeal;
            bool sneak = e.Controls.Sneak || (e.ServerControls?.Sneak ?? false);
            if (sneak) { ReleaseStorage(player); return; }
            int tier = Tier(e, code);
            float cost = Cost(Config, e, code);
            storePages.TryGetValue(player.PlayerUID, out int used);
            if (used >= StorePagesMax(tier) && !TestMode.On(e)) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-store-max", StorePagesMax(tier))); return; }
            if (!HasChakra(player, cost)) return;
            if (!FuinSeals.FindSeal(player, sapi.World.Seed, code, Config, out var sealSlot, out int sealPage))
            {
                // Test mode still needs a page to hold the items.
                player.SendIngameError("shinobiarts-noseal", Lang.Get("shinobiarts:fuin-err-noseal", FuinSeals.Get(code).Romaji));
                return;
            }
            var candidates = FuinSeals.PlayerSlots(player).Where(s => s != sealSlot && Storable(s.Itemstack, out _)).ToList();
            if (candidates.Count == 0) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-store-nothing")); return; }
            int max = StoreStacks(tier);
            Ask(player, new FuinPromptPacket
            {
                Kind = "store",
                Max = max,
                Text = Lang.Get("shinobiarts:fuin-store-ask", max),
                Items = candidates.Select(s => Ref(s) + "|" + s.Itemstack.StackSize + "x " + s.Itemstack.GetName()).ToArray()
            }, (p, ans) =>
            {
                // check everything again: things may have moved while the window was open
                if (!FuinSeals.FindSeal(p, sapi.World.Seed, code, Config, out var ss, out int sp)) { p.SendIngameError("shinobiarts-noseal", Lang.Get("shinobiarts:fuin-err-noseal", FuinSeals.Get(code).Romaji)); return; }
                var picked = (ans.SlotRefs ?? Array.Empty<string>()).Distinct().Take(max).Select(r => SlotByRef(p, r)).Where(s => s?.Itemstack != null && s != ss && Storable(s.Itemstack, out _)).ToList();
                if (picked.Count == 0) return;
                if (!Spend(p, Cost(Config, p.Entity, code))) return;
                var data = new TreeAttribute();
                int i = 0;
                foreach (var s in picked)
                {
                    data["s" + i++] = new ItemstackAttribute(s.TakeOutWhole());
                    s.MarkDirty();
                }
                FuinSeals.Tree(ss.Itemstack, true)["data" + sp] = data;
                FuinSeals.Tree(ss.Itemstack, true).SetString("storeby" + sp, p.PlayerUID);
                FuinSeals.MarkUsed(ss, sp, "store");
                storePages[p.PlayerUID] = (storePages.TryGetValue(p.PlayerUID, out int u) ? u : 0) + 1;
                Burst(p.Entity, null, code, false, 0.6f);
                p.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-store-done", picked.Count));
                Trained(p, code);
            });
        }

        void ReleaseStorage(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.StorageSeal;
            foreach (var slot in FuinSeals.PlayerSlots(player))
            {
                var tree = FuinSeals.Tree(slot.Itemstack, false);
                if (tree == null) continue;
                foreach (int page in FuinSeals.Pages(slot.Itemstack).ToList())
                {
                    if (tree.GetString("use" + page) != "store") continue;
                    if (!FuinSeals.CanRead(e, slot.Itemstack, page, code)) continue;
                    if (slot.Itemstack.Attributes.GetTreeAttribute(BookLockAttr) is ITreeAttribute bl && bl.GetDouble("until") > Now && bl.GetString("owner") != player.PlayerUID && bl.GetString("allowed") != player.PlayerUID)
                        continue;   // a Locking Seal on the book protects its storage pages too
                    var data = tree.GetTreeAttribute("data" + page);
                    var stacks = data == null ? new List<ItemStack>() : data.Values.OfType<ItemstackAttribute>().Select(a => (ItemStack)a.GetValue()).Where(s => s != null).ToList();
                    foreach (var s in stacks) s.ResolveBlockOrItem(sapi.World);
                    if (Tier(e, code) >= 3 && stacks.Count > 1)
                    {
                        var s0 = slot; int p0 = page;
                        Ask(player, new FuinPromptPacket
                        {
                            Kind = "release",
                            Max = stacks.Count,
                            Text = Lang.Get("shinobiarts:fuin-release-ask"),
                            Items = stacks.Select(s => s.StackSize + "x " + s.GetName()).ToArray()
                        }, (p, ans) => TakeOut(p, s0, p0, ans.Choice - 2));
                    }
                    else TakeOut(player, slot, page, -1);
                    return;
                }
            }
            player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-release-none"));
        }

        /// <summary>Takes one stored stack (index) or all of them (-1) out of a storage page.</summary>
        void TakeOut(IServerPlayer player, ItemSlot slot, int page, int index)
        {
            var e = player.Entity;
            var tree = FuinSeals.Tree(slot.Itemstack, false);
            var data = tree?.GetTreeAttribute("data" + page);
            if (data == null || tree.GetString("use" + page) != "store") return;
            float cost = Config.StorageReleaseChakraCost;
            if (!Spend(player, cost)) return;
            var keys = data.Select(kv => kv.Key).ToList();
            var take = index < 0 ? keys : keys.Skip(index).Take(1).ToList();
            foreach (var k in take)
            {
                var s = (data[k] as ItemstackAttribute)?.GetValue() as ItemStack;
                data.RemoveAttribute(k);
                if (s == null) continue;
                s.ResolveBlockOrItem(sapi.World);
                if (!player.InventoryManager.TryGiveItemstack(s, true)) sapi.World.SpawnItemEntity(s, e.Pos.XYZ);
            }
            if (!data.Any())
            {
                string painter = tree.GetString("storeby" + page);
                FuinSeals.ClearPage(slot.Itemstack, page);
                if (painter != null && storePages.TryGetValue(painter, out int n)) storePages[painter] = Math.Max(0, n - 1);
            }
            slot.MarkDirty();
            Burst(e, null, FuinSeals.StorageSeal, true, 0.6f);
        }
    }
}
