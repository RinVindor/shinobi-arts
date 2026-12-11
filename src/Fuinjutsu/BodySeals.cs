using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cairo;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Seal slots (ND20 p.120 seal slots, p.408 sealed items). A body has six slots: Forehead, Neck, Chest,
    /// Back, Arms, Legs, kept in the WatchedAttribute <see cref="AttrKey"/> (one sub-tree per slot: code, by, byuid,
    /// until = total in-game hours or 0 for no end, lvl). Items carry their own seal in the stack tree
    /// <see cref="ItemAttr"/> and use no body slot.
    /// </summary>
    public static class BodySeals
    {
        public const string AttrKey = "shinobiarts:bodyseals";
        public const string ItemAttr = "saItemSeal";
        public static readonly string[] Slots = { "forehead", "neck", "chest", "back", "arms", "legs" };

        public static ITreeAttribute Tree(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey);

        public static ITreeAttribute Get(Entity e, string slot) => Tree(e)?.GetTreeAttribute(slot);

        public static IEnumerable<(string Slot, ITreeAttribute Seal)> All(Entity e)
        {
            var t = Tree(e);
            if (t == null) yield break;
            foreach (var s in Slots)
            {
                var st = t.GetTreeAttribute(s);
                if (st != null) yield return (s, st);
            }
        }

        public static string FreeSlot(Entity e, params string[] preferred)
        {
            var t = Tree(e);
            foreach (var s in preferred.Concat(Slots))
                if (t?.GetTreeAttribute(s) == null) return s;
            return null;
        }

        public static void Place(Entity e, string slot, string code, Entity by, double untilHours, int lvl)
        {
            var t = Tree(e);
            if (t == null) { t = new TreeAttribute(); e.WatchedAttributes[AttrKey] = t; }
            var st = new TreeAttribute();
            st.SetString("code", code);
            st.SetString("by", (by as EntityPlayer)?.Player?.PlayerName ?? by?.GetName() ?? "?");
            st.SetString("byuid", (by as EntityPlayer)?.PlayerUID ?? "");
            st.SetDouble("until", untilHours);
            st.SetInt("lvl", lvl);
            t[slot] = st;
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            ApplyEffects(e);
        }

        public static void Remove(Entity e, string slot)
        {
            var t = Tree(e);
            if (t == null || !t.HasAttribute(slot)) return;
            t.RemoveAttribute(slot);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            ApplyEffects(e);
        }

        public static int Count(Entity e, string code) => All(e).Count(x => x.Seal.GetString("code") == code);

        // ---------------- Suihadō numbers (design doc: intensity 1 = +10% XP, -5% speed, -5% max chakra; +5/-3/-3 per step) ----------------

        public static float SuihadouXp(int n) => n <= 0 ? 0f : 0.10f + 0.05f * (n - 1);
        public static float SuihadouSpeed(int n) => n <= 0 ? 0f : 0.05f + 0.03f * (n - 1);
        public static float SuihadouChakra(int n) => n <= 0 ? 0f : 0.05f + 0.03f * (n - 1);

        static int SuihadouLevel(Entity e) => All(e).Where(x => x.Seal.GetString("code") == FuinSeals.FlowingWater).Select(x => x.Seal.GetInt("lvl")).DefaultIfEmpty(0).Max();

        /// <summary>Skill XP multiplier from body seals (SkillSystem.AddXp).</summary>
        public static float XpMul(Entity e) => 1f + SuihadouXp(SuihadouLevel(e));

        /// <summary>Server: re-applies stat effects of the seals on a body (after a change and on join).</summary>
        public static void ApplyEffects(Entity e)
        {
            if (e?.World?.Side != EnumAppSide.Server) return;
            int n = SuihadouLevel(e);
            if (e is EntityAgent ea)
            {
                if (n > 0) ea.Stats.Set("walkspeed", "shinobiarts-suihadou", -SuihadouSpeed(n), true);
                else ea.Stats.Remove("walkspeed", "shinobiarts-suihadou");
            }
            ChakraSystem.SetMaxPenalty(e, SuihadouChakra(n));
        }

        // ---------------- item seals ----------------

        public static ITreeAttribute ItemSeal(ItemStack s) => s?.Attributes.GetTreeAttribute(ItemAttr);

        // ---------------- item slots (ND20 Redux v1.30 p.408, Item Slots) ----------------
        // One chest, back, feet, waist, wrist, head and neck item, plus two ear or finger items. Each worn slot of the
        // game's character inventory (index = EnumCharacterDressType) belongs to one of them; when two worn items share
        // a slot, only the first sealed one in this order works (outer layer first). Vanilla has no ring or earring
        // slots, so the two ear/finger slots stay empty for now. A pair (boots, gloves) is one item in the game, so the
        // "whole set must be worn" rule is always met.
        public static readonly string[] ItemSlots = { "head", "neck", "chest", "back", "wrist", "waist", "legs", "feet", "ring1", "ring2" };

        static readonly Dictionary<string, int[]> dressBySlot = new()
        {
            ["head"] = new[] { 12, 0, 8 },     // ArmorHead, Head, Face (forehead protector, glasses, masks)
            ["neck"] = new[] { 6, 7 },         // Neck, Emblem
            ["chest"] = new[] { 13, 2 },       // ArmorBody, UpperBody (armor, shirt, vest)
            ["back"] = new[] { 11, 1 },        // UpperBodyOver, Shoulder (coat, cape, mantle)
            ["wrist"] = new[] { 5, 10 },       // Hand, Arm (gloves, bracers)
            ["waist"] = new[] { 9 },           // Waist (belt, sash)
            ["legs"] = new[] { 14, 3 },        // ArmorLegs, LowerBody (leg armor, trousers): the game's own slot, not in ND20
            ["feet"] = new[] { 4 },            // Foot (shoes, sandals)
            ["ring1"] = Array.Empty<int>(),
            ["ring2"] = Array.Empty<int>(),
        };

        /// <summary>The ND20 item slot of a character inventory index, or null.</summary>
        public static string ItemSlotOf(int dressIndex)
        {
            foreach (var kv in dressBySlot) if (Array.IndexOf(kv.Value, dressIndex) >= 0) return kv.Key;
            return null;
        }

        /// <summary>Per ND20 item slot: the worn items in it (outer first) and which one's seal works.</summary>
        public static Dictionary<string, (List<ItemSlot> Items, ItemSlot Active)> WornBySlot(IInventory worn)
        {
            var result = new Dictionary<string, (List<ItemSlot>, ItemSlot)>();
            foreach (var s in ItemSlots)
            {
                var items = new List<ItemSlot>();
                ItemSlot active = null;
                foreach (int i in dressBySlot[s])
                {
                    if (worn == null || i >= worn.Count || worn[i]?.Itemstack == null) continue;
                    items.Add(worn[i]);
                    if (active == null && ItemSeal(worn[i].Itemstack) != null) active = worn[i];
                }
                result[s] = (items, active);
            }
            return result;
        }

        /// <summary>Is this worn item's seal the working one in its ND20 slot?</summary>
        public static bool WornSealActive(IInventory worn, ItemSlot slot)
        {
            if (worn == null || slot == null) return true;
            int idx = -1;
            for (int i = 0; i < worn.Count; i++) if (worn[i] == slot) { idx = i; break; }
            string cat = idx < 0 ? null : ItemSlotOf(idx);
            if (cat == null) return true;
            return WornBySlot(worn)[cat].Active == slot;
        }

        public static string Describe(ITreeAttribute seal, IWorldAccessor world)
        {
            string code = seal.GetString("code");
            var d = FuinSeals.Get(code);
            string name = d != null ? d.Romaji : code;
            var sb = new StringBuilder(name);
            if (code == FuinSeals.FlowingWater) sb.Append(" ").Append(Lang.Get("shinobiarts:sealtab-intensity", seal.GetInt("lvl")));
            if (code == FuinSeals.EnergyAnchor) sb.Append(" ").Append(Lang.Get("shinobiarts:sealtab-chakra", seal.GetFloat("chakra").ToString("0.#")));
            double until = seal.GetDouble("until");
            if (until > 0 && world != null)
            {
                double left = until - world.Calendar.TotalHours;
                sb.Append(", ").Append(left > 48 ? Lang.Get("shinobiarts:sealtab-days", (left / 24).ToString("0.#")) : Lang.Get("shinobiarts:sealtab-hours", Math.Max(0, left).ToString("0.#")));
            }
            sb.Append(", ").Append(Lang.Get("shinobiarts:sealtab-by", seal.GetString("by")));
            return sb.ToString();
        }
    }

    [ProtoContract]
    public class BodySealRemovePacket { [ProtoMember(1)] public string Slot; }

    /// <summary>Seals tab in the Character window (C), added like the game's Traits tab; and removing your own body seals.</summary>
    public class BodySealSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-bodyseals";
        ICoreClientAPI capi;
        ICoreServerAPI sapi;
        GuiDialogCharacterBase charDlg;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<BodySealRemovePacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<BodySealRemovePacket>(OnRemove);
            api.Event.PlayerJoin += p => BodySeals.ApplyEffects(p.Entity);
            api.Event.RegisterGameTickListener(_ => Expire(), 5000);
        }

        void OnRemove(IServerPlayer player, BodySealRemovePacket p)
        {
            var seal = BodySeals.Get(player.Entity, p.Slot);
            if (seal == null) return;
            // The bearer can take off a training seal any time (Suihadō). Other seals need their own release.
            if (seal.GetString("code") != FuinSeals.FlowingWater) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:sealtab-cantremove")); return; }
            BodySeals.Remove(player.Entity, p.Slot);
        }

        void Expire()
        {
            double now = sapi.World.Calendar.TotalHours;
            foreach (var plr in sapi.World.AllOnlinePlayers)
            {
                var e = plr.Entity;
                foreach (var (slot, seal) in BodySeals.All(e).ToList())
                {
                    double until = seal.GetDouble("until");
                    if (until > 0 && now > until) BodySeals.Remove(e, slot);
                }
            }
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            // The game's Traits tab is added in CharacterSystem.StartClientSide with a fixed DataInt of 1, so it
            // must already be in the list before ours. Adding ours at LevelFinalize, after every mod system's
            // StartClientSide, keeps our handler from taking index 1 (which made the Traits tab open Seals).
            api.Event.LevelFinalize += AddTab;
        }

        void AddTab()
        {
            try
            {
                if (charDlg != null) return;
                charDlg = capi.Gui.LoadedGuis.Find(d => d is GuiDialogCharacterBase) as GuiDialogCharacterBase;
                if (charDlg == null) { capi.Logger.Warning("[shinobiarts] Seals tab not added: no character window found."); return; }
                int index = charDlg.RenderTabHandlers.Count;
                charDlg.Tabs.Add(new GuiTab { Name = Lang.Get("shinobiarts:sealtab-name"), DataInt = index });
                charDlg.RenderTabHandlers.Add(ComposeTab);
            }
            catch (Exception ex) { capi.Logger.Error("[shinobiarts] Seals tab could not be added: {0}", ex); }
        }

        static readonly (string Slot, double X, double Y)[] Doll =
        {
            ("forehead", 0.5, 0.06), ("neck", 0.5, 0.24), ("chest", 0.25, 0.40), ("back", 0.75, 0.40), ("arms", 0.12, 0.62), ("legs", 0.5, 0.86)
        };

        void ComposeTab(GuiComposer compo)
        {
            var e = capi.World.Player.Entity;
            const double W = 385, DollH = 250;
            compo.AddStaticText(Lang.Get("shinobiarts:sealtab-intro"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, 25, W, 20));
            compo.AddDynamicCustomDraw(ElementBounds.Fixed(0, 48, W, DollH), (ctx, surf, b) => DrawDoll(ctx, b, e));
            double y = 48 + DollH + 8;
            var sb = new StringBuilder();
            foreach (var (slot, seal) in BodySeals.All(e))
                sb.AppendLine(Lang.Get("shinobiarts:sealslot-" + slot) + ": " + BodySeals.Describe(seal, capi.World));
            if (sb.Length == 0) sb.AppendLine(Lang.Get("shinobiarts:sealtab-none"));
            // ND20 p.408 item slots: what is worn in each, and its seal
            sb.AppendLine();
            sb.AppendLine(Lang.Get("shinobiarts:sealtab-items"));
            var mgr = capi.World.Player.InventoryManager;
            var wornInv = mgr.GetOwnInventory(GlobalConstants.characterInvClassName);
            foreach (var kv in BodySeals.WornBySlot(wornInv))
            {
                string label = Lang.Get("shinobiarts:itemslot-" + kv.Key) + ": ";
                if (kv.Value.Items.Count == 0) { sb.AppendLine(label + Lang.Get("shinobiarts:sealtab-empty")); continue; }
                var parts = new List<string>();
                foreach (var it in kv.Value.Items)
                {
                    var s = BodySeals.ItemSeal(it.Itemstack);
                    string p = it.Itemstack.GetName();
                    if (s != null) p += " [" + BodySeals.Describe(s, capi.World) + (it == kv.Value.Active ? "" : ", " + Lang.Get("shinobiarts:sealtab-inactive")) + "]";
                    parts.Add(p);
                }
                sb.AppendLine(label + string.Join("; ", parts));
            }
            foreach (var held in new[] { mgr.ActiveHotbarSlot, mgr.OffhandHotbarSlot })
            {
                var s = BodySeals.ItemSeal(held?.Itemstack);
                if (s != null) sb.AppendLine(Lang.Get("shinobiarts:itemslot-held") + ": " + held.Itemstack.GetName() + " [" + BodySeals.Describe(s, capi.World) + "]");
            }
            compo.AddStaticText(sb.ToString(), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, W, 230));
            y += 234;
            double x = 0;
            foreach (var (slot, seal) in BodySeals.All(e))
            {
                if (seal.GetString("code") != FuinSeals.FlowingWater) continue;
                string sl = slot;
                compo.AddSmallButton(Lang.Get("shinobiarts:sealtab-remove", Lang.Get("shinobiarts:sealslot-" + slot)), () =>
                {
                    capi.Network.GetChannel(ChannelName).SendPacket(new BodySealRemovePacket { Slot = sl });
                    return true;
                }, ElementBounds.Fixed(x, y, 185, 26));
                x += 192;
                if (x > W - 100) { x = 0; y += 30; }
            }
        }

        static IEnumerable<ItemSlot> WornAndHeld(IPlayer p)
        {
            var mgr = p.InventoryManager;
            if (mgr.ActiveHotbarSlot?.Itemstack != null) yield return mgr.ActiveHotbarSlot;
            if (mgr.OffhandHotbarSlot?.Itemstack != null) yield return mgr.OffhandHotbarSlot;
            var worn = mgr.GetOwnInventory(GlobalConstants.characterInvClassName);
            if (worn == null) yield break;
            for (int i = 0; i < worn.Count; i++) if (worn[i]?.Itemstack != null) yield return worn[i];
        }

        void DrawDoll(Context ctx, ElementBounds b, Entity e)
        {
            double w = b.InnerWidth, h = b.InnerHeight;
            // silhouette
            ctx.SetSourceRGBA(0.75, 0.68, 0.55, 0.35);
            double cx = w / 2;
            ctx.Arc(cx, h * 0.12, h * 0.08, 0, Math.PI * 2); ctx.Fill();
            ctx.Rectangle(cx - w * 0.09, h * 0.22, w * 0.18, h * 0.38); ctx.Fill();
            ctx.Rectangle(cx - w * 0.16, h * 0.23, w * 0.06, h * 0.32); ctx.Fill();
            ctx.Rectangle(cx + w * 0.10, h * 0.23, w * 0.06, h * 0.32); ctx.Fill();
            ctx.Rectangle(cx - w * 0.085, h * 0.60, w * 0.07, h * 0.36); ctx.Fill();
            ctx.Rectangle(cx + w * 0.015, h * 0.60, w * 0.07, h * 0.36); ctx.Fill();
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            foreach (var (slot, fx, fy) in Doll)
            {
                var seal = BodySeals.Get(e, slot);
                double bw = 108, bh = 34, x = fx * w - bw / 2, y = fy * h - bh / 2;
                x = Math.Clamp(x, 0, w - bw); y = Math.Clamp(y, 0, h - bh);
                ctx.SetSourceRGBA(0.1, 0.08, 0.07, 0.85);
                ctx.Rectangle(x, y, bw, bh); ctx.Fill();
                ctx.SetSourceRGBA(seal != null ? 0.85 : 0.45, seal != null ? 0.25 : 0.4, seal != null ? 0.2 : 0.35, 1);
                ctx.LineWidth = 1.5;
                ctx.Rectangle(x + 0.5, y + 0.5, bw - 1, bh - 1); ctx.Stroke();
                ctx.SetFontSize(GuiElement.scaled(11));
                ctx.SetSourceRGBA(0.8, 0.75, 0.65, 1);
                ctx.MoveTo(x + 5, y + 13); ctx.ShowText(Lang.Get("shinobiarts:sealslot-" + slot));
                ctx.SetSourceRGBA(0.97, 0.94, 0.88, 1);
                ctx.MoveTo(x + 5, y + 28);
                ctx.ShowText(seal == null ? Lang.Get("shinobiarts:sealtab-empty") : (FuinSeals.Get(seal.GetString("code"))?.Romaji ?? seal.GetString("code")));
            }
        }
    }
}
