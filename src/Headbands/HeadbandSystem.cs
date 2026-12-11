using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Village headbands: each hidden village carves one emblem on a stamp die, and its Kage, Advisors and
    /// appointed Issuers strike plain headbands with it. Every strike writes a random serial; only strikes by an Issuer
    /// with a registered die of their own village are recorded as genuine. The registry is sent only to that village's
    /// Kage, Advisors and Issuers, so only they see "Genuine" or "Forgery" in a headband's info box.
    ///
    /// Stack attributes: headband saEmbV (village id), saEmbR (emblem revision), saSerial, saVName.
    /// Die: saEmbV, saEmbR, saDieNo (0 = traced copy, never genuine), saVName.
    /// </summary>
    public partial class HeadbandSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-headbands";
        public const string SaveKey = "shinobiarts-headbands";

        public const string AttrVillage = "saEmbV";
        public const string AttrRev = "saEmbR";
        public const string AttrSerial = "saSerial";
        public const string AttrVName = "saVName";
        public const string AttrDieNo = "saDieNo";

        ICoreAPI api;

        public override double ExecuteOrder() => 0.4; // after VillageSystem (0.3) so /hv and /hvadmin exist

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            api.RegisterItemClass("ShinobiStampDie", typeof(ItemStampDie));
            api.RegisterBlockClass("ShinobiEngraversBlock", typeof(BlockEngraversBlock));
            api.RegisterBlockEntityClass("ShinobiEngraversBlock", typeof(BlockEntityEngraversBlock));
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<EmblemSyncPacket>()
                .RegisterMessageType<IssuerViewPacket>()
                .RegisterMessageType<OpenCarvePacket>()
                .RegisterMessageType<CarveSubmitPacket>();
        }

        // ================= Item helpers (both sides) =================

        public static bool IsHeadband(CollectibleObject c) => HitaiateEngravingSystem.IsHitaiate(c);

        public static string SymbolOf(CollectibleObject c) => c?.Variant?["symbol"] ?? "plain";

        public static bool IsPlainHeadband(ItemStack s) => s != null && IsHeadband(s.Collectible) && SymbolOf(s.Collectible) == "plain";

        public static bool IsStampedHeadband(ItemStack s) => s != null && IsHeadband(s.Collectible) && SymbolOf(s.Collectible) != "plain";

        public static bool IsDie(CollectibleObject c) => c?.Code?.Domain == "shinobiarts" && c.Code.Path.StartsWith("stampdie-");

        public static bool IsBlankDie(ItemStack s) => s != null && IsDie(s.Collectible) && s.Collectible.Variant?["state"] == "blank";

        public static bool IsBoundDie(ItemStack s) => s != null && IsDie(s.Collectible) && s.Collectible.Variant?["state"] == "bound";

        /// <summary>Emblem a headband or die carries, or false if it has none.</summary>
        public static bool TryGetEmblem(ItemStack s, out int villageId, out int rev)
        {
            villageId = 0; rev = 0;
            if (s?.Attributes == null || !s.Attributes.HasAttribute(AttrVillage)) return false;
            villageId = s.Attributes.GetInt(AttrVillage);
            rev = s.Attributes.GetInt(AttrRev);
            return villageId != 0;
        }

        static string NewSerial()
        {
            var b = new byte[8];
            Random.Shared.NextBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public static string EmblemKey(int villageId, int rev) => villageId + ":" + rev;

        // ================= Server =================

        ICoreServerAPI sapi;
        IServerNetworkChannel serverChannel;
        VillageSystem villages;
        HeadbandSaveData data = new();

        /// <summary>Last issuer view signature sent to each player ("" = no view).</summary>
        readonly Dictionary<string, string> sentViews = new();
        string lastEmblemSignature = "";

        VillageConfig Cfg => villages?.Config ?? new VillageConfig();

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            villages = api.ModLoader.GetModSystem<VillageSystem>();
            serverChannel = api.Network.GetChannel(ChannelName);
            serverChannel.SetMessageHandler<CarveSubmitPacket>(OnCarveSubmit);

            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.PlayerNowPlaying += p =>
            {
                sentViews.Remove(p.PlayerUID);
                try { ConvertCanonHeadbands(p); } catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] Headband convert failed: {0}", ex.Message); }
                serverChannel.SendPacket(BuildEmblemSync(), p);
                SendViewIfChanged(p);
            };
            api.Event.PlayerDisconnect += p => sentViews.Remove(p.PlayerUID);
            api.Event.RegisterGameTickListener(_ => SyncTick(), 3000);

            RegisterCommands(api);
        }

        void Load()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null && bytes.Length > 0)
                    data = JsonConvert.DeserializeObject<HeadbandSaveData>(Encoding.UTF8.GetString(bytes)) ?? new();
            }
            catch (Exception ex)
            {
                sapi.Logger.Error("[shinobiarts] Could not read headband data: {0}", ex.Message);
                data = new();
            }
            data.Emblems ??= new();
            data.Villages ??= new();
            foreach (var v in data.Villages.Values)
            {
                v.Issuers ??= new();
                v.Dies ??= new();
                v.Headbands ??= new();
            }
        }

        void Save()
        {
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data)));
        }

        VillageHeadbands State(int villageId, bool create = true)
        {
            if (data.Villages.TryGetValue(villageId, out var s)) return s;
            if (!create) return null;
            return data.Villages[villageId] = new VillageHeadbands();
        }

        public byte[] CurrentMask(int villageId)
        {
            var st = State(villageId, false);
            if (st == null || st.CurrentRev == 0) return null;
            return MaskOf(villageId, st.CurrentRev);
        }

        byte[] MaskOf(int villageId, int rev)
        {
            if (!data.Emblems.TryGetValue(EmblemKey(villageId, rev), out var e) || e.Mask == null) return null;
            try { return Convert.FromBase64String(e.Mask); } catch { return null; }
        }

        // ---------- authority ----------

        public bool IsIssuer(Village v, string uid)
        {
            if (v == null || uid == null || !v.Members.ContainsKey(uid)) return false;
            if (v.LeaderUid == uid || v.IsOfficer(uid)) return true;
            return State(v.Id, false)?.Issuers.ContainsKey(uid) == true;
        }

        public static bool CanAppoint(Village v, string uid) => v != null && uid != null && (v.LeaderUid == uid || v.IsOfficer(uid));

        public static bool CanRecarve(Village v, string uid) => v != null && v.LeaderUid == uid;

        /// <summary>The village this player may issue headbands for, or null.</summary>
        public Village IssuerVillage(string uid)
        {
            var v = villages?.GetVillageOf(uid);
            return IsIssuer(v, uid) ? v : null;
        }

        // ---------- sync ----------

        EmblemSyncPacket BuildEmblemSync()
        {
            var pk = new EmblemSyncPacket { StrikeSeconds = Cfg.StrikeSeconds };
            foreach (var e in data.Emblems.Values)
            {
                byte[] mask;
                try { mask = Convert.FromBase64String(e.Mask); } catch { continue; }
                var v = villages?.GetVillageById(e.VillageId);
                pk.Entries.Add(new EmblemEntry
                {
                    VillageId = e.VillageId,
                    Rev = e.Rev,
                    Mask = mask,
                    VillageName = v?.Name ?? "a fallen village",
                    Current = State(e.VillageId, false)?.CurrentRev == e.Rev
                });
            }
            return pk;
        }

        string EmblemSignature()
        {
            var sb = new StringBuilder();
            sb.Append(Cfg.StrikeSeconds).Append('|');
            foreach (var e in data.Emblems.Values.OrderBy(x => x.VillageId).ThenBy(x => x.Rev))
            {
                var v = villages?.GetVillageById(e.VillageId);
                sb.Append(e.VillageId).Append(':').Append(e.Rev).Append(':').Append(v?.Name).Append(':')
                  .Append(State(e.VillageId, false)?.CurrentRev == e.Rev).Append(';');
            }
            return sb.ToString();
        }

        void BroadcastEmblems()
        {
            lastEmblemSignature = EmblemSignature();
            serverChannel.BroadcastPacket(BuildEmblemSync());
        }

        void SyncTick()
        {
            string sig = EmblemSignature();
            if (sig != lastEmblemSignature) BroadcastEmblems();
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers) SendViewIfChanged(p);
        }

        void SendViewIfChanged(IServerPlayer p)
        {
            if (p == null) return;
            var v = IssuerVillage(p.PlayerUID);
            var st = v == null ? null : State(v.Id);
            string sig = v == null ? "" : v.Id + ":" + st.Version + ":" + CanRecarve(v, p.PlayerUID);
            if (sentViews.TryGetValue(p.PlayerUID, out var old) && old == sig) return;
            sentViews[p.PlayerUID] = sig;
            var pk = new IssuerViewPacket();
            if (v != null)
            {
                pk.VillageId = v.Id;
                pk.CanRecarve = CanRecarve(v, p.PlayerUID);
                foreach (var kv in st.Headbands)
                {
                    if (kv.Value.Revoked) { pk.Revoked.Add(kv.Key); continue; }
                    pk.Serials.Add(kv.Key);
                    pk.SerialInfo.Add($"{kv.Value.Stamper}|{kv.Value.Die}|{kv.Value.Utc}");
                }
                foreach (var d in st.Dies.Values)
                {
                    if (d.Revoked) pk.RevokedDies.Add(d.No); else pk.Dies.Add(d.No);
                }
            }
            serverChannel.SendPacket(pk, p);
        }

        void Changed(int villageId)
        {
            State(villageId).Version++;
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers) SendViewIfChanged(p);
        }

        // ---------- strikes on the engraver's block ----------

        static void Tell(IServerPlayer p, string msg) => p?.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);

        static void Error(IServerPlayer p, string msg) => p?.SendIngameError("shinobiarts-headband", msg);

        /// <summary>Chisel + hammer on a blank die: carve (first emblem / Kage re-carve), bind, or trace a copy.</summary>
        public void ServerChiselDie(IServerPlayer p, BlockEntityEngraversBlock be, bool sneak)
        {
            if (p == null || be == null || !IsBlankDie(be.Contents)) return;
            var v = villages?.GetVillageOf(p.PlayerUID);
            if (v != null && IsIssuer(v, p.PlayerUID))
            {
                var st = State(v.Id);
                if (st.CurrentRev == 0 || (sneak && CanRecarve(v, p.PlayerUID)))
                {
                    serverChannel.SendPacket(new OpenCarvePacket
                    {
                        X = be.Pos.X,
                        Y = be.Pos.Y,
                        Z = be.Pos.Z,
                        VillageId = v.Id,
                        VillageName = v.Name,
                        StartMask = st.CurrentRev == 0 ? null : CurrentMask(v.Id),
                        Recarve = st.CurrentRev != 0,
                        MinVoxels = Cfg.EmblemMinVoxels,
                        MinDifference = Cfg.EmblemMinDifference,
                        SharingAllowed = Cfg.AllowSharedEmblems
                    }, p);
                    return;
                }
                if (sneak && !CanRecarve(v, p.PlayerUID)) Tell(p, "Only the Kage can carve a new emblem. Binding this die to the current one instead.");
                BindDie(be, v, st, st.CurrentRev, p.PlayerName);
                Tell(p, $"You cut the emblem of {v.Name} into the die. It is die #{st.NextDie - 1}.");
                return;
            }

            // Not an Issuer: trace a copy from a stamped headband the player carries.
            var source = FindStampedHeadband(p);
            if (source == null || !TryGetEmblem(source, out int sv, out int srev) || sv == Emblem.TestVillageId)
            {
                Error(p, "Only the Kage, Advisors and Issuers of a village can carve its emblem. To copy one, carry a stamped headband.");
                return;
            }
            var die = MakeDie(be.Contents, "bound");
            if (die == null) return;
            die.Attributes.SetInt(AttrVillage, sv);
            die.Attributes.SetInt(AttrRev, srev);
            die.Attributes.SetInt(AttrDieNo, 0);
            die.Attributes.SetString(AttrVName, source.Attributes.GetString(AttrVName) ?? "");
            be.SetContents(die);
            Tell(p, $"You trace the emblem from your headband into the die.");
        }

        ItemStack FindStampedHeadband(IServerPlayer p)
        {
            var inv = p?.InventoryManager;
            if (inv == null) return null;
            foreach (string name in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName, GlobalConstants.characterInvClassName })
            {
                var inventory = inv.GetOwnInventory(name);
                if (inventory == null) continue;
                foreach (var slot in inventory)
                    if (IsStampedHeadband(slot?.Itemstack) && TryGetEmblem(slot.Itemstack, out _, out _)) return slot.Itemstack;
            }
            return null;
        }

        ItemStack MakeDie(ItemStack from, string state)
        {
            string metal = from?.Collectible?.Variant?["metal"] ?? "iron";
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", $"stampdie-{state}-{metal}"));
            if (item == null) return null;
            return new ItemStack(item) { Attributes = from.Attributes.Clone() };
        }

        void BindDie(BlockEntityEngraversBlock be, Village v, VillageHeadbands st, int rev, string by)
        {
            var die = MakeDie(be.Contents, "bound");
            if (die == null) return;
            int no = st.NextDie++;
            st.Dies[no] = new DieRecord { No = no, Rev = rev, BoundBy = by, Utc = DateTime.UtcNow.Ticks };
            die.Attributes.SetInt(AttrVillage, v.Id);
            die.Attributes.SetInt(AttrRev, rev);
            die.Attributes.SetInt(AttrDieNo, no);
            die.Attributes.SetString(AttrVName, v.Name);
            be.SetContents(die);
            Changed(v.Id);
            Save();
        }

        void OnCarveSubmit(IServerPlayer p, CarveSubmitPacket pk)
        {
            if (p?.Entity == null || pk == null) return;
            var pos = new BlockPos(pk.X, pk.Y, pk.Z);
            if (p.Entity.Pos.XYZ.DistanceTo(pos.ToVec3d().Add(0.5, 0.5, 0.5)) > 8) { Error(p, "You walked away from the engraver's block."); return; }
            var be = sapi.World.BlockAccessor.GetBlockEntity(pos) as BlockEntityEngraversBlock;
            if (be == null || !IsBlankDie(be.Contents)) { Error(p, "There is no blank die on the engraver's block any more."); return; }
            var v = villages?.GetVillageOf(p.PlayerUID);
            if (v == null || !IsIssuer(v, p.PlayerUID)) { Error(p, "Only the Kage, Advisors and Issuers can carve the village emblem."); return; }
            var st = State(v.Id);
            if (st.CurrentRev != 0 && !CanRecarve(v, p.PlayerUID)) { Error(p, "Only the Kage can carve a new emblem."); return; }
            string err = CheckEmblem(v.Id, pk.Mask);
            if (err != null) { Error(p, err); Tell(p, err); return; }

            SetEmblem(v, st, pk.Mask, p.PlayerName);
            BindDie(be, v, st, st.CurrentRev, p.PlayerName);
            Tell(p, $"The emblem of {v.Name} is carved (version {st.CurrentRev}). This is die #{st.NextDie - 1}; strike plain headbands with it.");
        }

        /// <summary>Null if the emblem may be used by this village, else why not.</summary>
        public string CheckEmblem(int villageId, byte[] mask)
        {
            if (!Emblem.Valid(mask)) return "The emblem data is damaged.";
            int n = Emblem.Count(mask);
            if (n < Cfg.EmblemMinVoxels) return $"Carve at least {Cfg.EmblemMinVoxels} voxels (you have {n}).";
            if (!Cfg.AllowSharedEmblems)
            {
                foreach (var other in data.Villages)
                {
                    if (other.Key == villageId || other.Value.CurrentRev == 0) continue;
                    if (villages?.GetVillageById(other.Key) == null) continue;
                    var om = MaskOf(other.Key, other.Value.CurrentRev);
                    if (om == null) continue;
                    float d = Emblem.Difference(mask, om);
                    if (d < Cfg.EmblemMinDifference)
                        return $"Too close to the emblem of {villages.GetVillageById(other.Key).Name} ({(int)(d * 100)}% different, needs {(int)(Cfg.EmblemMinDifference * 100)}%).";
                }
            }
            return null;
        }

        void SetEmblem(Village v, VillageHeadbands st, byte[] mask, string by)
        {
            int rev = st.NextRev++;
            data.Emblems[EmblemKey(v.Id, rev)] = new EmblemRecord { VillageId = v.Id, Rev = rev, Mask = Convert.ToBase64String(mask), CarvedBy = by, Utc = DateTime.UtcNow.Ticks };
            if (st.CurrentRev != 0) foreach (var d in st.Dies.Values) d.Revoked = true;
            st.CurrentRev = rev;
            Changed(v.Id);
            Save();
            BroadcastEmblems();
        }

        /// <summary>Bound die + hammer on a plain headband.</summary>
        public void ServerStamp(IServerPlayer p, BlockEntityEngraversBlock be, ItemStack die)
        {
            if (p == null || be == null || !IsPlainHeadband(be.Contents) || !IsBoundDie(die)) return;
            if (!TryGetEmblem(die, out int dv, out int drev)) { Error(p, "This die has no emblem."); return; }
            int dno = die.Attributes.GetInt(AttrDieNo);

            var band = be.Contents;
            string cloth = band.Collectible.Variant["cloth"];
            string wear = HitaiateEngravingSystem.WearOf(band.Collectible);
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", HitaiateEngravingSystem.CodeFor(cloth, "stamped", wear)));
            if (item == null) return;
            var stamped = new ItemStack(item, band.StackSize) { Attributes = band.Attributes.Clone() };
            string serial = NewSerial();
            stamped.Attributes.SetInt(AttrVillage, dv);
            stamped.Attributes.SetInt(AttrRev, drev);
            stamped.Attributes.SetString(AttrSerial, serial);
            var v = villages?.GetVillageById(dv);
            stamped.Attributes.SetString(AttrVName, v?.Name ?? die.Attributes.GetString(AttrVName) ?? "");

            var st = State(dv, false);
            bool dieOk = dno > 0 && st != null && st.Dies.TryGetValue(dno, out var drec) && !drec.Revoked;
            bool byIssuer = v != null && IsIssuer(v, p.PlayerUID);
            if (dieOk && (byIssuer || Cfg.StolenDieMakesGenuine))
            {
                st.Headbands[serial] = new HeadbandRecord { Stamper = p.PlayerName, Die = dno, Rev = drev, Utc = DateTime.UtcNow.Ticks };
                Changed(dv);
                Save();
            }
            be.SetContents(stamped);
            Tell(p, v != null ? $"You stamp the headband with the emblem of {v.Name}." : "You stamp the headband.");
        }

        // ---------- verdicts (server side, for commands) ----------

        public string Verdict(Village viewerVillage, ItemStack s)
        {
            if (!TryGetEmblem(s, out int vid, out _)) return "Unregistered (no serial)";
            if (viewerVillage == null || viewerVillage.Id != vid) return null;
            var st = State(vid, false);
            if (IsDie(s.Collectible))
            {
                int no = s.Attributes.GetInt(AttrDieNo);
                if (no > 0 && st != null && st.Dies.TryGetValue(no, out var d)) return d.Revoked ? $"Revoked die #{no}" : $"Genuine die #{no}, bound by {d.BoundBy}";
                return "Forged die";
            }
            string serial = s.Attributes.GetString(AttrSerial);
            if (serial == null) return "Unregistered (no serial)";
            if (st != null && st.Headbands.TryGetValue(serial, out var h))
                return h.Revoked ? $"Revoked by {h.RevokedBy ?? "the Kage"}" : $"Genuine. Stamped by {h.Stamper}, die #{h.Die}, {new DateTime(h.Utc, DateTimeKind.Utc):yyyy-MM-dd}";
            return "Forgery";
        }
    }
}
