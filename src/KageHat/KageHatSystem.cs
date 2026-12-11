using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The Kage hat, replacing the five canon Kage hats.
    ///
    /// - Anyone can sew a hat (3 white cloth under 1 cloth of any colour), but it only becomes a Kage hat when a
    ///   village's current Kage sneak + right-clicks it and paints its symbol. That binds it to the Kage and the village
    ///   (serial = ++village.HatSerial; any older hat of the village is retired).
    /// - Only the hat's owner can wear it (character slot check on both sides).
    /// - Re-dye with the hat plus one cloth in the crafting grid; repaint with sneak + right-click.
    /// - New Kage (vote, transfer, admin): the village's design is copied onto a fresh hat for them (now, or when they
    ///   next join). Hats with an older serial vanish from the old Kage's inventories when they next join (or at once,
    ///   if online), and from anyone else who holds one.
    /// </summary>
    public partial class KageHatSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-kagehat";
        const string HarmonyId = "shinobiarts.kagehat";
        static int patchUsers;
        static Harmony harmony;
        static ICoreClientAPI wearCapi;
        static long lastWearError;

        ICoreAPI api;

        public override double ExecuteOrder() => 0.45; // after VillageSystem (0.3) and HeadbandSystem (0.4)

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            api.RegisterItemClass("ShinobiKageHat", typeof(ItemKageHat));
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<KageHatOpenPaintPacket>()
                .RegisterMessageType<KageHatPaintSubmitPacket>();
            PatchWear(api);
        }

        public override void Dispose()
        {
            if (harmony != null && --patchUsers <= 0)
            {
                harmony.UnpatchAll(HarmonyId);
                harmony = null;
                patchUsers = 0;
            }
            DisposeClient();
            base.Dispose();
        }

        // ================= Who may wear it (both sides) =================

        void PatchWear(ICoreAPI api)
        {
            patchUsers++;
            if (harmony != null) return;
            try
            {
                harmony = new Harmony(HarmonyId);
                var t = typeof(ItemSlotCharacter);
                var canHold = t.GetMethod("CanHold", new[] { typeof(ItemSlot) });
                var canTake = t.GetMethod("CanTakeFrom", new[] { typeof(ItemSlot), typeof(EnumMergePriority) });
                if (canHold != null) harmony.Patch(canHold, postfix: new HarmonyMethod(typeof(KageHatSystem), nameof(CanHoldPostfix)));
                if (canTake != null) harmony.Patch(canTake, postfix: new HarmonyMethod(typeof(KageHatSystem), nameof(CanTakeFromPostfix)));
                if (canHold == null || canTake == null) api.Logger.Warning("[shinobiarts] Kage hat: character slot checks not found; anyone could wear a Kage hat.");
            }
            catch (Exception e)
            {
                api.Logger.Error("[shinobiarts] Kage hat: could not patch character slots: {0}", e);
            }
        }

        public static void CanHoldPostfix(ItemSlot __instance, ItemSlot itemstackFromSourceSlot, ref bool __result)
        {
            if (__result && !MayWear(__instance, itemstackFromSourceSlot?.Itemstack)) __result = false;
        }

        public static void CanTakeFromPostfix(ItemSlot __instance, ItemSlot sourceSlot, ref bool __result)
        {
            if (__result && !MayWear(__instance, sourceSlot?.Itemstack)) __result = false;
        }

        /// <summary>A Kage hat goes on a player only if it is bound to that player. Other gear holders (stands) are not limited.</summary>
        static bool MayWear(ItemSlot target, ItemStack stack)
        {
            try
            {
                if (!ItemKageHat.IsKageHat(stack)) return true;
                var player = (target?.Inventory as InventoryBasePlayer)?.Player;
                if (player == null) return true;
                if (ItemKageHat.IsBound(stack) && ItemKageHat.OwnerOf(stack) == player.PlayerUID) return true;
                var capi = wearCapi;
                if (capi != null && player.PlayerUID == capi.World.Player?.PlayerUID)
                {
                    long now = Environment.TickCount64;
                    if (now - lastWearError > 2000)
                    {
                        lastWearError = now;
                        capi.TriggerIngameError(null, "kagehat-notyours", ItemKageHat.IsBound(stack)
                            ? $"Only {stack.Attributes.GetString(ItemKageHat.AttrOwnerName) ?? "its Kage"} may wear this Kage hat."
                            : "A Kage hat must be claimed by a Kage first (sneak + right-click it in hand).");
                    }
                }
                return false;
            }
            catch { return true; }
        }

        // ================= Server =================

        ICoreServerAPI sapi;
        IServerNetworkChannel serverChannel;
        VillageSystem villages;
        HeadbandSystem headbands;

        static readonly Regex CanonHat = new Regex(@"^kagehat-(hokage|kazekage|mizukage|raikage|tsuchikage)$");
        static readonly Dictionary<string, string> CanonColor = new()
        {
            ["hokage"] = "red",
            ["kazekage"] = "green",
            ["mizukage"] = "blue",
            ["raikage"] = "yellow",
            ["tsuchikage"] = "brown"
        };

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            villages = api.ModLoader.GetModSystem<VillageSystem>();
            headbands = api.ModLoader.GetModSystem<HeadbandSystem>();
            serverChannel = api.Network.GetChannel(ChannelName);
            serverChannel.SetMessageHandler<KageHatPaintSubmitPacket>(OnPaintSubmit);
            if (villages != null) villages.LeaderChanged += OnLeaderChanged;
            api.Event.PlayerNowPlaying += p =>
            {
                try { CheckPlayer(p, joined: true); }
                catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Kage hat join check failed for {0}: {1}", p?.PlayerName, e.Message); }
            };
            api.Event.RegisterGameTickListener(_ =>
            {
                foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
                {
                    if (p.ConnectionState != EnumClientState.Playing) continue;
                    try { CheckPlayer(p, joined: false); } catch { }
                }
            }, 10000);
            RegisterCommands(api);
        }

        Item HatItem => sapi.World.GetItem(new AssetLocation("shinobiarts", "kagehat"));

        static void Tell(IServerPlayer p, string msg) => p?.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        static void Error(IServerPlayer p, string msg) => p?.SendIngameError("kagehat", msg);

        Village HatVillage(ItemStack s) => villages?.GetVillageById(s.Attributes.GetInt(ItemKageHat.AttrVillage));

        /// <summary>True if this bound hat is its village's current one.</summary>
        bool IsCurrent(ItemStack s, out Village v)
        {
            v = HatVillage(s);
            return v != null && v.HatSerial != 0 && s.Attributes.GetInt(ItemKageHat.AttrSerial) == v.HatSerial;
        }

        // ---------- paint ----------

        public void ServerOpenPaint(IServerPlayer p, ItemSlot slot)
        {
            var s = slot?.Itemstack;
            if (!ItemKageHat.IsKageHat(s)) return;
            var v = villages?.GetVillageOf(p.PlayerUID);
            if (v == null || v.LeaderUid != p.PlayerUID) { Error(p, "Only the Kage of a hidden village can claim and paint a Kage hat."); return; }
            bool claim = !ItemKageHat.IsBound(s);
            if (!claim)
            {
                if (s.Attributes.GetInt(ItemKageHat.AttrVillage) != v.Id || ItemKageHat.OwnerOf(s) != p.PlayerUID) { Error(p, "This Kage hat belongs to someone else."); return; }
                if (!IsCurrent(s, out _)) { Error(p, "This hat was retired. Sew a new one and claim it."); return; }
            }
            var start = ItemKageHat.MaskOf(s);
            if (start == null && v.HatMask != null) { try { start = KageHatArt.Clean(Convert.FromBase64String(v.HatMask)); } catch { } }
            serverChannel.SendPacket(new KageHatOpenPaintPacket
            {
                VillageId = v.Id,
                VillageName = v.Name,
                Color = ItemKageHat.ColorOf(s),
                StartMask = start,
                EmblemMask = headbands?.CurrentMask(v.Id),
                Claim = claim,
                ReplacesOld = claim && v.HatSerial != 0
            }, p);
        }

        void OnPaintSubmit(IServerPlayer p, KageHatPaintSubmitPacket pk)
        {
            var slot = p.InventoryManager?.ActiveHotbarSlot;
            var s = slot?.Itemstack;
            if (!ItemKageHat.IsKageHat(s)) { Error(p, "Hold the Kage hat in your hand to paint it."); return; }
            var v = villages?.GetVillageOf(p.PlayerUID);
            if (v == null || v.LeaderUid != p.PlayerUID) { Error(p, "Only the Kage can paint the Kage hat."); return; }
            var mask = KageHatArt.Clean(pk?.Mask);
            if (ItemKageHat.IsBound(s))
            {
                if (s.Attributes.GetInt(ItemKageHat.AttrVillage) != v.Id || ItemKageHat.OwnerOf(s) != p.PlayerUID || !IsCurrent(s, out _))
                { Error(p, "This hat can't be painted any more."); return; }
                s.Attributes.SetBytes(ItemKageHat.AttrMask, mask);
                SaveDesign(v, s);
                slot.MarkDirty();
                Tell(p, "You repaint the symbol on your Kage hat.");
                return;
            }
            // claim: this hat becomes the village's Kage hat; older ones retire
            bool hadOld = v.HatSerial != 0;
            v.HatSerial++;
            v.HatOwnerUid = p.PlayerUID;
            v.HatPending = false;
            s.Attributes.SetBytes(ItemKageHat.AttrMask, mask);
            Bind(s, v, p);
            SaveDesign(v, s);
            slot.MarkDirty();
            Tell(p, hadOld
                ? $"This is now the Kage hat of {v.Name}. Any older Kage hat of {v.Name} is retired."
                : $"You are the first Kage of {v.Name} to wear the hat. It is yours alone; it passes to the next Kage when you step down.");
            sapi.Logger.Notification("[shinobiarts] Kage hat: {0} claimed hat #{1} of {2}.", p.PlayerName, v.HatSerial, v.Name);
            SweepOnline();
        }

        void Bind(ItemStack s, Village v, IPlayer owner)
        {
            s.Attributes.SetInt(ItemKageHat.AttrVillage, v.Id);
            s.Attributes.SetInt(ItemKageHat.AttrSerial, v.HatSerial);
            s.Attributes.SetString(ItemKageHat.AttrOwner, owner?.PlayerUID ?? v.LeaderUid);
            s.Attributes.SetString(ItemKageHat.AttrOwnerName, owner?.PlayerName ?? v.LeaderName);
            s.Attributes.SetString(ItemKageHat.AttrVName, v.Name);
        }

        void SaveDesign(Village v, ItemStack s)
        {
            v.HatColor = ItemKageHat.ColorOf(s);
            var m = ItemKageHat.MaskOf(s);
            v.HatMask = m == null ? null : Convert.ToBase64String(m);
        }

        /// <summary>Called from crafting when a hat was re-dyed (server).</summary>
        public void OnHatDyed(ItemStack s)
        {
            if (ItemKageHat.IsBound(s) && IsCurrent(s, out var v)) v.HatColor = ItemKageHat.ColorOf(s);
        }

        /// <summary>A fresh hat carrying the village's saved design, bound to its current Kage.</summary>
        ItemStack MakeVillageHat(Village v, IPlayer owner)
        {
            var item = HatItem;
            if (item == null) return null;
            var s = new ItemStack(item);
            s.Attributes.SetString(ItemKageHat.AttrColor, KageHatArt.IsColor(v.HatColor) ? v.HatColor : KageHatArt.DefaultColor);
            if (v.HatMask != null)
            {
                try { s.Attributes.SetBytes(ItemKageHat.AttrMask, KageHatArt.Clean(Convert.FromBase64String(v.HatMask))); } catch { }
            }
            Bind(s, v, owner);
            return s;
        }

        void Give(IServerPlayer p, ItemStack s)
        {
            if (!p.InventoryManager.TryGiveItemstack(s, true))
                sapi.World.SpawnItemEntity(s, p.Entity.Pos.XYZ);
        }

        // ---------- succession ----------

        void OnLeaderChanged(Village v, string oldUid)
        {
            if (v.HatSerial == 0) return; // the village never had a hat: the new Kage makes the first one
            v.HatSerial++;
            v.HatOwnerUid = v.LeaderUid;
            v.HatPending = true;
            var newKage = sapi.World.PlayerByUid(v.LeaderUid) as IServerPlayer;
            if (newKage?.ConnectionState == EnumClientState.Playing) GivePending(newKage, v);
            sapi.Logger.Notification("[shinobiarts] Kage hat: {0} has a new Kage; hat #{1} {2}.", v.Name, v.HatSerial, v.HatPending ? "waits for them" : "given");
            SweepOnline();
        }

        void GivePending(IServerPlayer p, Village v)
        {
            if (!v.HatPending || v.LeaderUid != p.PlayerUID) return;
            var s = MakeVillageHat(v, p);
            if (s == null) return;
            Give(p, s);
            v.HatPending = false;
            Tell(p, $"As Kage of {v.Name} you receive the Kage hat. Only you may wear it.");
        }

        // ---------- checks ----------

        void SweepOnline()
        {
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
            {
                if (p.ConnectionState != EnumClientState.Playing) continue;
                try { CheckPlayer(p, joined: false); } catch { }
            }
        }

        /// <summary>
        /// Removes retired Kage hats (older serial, or the village is gone) from a player's inventories, turns old
        /// canon hats into unclaimed hats of the same colour, and hands a waiting hat to a new Kage. Returns stacks changed.
        /// </summary>
        public int CheckPlayer(IServerPlayer p, bool joined)
        {
            int removed = 0, converted = 0;
            var item = HatItem;
            var invs = p?.InventoryManager?.Inventories;
            if (invs == null) return 0;
            foreach (var inv in invs.Values)
            {
                if (inv == null || inv.ClassName == "creative") continue;
                int count;
                try { count = inv.Count; } catch { continue; }
                for (int i = 0; i < count; i++)
                {
                    ItemSlot slot;
                    try { slot = inv[i]; } catch { continue; }
                    var s = slot?.Itemstack;
                    var coll = s?.Collectible;
                    if (coll == null) continue;
                    if (coll is ItemKageHat)
                    {
                        if (!ItemKageHat.IsBound(s) || IsCurrent(s, out _)) continue;
                        slot.Itemstack = null;
                        slot.MarkDirty();
                        removed++;
                        continue;
                    }
                    if (item != null && coll.Code?.Domain == "shinobiarts")
                    {
                        var m = CanonHat.Match(coll.Code.Path);
                        if (!m.Success) continue;
                        var ns = new ItemStack(item, Math.Max(1, s.StackSize));
                        ns.Attributes.SetString(ItemKageHat.AttrColor, CanonColor[m.Groups[1].Value]);
                        slot.Itemstack = ns;
                        slot.MarkDirty();
                        converted++;
                    }
                }
            }
            if (removed > 0) Tell(p, removed == 1 ? "Your old Kage hat has been passed on: it belongs to the village's current Kage now." : $"{removed} retired Kage hats were removed from your inventory.");
            if (converted > 0)
            {
                Tell(p, "The old canon Kage hats are gone. Yours became an unclaimed Kage hat of the same colour; a Kage sneak + right-clicks it to claim it and paint its symbol.");
                sapi.Logger.Notification("[shinobiarts] Turned {0} old canon Kage hat(s) of {1} into unclaimed Kage hats.", converted, p.PlayerName);
            }
            if (removed > 0) sapi.Logger.Notification("[shinobiarts] Removed {0} retired Kage hat(s) from {1}.", removed, p.PlayerName);
            var v = villages?.GetVillageOf(p.PlayerUID);
            if (v != null && v.LeaderUid == p.PlayerUID && v.HatPending) GivePending(p, v);
            return removed + converted;
        }
    }
}
