using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Server -> client: a choice to make (Suihadō intensity, consent, Gesōin store/release).</summary>
    [ProtoContract]
    public class FuinPromptPacket
    {
        [ProtoMember(1)] public string Kind;
        [ProtoMember(2)] public long RequestId;
        [ProtoMember(3)] public int Max;
        [ProtoMember(4)] public string Text;
        [ProtoMember(5)] public string[] Items;
    }

    /// <summary>Client -> server: the answer to a <see cref="FuinPromptPacket"/>. Choice 0 = cancel/decline.</summary>
    [ProtoContract]
    public class FuinChoicePacket
    {
        [ProtoMember(1)] public long RequestId;
        [ProtoMember(2)] public int Choice;
        [ProtoMember(3)] public string[] SlotRefs;
    }

    /// <summary>Server -> client: every strengthened block (Tsuyome no In) with its break-time multiplier.</summary>
    [ProtoContract]
    public class TsuyomeSyncPacket
    {
        [ProtoMember(1)] public int[] Xyz;
        [ProtoMember(2)] public float[] Mul;
    }

    /// <summary>
    /// The starter Fūinjutsu: Jō no In, Jō no In Kai, Suihadō, Teiryoku no In, Gesōin, Tsuyome no In.
    /// Every one but Kai needs a painted seal (FuinSeals), used up on a successful cast. Contests between seals
    /// compare mastery tier, then Fūinjutsu level; nobody is notified.
    /// </summary>
    public partial class FuinjutsuSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-fuinjutsu";
        const string SaveKey = "shinobiarts-fuinjutsu";

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        ChakraSystem chakra;
        SkillSystem skills;
        ProficiencySystem prof;
        static FuinjutsuSystem serverInstance;

        ShinobiConfig Config => chakra.Config;
        readonly Dictionary<string, long> lastCastMs = new();

        // ---------------- saved state ----------------

        public class LockData
        {
            public int X, Y, Z;
            public string Owner, OwnerName, Allowed;
            public int Tier, Level;
            public double Until;
        }

        public class StrengthData
        {
            public int X, Y, Z;
            public float Mul;
            public int Count;
            public double Until;
            public string Owner;
        }

        class SavedState
        {
            public List<LockData> Locks = new();
            public List<StrengthData> Strong = new();
            public Dictionary<string, int> StorePages = new();
            public Dictionary<string, List<ChakraTrace>> SealedTraces = new();
            public Dictionary<string, MessageRecord> Messages = new();
            public Dictionary<string, List<string>> Alerts = new();
        }

        readonly Dictionary<BlockPos, LockData> locks = new();
        readonly Dictionary<BlockPos, StrengthData> strong = new();
        Dictionary<string, int> storePages = new();

        // client copy of the strengthened blocks
        static readonly Dictionary<BlockPos, float> clientStrong = new();

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<FuinPromptPacket>()
                .RegisterMessageType<FuinChoicePacket>()
                .RegisterMessageType<TsuyomeSyncPacket>();
            TryPatch(api);
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverInstance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Network.GetChannel(ChannelName).SetMessageHandler<FuinChoicePacket>(OnChoice);
            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.CanUseBlock += CanUseBlock;
            api.Event.CanPlaceOrBreakBlock += CanBreak;
            api.Event.PlayerJoin += p => { SyncStrong(p); Teiryoku.Refresh(p.Entity); DeliverAlerts(p); };
            api.Event.RegisterGameTickListener(Tick, 250);
            RegisterCommands(api);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName)
                .SetMessageHandler<FuinPromptPacket>(OnPromptClient)
                .SetMessageHandler<TsuyomeSyncPacket>(p =>
                {
                    lock (clientStrong)
                    {
                        clientStrong.Clear();
                        for (int i = 0; p.Xyz != null && i * 3 + 2 < p.Xyz.Length; i++)
                            clientStrong[new BlockPos(p.Xyz[i * 3], p.Xyz[i * 3 + 1], p.Xyz[i * 3 + 2])] = p.Mul[i];
                    }
                });
        }

        public override void Dispose() { if (serverInstance == this) serverInstance = null; }

        void Load()
        {
            locks.Clear(); strong.Clear(); storePages = new();
            sealedTraces = new(); messages = new(); alerts = new();
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes == null || bytes.Length == 0) return;
                var s = JsonConvert.DeserializeObject<SavedState>(Encoding.UTF8.GetString(bytes));
                foreach (var l in s?.Locks ?? new()) locks[new BlockPos(l.X, l.Y, l.Z)] = l;
                foreach (var t in s?.Strong ?? new()) strong[new BlockPos(t.X, t.Y, t.Z)] = t;
                storePages = s?.StorePages ?? new();
                sealedTraces = s?.SealedTraces ?? new();
                messages = s?.Messages ?? new();
                alerts = s?.Alerts ?? new();
            }
            catch (Exception ex) { sapi.Logger.Error("[shinobiarts] Could not read the Fūinjutsu seals list: {0}", ex.Message); }
        }

        void Save()
        {
            var s = new SavedState
            {
                Locks = locks.Values.ToList(),
                Strong = strong.Values.ToList(),
                StorePages = storePages,
                SealedTraces = sealedTraces,
                Messages = messages,
                Alerts = alerts
            };
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(s)));
        }

        double Now => sapi.World.Calendar.TotalHours;

        // ---------------- shared casting ----------------

        public static int Tier(Entity e, string code) => Math.Clamp(ProficiencySystem.GetTier(e, code) + PerkSystem.BonusTiers(e, code), 0, ProficiencySystem.MaxTier);
        static int Level(Entity e) => SkillSystem.GetLevel(e, SkillSystem.Fuinjutsu);

        public static float BaseCost(ShinobiConfig c, string code) => code switch
        {
            FuinSeals.LockSeal => c.LockSealChakraCost,
            FuinSeals.LockRelease => c.LockReleaseChakraCost,
            FuinSeals.FlowingWater => c.FlowingWaterChakraCost,
            FuinSeals.EnergyAnchor => c.EnergyAnchorChakraCost,
            FuinSeals.StorageSeal => c.StorageSealChakraCost,
            FuinSeals.Strengthening => c.StrengtheningChakraCost,
            FuinSeals.ElementalSeal => c.ElementalSealChakraCost,
            FuinSeals.Cancellation => c.CancellationChakraCost,
            FuinSeals.MessageCarrier => c.MessageCarrierChakraCost,
            _ => 2f
        };

        public static float Cost(ShinobiConfig c, Entity e, string code)
            => BaseCost(c, code) * ProficiencySystem.CostMul(e, code) * PerkSystem.BranchCostMul(e, "fuinjutsu");

        public static float Cooldown(ShinobiConfig c, Entity e, string code)
            => c.FuinCooldown * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, code));

        bool CooldownReady(IServerPlayer player, string code)
        {
            var e = player.Entity;
            if (TestMode.On(e)) return true;
            if (lastCastMs.TryGetValue(player.PlayerUID + "/" + code, out long last) && sapi.World.ElapsedMilliseconds - last < Cooldown(Config, e, code) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", FuinSeals.Get(code).Romaji + " is not ready yet.");
                return false;
            }
            return true;
        }

        bool HasChakra(IServerPlayer player, float amount)
        {
            if (TestMode.On(player.Entity) || ChakraSystem.GetCurrent(player.Entity) >= amount) return true;
            player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
            return false;
        }

        bool Spend(IServerPlayer player, float amount)
        {
            if (chakra.TrySpendExact(player.Entity, amount, Config.BoltChakraGrowth)) return true;
            player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
            return false;
        }

        /// <summary>Finds the painted seal a jutsu needs. Test mode needs none.</summary>
        bool FindSeal(IServerPlayer player, string code, out ItemSlot slot, out int page)
        {
            slot = null; page = -1;
            if (TestMode.On(player.Entity)) return true;
            if (FuinSeals.FindSeal(player, sapi.World.Seed, code, Config, out slot, out page)) return true;
            player.SendIngameError("shinobiarts-noseal", Lang.Get("shinobiarts:fuin-err-noseal", FuinSeals.Get(code).Romaji));
            return false;
        }

        void UseSeal(ItemSlot slot, int page) { if (slot != null) FuinSeals.Consume(slot, page); }

        void Trained(IServerPlayer player, string code)
        {
            var e = player.Entity;
            lastCastMs[player.PlayerUID + "/" + code] = sapi.World.ElapsedMilliseconds;
            JutsuCooldowns.Start(player, code, Cooldown(Config, e, code));
            skills.AddSkillUse(e, SkillSystem.Fuinjutsu, Config.FuinCastXp * FuinjutsuPerks.XpMul(e));
            prof.Add(e, code, Config.ProficiencyPerBoltCast * FuinjutsuPerks.XpMul(e));
        }

        BlockSelection LookedBlock(EntityPlayer e, ToggleAbilityPacket packet, float range)
        {
            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            BlockSelection bs = null; EntitySelection es = null;
            sapi.World.RayTraceForSelection(eye, eye.AddCopy(dir.X * range, dir.Y * range, dir.Z * range), ref bs, ref es, null, x => false);
            return bs;
        }

        EntityPlayer LookedPlayer(EntityPlayer e, ToggleAbilityPacket packet, float range)
        {
            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            BlockSelection bs = null; EntitySelection es = null;
            sapi.World.RayTraceForSelection(eye, eye.AddCopy(dir.X * range, dir.Y * range, dir.Z * range), ref bs, ref es, null, x => x is EntityPlayer && x != e);
            return es?.Entity as EntityPlayer;
        }

        /// <summary>Entry point from AbilitySystem for every starter Fūinjutsu.</summary>
        public void Cast(IServerPlayer player, string code, ToggleAbilityPacket packet)
        {
            if (!CooldownReady(player, code)) return;
            switch (code)
            {
                case FuinSeals.LockSeal: CastLock(player, packet); break;
                case FuinSeals.LockRelease: CastRelease(player, packet); break;
                case FuinSeals.FlowingWater: CastFlowingWater(player, packet); break;
                case FuinSeals.EnergyAnchor: CastEnergyAnchor(player); break;
                case FuinSeals.StorageSeal: CastStorage(player); break;
                case FuinSeals.Strengthening: CastStrengthen(player, packet); break;
                case FuinSeals.ElementalSeal: CastElemental(player, packet); break;
                case FuinSeals.Cancellation: CastCancellation(player); break;
                case FuinSeals.MessageCarrier: CastMessage(player); break;
            }
        }

        void Burst(Entity caster, BlockSelection bs, string code, bool reverse, float size = 1f)
        {
            if (bs != null) SealFxSystem.Send(sapi, caster, SealFxSystem.FaceCenter(bs.Position, bs.Face), bs.Face, code, reverse, size);
            else
            {
                // on the caster's own body / item: the burst on the ground at their feet
                var p = caster.Pos.XYZ.AddCopy(0, 0.02, 0);
                SealFxSystem.Send(sapi, caster, p, BlockFacing.UP, code, reverse, size * 0.8f);
            }
        }

        // ---------------- periodic ----------------

        readonly Dictionary<string, Channel> channels = new();
        class Channel { public BlockPos Pos; public bool Book; public long DoneMs; public Vec3d Start; }
        int tickN;

        void Tick(float dt)
        {
            long nowMs = sapi.World.ElapsedMilliseconds;
            // Kai channels
            foreach (var kv in channels.ToList())
            {
                var plr = sapi.World.PlayerByUid(kv.Key) as IServerPlayer;
                var c = kv.Value;
                if (plr?.Entity == null || !plr.Entity.Alive || plr.Entity.Pos.XYZ.SquareDistanceTo(c.Start) > 2.25)
                {
                    channels.Remove(kv.Key);
                    plr?.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kai-broken"));
                    continue;
                }
                if (nowMs < c.DoneMs) continue;
                channels.Remove(kv.Key);
                FinishRelease(plr, c);
            }
            if (++tickN % 4 != 0) return;   // once a second from here
            double now = Now;
            bool changed = false;
            foreach (var k in locks.Where(x => x.Value.Until < now).Select(x => x.Key).ToList()) locks.Remove(k);
            foreach (var k in strong.Where(x => x.Value.Until < now).Select(x => x.Key).ToList()) { strong.Remove(k); changed = true; }
            if (changed) SyncStrong(null);
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers) Teiryoku.Refresh(p.Entity);
            TickTraces();
        }

        // ---------------- client hooks (Tsuyome break time, locked books) ----------------

        static bool patched;
        static void TryPatch(ICoreAPI api)
        {
            if (patched) return;
            patched = true;
            var h = new Harmony("shinobiarts.fuinjutsu");
            try
            {
                h.Patch(AccessTools.Method(typeof(Block), nameof(Block.OnGettingBroken)), prefix: new HarmonyMethod(typeof(FuinjutsuSystem), nameof(BreakPrefix)));
            }
            catch (Exception ex) { api.Logger.Error("[shinobiarts] Strengthening Seal break-time patch failed: {0}", ex); }
            try
            {
                var book = AccessTools.TypeByName("Vintagestory.GameContent.ItemBook");
                var m = book == null ? null : AccessTools.Method(book, "OnHeldInteractStart");
                if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(FuinjutsuSystem), nameof(BookPrefix)));
            }
            catch (Exception ex) { api.Logger.Error("[shinobiarts] Locking Seal book patch failed: {0}", ex); }
        }

        /// <summary>Strengthened blocks break slower (the client decides break time).</summary>
        static void BreakPrefix(BlockSelection blockSel, ref float dt)
        {
            if (blockSel?.Position == null || clientStrong.Count == 0) return;
            float mul;
            lock (clientStrong) { if (!clientStrong.TryGetValue(blockSel.Position, out mul)) return; }
            if (mul > 1f) dt /= mul;
        }

        /// <summary>A locked book or scroll won't open for anyone but its owner (and the one allowed player).</summary>
        static bool BookPrefix(ItemSlot slot, EntityAgent byEntity, ref EnumHandHandling handling)
        {
            var l = slot?.Itemstack?.Attributes.GetTreeAttribute(BookLockAttr);
            if (l == null || byEntity == null) return true;
            if (l.GetDouble("until") < byEntity.World.Calendar.TotalHours) return true;
            string uid = (byEntity as EntityPlayer)?.PlayerUID;
            if (uid != null && (uid == l.GetString("owner") || uid == l.GetString("allowed"))) return true;
            handling = EnumHandHandling.PreventDefault;
            if (byEntity.World.Side == EnumAppSide.Client)
                (byEntity.World.Api as ICoreClientAPI)?.TriggerIngameError(null, "shinobiarts-locked", Lang.Get("shinobiarts:fuin-lock-book-shut"));
            return false;
        }

        // ---------------- client prompts ----------------

        void OnPromptClient(FuinPromptPacket p)
        {
            if (p.Kind == "misshi")
            {
                new GuiDialogMisshi(capi, p, (choice, refs) =>
                    capi.Network.GetChannel(ChannelName).SendPacket(new FuinChoicePacket { RequestId = p.RequestId, Choice = choice, SlotRefs = refs })).TryOpen();
                return;
            }
            if (p.Kind == "message") { new GuiDialogFuinPrompt(capi, p, (_, _) => { }).TryOpen(); return; }
            new GuiDialogFuinPrompt(capi, p, (choice, refs) =>
                capi.Network.GetChannel(ChannelName).SendPacket(new FuinChoicePacket { RequestId = p.RequestId, Choice = choice, SlotRefs = refs })).TryOpen();
        }

        // pending server-side prompts
        class Pending
        {
            public string Kind, Uid;
            public Action<IServerPlayer, FuinChoicePacket> Answer;
            public long ExpireMs;
        }
        readonly Dictionary<long, Pending> pending = new();
        long nextRequest = 1;

        void Ask(IServerPlayer player, FuinPromptPacket p, Action<IServerPlayer, FuinChoicePacket> answer)
        {
            p.RequestId = nextRequest++;
            foreach (var k in pending.Where(x => x.Value.ExpireMs < sapi.World.ElapsedMilliseconds).Select(x => x.Key).ToList()) pending.Remove(k);
            pending[p.RequestId] = new Pending { Kind = p.Kind, Uid = player.PlayerUID, Answer = answer, ExpireMs = sapi.World.ElapsedMilliseconds + 120000 };
            sapi.Network.GetChannel(ChannelName).SendPacket(p, player);
        }

        void OnChoice(IServerPlayer player, FuinChoicePacket p)
        {
            if (!pending.TryGetValue(p.RequestId, out var q) || q.Uid != player.PlayerUID) return;
            pending.Remove(p.RequestId);
            if (p.Choice <= 0) return;
            q.Answer(player, p);
        }
    }
}
