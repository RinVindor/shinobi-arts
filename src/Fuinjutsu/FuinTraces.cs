using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The three Fūinjutsu that work on chakra traces and signatures.
    ///   Yōso Fūin no Jutsu (Elemental Seal)  ND20 Redux v1.30 p.127, rank 1 (C), unlock 0
    ///   Kaikken no In (Cancellation Seal)    ND20 Redux v1.30 p.124, rank 4 (C), unlock 16
    ///   Misshi (Message Carrier)             ND20 Redux v1.30 p.125, rank 4 (C), unlock 16, Advanced Seal, no hand seals (C, M, S)
    /// What a sealed page holds is kept in the stack's seal tree: use{n} (yoso / kaikken / misshi), info{n} (what a
    /// qualified reader is told) and rec{n} (a record id). Sealed traces and messages themselves stay on the server,
    /// so signatures and message text never reach a client that shouldn't have them.
    /// </summary>
    public partial class FuinjutsuSystem
    {
        public class MessageRecord
        {
            public string Reader, ReaderName, Writer, WriterName, Text;
            public double Until;
        }

        Dictionary<string, List<ChakraTrace>> sealedTraces = new();
        Dictionary<string, MessageRecord> messages = new();
        Dictionary<string, List<string>> alerts = new();

        // ---- numbers per tier (design doc) ----
        public static double ReachHours(int tier) => 2 + 2 * tier;                 // 2 -> 12 in-game hours
        public static float ElementalRange(int tier) => 6f + 1.8f * tier;          // 6 -> 15 blocks
        public static float StudyMul(int tier) => 1f + 0.2f * tier;                // x1 -> x2
        public static float CancelRadius(int tier) => 6f + 1.2f * tier;            // 6 -> 12 blocks
        public static int MessageWords(int tier) => 20 + 8 * tier;                 // 20 -> 60 words
        public static double MessageDays(int tier) => 1 + 1.2 * tier;              // 1 -> 7 days

        static string JutsuName(string code)
        {
            if (string.IsNullOrEmpty(code)) return Lang.Get("shinobiarts:sense-cat-chakra");
            return JutsuCatalog.Get(code)?.DisplayName ?? AbilitySystem.Get(code)?.Name ?? code;
        }

        static string NewRecordId() => Guid.NewGuid().ToString("N").Substring(0, 16);

        static void SetInfo(ItemSlot slot, int page, string use, string info, string rec)
        {
            var t = FuinSeals.Tree(slot.Itemstack, true);
            t.SetString("use" + page, use);
            if (info != null) t.SetString("info" + page, info);
            if (rec != null) t.SetString("rec" + page, rec);
            slot.MarkDirty();
        }

        /// <summary>Test mode needs no painted seal, but the result still needs a page: the first free page of the offhand item.</summary>
        bool PageFor(IServerPlayer player, string code, ref ItemSlot slot, ref int page)
        {
            if (slot != null) return true;
            var off = player.InventoryManager.OffhandHotbarSlot;
            if (off?.Itemstack != null && FuinSeals.CanHoldSeals(off.Itemstack))
            {
                for (int i = 0; i < FuinSeals.PageCount(off.Itemstack); i++)
                {
                    if (FuinSeals.HasPage(off.Itemstack, i)) continue;
                    FuinSeals.SetPage(off.Itemstack, i, FuinSeals.Pack(FuinSeals.Glyph(sapi.World.Seed, code)), player.PlayerUID, Level(player.Entity));
                    slot = off; page = i;
                    return true;
                }
            }
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-err-testpage"));
            return false;
        }

        // ---------------- Yōso Fūin ----------------

        void CastElemental(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            const string code = FuinSeals.ElementalSeal;
            if (e.Controls.Sneak) { ReadCancellation(player); return; }
            var sense = ChakraSenseSystem.Server;
            if (sense == null) return;
            int tier = Tier(e, code);
            var t = sense.TracesNear(e.Pos.XYZ, e.Pos.Dimension, ElementalRange(tier), ReachHours(tier))
                .FirstOrDefault(x => !string.IsNullOrEmpty(x.Element) && x.Uid != null
                    && (AbilitySystem.Get(x.Jutsu)?.Skill ?? JutsuCatalog.Get(x.Jutsu)?.Skill ?? "ninjutsu") == "ninjutsu");
            if (t == null) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-yoso-none", N(ElementalRange(tier)), N(ReachHours(tier)))); return; }
            if (!FindSeal(player, code, out var slot, out int page)) return;
            if (!PageFor(player, code, ref slot, ref page)) return;
            if (!Spend(player, Cost(Config, e, code))) return;

            float hue = tier >= 4 ? sense.Hue(t.Uid) : -1f;
            SetInfo(slot, page, "yoso", string.Join("|", t.Jutsu, t.Element, hue.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), StudyMul(tier).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)), null);
            sense.RemoveTraces(new[] { t });
            SealFxSystem.Send(sapi, e, new Vec3d(t.X, Math.Floor(t.Y - 0.4) + 0.02, t.Z), BlockFacing.UP, code, true, 0.8f);
            Trained(player, code);
            player.SendMessage(GlobalConstants.GeneralChatGroup, Lang.Get("shinobiarts:fuin-yoso-done", JutsuName(t.Jutsu), ChakraSenseSystem.CatName(t.Element)), EnumChatType.Notification);
        }

        /// <summary>Sneak-cast Yōso Fūin: read the traces sealed on a Kaikken page you carry (ND20 p.124: another technique like Yōso Fūin can read and identify them).</summary>
        void ReadCancellation(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.ElementalSeal;
            var sense = ChakraSenseSystem.Server;
            foreach (var s in FuinSeals.PlayerSlots(player))
            {
                if (!FuinSeals.CanHoldSeals(s.Itemstack)) continue;
                var tree = FuinSeals.Tree(s.Itemstack, false);
                foreach (int p in FuinSeals.Pages(s.Itemstack))
                {
                    if (tree.GetString("use" + p) != "kaikken") continue;
                    if (!TestMode.On(e) && Level(e) < FuinSeals.PainterLevel(s.Itemstack, p)) continue;
                    string rec = tree.GetString("rec" + p);
                    if (rec == null || !sealedTraces.TryGetValue(rec, out var list)) continue;
                    if (!Spend(player, Config.ElementalSealReadChakraCost * ProficiencySystem.CostMul(e, code))) return;
                    var lines = new List<string> { Lang.Get("shinobiarts:fuin-yoso-read-header", list.Count) };
                    double now = Now;
                    foreach (var t in list.Take(20))
                    {
                        int band = ChakraSenseSystem.ActivityBand(t.Chakra);
                        string who = sense?.NameFor(player.PlayerUID, t.Uid, band) ?? Lang.Get("shinobiarts:sense-unknown");
                        string elem = string.IsNullOrEmpty(t.Element) ? "" : " (" + ChakraSenseSystem.CatName(t.Element) + ")";
                        lines.Add(Lang.Get("shinobiarts:fuin-yoso-read-line", JutsuName(t.Jutsu) + elem, ChakraSenseSystem.BandNames[band], who));
                    }
                    if (list.Count > 20) lines.Add(Lang.Get("shinobiarts:fuin-yoso-read-more", list.Count - 20));
                    player.SendMessage(GlobalConstants.GeneralChatGroup, string.Join("\n", lines), EnumChatType.Notification);
                    Trained(player, code);
                    return;
                }
            }
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-yoso-noread"));
        }

        /// <summary>Meditating with a Yōso page in your right hand studies the sealed jutsu (like a technique scroll).</summary>
        void TickStudy()
        {
            var learning = sapi.ModLoader.GetModSystem<JutsuLearning>();
            if (learning?.Config == null) return;
            foreach (IServerPlayer sp in sapi.World.AllOnlinePlayers)
            {
                var e = sp.Entity;
                if (e == null || !e.Alive || !ChakraSystem.IsMeditating(e)) continue;
                var stack = e.RightHandItemSlot?.Itemstack;
                if (stack == null || !FuinSeals.CanHoldSeals(stack)) continue;
                var tree = FuinSeals.Tree(stack, false);
                if (tree == null) continue;
                foreach (int p in FuinSeals.Pages(stack))
                {
                    if (tree.GetString("use" + p) != "yoso") continue;
                    string[] parts = (tree.GetString("info" + p) ?? "").Split('|');
                    string jutsu = parts.Length > 0 ? parts[0] : null;
                    var info = JutsuCatalog.Get(jutsu);
                    if (info == null || JutsuLearning.Knows(e, jutsu)) continue;
                    if (learning.ScrollReadBlock(sp, jutsu) is string block) { StudyNote(sp, block); break; }
                    float mul = parts.Length > 3 && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float m) ? m : 1f;
                    float minutes = Math.Max(0.1f, learning.Config.TeachMinutes(info.Rank)) / learning.Config.ScrollSpeed;
                    learning.AddStudy(sp, jutsu, 1f / 60f / minutes * learning.Config.StudySpeedMultiplier * mul, "yoso", Lang.Get("shinobiarts:fuin-yoso-studyhow"));
                    break;
                }
            }
        }

        readonly Dictionary<string, long> studyNoteMs = new();
        void StudyNote(IServerPlayer sp, string msg)
        {
            long now = sapi.World.ElapsedMilliseconds;
            if (studyNoteMs.TryGetValue(sp.PlayerUID, out long last) && now - last < 30000) return;
            studyNoteMs[sp.PlayerUID] = now;
            sp.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        }

        // ---------------- Kaikken no In ----------------

        void CastCancellation(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.Cancellation;
            var sense = ChakraSenseSystem.Server;
            if (sense == null) return;
            int tier = Tier(e, code);
            var found = sense.TracesNear(e.Pos.XYZ, e.Pos.Dimension, CancelRadius(tier), ReachHours(tier));
            if (found.Count == 0) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kaikken-none", N(CancelRadius(tier)), N(ReachHours(tier)))); return; }
            if (!FindSeal(player, code, out var slot, out int page)) return;
            if (!PageFor(player, code, ref slot, ref page)) return;
            if (!Spend(player, Cost(Config, e, code))) return;

            string rec = NewRecordId();
            sealedTraces[rec] = found.ToList();
            sense.RemoveTraces(found);
            SetInfo(slot, page, "kaikken", found.Count.ToString(), rec);
            SealFxSystem.Send(sapi, e, e.Pos.XYZ.AddCopy(0, 0.02, 0), BlockFacing.UP, code, true, 1.6f);
            Trained(player, code);
            player.SendMessage(GlobalConstants.GeneralChatGroup, Lang.Get("shinobiarts:fuin-kaikken-done", found.Count), EnumChatType.Notification);
        }

        // ---------------- Misshi ----------------

        void CastMessage(IServerPlayer player)
        {
            var e = player.Entity;
            const string code = FuinSeals.MessageCarrier;
            var sense = ChakraSenseSystem.Server;
            if (!FindSeal(player, code, out _, out _)) return;
            if (!HasChakra(player, Cost(Config, e, code))) return;
            var uids = sapi.World.AllOnlinePlayers.Select(p => p.PlayerUID).Concat(sense?.MetPlayers(player.PlayerUID) ?? new List<string>())
                .Where(u => u != player.PlayerUID).Distinct().Take(12).ToList();
            if (uids.Count == 0) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-misshi-noone")); return; }
            var names = uids.Select(u => sense?.NameOf(u) ?? sapi.World.PlayerByUid(u)?.PlayerName ?? "?").ToArray();
            int tier = Tier(e, code);
            int words = MessageWords(tier);
            Ask(player, new FuinPromptPacket { Kind = "misshi", Max = words, Items = names, Text = Lang.Get("shinobiarts:fuin-misshi-prompt", words, N(MessageDays(tier))) },
                (pl, choice) =>
                {
                    int idx = choice.Choice - 1;
                    string answer = choice.SlotRefs?.FirstOrDefault()?.Trim() ?? "";
                    if (idx < 0 || idx >= uids.Count || answer.Length == 0) return;
                    int count = answer.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
                    if (count > words) { pl.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-misshi-toolong", words)); return; }
                    if (answer.Length > 600) answer = answer.Substring(0, 600);
                    if (!CooldownReady(pl, code)) return;
                    if (!FindSeal(pl, code, out var slot, out int page)) return;
                    if (!PageFor(pl, code, ref slot, ref page)) return;
                    ChakraSenseSystem.BeginContext(code, null);
                    bool paid;
                    try { paid = Spend(pl, Cost(Config, pl.Entity, code)); }
                    finally { ChakraSenseSystem.EndContext(); }
                    if (!paid) return;
                    string rec = NewRecordId();
                    messages[rec] = new MessageRecord
                    {
                        Reader = uids[idx],
                        ReaderName = names[idx],
                        Writer = pl.PlayerUID,
                        WriterName = pl.PlayerName,
                        Text = answer,
                        Until = Now + MessageDays(Tier(pl.Entity, code)) * 24
                    };
                    SetInfo(slot, page, "misshi", names[idx], rec);
                    Burst(pl.Entity, null, code, false, 0.5f);
                    Trained(pl, code);
                    pl.SendMessage(GlobalConstants.GeneralChatGroup, Lang.Get("shinobiarts:fuin-misshi-done", names[idx]), EnumChatType.Notification);
                });
        }

        /// <summary>ND20 p.125: the first time the chosen signature touches the seal it recites the message, the writer knows, and the seal fades.
        /// Here: the reader holds the page (either hand). Henge can't fool it, the server keys it to the player.</summary>
        void TickMessages()
        {
            if (messages.Count == 0) return;
            double now = Now;
            foreach (IServerPlayer sp in sapi.World.AllOnlinePlayers)
            {
                var e = sp.Entity;
                if (e == null || !e.Alive) continue;
                foreach (var slot in new[] { e.RightHandItemSlot, e.LeftHandItemSlot })
                {
                    var stack = slot?.Itemstack;
                    if (stack == null || !FuinSeals.CanHoldSeals(stack)) continue;
                    var tree = FuinSeals.Tree(stack, false);
                    if (tree == null) continue;
                    foreach (int p in FuinSeals.Pages(stack).ToList())
                    {
                        if (tree.GetString("use" + p) != "misshi") continue;
                        string rec = tree.GetString("rec" + p);
                        if (rec == null || !messages.TryGetValue(rec, out var m) || m.Until < now)
                        {
                            // expired or lost: the seal has faded
                            if (rec != null) messages.Remove(rec);
                            FuinSeals.ClearPage(stack, p);
                            slot.MarkDirty();
                            continue;
                        }
                        if (m.Reader != sp.PlayerUID) continue;
                        messages.Remove(rec);
                        FuinSeals.ClearPage(stack, p);
                        slot.MarkDirty();
                        sapi.Network.GetChannel(ChannelName).SendPacket(new FuinPromptPacket
                        {
                            Kind = "message",
                            RequestId = 0,
                            Text = Lang.Get("shinobiarts:fuin-misshi-recite", m.WriterName) + "\n\n\"" + m.Text + "\""
                        }, sp);
                        Burst(e, null, FuinSeals.MessageCarrier, true, 0.4f);
                        Alert(m.Writer, Lang.Get("shinobiarts:fuin-misshi-read", m.ReaderName));
                    }
                }
            }
            foreach (var k in messages.Where(kv => kv.Value.Until < now - 24).Select(kv => kv.Key).ToList()) messages.Remove(k);
        }

        void Alert(string uid, string msg)
        {
            if (sapi.World.PlayerByUid(uid) is IServerPlayer w && w.ConnectionState == EnumClientState.Playing)
            {
                w.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
                return;
            }
            if (!alerts.TryGetValue(uid, out var l)) alerts[uid] = l = new List<string>();
            l.Add(msg);
        }

        void DeliverAlerts(IServerPlayer p)
        {
            if (!alerts.TryGetValue(p.PlayerUID, out var l)) return;
            alerts.Remove(p.PlayerUID);
            foreach (var msg in l) p.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        }

        void TickTraces()
        {
            TickMessages();
            TickStudy();
        }
    }
}
