using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace ShinobiArts
{
    /// <summary>Settings for the shared temporary-blocks system. Lives in shinobiarts.json under "TemporaryBlocks".</summary>
    public class TemporaryBlocksConfig
    {
        /// <summary>How often the system places or restores a batch of blocks (milliseconds).</summary>
        public int TickIntervalMs = 100;

        /// <summary>Most blocks placed or restored per tick, shared by every active jutsu.</summary>
        public int BlocksPerTick = 200;

        /// <summary>Most blocks one jutsu cast may change.</summary>
        public int MaxBlocksPerJob = 2000;

        /// <summary>Most temporary blocks in the world at once (all players). New casts are refused above this.</summary>
        public int MaxActiveBlocks = 20000;

        /// <summary>Seconds a temporary block lasts when a jutsu doesn't say.</summary>
        public float DefaultDurationSeconds = 30f;

        /// <summary>Skip blocks inside land claims the caster can't build in.</summary>
        public bool RespectLandClaims = true;

        /// <summary>Whether a temporary block a player breaks drops itself. Off stops jutsu from making free stone.</summary>
        public bool DropItemsWhenBroken = false;

        /// <summary>Blocks the system never replaces (wildcards allowed, e.g. "game:meteorite-*").</summary>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> ProtectedBlocks = new List<string> { "game:mantle" };

        /// <summary>Blocks needing at least this mining tier are never replaced (5 = above steel).</summary>
        public int ProtectedMiningTier = 6;

        /// <summary>Restoring a block in an unloaded chunk: load that chunk so the block is put back now (otherwise it waits until someone visits).</summary>
        public bool LoadChunksToRestore = true;

        /// <summary>Seconds between tries for blocks whose chunk wasn't loaded.</summary>
        public float RetryUnloadedSeconds = 5f;

        public void Clamp()
        {
            TickIntervalMs = GameMath.Clamp(TickIntervalMs, 20, 2000);
            BlocksPerTick = GameMath.Clamp(BlocksPerTick, 1, 10000);
            MaxBlocksPerJob = Math.Max(1, MaxBlocksPerJob);
            MaxActiveBlocks = Math.Max(MaxBlocksPerJob, MaxActiveBlocks);
            DefaultDurationSeconds = Math.Max(1f, DefaultDurationSeconds);
            RetryUnloadedSeconds = Math.Max(0.5f, RetryUnloadedSeconds);
            // Files saved before 0.105.6 repeat these entries once per game start.
            ProtectedBlocks = (ProtectedBlocks ?? new List<string>()).Distinct().ToList();
        }
    }

    public enum TempJobState { Placing, Waiting, Restoring, Done }

    /// <summary>One cast's worth of temporary blocks.</summary>
    public class TempBlockJob
    {
        public int Id;
        /// <summary>Which jutsu made it (shown in /sa tempblocks list).</summary>
        public string Source;
        public string OwnerUid;
        public string OwnerName;
        /// <summary>How long the blocks stay once placed. 0 or less = permanent (nothing is recorded or restored).</summary>
        public float DurationSeconds;
        /// <summary>Solid blocks only go where the current block is replaceable (air, grass, snow, water) unless this is set.</summary>
        public bool ReplaceSolid;
        public TempJobState State;
        /// <summary>Most blocks this job places per tick (0 = no limit beyond the shared budget). Lets a wall rise row by row.</summary>
        public int MaxPerTick;

        /// <summary>Blocks still to place, in order.</summary>
        internal List<TempBlockChange> Pending = new();
        internal int PendingCursor;
        /// <summary>Blocks this job actually changed, in the order placed.</summary>
        internal List<TempBlockRecord> Placed = new();
        /// <summary>Restore: blocks whose chunk wasn't loaded, retried later.</summary>
        internal List<TempBlockRecord> Deferred = new();
        internal int RestoreCursor;
        internal long ExpireAtMs;
        internal long NextRetryMs;
        internal int Skipped;

        public bool Permanent => DurationSeconds <= 0;
        public int PlacedCount => Placed.Count + Deferred.Count;
        public int PendingCount => Math.Max(0, Pending.Count - PendingCursor);
        public int SkippedCount => Skipped;
    }

    /// <summary>A requested change. Null layer = leave that layer as it is.</summary>
    public struct TempBlockChange
    {
        public BlockPos Pos;
        public Block Solid;
        public Block Fluid;
    }

    /// <summary>What a block was before, and what we made it. Block ids are for this save; codes are used when saving.</summary>
    public class TempBlockRecord
    {
        public BlockPos Pos;
        public int OrigSolid, OrigFluid, NewSolid, NewFluid;
    }

    /// <summary>
    /// Collects the blocks for one cast. Get one from <see cref="TemporaryBlocks.Begin"/>, add blocks, then <see cref="Commit"/>.
    /// Nothing is checked or changed until the blocks are placed, a batch per tick.
    /// </summary>
    public class TempBlockBuilder
    {
        readonly TemporaryBlocks system;
        internal readonly TempBlockJob Job;
        readonly Dictionary<BlockPos, int> index = new();

        internal TempBlockBuilder(TemporaryBlocks system, TempBlockJob job) { this.system = system; Job = job; }

        public int Count => Job.Pending.Count;

        /// <summary>Let solid blocks replace existing terrain (pits, mud swaps, ice over water). Off by default: walls only fill air and plants.</summary>
        public TempBlockBuilder ReplacingSolid(bool on = true) { Job.ReplaceSolid = on; return this; }

        /// <summary>Place at most this many blocks per tick (e.g. one row of a wall per tick so it visibly rises).</summary>
        public TempBlockBuilder Rate(int blocksPerTick) { Job.MaxPerTick = Math.Max(0, blocksPerTick); return this; }

        /// <summary>Change one or both layers. Null leaves that layer alone. A later call for the same spot replaces the earlier one.</summary>
        public TempBlockBuilder Set(BlockPos pos, Block solid, Block fluid)
        {
            if (pos == null || (solid == null && fluid == null)) return this;
            var change = new TempBlockChange { Pos = pos.Copy(), Solid = solid, Fluid = fluid };
            if (index.TryGetValue(change.Pos, out int i)) Job.Pending[i] = change;
            else { index[change.Pos] = Job.Pending.Count; Job.Pending.Add(change); }
            return this;
        }

        /// <summary>Place a solid block and clear any water there (an earth wall rising out of a pond).</summary>
        public TempBlockBuilder Solid(BlockPos pos, Block block) => Set(pos, block, block == null ? null : system.Air);

        /// <summary>Place a liquid (or ice-like fluid layer block) without touching the solid layer.</summary>
        public TempBlockBuilder Fluid(BlockPos pos, Block fluid) => Set(pos, null, fluid);

        /// <summary>Empty the spot: solid to air and no liquid (pits, trenches). Implies replacing solid blocks.</summary>
        public TempBlockBuilder Remove(BlockPos pos) { Job.ReplaceSolid = true; return Set(pos, system.Air, system.Air); }

        public TempBlockBuilder Solid(IEnumerable<BlockPos> positions, Block block) { foreach (var p in positions) Solid(p, block); return this; }
        public TempBlockBuilder Fluid(IEnumerable<BlockPos> positions, Block fluid) { foreach (var p in positions) Fluid(p, fluid); return this; }
        public TempBlockBuilder Remove(IEnumerable<BlockPos> positions) { foreach (var p in positions) Remove(p); return this; }

        /// <summary>Queue the blocks. Returns the job, or null with a reason (too many blocks, nothing to place).</summary>
        public TempBlockJob Commit(out string error) => system.Commit(this, out error);
    }

    /// <summary>
    /// Shared temporary-terrain system for Earth, Water, Ice and Wood jutsu (server only).
    ///
    /// Usage from a jutsu:
    /// <code>
    /// var tb = sapi.ModLoader.GetModSystem&lt;TemporaryBlocks&gt;();
    /// var job = tb.Begin("doryuheki", player, 30f)
    ///             .Solid(TempShapes.Wall(origin, facing, 5, 3, 1), stone)
    ///             .Commit(out string error);
    /// </code>
    ///
    /// How it works:
    /// - Blocks go in over several ticks (BlocksPerTick every TickIntervalMs, shared by all casts), using one bulk accessor per tick.
    /// - Right before each block changes, the old solid and liquid layers are recorded.
    /// - Skipped: spots holding a block entity (chests, crocks, forges), protected blocks (mantle), land claims
    ///   the caster can't build in, unloaded chunks, and spots another temporary job already owns.
    /// - The timer starts when the last block is in. Then blocks go back newest first, a batch per tick.
    ///   A spot is put back only if it still holds our block or was broken to air; anything a player built there stays.
    /// - The restore list is saved with the world (timers pause while the server is off), so restarts and chunk unloads
    ///   don't leave blocks forever. Blocks in unloaded chunks are restored once the chunk is loaded.
    ///
    /// The game's revertable block accessor was considered and not used: its undo history is in memory only (lost on restart)
    /// and undoes whole commits in stack order, so overlapping jutsu with different timers can't be reverted independently.
    /// </summary>
    public class TemporaryBlocks : ModSystem
    {
        const string SaveKey = "shinobiarts-tempblocks";

        ICoreServerAPI sapi;
        TemporaryBlocksConfig cfg;
        readonly List<TempBlockJob> jobs = new();
        /// <summary>Every spot a live job changed, and which job owns it.</summary>
        readonly Dictionary<BlockPos, TempBlockJob> owned = new();
        int nextId = 1;
        bool dirty;

        Block air;
        internal Block Air => air ??= sapi.World.GetBlock(0);
        /// <summary>Spots restored this tick: the world read accessor doesn't see them yet, so placing there waits a tick.</summary>
        readonly HashSet<BlockPos> touchedThisTick = new();
        /// <summary>Spots restored this tick whose neighbouring liquid must be told (see <see cref="WakeLiquidsAround"/>).</summary>
        readonly List<BlockPos> restoredThisTick = new();

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override double ExecuteOrder() => 0.21; // after AdminCommands (0.2) so /shinobi exists

        public TemporaryBlocksConfig Config => cfg;
        public IReadOnlyList<TempBlockJob> Jobs => jobs;
        public int ActiveBlocks => owned.Count;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config.TemporaryBlocks ?? new TemporaryBlocksConfig();

            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.BreakBlock += OnBreakBlock;
            api.Event.RegisterGameTickListener(_ => Tick(), cfg.TickIntervalMs);

            TempBlocksCommands.Register(api, this);
        }

        // ================= Public API =================

        /// <summary>Start a cast. Owner is used for land claim checks (null = refuse any claimed spot). Duration null = config default; 0 or less = permanent.</summary>
        public TempBlockBuilder Begin(string source, IPlayer owner, float? durationSeconds = null)
        {
            var job = new TempBlockJob
            {
                Source = source ?? "unknown",
                OwnerUid = owner?.PlayerUID,
                OwnerName = owner?.PlayerName,
                DurationSeconds = durationSeconds ?? cfg.DefaultDurationSeconds,
                State = TempJobState.Placing
            };
            return new TempBlockBuilder(this, job);
        }

        // ================= Liquid guards =================

        /// <summary>
        /// A box where a jutsu put temporary liquid. Placed liquid that flows out of its recorded spots
        /// (into new spots the restore list doesn't know about) is found and drained by sweeps after the jutsu ends.
        /// Liquid that was already in the box when the guard was made is never touched.
        /// </summary>
        public class LiquidGuard
        {
            public int Id;
            public int MinX, MinY, MinZ, MaxX, MaxY, MaxZ, Dim;
            /// <summary>Liquid codes to drain (e.g. "water"); other liquids (lava) are left alone.</summary>
            public HashSet<string> Liquids = new();
            /// <summary>Spots that held liquid before the jutsu.</summary>
            public HashSet<BlockPos> Existing = new();
            /// <summary>Game-time ms of the sweeps still to run (empty until the jutsu schedules them).</summary>
            public List<long> SweepAtMs = new();
        }

        readonly List<LiquidGuard> guards = new();
        int nextGuardId = 1;

        /// <summary>
        /// Record the liquid already inside a box before a jutsu adds liquid of these kinds there.
        /// Call <see cref="SweepLiquids"/> when the jutsu ends to drain whatever spread.
        /// </summary>
        public LiquidGuard GuardLiquids(BlockPos min, BlockPos max, params string[] liquidCodes)
        {
            var ba = sapi.World.BlockAccessor;
            var g = new LiquidGuard
            {
                Id = nextGuardId++,
                MinX = Math.Min(min.X, max.X),
                MinY = Math.Max(1, Math.Min(min.Y, max.Y)),
                MinZ = Math.Min(min.Z, max.Z),
                MaxX = Math.Max(min.X, max.X),
                MaxY = Math.Min(ba.MapSizeY - 2, Math.Max(min.Y, max.Y)),
                MaxZ = Math.Max(min.Z, max.Z),
                Dim = min.dimension
            };
            foreach (var c in liquidCodes) if (!string.IsNullOrEmpty(c)) g.Liquids.Add(c);
            var p = new BlockPos(0, 0, 0, g.Dim);
            for (int x = g.MinX; x <= g.MaxX; x++)
                for (int y = g.MinY; y <= g.MaxY; y++)
                    for (int z = g.MinZ; z <= g.MaxZ; z++)
                    {
                        p.Set(x, y, z);
                        var f = ba.GetBlock(p, BlockLayersAccess.Fluid);
                        if (f != null && f.Id != 0) g.Existing.Add(p.Copy());
                    }
            guards.Add(g);
            dirty = true;
            return g;
        }

        /// <summary>Forget a guard without sweeping (the liquid is meant to stay).</summary>
        public void DropGuard(LiquidGuard g) { if (g != null && guards.Remove(g)) dirty = true; }

        /// <summary>Grow a guard's box downwards (a wave running downhill), recording the liquid already in the new layers.</summary>
        public void ExtendGuardDown(LiquidGuard g, int newMinY)
        {
            newMinY = Math.Max(1, newMinY);
            if (g == null || newMinY >= g.MinY) return;
            var ba = sapi.World.BlockAccessor;
            var p = new BlockPos(0, 0, 0, g.Dim);
            for (int x = g.MinX; x <= g.MaxX; x++)
                for (int y = newMinY; y < g.MinY; y++)
                    for (int z = g.MinZ; z <= g.MaxZ; z++)
                    {
                        p.Set(x, y, z);
                        var f = ba.GetBlock(p, BlockLayersAccess.Fluid);
                        if (f != null && f.Id != 0) g.Existing.Add(p.Copy());
                    }
            g.MinY = newMinY;
            dirty = true;
        }

        /// <summary>Drain stray liquid in the guard's box this many seconds from now (several sweeps catch water still flowing).</summary>
        public void SweepLiquids(LiquidGuard g, params float[] secondsFromNow)
        {
            if (g == null) return;
            long now = sapi.World.ElapsedMilliseconds;
            foreach (var s in secondsFromNow) g.SweepAtMs.Add(now + (long)(Math.Max(0f, s) * 1000));
            g.SweepAtMs.Sort();
            dirty = true;
        }

        void TickGuards(long now)
        {
            for (int i = guards.Count - 1; i >= 0; i--)
            {
                var g = guards[i];
                if (g.SweepAtMs.Count == 0 || now < g.SweepAtMs[0]) continue;
                g.SweepAtMs.RemoveAt(0);
                Sweep(g);
                if (g.SweepAtMs.Count == 0) { guards.RemoveAt(i); dirty = true; }
            }
        }

        /// <returns>How many spots were drained.</returns>
        int Sweep(LiquidGuard g)
        {
            var ba = sapi.World.BlockAccessor;
            IBulkBlockAccessor w = null;
            var removed = new List<BlockPos>();
            int n = 0;
            var p = new BlockPos(0, 0, 0, g.Dim);
            for (int x = g.MinX; x <= g.MaxX; x++)
                for (int z = g.MinZ; z <= g.MaxZ; z++)
                {
                    p.Set(x, g.MinY, z);
                    if (ba.GetChunkAtBlockPos(p) == null) continue;
                    for (int y = g.MinY; y <= g.MaxY; y++)
                    {
                        p.Set(x, y, z);
                        var f = ba.GetBlock(p, BlockLayersAccess.Fluid);
                        if (f == null || f.Id == 0 || f.LiquidCode == null || !g.Liquids.Contains(f.LiquidCode)) continue;
                        if (g.Existing.Contains(p) || owned.ContainsKey(p)) continue;
                        (w ??= sapi.World.GetBlockAccessorBulkUpdate(true, true)).SetBlock(0, p, BlockLayersAccess.Fluid);
                        removed.Add(p.Copy());
                        n++;
                    }
                }
            w?.Commit();
            WakeLiquidsAround(removed);
            return n;
        }

        /// <summary>
        /// Tell liquid next to these spots that its neighbour changed. Bulk block writes don't do this
        /// (unlike a player breaking a block), so flowing water that was fed by liquid we just removed
        /// would otherwise sit there forever instead of drying up. The game then drains it normally.
        /// </summary>
        public void WakeLiquidsAround(IReadOnlyCollection<BlockPos> changed)
        {
            if (changed == null || changed.Count == 0) return;
            var ba = sapi.World.BlockAccessor;
            var set = changed as HashSet<BlockPos> ?? new HashSet<BlockPos>(changed);
            var woken = new HashSet<BlockPos>();
            foreach (var pos in changed)
            {
                foreach (var face in BlockFacing.ALLFACES)
                {
                    var np = pos.AddCopy(face);
                    if (set.Contains(np) || !woken.Add(np)) continue;
                    if (ba.GetChunkAtBlockPos(np) == null) continue;
                    var f = ba.GetBlock(np, BlockLayersAccess.Fluid);
                    if (f == null || f.Id == 0 || f.LiquidCode == null) continue;
                    try { f.OnNeighbourBlockChange(sapi.World, np, pos); }
                    catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Liquid update at {0} failed: {1}", np, e.Message); }
                }
            }
        }

        /// <summary>
        /// Admin cleanup: remove every block of this liquid block family (e.g. "game:rapidwater") within a radius
        /// that no live temporary job owns, then let nearby liquid settle. Returns how many spots were drained.
        /// </summary>
        public int DrainAround(BlockPos center, int radius, string codePrefix)
        {
            var ba = sapi.World.BlockAccessor;
            IBulkBlockAccessor w = null;
            var removed = new List<BlockPos>();
            var p = new BlockPos(0, 0, 0, center.dimension);
            for (int x = center.X - radius; x <= center.X + radius; x++)
                for (int z = center.Z - radius; z <= center.Z + radius; z++)
                    for (int y = Math.Max(1, center.Y - radius); y <= Math.Min(ba.MapSizeY - 2, center.Y + radius); y++)
                    {
                        p.Set(x, y, z);
                        if (ba.GetChunkAtBlockPos(p) == null) break;
                        var f = ba.GetBlock(p, BlockLayersAccess.Fluid);
                        if (f == null || f.Id == 0 || f.Code == null || owned.ContainsKey(p)) continue;
                        if (!f.Code.ToString().StartsWith(codePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        (w ??= sapi.World.GetBlockAccessorBulkUpdate(true, true)).SetBlock(0, p, BlockLayersAccess.Fluid);
                        removed.Add(p.Copy());
                    }
            w?.Commit();
            WakeLiquidsAround(removed);
            return removed.Count;
        }

        /// <summary>True if this spot currently holds a temporary block.</summary>
        public bool IsTemporary(BlockPos pos) => pos != null && owned.ContainsKey(pos);

        public TempBlockJob GetJob(int id) => jobs.FirstOrDefault(j => j.Id == id);

        /// <summary>Put a job's blocks back now (a jutsu being released or dispelled). Stops any placing still going.</summary>
        public bool RestoreNow(int id)
        {
            var job = GetJob(id);
            if (job == null || job.State == TempJobState.Done) return false;
            if (job.State != TempJobState.Restoring) BeginRestore(job);
            return true;
        }

        public int RestoreAll()
        {
            int n = 0;
            foreach (var job in jobs) if (job.State != TempJobState.Done && job.State != TempJobState.Restoring) { BeginRestore(job); n++; }
            return n;
        }

        internal TempBlockJob Commit(TempBlockBuilder b, out string error)
        {
            error = null;
            var job = b.Job;
            if (job.Pending.Count == 0) { error = "no blocks to place"; return null; }
            if (job.Pending.Count > cfg.MaxBlocksPerJob) { error = $"too many blocks ({job.Pending.Count}, limit {cfg.MaxBlocksPerJob})"; return null; }
            if (!job.Permanent)
            {
                int queued = jobs.Where(j => j.State == TempJobState.Placing && !j.Permanent).Sum(j => j.PendingCount);
                if (owned.Count + queued + job.Pending.Count > cfg.MaxActiveBlocks) { error = $"too many temporary blocks in the world (limit {cfg.MaxActiveBlocks})"; return null; }
            }
            job.Id = nextId++;
            jobs.Add(job);
            dirty = true;
            return job;
        }

        // ================= Ticking =================

        void Tick()
        {
            if (guards.Count > 0) TickGuards(sapi.World.ElapsedMilliseconds);
            if (jobs.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            int budget = cfg.BlocksPerTick;
            var read = sapi.World.BlockAccessor;
            IBulkBlockAccessor write = null;
            IBulkBlockAccessor Writer() => write ??= sapi.World.GetBlockAccessorBulkUpdate(true, true);
            touchedThisTick.Clear();

            foreach (var job in jobs)
            {
                if (job.State == TempJobState.Waiting && now >= job.ExpireAtMs) BeginRestore(job);
            }

            // Restoring first so cleanup never waits behind new casts.
            foreach (var job in jobs)
            {
                if (budget <= 0) break;
                if (job.State == TempJobState.Restoring && now >= job.NextRetryMs) budget = RestoreSome(job, budget, read, Writer, now);
            }
            foreach (var job in jobs)
            {
                if (budget <= 0) break;
                if (job.State == TempJobState.Placing) budget = PlaceSome(job, budget, read, Writer, now);
            }

            write?.Commit();
            if (restoredThisTick.Count > 0)
            {
                WakeLiquidsAround(restoredThisTick.ToList());
                restoredThisTick.Clear();
            }
            if (jobs.RemoveAll(j => j.State == TempJobState.Done) > 0) dirty = true;
        }

        int PlaceSome(TempBlockJob job, int budget, IBlockAccessor read, Func<IBulkBlockAccessor> writer, long now)
        {
            IPlayer owner = job.OwnerUid == null ? null : sapi.World.PlayerByUid(job.OwnerUid);
            int own = job.MaxPerTick > 0 ? job.MaxPerTick : int.MaxValue;
            while (budget > 0 && own > 0 && job.PendingCursor < job.Pending.Count)
            {
                var c = job.Pending[job.PendingCursor];
                if (touchedThisTick.Contains(c.Pos)) break; // just restored by another job; read it next tick
                job.PendingCursor++;
                budget--;
                own--;
                if (!TryPlace(job, c, owner, read, writer)) job.Skipped++;
            }
            if (job.PendingCursor >= job.Pending.Count)
            {
                job.Pending = new();
                job.PendingCursor = 0;
                if (job.Permanent || job.Placed.Count == 0) job.State = TempJobState.Done;
                else
                {
                    job.State = TempJobState.Waiting;
                    job.ExpireAtMs = now + (long)(job.DurationSeconds * 1000);
                }
                dirty = true;
            }
            return budget;
        }

        bool TryPlace(TempBlockJob job, TempBlockChange c, IPlayer owner, IBlockAccessor read, Func<IBulkBlockAccessor> writer)
        {
            var pos = c.Pos;
            if (pos.Y <= 0 || pos.Y >= read.MapSizeY - 1) return false;
            if (read.GetChunkAtBlockPos(pos) == null) return false;
            if (owned.ContainsKey(pos)) return false;
            if (read.GetBlockEntity(pos) != null) return false;

            var curSolid = read.GetBlock(pos, BlockLayersAccess.Solid);
            var curFluid = read.GetBlock(pos, BlockLayersAccess.Fluid);
            if (IsProtected(curSolid) || IsProtected(curFluid)) return false;
            if (c.Solid != null && c.Solid.Id != curSolid.Id && !job.ReplaceSolid && curSolid.Replaceable < 6000) return false;
            // Liquid only goes into open space (no water inside stone) unless the jutsu replaces solid blocks.
            if (c.Solid == null && c.Fluid != null && c.Fluid.Id != 0 && !job.ReplaceSolid && curSolid.Replaceable < 6000) return false;
            if (!ClaimAllows(owner, pos)) return false;

            int newSolid = c.Solid?.Id ?? curSolid.Id;
            int newFluid = c.Fluid?.Id ?? curFluid.Id;
            if (newSolid == curSolid.Id && newFluid == curFluid.Id) return false;

            var w = writer();
            if (newSolid != curSolid.Id) w.SetBlock(newSolid, pos, BlockLayersAccess.Solid);
            if (newFluid != curFluid.Id) w.SetBlock(newFluid, pos, BlockLayersAccess.Fluid);

            if (!job.Permanent)
            {
                // Flowing (not source) liquid of the same kind here is usually spill from this same jutsu running ahead of it.
                // Don't put that back on restore: leave the spot empty and let the game refill it if a real source feeds it.
                int origFluid = curFluid.Id;
                if (c.Fluid != null && curFluid.Id != 0 && curFluid.LiquidCode != null && curFluid.LiquidCode == c.Fluid.LiquidCode && curFluid.LiquidLevel < 7) origFluid = 0;
                job.Placed.Add(new TempBlockRecord { Pos = pos, OrigSolid = curSolid.Id, OrigFluid = origFluid, NewSolid = newSolid, NewFluid = newFluid });
                owned[pos] = job;
            }
            return true;
        }

        void BeginRestore(TempBlockJob job)
        {
            job.Pending = new();
            job.PendingCursor = 0;
            job.Placed.AddRange(job.Deferred);
            job.Deferred.Clear();
            job.RestoreCursor = job.Placed.Count - 1;
            job.State = job.Placed.Count == 0 ? TempJobState.Done : TempJobState.Restoring;
            job.NextRetryMs = 0;
            dirty = true;
        }

        int RestoreSome(TempBlockJob job, int budget, IBlockAccessor read, Func<IBulkBlockAccessor> writer, long now)
        {
            while (budget > 0 && job.RestoreCursor >= 0)
            {
                var r = job.Placed[job.RestoreCursor--];
                budget--;
                if (read.GetChunkAtBlockPos(r.Pos) == null)
                {
                    job.Deferred.Add(r);
                    continue;
                }
                RestoreOne(r, read, writer);
                touchedThisTick.Add(r.Pos);
                if (owned.TryGetValue(r.Pos, out var o) && o == job) owned.Remove(r.Pos);
            }
            if (job.RestoreCursor < 0)
            {
                if (job.Deferred.Count == 0) job.State = TempJobState.Done;
                else
                {
                    // Chunks not loaded: ask for them and try again shortly. Oldest first was reversed; keep newest-first order.
                    job.Deferred.Reverse();
                    job.Placed = job.Deferred;
                    job.Deferred = new();
                    job.RestoreCursor = job.Placed.Count - 1;
                    job.NextRetryMs = now + (long)(cfg.RetryUnloadedSeconds * 1000);
                    if (cfg.LoadChunksToRestore) RequestChunks(job.Placed);
                }
                dirty = true;
            }
            return budget;
        }

        void RestoreOne(TempBlockRecord r, IBlockAccessor read, Func<IBulkBlockAccessor> writer)
        {
            var curSolid = read.GetBlock(r.Pos, BlockLayersAccess.Solid);
            var curFluid = read.GetBlock(r.Pos, BlockLayersAccess.Fluid);
            // A player built something here (or put a chest in the pit): leave it.
            if (curSolid.Id != r.NewSolid && curSolid.Id != 0) return;
            if (read.GetBlockEntity(r.Pos) != null) return;
            if (read.GetBlock(r.OrigSolid) == null) return; // block gone (mod removed)

            var w = writer();
            if (curSolid.Id != r.OrigSolid) w.SetBlock(r.OrigSolid, r.Pos, BlockLayersAccess.Solid);
            if (curFluid.Id != r.OrigFluid && read.GetBlock(r.OrigFluid) != null) w.SetBlock(r.OrigFluid, r.Pos, BlockLayersAccess.Fluid);
            restoredThisTick.Add(r.Pos);
        }

        void RequestChunks(List<TempBlockRecord> records)
        {
            int size = GlobalConstants.ChunkSize;
            foreach (var key in records.Select(r => (r.Pos.X / size, r.Pos.Z / size)).Distinct())
            {
                try { sapi.WorldManager.LoadChunkColumnPriority(key.Item1, key.Item2); }
                catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Could not load chunk {0},{1} to restore temporary blocks: {2}", key.Item1, key.Item2, e.Message); }
            }
        }

        // ================= Rules =================

        bool IsProtected(Block b)
        {
            if (b == null || b.Id == 0) return false;
            if (b.RequiredMiningTier >= cfg.ProtectedMiningTier) return true;
            foreach (var pattern in cfg.ProtectedBlocks)
            {
                if (string.IsNullOrWhiteSpace(pattern)) continue;
                if (WildcardUtil.Match(new AssetLocation(pattern), b.Code)) return true;
            }
            return false;
        }

        bool ClaimAllows(IPlayer owner, BlockPos pos)
        {
            if (!cfg.RespectLandClaims) return true;
            if (owner != null) return sapi.World.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted;
            var claims = sapi.World.Claims.Get(pos);
            return claims == null || claims.Length == 0;
        }

        void OnBreakBlock(IServerPlayer byPlayer, BlockSelection blockSel, ref float dropQuantityMultiplier, ref EnumHandling handling)
        {
            if (cfg.DropItemsWhenBroken || blockSel?.Position == null) return;
            if (owned.ContainsKey(blockSel.Position)) dropQuantityMultiplier = 0f;
        }

        // ================= Saving =================

        /// <summary>Saved form of a job: a palette of block codes plus 7 ints per block (x, y, z, orig solid, orig fluid, new solid, new fluid).</summary>
        class SavedJob
        {
            public int Id;
            public string Source, OwnerUid, OwnerName;
            public float DurationSeconds;
            public float RemainingSeconds;
            public bool Restoring;
            public List<string> Palette = new();
            public List<int> Data = new();
        }

        class SavedGuard
        {
            public int Id, MinX, MinY, MinZ, MaxX, MaxY, MaxZ, Dim;
            public List<string> Liquids = new();
            /// <summary>x, y, z per spot that held liquid before.</summary>
            public List<int> Existing = new();
            /// <summary>Seconds from now of each sweep still to run; empty = the jutsu hadn't ended, sweep soon after loading.</summary>
            public List<float> SweepInSeconds = new();
        }

        class SavedState
        {
            public int NextId = 1;
            public List<SavedJob> Jobs = new();
            public int NextGuardId = 1;
            public List<SavedGuard> Guards = new();
        }

        void Save()
        {
            if (!dirty && jobs.Count == 0 && guards.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            var state = new SavedState { NextId = nextId, NextGuardId = nextGuardId };
            foreach (var g in guards)
            {
                var sg = new SavedGuard
                {
                    Id = g.Id,
                    MinX = g.MinX,
                    MinY = g.MinY,
                    MinZ = g.MinZ,
                    MaxX = g.MaxX,
                    MaxY = g.MaxY,
                    MaxZ = g.MaxZ,
                    Dim = g.Dim,
                    Liquids = g.Liquids.ToList(),
                    SweepInSeconds = g.SweepAtMs.Select(t => Math.Max(0f, (t - now) / 1000f)).ToList()
                };
                foreach (var e in g.Existing) { sg.Existing.Add(e.X); sg.Existing.Add(e.Y); sg.Existing.Add(e.Z); }
                state.Guards.Add(sg);
            }
            foreach (var job in jobs)
            {
                if (job.Permanent || job.State == TempJobState.Done || job.PlacedCount == 0) continue;
                var s = new SavedJob
                {
                    Id = job.Id,
                    Source = job.Source,
                    OwnerUid = job.OwnerUid,
                    OwnerName = job.OwnerName,
                    DurationSeconds = job.DurationSeconds,
                    RemainingSeconds = job.State switch
                    {
                        TempJobState.Waiting => Math.Max(0f, (job.ExpireAtMs - now) / 1000f),
                        TempJobState.Placing => job.DurationSeconds,
                        _ => 0f
                    },
                    Restoring = job.State == TempJobState.Restoring
                };
                var pal = new Dictionary<int, int>();
                int Code(int id)
                {
                    if (pal.TryGetValue(id, out int i)) return i;
                    i = s.Palette.Count;
                    s.Palette.Add(sapi.World.GetBlock(id)?.Code?.ToString() ?? "game:air");
                    pal[id] = i;
                    return i;
                }
                // While restoring, only blocks not yet put back are saved.
                IEnumerable<TempBlockRecord> records = job.State == TempJobState.Restoring
                    ? job.Placed.Take(job.RestoreCursor + 1).Concat(job.Deferred)
                    : job.Placed.Concat(job.Deferred);
                foreach (var r in records)
                {
                    s.Data.Add(r.Pos.X); s.Data.Add(r.Pos.Y); s.Data.Add(r.Pos.Z);
                    s.Data.Add(Code(r.OrigSolid)); s.Data.Add(Code(r.OrigFluid)); s.Data.Add(Code(r.NewSolid)); s.Data.Add(Code(r.NewFluid));
                }
                if (s.Data.Count > 0) state.Jobs.Add(s);
            }
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(state)));
            dirty = false;
        }

        void Load()
        {
            jobs.Clear();
            owned.Clear();
            guards.Clear();
            SavedState state = null;
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null && bytes.Length > 0) state = JsonConvert.DeserializeObject<SavedState>(Encoding.UTF8.GetString(bytes));
            }
            catch (Exception e)
            {
                sapi.Logger.Error("[shinobiarts] Could not read the temporary blocks list; those blocks will stay in the world: {0}", e.Message);
            }
            if (state == null) return;

            nextId = Math.Max(1, state.NextId);
            long now = sapi.World.ElapsedMilliseconds;
            nextGuardId = Math.Max(1, state.NextGuardId);
            foreach (var sg in state.Guards ?? new List<SavedGuard>())
            {
                var g = new LiquidGuard { Id = sg.Id, MinX = sg.MinX, MinY = sg.MinY, MinZ = sg.MinZ, MaxX = sg.MaxX, MaxY = sg.MaxY, MaxZ = sg.MaxZ, Dim = sg.Dim };
                foreach (var c in sg.Liquids ?? new List<string>()) g.Liquids.Add(c);
                var ex = sg.Existing ?? new List<int>();
                for (int i = 0; i + 2 < ex.Count; i += 3) g.Existing.Add(new BlockPos(ex[i], ex[i + 1], ex[i + 2], g.Dim));
                // A jutsu that was still running when the server stopped won't schedule its sweeps: do it now.
                var times = sg.SweepInSeconds != null && sg.SweepInSeconds.Count > 0 ? sg.SweepInSeconds : new List<float> { 5f, 12f, 25f };
                foreach (var t in times) g.SweepAtMs.Add(now + (long)(t * 1000));
                g.SweepAtMs.Sort();
                guards.Add(g);
                nextGuardId = Math.Max(nextGuardId, g.Id + 1);
            }
            int blocks = 0;
            foreach (var s in state.Jobs ?? new List<SavedJob>())
            {
                var ids = (s.Palette ?? new List<string>()).Select(code => sapi.World.GetBlock(new AssetLocation(code))?.Id ?? -1).ToArray();
                var job = new TempBlockJob
                {
                    Id = s.Id,
                    Source = s.Source,
                    OwnerUid = s.OwnerUid,
                    OwnerName = s.OwnerName,
                    DurationSeconds = Math.Max(1f, s.DurationSeconds),
                    State = TempJobState.Waiting,
                    ExpireAtMs = now + (long)(s.RemainingSeconds * 1000)
                };
                var data = s.Data ?? new List<int>();
                for (int i = 0; i + 6 < data.Count; i += 7)
                {
                    int Id(int k) => k >= 0 && k < ids.Length ? ids[k] : -1;
                    var r = new TempBlockRecord
                    {
                        Pos = new BlockPos(data[i], data[i + 1], data[i + 2]),
                        OrigSolid = Id(data[i + 3]),
                        OrigFluid = Id(data[i + 4]),
                        NewSolid = Id(data[i + 5]),
                        NewFluid = Id(data[i + 6])
                    };
                    if (r.OrigSolid < 0 || r.OrigFluid < 0) { sapi.Logger.Warning("[shinobiarts] Temporary block at {0} can't be restored: its original block no longer exists.", r.Pos); continue; }
                    if (owned.ContainsKey(r.Pos)) continue;
                    job.Placed.Add(r);
                    owned[r.Pos] = job;
                }
                if (job.Placed.Count == 0) continue;
                if (s.Restoring) BeginRestore(job);
                jobs.Add(job);
                nextId = Math.Max(nextId, job.Id + 1);
                blocks += job.Placed.Count;
            }
            if (jobs.Count > 0) sapi.Logger.Notification("[shinobiarts] Loaded {0} temporary block jobs ({1} blocks) to restore.", jobs.Count, blocks);
        }
    }

    /// <summary>Shape helpers for terrain jutsu. All return block positions; they don't check the world.</summary>
    public static class TempShapes
    {
        /// <summary>The horizontal direction an entity is looking, snapped to N/E/S/W.</summary>
        public static BlockFacing LookFacing(Vintagestory.API.Common.Entities.Entity e)
        {
            var v = e.Pos.GetViewVector();
            if (Math.Abs(v.X) > Math.Abs(v.Z)) return v.X > 0 ? BlockFacing.EAST : BlockFacing.WEST;
            return v.Z > 0 ? BlockFacing.SOUTH : BlockFacing.NORTH;
        }

        /// <summary>
        /// A wall facing <paramref name="facing"/> (the direction it blocks), starting at <paramref name="baseCenter"/> (bottom middle)
        /// and going up. Width runs sideways, thickness runs away from the caster.
        /// </summary>
        public static IEnumerable<BlockPos> Wall(BlockPos baseCenter, BlockFacing facing, int width, int height, int thickness = 1)
        {
            var side = facing.GetCW();
            int half = width / 2;
            for (int t = 0; t < thickness; t++)
                for (int y = 0; y < height; y++)
                    for (int s = -half; s < width - half; s++)
                        yield return baseCenter.AddCopy(side.Normali.X * s + facing.Normali.X * t, y, side.Normali.Z * s + facing.Normali.Z * t);
        }

        /// <summary>A dome (half sphere) around <paramref name="center"/>, shell only when hollow (Earth Prison).</summary>
        public static IEnumerable<BlockPos> Dome(BlockPos center, int radius, bool hollow = true)
        {
            double outer = (radius + 0.5) * (radius + 0.5);
            double inner = (radius - 0.5) * (radius - 0.5);
            for (int y = 0; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                    for (int z = -radius; z <= radius; z++)
                    {
                        double d = x * x + y * y + z * z;
                        if (d > outer || (hollow && d < inner)) continue;
                        yield return center.AddCopy(x, y, z);
                    }
        }

        /// <summary>A round pit going down from <paramref name="topCenter"/> (top layer included).</summary>
        public static IEnumerable<BlockPos> Pit(BlockPos topCenter, int radius, int depth)
        {
            double r2 = (radius + 0.5) * (radius + 0.5);
            for (int y = 0; y < depth; y++)
                for (int x = -radius; x <= radius; x++)
                    for (int z = -radius; z <= radius; z++)
                        if (x * x + z * z <= r2) yield return topCenter.AddCopy(x, -y, z);
        }

        /// <summary>A filled box between two corners.</summary>
        public static IEnumerable<BlockPos> Box(BlockPos a, BlockPos b)
        {
            for (int x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++)
                for (int y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++)
                    for (int z = Math.Min(a.Z, b.Z); z <= Math.Max(a.Z, b.Z); z++)
                        yield return new BlockPos(x, y, z, a.dimension);
        }
    }
}
