using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    // ---------------- packets ----------------

    /// <summary>Client -> server: the Suppress Chakra key went down (true) or up (false).</summary>
    [ProtoContract]
    public class SuppressHoldPacket
    {
        [ProtoMember(1)] public bool Holding;
    }

    [ProtoContract]
    public class SenseEntry
    {
        /// <summary>0 = a living signature, 1 = a lingering trace.</summary>
        [ProtoMember(1)] public int Kind;
        [ProtoMember(2)] public int Band;
        /// <summary>Who it is, only when the sensor is familiar enough with the signature.</summary>
        [ProtoMember(3)] public string Name;
        /// <summary>Broad category (element or skill line) of a trace.</summary>
        [ProtoMember(4)] public string Category;
        [ProtoMember(5)] public float DX;
        [ProtoMember(6)] public float DY;
        [ProtoMember(7)] public float DZ;
        [ProtoMember(8)] public float Dist;
        [ProtoMember(9)] public double X;
        [ProtoMember(10)] public double Y;
        [ProtoMember(11)] public double Z;
        [ProtoMember(12)] public float AgeHours;
    }

    /// <summary>Server -> client, once a second while Sense Chakra is on.</summary>
    [ProtoContract]
    public class SenseResultPacket
    {
        [ProtoMember(1)] public SenseEntry[] Entries;
        [ProtoMember(2)] public float Range;
    }

    /// <summary>Server -> client, once a second while a chakra-seeing eye is on: auras and cast residue.</summary>
    [ProtoContract]
    public class SeeChakraPacket
    {
        [ProtoMember(1)] public long[] EntityIds;
        [ProtoMember(2)] public float[] Hues;
        [ProtoMember(3)] public int[] Bands;
        [ProtoMember(4)] public double[] TraceXyz;
        [ProtoMember(5)] public float[] TraceHues;
        [ProtoMember(6)] public int[] TraceBands;
    }

    /// <summary>Client -> server: See Through Chakra is focused on this entity (0 = nothing).</summary>
    [ProtoContract]
    public class ChakraLookPacket
    {
        [ProtoMember(1)] public long EntityId;
    }

    [ProtoContract]
    public class ChakraLookInfoPacket
    {
        [ProtoMember(1)] public long EntityId;
        [ProtoMember(2)] public string Text;
    }

    /// <summary>A jutsu's lingering chakra (ND20 p.10-11, Chakra Activities).</summary>
    public class ChakraTrace
    {
        public long Id;
        public double X, Y, Z;
        public int Dim;
        public string Jutsu, Element, Uid;
        public float Chakra;
        public double Start, Last;
    }

    /// <summary>
    /// Chakra signatures, traces, familiarity, Sense / Suppress / See / See Through Chakra.
    /// Rules from ND20 Redux v1.30 p.10-11
    /// (Detecting and Suppressing Chakra, Table 1-1 Chakra Activities).
    ///
    /// Every character has a random signature ID that lives only in this server's save and is never sent to a
    /// client (clients only ever get a colour derived from it). Henge doesn't change it. Signature strength comes
    /// from current chakra with ND20's bands: Suppressed 0, Faint 1-10, Moderate 11-50, Strong 51-99,
    /// Overwhelming 100+. Every chakra spend on the server leaves a trace where it happened, graded by the chakra
    /// spent (Faint 0-5, Moderate 6-15, Strong 16-25, Overwhelming 26+); stronger traces last longer.
    /// </summary>
    public class ChakraSenseSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-chakrasense";
        public const string SenseCode = "sensechakra";
        public const string DropAttr = "shinobiarts:sigdrop";
        const string SaveKey = "shinobiarts-chakrasense";
        public static readonly string[] BandNames = { "Suppressed", "Faint", "Moderate", "Strong", "Overwhelming" };

        static ChakraSenseSystem server;
        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;
        ShinobiConfig Config => chakra.Config;

        // ---- what the current chakra spend belongs to (set by AbilitySystem around casts and drains) ----
        [ThreadStatic] static string ctxJutsu, ctxElement;
        [ThreadStatic] static float ctxCheckCost;

        /// <summary>Server: the chakra spent until <see cref="EndContext"/> belongs to this jutsu.
        /// checkCost (when above 0) is what Suppress Chakra compares instead of each small spend (drains per second).</summary>
        public static void BeginContext(string jutsu, string element, float checkCost = 0f)
        {
            ctxJutsu = jutsu; ctxElement = element; ctxCheckCost = checkCost;
        }

        public static void EndContext() { ctxJutsu = null; ctxElement = null; ctxCheckCost = 0f; }

        /// <summary>Server: the jutsu the chakra being spent right now belongs to, or null.</summary>
        public static string CurrentJutsu => ctxJutsu;

        /// <summary>
        /// Server: like <see cref="BeginContext"/> for a block of code (a jutsu's own upkeep tick), and puts the
        /// previous context back when disposed, so it also works inside a cast.
        /// </summary>
        public static ContextScope Scope(string jutsu, string element = null, float checkCost = 0f)
        {
            var saved = new ContextScope(ctxJutsu, ctxElement, ctxCheckCost);
            BeginContext(jutsu, element, checkCost);
            return saved;
        }

        /// <summary>The context that <see cref="Scope"/> replaced; disposing it restores that context.</summary>
        public readonly struct ContextScope : IDisposable
        {
            readonly string jutsu, element;
            readonly float checkCost;
            public ContextScope(string jutsu, string element, float checkCost) { this.jutsu = jutsu; this.element = element; this.checkCost = checkCost; }
            public void Dispose() => BeginContext(jutsu, element, checkCost);
        }

        // ---------------- saved state ----------------

        class SavedState
        {
            public Dictionary<string, int> Signatures = new();
            public List<ChakraTrace> Traces = new();
            public Dictionary<string, float> Familiar = new();
            public long NextId = 1;
        }

        Dictionary<string, int> signatures = new();
        List<ChakraTrace> traces = new();
        Dictionary<string, float> familiar = new();
        long nextId = 1;
        readonly Dictionary<string, ChakraTrace> lastTrace = new();
        readonly Dictionary<string, long> holdingSince = new();
        readonly Dictionary<string, int> holdStartDrop = new();
        readonly Dictionary<string, long> lastLookMs = new();
        int tickN;

        public override double ExecuteOrder() => 0.3;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<SuppressHoldPacket>()
                .RegisterMessageType<SenseResultPacket>()
                .RegisterMessageType<SeeChakraPacket>()
                .RegisterMessageType<ChakraLookPacket>()
                .RegisterMessageType<ChakraLookInfoPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            server = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            api.Network.GetChannel(ChannelName)
                .SetMessageHandler<SuppressHoldPacket>(OnHold)
                .SetMessageHandler<ChakraLookPacket>(OnLook);
            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.PlayerJoin += p => SignatureOf(p.PlayerUID);
            api.Event.PlayerDisconnect += p => { holdingSince.Remove(p.PlayerUID); holdStartDrop.Remove(p.PlayerUID); };
            api.Event.RegisterGameTickListener(Tick, 1000);
        }

        public override void Dispose() { if (server == this) server = null; }

        public static ChakraSenseSystem Server => server;

        // Source: ND20 Redux v1.30 p.11 (Sense Chakra ability; Detecting and Suppressing Chakra). Not a jutsu, so no seals.
        public static JutsuInfo CatalogEntry()
            => new JutsuInfo { Code = SenseCode, English = "Sense Chakra", Rank = "E", Skill = SkillSystem.ChakraControl };

        public static NinjaAbility AbilityEntry()
            => new NinjaAbility
            {
                Code = SenseCode,
                Name = "Sense Chakra",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };

        public static float DrainPerSecond(ShinobiConfig c, Entity e)
            => c.SenseChakraChakraPerSecond * ProficiencySystem.CostMul(e, SenseCode) * PerkSystem.BranchCostMul(e, "chakracontrol");

        void Load()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes == null || bytes.Length == 0) return;
                var s = JsonConvert.DeserializeObject<SavedState>(Encoding.UTF8.GetString(bytes));
                signatures = s?.Signatures ?? new();
                traces = s?.Traces ?? new();
                familiar = s?.Familiar ?? new();
                nextId = Math.Max(1, s?.NextId ?? 1);
            }
            catch (Exception ex) { sapi.Logger.Error("[shinobiarts] Could not read chakra signatures and traces: {0}", ex.Message); }
        }

        void Save()
        {
            var s = new SavedState { Signatures = signatures, Traces = traces, Familiar = familiar, NextId = nextId };
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(s)));
        }

        double Now => sapi.World.Calendar.TotalHours;

        // ---------------- signatures ----------------

        int SignatureOf(string uid)
        {
            if (uid == null) return 0;
            if (!signatures.TryGetValue(uid, out int sig))
            {
                do sig = sapi.World.Rand.Next(1, int.MaxValue); while (signatures.ContainsValue(sig));
                signatures[uid] = sig;
            }
            return sig;
        }

        /// <summary>The colour (hue 0..1) a See Chakra user sees for this player. Derived from the signature; the ID never leaves the server.</summary>
        public float Hue(string uid)
        {
            uint h = (uint)SignatureOf(uid) * 2654435761u;
            return ((h >> 8) & 0xFFFF) / 65536f;
        }

        /// <summary>ND20 signature band from current chakra: 0 Suppressed, 1 Faint (1-10), 2 Moderate (11-50), 3 Strong (51-99), 4 Overwhelming (100+).</summary>
        public static int NaturalBand(float current)
        {
            if (current <= 0f) return 0;
            if (current <= 10f) return 1;
            if (current <= 50f) return 2;
            if (current < 100f) return 3;
            return 4;
        }

        /// <summary>Signature band as others sense it, after Suppress Chakra.</summary>
        public static int Band(Entity e)
        {
            if (e is not EntityPlayer || !e.Alive) return 0;
            int drop = e.WatchedAttributes.GetInt(DropAttr);
            return Math.Max(0, NaturalBand(ChakraSystem.GetCurrent(e)) - drop);
        }

        /// <summary>ND20 Table 1-1: the band of a chakra activity from the chakra spent.</summary>
        public static int ActivityBand(float spent)
        {
            if (spent <= 5f) return 1;
            if (spent <= 15f) return 2;
            if (spent <= 25f) return 3;
            return 4;
        }

        public double TraceLifeHours(int band) => band switch
        {
            1 => Config.TraceHoursFaint,
            2 => Config.TraceHoursModerate,
            3 => Config.TraceHoursStrong,
            _ => Config.TraceHoursOverwhelming
        };

        // ---------------- familiarity ----------------

        static string Pair(string observer, string target) => observer + ">" + target;

        public float FamiliarSeconds(string observer, string target)
            => observer != null && target != null && familiar.TryGetValue(Pair(observer, target), out float s) ? s : 0f;

        /// <summary>Can the observer put a name to this signature at this band? (Met: Strong+; acquaintance: Moderate+; intimate: Faint+.)</summary>
        public bool CanName(string observer, string target, int band)
        {
            if (observer == null || target == null || band <= 0) return false;
            if (observer == target) return true;
            float s = FamiliarSeconds(observer, target);
            if (s >= Config.FamiliarIntimateSeconds) return true;
            if (s >= Config.FamiliarAcquaintSeconds) return band >= 2;
            if (s >= Config.FamiliarMetSeconds) return band >= 3;
            return false;
        }

        public string NameOf(string uid)
        {
            if (uid == null) return null;
            return sapi.World.PlayerByUid(uid)?.PlayerName ?? sapi.PlayerData.GetPlayerDataByUid(uid)?.LastKnownPlayername ?? "?";
        }

        /// <summary>The name to show this observer, or null when they can't tell who it is.</summary>
        public string NameFor(string observer, string target, int band)
            => CanName(observer, target, band) ? (observer == target ? Lang.Get("shinobiarts:sense-you") : NameOf(target)) : null;

        /// <summary>Players this observer has at least met (for Misshi's reader list).</summary>
        public List<string> MetPlayers(string observer)
        {
            string prefix = observer + ">";
            return familiar.Where(kv => kv.Key.StartsWith(prefix) && kv.Value >= Config.FamiliarMetSeconds)
                .Select(kv => kv.Key.Substring(prefix.Length)).ToList();
        }

        void TickFamiliarity(float dt)
        {
            var players = sapi.World.AllOnlinePlayers.Select(p => p.Entity).Where(e => e != null && e.Alive).ToList();
            double r2 = Config.FamiliarityRange * Config.FamiliarityRange;
            foreach (var a in players)
                foreach (var b in players)
                {
                    if (a == b || a.Pos.Dimension != b.Pos.Dimension) continue;
                    if (a.Pos.SquareDistanceTo(b.Pos) > r2) continue;
                    if (Band(b) <= 0) continue;    // a suppressed signature can't be learned
                    string k = Pair(a.PlayerUID, b.PlayerUID);
                    familiar.TryGetValue(k, out float s);
                    familiar[k] = Math.Min(s + dt, Config.FamiliarIntimateSeconds * 2f);
                }
        }

        // ---------------- traces ----------------

        /// <summary>Server: called by ChakraSystem.Spend for every chakra spend.</summary>
        public static void OnSpend(Entity e, float amount)
        {
            var s = server;
            if (s == null || amount <= 0f || e is not EntityPlayer ep || e.World.Side != EnumAppSide.Server) return;
            try { s.RecordSpend(ep, amount); }
            catch (Exception ex) { s.sapi.Logger.Warning("[shinobiarts] chakra trace: {0}", ex.Message); }
        }

        void RecordSpend(EntityPlayer e, float amount)
        {
            string uid = e.PlayerUID;
            SignatureOf(uid);
            string jutsu = ctxJutsu ?? "";
            string element = ctxElement;

            // Suppress Chakra breaks unless the jutsu costs less than Chakra Control level / 20.
            int drop = e.WatchedAttributes.GetInt(DropAttr);
            float check = ctxCheckCost > 0f ? ctxCheckCost : amount;
            if (drop > 0 && check >= SkillSystem.GetLevel(e, "chakracontrol") * Config.SuppressFreeCostPerLevel)
            {
                SetDrop(e, 0);
                holdingSince.Remove(uid);
                (e.Player as IServerPlayer)?.SendMessage(GlobalConstants.GeneralChatGroup,
                    Lang.Get("shinobiarts:suppress-broken", BandNames[Band(e)]), EnumChatType.Notification);
            }

            double now = Now;
            string key = uid + "/" + jutsu;
            var pos = e.Pos;
            if (lastTrace.TryGetValue(key, out var t) && t.Dim == pos.Dimension && now - t.Last < Config.TraceMergeHours
                && (t.X - pos.X) * (t.X - pos.X) + (t.Y - pos.Y) * (t.Y - pos.Y) + (t.Z - pos.Z) * (t.Z - pos.Z) <= Config.TraceMergeDistance * Config.TraceMergeDistance
                && traces.Contains(t))
            {
                t.Chakra += amount;
                t.Last = now;
                return;
            }
            t = new ChakraTrace
            {
                Id = nextId++,
                X = pos.X,
                Y = pos.Y + 0.5,
                Z = pos.Z,
                Dim = pos.Dimension,
                Jutsu = jutsu,
                Element = element,
                Uid = uid,
                Chakra = amount,
                Start = now,
                Last = now
            };
            traces.Add(t);
            lastTrace[key] = t;
            if (traces.Count > Config.MaxChakraTraces) traces.RemoveRange(0, traces.Count - Config.MaxChakraTraces);
        }

        void PruneTraces()
        {
            double now = Now;
            traces.RemoveAll(t => now - t.Last > TraceLifeHours(ActivityBand(t.Chakra)));
            foreach (var k in lastTrace.Where(kv => now - kv.Value.Last > 1).Select(kv => kv.Key).ToList()) lastTrace.Remove(k);
        }

        /// <summary>Live traces within a radius that were last fed no more than maxAgeHours ago, newest first.</summary>
        public List<ChakraTrace> TracesNear(Vec3d pos, int dim, double radius, double maxAgeHours)
        {
            double now = Now, r2 = radius * radius;
            return traces.Where(t => t.Dim == dim && now - t.Last <= maxAgeHours && now - t.Last <= TraceLifeHours(ActivityBand(t.Chakra))
                    && (t.X - pos.X) * (t.X - pos.X) + (t.Y - pos.Y) * (t.Y - pos.Y) + (t.Z - pos.Z) * (t.Z - pos.Z) <= r2)
                .OrderByDescending(t => t.Last).ToList();
        }

        public void RemoveTraces(IEnumerable<ChakraTrace> list)
        {
            var set = new HashSet<long>(list.Select(t => t.Id));
            traces.RemoveAll(t => set.Contains(t.Id));
        }

        public double HoursAgo(ChakraTrace t) => Math.Max(0, Now - t.Last);

        /// <summary>Broad category of a jutsu for Sense Chakra (ND20: you can't tell which technique, only a broad category).</summary>
        /// <summary>Display name of an element or skill line ("Fire", "Genjutsu"); unknown codes are capitalised.</summary>
        public static string CatName(string code)
        {
            if (string.IsNullOrEmpty(code)) return Lang.Get("shinobiarts:sense-cat-chakra");
            string s = Lang.Get("shinobiarts:sense-cat-" + code);
            return s.StartsWith("shinobiarts:") ? char.ToUpperInvariant(code[0]) + code.Substring(1) : s;
        }

        public static string Category(string jutsu, string element)
        {
            if (!string.IsNullOrEmpty(element)) return CatName(element);
            string skill = AbilitySystem.Get(jutsu)?.Skill ?? JutsuCatalog.Get(jutsu)?.Skill;
            return CatName(skill);
        }

        // ---------------- Suppress Chakra ----------------

        void SetDrop(EntityPlayer e, int drop)
        {
            if (e.WatchedAttributes.GetInt(DropAttr) == drop) return;
            e.WatchedAttributes.SetInt(DropAttr, drop);
            e.WatchedAttributes.MarkPathDirty(DropAttr);
        }

        void OnHold(IServerPlayer player, SuppressHoldPacket p)
        {
            var e = player.Entity;
            if (e == null) return;
            if (p.Holding)
            {
                if (holdingSince.ContainsKey(player.PlayerUID)) return;
                holdingSince[player.PlayerUID] = sapi.World.ElapsedMilliseconds;
                holdStartDrop[player.PlayerUID] = e.WatchedAttributes.GetInt(DropAttr);
            }
            else holdingSince.Remove(player.PlayerUID);
        }

        void TickSuppress()
        {
            long nowMs = sapi.World.ElapsedMilliseconds;
            foreach (var kv in holdingSince.ToList())
            {
                var e = sapi.World.PlayerByUid(kv.Key)?.Entity;
                if (e == null || !e.Alive) { holdingSince.Remove(kv.Key); continue; }
                float secs = (nowMs - kv.Value) / 1000f;
                int start = holdStartDrop.TryGetValue(kv.Key, out int sd) ? sd : 0;
                // ND20 p.11 / user rule: the first band takes 15 s, every further band 30 s more.
                int steps = start == 0
                    ? (secs < Config.SuppressFirstSeconds ? 0 : 1 + (int)((secs - Config.SuppressFirstSeconds) / Config.SuppressNextSeconds))
                    : (int)(secs / Config.SuppressNextSeconds);
                int natural = NaturalBand(ChakraSystem.GetCurrent(e));
                int drop = Math.Min(Math.Max(1, natural), start + steps);
                int old = e.WatchedAttributes.GetInt(DropAttr);
                if (drop > old)
                {
                    SetDrop(e, drop);
                    (e.Player as IServerPlayer)?.SendMessage(GlobalConstants.GeneralChatGroup,
                        Lang.Get("shinobiarts:suppress-step", BandNames[Math.Max(0, natural - drop)]), EnumChatType.Notification);
                    skills.AddSkillUse(e, "chakracontrol", Config.SuppressXpPerStep);
                }
            }
        }

        // ---------------- periodic ----------------

        void Tick(float dt)
        {
            tickN++;
            TickSuppress();
            if (tickN % 5 == 0) TickFamiliarity(5f);
            if (tickN % 30 == 0) PruneTraces();
            var ch = sapi.Network.GetChannel(ChannelName);
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e == null || !e.Alive) continue;
                if (AbilitySystem.IsActive(e, SenseCode)) ch.SendPacket(BuildSense(e), p);
                if (SeesChakra(e)) ch.SendPacket(BuildSee(e), p);
            }
        }

        public float SenseRange(Entity e)
            => Math.Max(Config.SenseChakraStartRange, SkillSystem.GetLevel(e, SkillSystem.ChakraControl) * Config.SenseChakraRangePerLevel)
               * JutsuMods.ReachMul(e, SenseCode);

        SenseResultPacket BuildSense(EntityPlayer e)
        {
            float range = SenseRange(e);
            var list = new List<(SenseEntry entry, double d)>();
            var me = e.Pos.XYZ;
            foreach (var other in sapi.World.AllOnlinePlayers)
            {
                var o = other.Entity;
                if (o == null || o == e || !o.Alive || o.Pos.Dimension != e.Pos.Dimension) continue;
                double d = o.Pos.DistanceTo(e.Pos.XYZ);
                if (d > range) continue;
                int band = Band(o);
                if (band <= 0) continue;
                list.Add((Entry(0, band, NameFor(e.PlayerUID, other.PlayerUID, band), null, me, o.Pos.XYZ.AddCopy(0, 1, 0), d, 0), d));
            }
            foreach (var t in TracesNear(me, e.Pos.Dimension, range, double.MaxValue))
            {
                if (t.Uid == e.PlayerUID) continue;
                var tp = new Vec3d(t.X, t.Y, t.Z);
                double d = tp.DistanceTo(me);
                int band = ActivityBand(t.Chakra);
                list.Add((Entry(1, band, NameFor(e.PlayerUID, t.Uid, band), Category(t.Jutsu, t.Element), me, tp, d, (float)HoursAgo(t)), d));
            }
            var entries = list.OrderBy(x => x.entry.Kind).ThenByDescending(x => x.entry.Band).ThenBy(x => x.d).Take(Config.SenseMaxEntries).Select(x => x.entry).ToArray();
            return new SenseResultPacket { Entries = entries, Range = range };
        }

        static SenseEntry Entry(int kind, int band, string name, string cat, Vec3d from, Vec3d to, double d, float age)
        {
            var s = new SenseEntry { Kind = kind, Band = band, Name = name, Category = cat, AgeHours = age };
            if (band >= 2)
            {
                double dx = to.X - from.X, dz = to.Z - from.Z, h = Math.Sqrt(dx * dx + dz * dz);
                if (h > 0.01) { s.DX = (float)(dx / h); s.DZ = (float)(dz / h); }
                s.DY = (float)(to.Y - from.Y);
            }
            if (band >= 3) s.Dist = (float)(Math.Round(d / 2.0) * 2.0);   // approximate distance
            if (band >= 4) { s.Dist = (float)d; s.X = to.X; s.Y = to.Y; s.Z = to.Z; }
            return s;
        }

        // ---------------- See Chakra / See Through Chakra ----------------

        /// <summary>See Chakra: Byakugan (ND20 p.312) and Sharingan (ND20, Sharingan: See Chakra while active).</summary>
        public static bool SeesChakra(Entity e)
            => AbilitySystem.IsActive(e, VisionJutsu.Byakugan) || AbilitySystem.IsActive(e, VisionJutsu.Sharingan);

        /// <summary>See Through Chakra: Byakugan (ND20 p.312, concentrating to See Through Chakra).</summary>
        public static bool SeesThrough(Entity e) => AbilitySystem.IsActive(e, VisionJutsu.Byakugan);

        SeeChakraPacket BuildSee(EntityPlayer e)
        {
            var ids = new List<long>(); var hues = new List<float>(); var bands = new List<int>();
            double r = Config.SeeChakraRange;
            foreach (var other in sapi.World.AllOnlinePlayers)
            {
                var o = other.Entity;
                if (o == null || !o.Alive || o.Pos.Dimension != e.Pos.Dimension || o.Pos.DistanceTo(e.Pos.XYZ) > r) continue;
                int band = o == e ? NaturalBand(ChakraSystem.GetCurrent(o)) : Band(o);
                if (band <= 0) continue;
                ids.Add(o.EntityId); hues.Add(Hue(other.PlayerUID)); bands.Add(band);
            }
            var xyz = new List<double>(); var th = new List<float>(); var tb = new List<int>();
            foreach (var t in TracesNear(e.Pos.XYZ, e.Pos.Dimension, Config.SeeChakraTraceRange, double.MaxValue).Take(60))
            {
                xyz.Add(t.X); xyz.Add(t.Y); xyz.Add(t.Z);
                th.Add(Hue(t.Uid)); tb.Add(ActivityBand(t.Chakra));
            }
            return new SeeChakraPacket { EntityIds = ids.ToArray(), Hues = hues.ToArray(), Bands = bands.ToArray(), TraceXyz = xyz.ToArray(), TraceHues = th.ToArray(), TraceBands = tb.ToArray() };
        }

        void OnLook(IServerPlayer player, ChakraLookPacket p)
        {
            var e = player.Entity;
            if (e == null || p.EntityId == 0 || !SeesThrough(e)) return;
            long now = sapi.World.ElapsedMilliseconds;
            if (lastLookMs.TryGetValue(player.PlayerUID, out long last) && now - last < 300) return;
            lastLookMs[player.PlayerUID] = now;
            var target = sapi.World.GetEntityById(p.EntityId);
            if (target == null || target.Pos.DistanceTo(e.Pos.XYZ) > Config.SeeChakraRange) return;
            sapi.Network.GetChannel(ChannelName).SendPacket(new ChakraLookInfoPacket { EntityId = p.EntityId, Text = Describe(e, target) }, player);
        }

        /// <summary>See Through Chakra (ND20 p.11): constructs, bloodline abilities in use, Speed and Strength techniques in use.</summary>
        string Describe(EntityPlayer viewer, Entity target)
        {
            var lines = new List<string>();
            switch (target)
            {
                case EntityShadowClone:
                    lines.Add(Lang.Get("shinobiarts:seethrough-clone")); break;
                case EntitySummon:
                    lines.Add(Lang.Get("shinobiarts:seethrough-summon")); break;
                case EntityDisguise:
                    lines.Add(Lang.Get("shinobiarts:seethrough-henge")); break;
                case EntityIllusionBlock:
                    lines.Add(Lang.Get("shinobiarts:seethrough-illusion")); break;
            }
            if (target is EntityPlayer tp)
            {
                int band = Band(tp);
                string name = band > 0 && FamiliarSeconds(viewer.PlayerUID, tp.PlayerUID) >= Config.FamiliarIntimateSeconds ? NameOf(tp.PlayerUID) : null;
                lines.Add(Lang.Get("shinobiarts:seethrough-signature", BandNames[band]) + (name != null ? " (" + name + ")" : ""));
                if (AbilitySystem.IsActive(tp, "henge")) lines.Add(Lang.Get("shinobiarts:seethrough-henge"));
                foreach (var a in AbilitySystem.Abilities)
                {
                    if (!AbilitySystem.IsActive(tp, a.Code)) continue;
                    if (a.Bloodline != null) lines.Add(Lang.Get("shinobiarts:seethrough-bloodline", a.Name));
                    else if (a.Kind == AbilityKind.Continuous && a.Skill == "taijutsu") lines.Add(Lang.Get("shinobiarts:seethrough-rank", a.Name));
                }
            }
            if (lines.Count == 0) lines.Add(Lang.Get("shinobiarts:seethrough-nothing"));
            return string.Join("\n", lines);
        }
    }
}
