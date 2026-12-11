using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Teiryoku no In (Energy Anchor Seal, ND20 p.126) on one weapon or one piece of armor/clothing.</summary>
    public static class Teiryoku
    {
        public const string PlayerAttr = "shinobiarts:teiryoku";
        static readonly int[] Caps = { 6, 8, 11, 13, 16, 18 };
        public static int Cap(int tier) => Caps[Math.Clamp(tier, 0, 5)];

        public static ITreeAttribute SealOf(ItemStack s)
        {
            var t = BodySeals.ItemSeal(s);
            return t?.GetString("code") == FuinSeals.EnergyAnchor ? t : null;
        }

        /// <summary>Damage multiplier for a hit made with the attacker's held weapon (TaijutsuSystem.DamagePrefix).</summary>
        public static float DamageMul(Entity attacker)
        {
            var s = (attacker as EntityAgent)?.RightHandItemSlot?.Itemstack;
            var t = SealOf(s);
            if (t == null) return 1f;
            return Math.Max(0.1f, 1f - 0.03f * t.GetFloat("chakra"));
        }

        /// <summary>Server: walk speed penalty from sealed worn gear, and clears seals that a newer cast replaced.</summary>
        public static void Refresh(EntityPlayer e)
        {
            if (e?.Player?.InventoryManager == null) return;
            string current = e.WatchedAttributes.GetString(PlayerAttr);
            float worn = 0f;
            var mgr = e.Player.InventoryManager;
            foreach (var slot in FuinSeals.PlayerSlots(e.Player).Concat(Worn(mgr)))
            {
                var t = SealOf(slot.Itemstack);
                if (t == null) continue;
                if (t.GetString("byuid") == e.PlayerUID && t.GetString("id") != current)
                {
                    // replaced by a newer Energy Anchor of the same caster: the old one is gone
                    slot.Itemstack.Attributes.RemoveAttribute(BodySeals.ItemAttr);
                    slot.MarkDirty();
                }
            }
            var wornInv = mgr.GetOwnInventory(GlobalConstants.characterInvClassName);
            foreach (var slot in Worn(mgr))
            {
                var t = SealOf(slot.Itemstack);
                // ND20 p.408: only one sealed item per item slot works
                if (t != null && BodySeals.WornSealActive(wornInv, slot)) worn += t.GetFloat("chakra");
            }
            if (worn > 0) e.Stats.Set("walkspeed", "shinobiarts-teiryoku", -Math.Min(0.6f, 0.01f * worn), true);
            else e.Stats.Remove("walkspeed", "shinobiarts-teiryoku");
        }

        public static IEnumerable<ItemSlot> Worn(IPlayerInventoryManager mgr)
        {
            var inv = mgr.GetOwnInventory(GlobalConstants.characterInvClassName);
            if (inv == null) yield break;
            for (int i = 0; i < inv.Count; i++) if (inv[i]?.Itemstack != null) yield return inv[i];
        }
    }

    public partial class FuinjutsuSystem
    {
        // ---------------- Suihadō (Way of Flowing Water) ----------------

        void CastFlowingWater(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            const string code = FuinSeals.FlowingWater;
            int tier = Tier(e, code);
            float cost = Cost(Config, e, code);
            var friend = tier >= 3 ? LookedPlayer(e, packet, 3f) : null;
            EntityPlayer target = friend ?? e;
            if (!HasChakra(player, cost) || !FindSeal(player, code, out _, out _)) return;
            bool has = BodySeals.Count(target, code) > 0;
            if (!has && BodySeals.FreeSlot(target, "back") == null) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-noslot", target.Player?.PlayerName)); return; }
            int max = Math.Clamp(tier + 1, 1, 6);
            Ask(player, new FuinPromptPacket
            {
                Kind = "intensity",
                Max = max,
                Text = Lang.Get(friend != null ? "shinobiarts:fuin-suihadou-ask-friend" : "shinobiarts:fuin-suihadou-ask", friend?.Player?.PlayerName)
            }, (p, ans) =>
            {
                int n = Math.Clamp(ans.Choice, 1, max);
                if (friend == null) { ApplyFlowingWater(p, p.Entity, n); return; }
                var fp = friend.Player as IServerPlayer;
                if (fp == null) return;
                Ask(fp, new FuinPromptPacket
                {
                    Kind = "consent",
                    Max = 1,
                    Text = Lang.Get("shinobiarts:fuin-suihadou-consent", p.PlayerName, n,
                        Math.Round(BodySeals.SuihadouXp(n) * 100), Math.Round(BodySeals.SuihadouSpeed(n) * 100), Math.Round(BodySeals.SuihadouChakra(n) * 100))
                }, (fp2, ok) =>
                {
                    if (p.Entity == null || p.Entity.Pos.SquareDistanceTo(fp2.Entity.Pos.XYZ) > 25) { p.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-toofar")); return; }
                    ApplyFlowingWater(p, fp2.Entity, n);
                });
            });
        }

        void ApplyFlowingWater(IServerPlayer caster, EntityPlayer target, int n)
        {
            const string code = FuinSeals.FlowingWater;
            var e = caster.Entity;
            float cost = Cost(Config, e, code);
            if (!HasChakra(caster, cost) || !FindSeal(caster, code, out var slot, out int page)) return;
            var existing = BodySeals.All(target).FirstOrDefault(x => x.Seal.GetString("code") == code).Slot;
            string where = existing ?? BodySeals.FreeSlot(target, "back");
            if (where == null) { caster.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-noslot", target.Player?.PlayerName)); return; }
            if (!Spend(caster, cost)) return;
            UseSeal(slot, page);
            BodySeals.Place(target, where, code, e, 0, n);
            Burst(e, null, code, false, 0.7f);
            caster.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-suihadou-done", n, Lang.Get("shinobiarts:sealslot-" + where)));
            Trained(caster, code);
        }

        // ---------------- Teiryoku no In (Energy Anchor Seal) ----------------

        static bool IsGear(ItemStack s)
        {
            if (s?.Collectible == null) return false;
            if (s.Collectible.Tool != null) return true;
            if (s.Collectible.Attributes?["attachableToEntity"].Exists == true || s.Collectible.Attributes?["wearableAttachment"].Exists == true) return true;
            if (s.Collectible.Attributes?["clothescategory"].Exists == true) return true;
            return s.Collectible.Code?.Path?.Contains("armor") == true || s.Collectible.Code?.Path?.Contains("clothes") == true;
        }

        void CastEnergyAnchor(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.EnergyAnchor;
            var slot = player.InventoryManager.ActiveHotbarSlot;
            var stack = slot?.Itemstack;
            bool sneak = e.Controls.Sneak || (e.ServerControls?.Sneak ?? false);
            var seal = Teiryoku.SealOf(stack);
            // Sneak-cast on your sealed item: release it, getting back 1 chakra for every 2 stored.
            if (sneak && seal != null)
            {
                float back = (float)Math.Floor(seal.GetFloat("chakra") / 2f);
                stack.Attributes.RemoveAttribute(BodySeals.ItemAttr);
                slot.MarkDirty();
                if (seal.GetString("byuid") == player.PlayerUID) e.WatchedAttributes.RemoveAttribute(Teiryoku.PlayerAttr);
                if (back > 0) chakra.Restore(e, back);
                Burst(e, null, code, true, 0.6f);
                player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-teiryoku-released", back));
                Teiryoku.Refresh(e);
                return;
            }
            if (stack == null || !IsGear(stack) || stack.StackSize > 1) { player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-teiryoku-target")); return; }
            if (BodySeals.ItemSeal(stack) != null && seal == null) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-itemslot-taken")); return; }
            int cap = Teiryoku.Cap(Tier(e, code));
            float stored = seal?.GetFloat("chakra") ?? 0f;
            float pour = Math.Max(0, cap - stored);
            if (pour <= 0) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-teiryoku-full", cap)); return; }
            float cost = Cost(Config, e, code) + pour;
            bool topUp = seal != null && seal.GetString("byuid") == player.PlayerUID;
            ItemSlot sealSlot = null; int sealPage = -1;
            if (!HasChakra(player, cost)) return;
            if (!topUp && !FindSeal(player, code, out sealSlot, out sealPage)) return;   // adding chakra needs no new seal (ND20)
            if (!Spend(player, cost)) return;
            UseSeal(sealSlot, sealPage);
            if (!topUp)
            {
                // Casting on a new item ends the old seal and refunds it (1 for every 2 stored).
                float oldStored = e.WatchedAttributes.GetFloat(Teiryoku.PlayerAttr + "-chakra");
                if (e.WatchedAttributes.HasAttribute(Teiryoku.PlayerAttr) && oldStored > 0) chakra.Restore(e, (float)Math.Floor(oldStored / 2f));
                string id = Guid.NewGuid().ToString("N").Substring(0, 12);
                var t = new TreeAttribute();
                t.SetString("code", code);
                t.SetString("by", player.PlayerName);
                t.SetString("byuid", player.PlayerUID);
                t.SetString("id", id);
                t.SetFloat("chakra", cap);
                stack.Attributes[BodySeals.ItemAttr] = t;
                e.WatchedAttributes.SetString(Teiryoku.PlayerAttr, id);
            }
            else seal.SetFloat("chakra", cap);
            e.WatchedAttributes.SetFloat(Teiryoku.PlayerAttr + "-chakra", cap);
            slot.MarkDirty();
            Burst(e, null, code, false, 0.6f);
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-teiryoku-done", cap));
            Teiryoku.Refresh(e);
            Trained(player, code);
        }

        // ---------------- Tsuyome no In (Strengthening Seal) ----------------

        public static int StrengthSide(int tier) => 3 + 2 * tier;
        public static double StrengthDays(int tier) => 1 + tier;
        public static float StrengthMul(int tier) => 2f + 0.4f * tier;

        void CastStrengthen(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            const string code = FuinSeals.Strengthening;
            int tier = Tier(e, code);
            var bs = LookedBlock(e, packet, 4.5f);
            if (bs == null) { player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-tsuyome-target")); return; }
            float cost = Cost(Config, e, code);
            if (!HasChakra(player, cost) || !FindSeal(player, code, out var slot, out int page)) return;
            if (!Spend(player, cost)) return;
            UseSeal(slot, page);
            int half = StrengthSide(tier) / 2;
            var n = bs.Face.Normali;
            // the two axes that lie in the face
            Vec3i a = n.X != 0 ? new Vec3i(0, 1, 0) : new Vec3i(1, 0, 0);
            Vec3i b = n.Z != 0 ? new Vec3i(0, 1, 0) : n.Y != 0 ? new Vec3i(0, 0, 1) : new Vec3i(0, 0, 1);
            double until = Now + StrengthDays(tier) * 24;
            float mul = StrengthMul(tier);
            var ba = sapi.World.BlockAccessor;
            int count = 0;
            for (int i = -half; i <= half; i++)
                for (int j = -half; j <= half; j++)
                {
                    var p = bs.Position.AddCopy(a.X * i + b.X * j, a.Y * i + b.Y * j, a.Z * i + b.Z * j);
                    var blk = ba.GetBlock(p);
                    if (blk == null || blk.Id == 0 || blk.Replaceable >= 6000) continue;
                    if (strong.TryGetValue(p, out var old) && old.Until > Now)
                    {
                        // From Expert a second seal stacks on the same spot (two at most).
                        if (tier >= 4 && old.Count < 2) { old.Mul *= mul; old.Count = 2; old.Until = Math.Max(old.Until, until); }
                        else { old.Mul = Math.Max(old.Mul, mul); old.Until = Math.Max(old.Until, until); }
                    }
                    else strong[p.Copy()] = new StrengthData { X = p.X, Y = p.Y, Z = p.Z, Mul = mul, Count = 1, Until = until, Owner = player.PlayerUID };
                    count++;
                }
            SyncStrong(null);
            Burst(e, bs, code, false, Math.Min(4f, StrengthSide(tier) / 2.5f));
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-tsuyome-done", count, StrengthDays(tier)));
            Trained(player, code);
        }

        void SyncStrong(IServerPlayer to)
        {
            var list = strong.Values.ToList();
            var pk = new TsuyomeSyncPacket
            {
                Xyz = list.SelectMany(s => new[] { s.X, s.Y, s.Z }).ToArray(),
                Mul = list.Select(s => s.Mul).ToArray()
            };
            var ch = sapi.Network.GetChannel(ChannelName);
            if (to != null) ch.SendPacket(pk, to);
            else ch.BroadcastPacket(pk);
        }
    }
}
