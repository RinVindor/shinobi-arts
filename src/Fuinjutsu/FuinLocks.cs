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
    /// <summary>Jō no In (Locking Seal, ND20 p.124) and Jō no In Kai (Locking Seal Release, ND20 p.124).</summary>
    public partial class FuinjutsuSystem
    {
        public const string BookLockAttr = "saLock";

        public static double LockDays(int tier) => 1 + tier * 1.2;

        static bool IsCloseable(IWorldAccessor world, BlockPos pos, Block b)
        {
            if (b == null || b.Id == 0) return false;
            string path = b.Code?.Path ?? "", cls = b.Class ?? "";
            if (path.Contains("door") || path.Contains("trapdoor") || path.Contains("gate") || cls.Contains("Door") || cls.Contains("Gate")) return true;
            return world.BlockAccessor.GetBlockEntity(pos) is IBlockEntityContainer;
        }

        /// <summary>The block and the parts that open with it: the other half of a door, and from Adept a door or chest beside it of the same kind.</summary>
        static List<BlockPos> LockGroup(IWorldAccessor world, BlockPos start, Block b, int tier)
        {
            var list = new List<BlockPos> { start.Copy() };
            string kind = b.FirstCodePart();
            var q = new Queue<BlockPos>(); q.Enqueue(start.Copy());
            while (q.Count > 0 && list.Count < 8)
            {
                var p = q.Dequeue();
                var dirs = new List<BlockPos> { p.UpCopy(), p.DownCopy() };
                if (tier >= 3) dirs.AddRange(new[] { p.NorthCopy(), p.SouthCopy(), p.EastCopy(), p.WestCopy() });
                foreach (var n in dirs)
                {
                    if (list.Any(x => x.Equals(n))) continue;
                    var nb = world.BlockAccessor.GetBlock(n);
                    if (nb?.FirstCodePart() != kind) continue;
                    list.Add(n); q.Enqueue(n);
                }
            }
            return list;
        }

        LockData LockAt(BlockPos pos)
        {
            if (!locks.TryGetValue(pos, out var l)) return null;
            if (l.Until < Now) { locks.Remove(pos); return null; }
            return l;
        }

        static bool MayPass(LockData l, string uid) => uid != null && (uid == l.Owner || (l.Allowed != null && uid == l.Allowed));

        bool CanUseBlock(IServerPlayer player, BlockSelection bs)
        {
            var l = bs?.Position == null ? null : LockAt(bs.Position);
            if (l == null || MayPass(l, player.PlayerUID)) return true;
            player.SendIngameError("shinobiarts-locked", Lang.Get("shinobiarts:fuin-lock-shut"));
            return false;
        }

        bool CanBreak(IServerPlayer player, BlockSelection bs, out string claimant)
        {
            claimant = null;
            var l = bs?.Position == null ? null : LockAt(bs.Position);
            if (l == null || MayPass(l, player.PlayerUID)) return true;
            claimant = Lang.Get("shinobiarts:fuin-lock-claimant");
            return false;
        }

        static ItemSlot OffhandBook(IServerPlayer player)
        {
            var off = player.InventoryManager.OffhandHotbarSlot;
            return off?.Itemstack != null && FuinSeals.CanHoldSeals(off.Itemstack) ? off : null;
        }

        // ---------------- Jō no In ----------------

        void CastLock(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            const string code = FuinSeals.LockSeal;
            int tier = Tier(e, code);
            float cost = Cost(Config, e, code);
            var bs = LookedBlock(e, packet, 4f);
            var book = bs == null ? OffhandBook(player) : null;
            if (bs == null && book == null) { player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-lock-target")); return; }
            if (bs != null)
            {
                var b = sapi.World.BlockAccessor.GetBlock(bs.Position);
                if (!IsCloseable(sapi.World, bs.Position, b)) { player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-lock-target")); return; }
                var existing = LockAt(bs.Position);
                if (existing != null && existing.Owner != player.PlayerUID) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-lock-already")); return; }
            }
            if (book != null && book.Itemstack.StackSize > 1) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-lock-onesheet")); return; }
            if (!HasChakra(player, cost) || !FindSeal(player, code, out var sealSlot, out int sealPage)) return;
            // The seal used can't be the book being locked: look again past it.
            if (book != null && sealSlot == book && !TestMode.On(e))
            {
                // paint the lock seal on another sheet; a book can't hold its own lock seal
                player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-lock-ownpage"));
                return;
            }
            if (!Spend(player, cost)) return;
            UseSeal(sealSlot, sealPage);
            double lockDays = LockDays(tier) * JutsuMods.DurationMul(e, code);
            double until = Now + lockDays * 24;
            if (bs != null)
            {
                var b = sapi.World.BlockAccessor.GetBlock(bs.Position);
                foreach (var p in LockGroup(sapi.World, bs.Position, b, tier))
                    locks[p.Copy()] = new LockData { X = p.X, Y = p.Y, Z = p.Z, Owner = player.PlayerUID, OwnerName = player.PlayerName, Tier = tier, Level = Level(e), Until = until };
                Burst(e, bs, code, false);
            }
            else
            {
                var t = new TreeAttribute();
                t.SetString("owner", player.PlayerUID);
                t.SetString("ownername", player.PlayerName);
                t.SetInt("tier", tier);
                t.SetInt("lvl", Level(e));
                t.SetDouble("until", until);
                book.Itemstack.Attributes[BookLockAttr] = t;
                book.MarkDirty();
                Burst(e, null, code, false, 0.6f);
            }
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-lock-done", lockDays.ToString("0.#")));
            Trained(player, code);
        }

        // ---------------- Jō no In Kai ----------------

        public static float KaiSeconds(int casterTier, int lockTier) => Math.Max(1f, 8f - 1.5f * Math.Max(0, casterTier - lockTier));

        void CastRelease(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            const string code = FuinSeals.LockRelease;
            if (channels.Remove(player.PlayerUID)) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kai-stopped")); return; }
            var bs = LookedBlock(e, packet, 4f);
            LockData l = bs == null ? null : LockAt(bs.Position);
            ItemSlot book = null;
            ITreeAttribute bl = null;
            if (l == null)
            {
                book = OffhandBook(player);
                bl = book?.Itemstack.Attributes.GetTreeAttribute(BookLockAttr);
                if (bl != null && bl.GetDouble("until") < Now) { book.Itemstack.Attributes.RemoveAttribute(BookLockAttr); book.MarkDirty(); bl = null; }
            }
            if (l == null && bl == null) { player.SendIngameError("shinobiarts-notarget", Lang.Get("shinobiarts:fuin-kai-target")); return; }
            float cost = Cost(Config, e, code);
            if (!Spend(player, cost)) return;
            string owner = l?.Owner ?? bl.GetString("owner");
            int lockTier = l?.Tier ?? bl.GetInt("tier"), lockLevel = l?.Level ?? bl.GetInt("lvl");
            int myTier = Tier(e, code), myLevel = Level(e);
            Trained(player, code);
            if (owner == player.PlayerUID)
            {
                FinishRelease(player, new Channel { Pos = bs?.Position, Book = l == null });
                return;
            }
            // Contest: higher tier wins, then higher Fūinjutsu level. Losing just fails; nobody is told.
            bool wins = myTier > lockTier || (myTier == lockTier && myLevel >= lockLevel);
            if (!wins && !TestMode.On(e)) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kai-holds")); return; }
            float secs = TestMode.On(e) ? 1f : KaiSeconds(myTier, lockTier);
            channels[player.PlayerUID] = new Channel { Pos = bs?.Position?.Copy(), Book = l == null, Start = e.Pos.XYZ, DoneMs = sapi.World.ElapsedMilliseconds + (long)(secs * 1000) };
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kai-channel", secs.ToString("0.#")));
        }

        void FinishRelease(IServerPlayer player, Channel c)
        {
            var e = player.Entity;
            if (c.Book)
            {
                var book = OffhandBook(player);
                if (book?.Itemstack.Attributes.HasAttribute(BookLockAttr) != true) return;
                book.Itemstack.Attributes.RemoveAttribute(BookLockAttr);
                book.MarkDirty();
                Burst(e, null, FuinSeals.LockSeal, true, 0.6f);
            }
            else
            {
                var l = c.Pos == null ? null : LockAt(c.Pos);
                if (l == null) return;
                // the whole group locked together comes off together
                foreach (var k in locks.Where(x => x.Value.Owner == l.Owner && Math.Abs(x.Key.X - c.Pos.X) <= 2 && Math.Abs(x.Key.Y - c.Pos.Y) <= 2 && Math.Abs(x.Key.Z - c.Pos.Z) <= 2 && x.Value.Until == l.Until).Select(x => x.Key).ToList())
                    locks.Remove(k);
                var bs = new BlockSelection { Position = c.Pos, Face = BlockFacing.UP };
                var dir = e.Pos.XYZ.Sub(c.Pos.ToVec3d().Add(0.5, 0.5, 0.5));
                bs.Face = BlockFacing.FromVector(dir.X, 0, dir.Z);
                Burst(e, bs, FuinSeals.LockSeal, true);
            }
            player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:fuin-kai-done"));
        }

        // ---------------- commands ----------------

        void RegisterCommands(ICoreServerAPI api)
        {
            api.ChatCommands.Create("seal")
                .WithDescription("Fūinjutsu seals: let one player through your Locking Seal (Master)")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .BeginSubCommand("allow")
                    .WithDescription("Let a player through the Locking Seal you are looking at (Master tier)")
                    .WithArgs(api.ChatCommands.Parsers.Word("player"))
                    .HandleWith(args => AllowCmd(args, (string)args[0]))
                .EndSubCommand()
                .BeginSubCommand("deny")
                    .WithDescription("Take back the allowed player of the Locking Seal you are looking at")
                    .HandleWith(args => AllowCmd(args, null))
                .EndSubCommand();
        }

        TextCommandResult AllowCmd(TextCommandCallingArgs args, string name)
        {
            var player = args.Caller.Player as IServerPlayer;
            var e = player.Entity;
            string uid = null;
            if (name != null)
            {
                var target = sapi.World.AllPlayers.FirstOrDefault(p => string.Equals(p.PlayerName, name, StringComparison.OrdinalIgnoreCase));
                if (target == null) return TextCommandResult.Error(Lang.Get("shinobiarts:fuin-allow-noplayer", name));
                uid = target.PlayerUID;
                if (Tier(e, FuinSeals.LockSeal) < 5 && !TestMode.On(e)) return TextCommandResult.Error(Lang.Get("shinobiarts:fuin-allow-master"));
            }
            var bs = LookedBlock(e, new ToggleAbilityPacket(), 5f);
            var l = bs == null ? null : LockAt(bs.Position);
            if (l != null)
            {
                if (l.Owner != player.PlayerUID) return TextCommandResult.Error(Lang.Get("shinobiarts:fuin-allow-notyours"));
                foreach (var x in locks.Values.Where(x => x.Owner == l.Owner && x.Until == l.Until)) x.Allowed = uid;
                return TextCommandResult.Success(name == null ? Lang.Get("shinobiarts:fuin-allow-cleared") : Lang.Get("shinobiarts:fuin-allow-done", name));
            }
            var book = OffhandBook(player);
            var bl = book?.Itemstack.Attributes.GetTreeAttribute(BookLockAttr);
            if (bl == null) return TextCommandResult.Error(Lang.Get("shinobiarts:fuin-allow-nolock"));
            if (bl.GetString("owner") != player.PlayerUID) return TextCommandResult.Error(Lang.Get("shinobiarts:fuin-allow-notyours"));
            if (uid == null) bl.RemoveAttribute("allowed"); else bl.SetString("allowed", uid);
            book.MarkDirty();
            return TextCommandResult.Success(name == null ? Lang.Get("shinobiarts:fuin-allow-cleared") : Lang.Get("shinobiarts:fuin-allow-done", name));
        }
    }
}
