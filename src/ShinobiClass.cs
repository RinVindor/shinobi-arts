using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The Shinobi character class. The class itself is plain vanilla JSON
    /// (config/characterclasses.json + config/traits.json): the game puts its traits'
    /// attributes on the player as entity stats under the "trait" key. This system reads
    /// the three custom stats those traits set, and runs the optional server switch
    /// <see cref="ShinobiConfig.JutsuRequiresShinobiClass"/>.
    ///
    /// Stats (all read as "blended value minus 1", so they are 0 when no trait sets them,
    /// and other mods or /entity stat commands can add to them too):
    ///   shinobiChakraMax   flat max chakra added to the stored max and to the cap
    ///   shinobiChakraRegen fraction added to the chakra regen rate (0.25 = +25%)
    ///   shinobiSkillXp     fraction added to all ninja skill XP (0.05 = +5%)
    ///
    /// The switch: the server keeps a synced bool "shinobiarts:classlocked" on every online
    /// player (true when the switch is on and their class is not "shinobi"). Client and
    /// server both read it: a locked player has every jutsu locked, earns no ninja XP, and
    /// their chakra stays at 0 so leaps and toggles cannot run.
    /// </summary>
    public class ShinobiClass : ModSystem
    {
        public const string ClassCode = "shinobi";
        public const string LockedAttr = "shinobiarts:classlocked";
        public const string StatChakraMax = "shinobiChakraMax";
        public const string StatChakraRegen = "shinobiChakraRegen";
        public const string StatSkillXp = "shinobiSkillXp";
        /// <summary>Key in the chakra tree: how much class max chakra is already added to "max".</summary>
        public const string AppliedMaxKey = "classMaxApplied";

        static ICoreServerAPI sapi;
        static ChakraSystem chakra;

        public override double ExecuteOrder() => 0.3;

        public static float Bonus(Entity e, string stat)
        {
            if (e?.Stats == null) return 0f;
            try { return e.Stats.GetBlended(stat) - 1f; }
            catch { return 0f; }
        }

        public static float ChakraMaxBonus(Entity e) => Math.Max(0f, Bonus(e, StatChakraMax));
        public static float RegenMul(Entity e) => Math.Max(0f, 1f + Bonus(e, StatChakraRegen));
        public static float XpMul(Entity e) => Math.Max(0f, 1f + Bonus(e, StatSkillXp));

        public static string ClassOf(Entity e) => e?.WatchedAttributes?.GetString("characterClass");

        /// <summary>True when the server switch blocks this player's ninja arts. Test mode always wins.</summary>
        public static bool IsLocked(Entity e)
        {
            if (e == null || TestMode.On(e)) return false;
            return e.WatchedAttributes.GetBool(LockedAttr);
        }

        public static string LockReason => "This server lets only the " + Lang.Get("game:characterclass-" + ClassCode) + " class use the ninja arts.";

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            api.Event.PlayerNowPlaying += p => Sync(p?.Entity);
            api.Event.RegisterGameTickListener(_ =>
            {
                foreach (IPlayer p in sapi.World.AllOnlinePlayers) Sync(p.Entity);
            }, 1000);
            // /shinobi is created by AdminCommands (later ExecuteOrder), so add the subcommand once every mod has started.
            api.Event.SaveGameLoaded += () => RegisterCommand(api);
        }

        /// <summary>Server: refresh the lock flag and move the class chakra bonus into the stored max when it changes
        /// (new character, class switch, or a trait added/removed).</summary>
        public static void Sync(EntityPlayer e)
        {
            if (e == null || chakra?.Config == null) return;

            bool locked = chakra.Config.JutsuRequiresShinobiClass && ClassOf(e) != ClassCode;
            if (e.WatchedAttributes.GetBool(LockedAttr) != locked)
            {
                e.WatchedAttributes.SetBool(LockedAttr, locked);
            }

            ITreeAttribute tree = e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey);
            if (tree == null || !tree.HasAttribute("max")) return; // ChakraSystem creates it on join
            float want = ChakraMaxBonus(e);
            float have = tree.GetFloat(AppliedMaxKey);
            bool dirty = false;
            if (Math.Abs(want - have) > 0.001f)
            {
                float max = Math.Max(1f, tree.GetFloat("max") + (want - have));
                tree.SetFloat("max", Math.Min(chakra.MaxCap(e), max));
                tree.SetFloat(AppliedMaxKey, want);
                if (want > have) tree.SetFloat("current", Math.Min(tree.GetFloat("max"), tree.GetFloat("current") + (want - have)));
                dirty = true;
            }
            if (IsLocked(e) && tree.GetFloat("current") > 0f)
            {
                tree.SetFloat("current", 0f);
                tree.SetBool("meditating", false);
                dirty = true;
            }
            if (tree.GetFloat("current") > tree.GetFloat("max"))
            {
                tree.SetFloat("current", tree.GetFloat("max"));
                dirty = true;
            }
            if (dirty) e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
        }

        static void RegisterCommand(ICoreServerAPI api)
        {
            IChatCommand root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi class is unavailable.");
                return;
            }
            root.BeginSubCommand("class")
                .WithDescription("class <player>: show the player's character class, the Shinobi class trait bonuses they have (chakra, regen, XP), their stored max chakra, and whether JutsuRequiresShinobiClass locks their ninja arts.")
                .WithArgs(api.ChatCommands.Parsers.Word("player"))
                .HandleWith(OnClassCommand)
                .EndSubCommand();
        }

        static TextCommandResult OnClassCommand(TextCommandCallingArgs args)
        {
            string name = (args[0] as string)?.Trim();
            IServerPlayer target = null;
            foreach (IPlayer pl in sapi.World.AllOnlinePlayers)
            {
                if (string.Equals(pl.PlayerName, name, StringComparison.OrdinalIgnoreCase)) { target = pl as IServerPlayer; break; }
            }
            EntityPlayer e = target?.Entity;
            if (e == null) return TextCommandResult.Error("No online player named '" + name + "'.");

            Sync(e);
            string cls = ClassOf(e) ?? "(none yet)";
            ITreeAttribute tree = e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey);
            float max = tree?.GetFloat("max") ?? 0f;
            float applied = tree?.GetFloat(AppliedMaxKey) ?? 0f;
            bool on = chakra?.Config?.JutsuRequiresShinobiClass == true;
            string lockText = !on ? "switch off (any class may use jutsu)"
                : IsLocked(e) ? "LOCKED (switch on, not a Shinobi)"
                : TestMode.On(e) ? "switch on, test mode bypasses it"
                : "allowed (switch on, Shinobi)";
            return TextCommandResult.Success(
                $"{target.PlayerName}: class {cls}. Max chakra bonus +{ChakraMaxBonus(e):0.##} (applied +{applied:0.##}), " +
                $"regen x{RegenMul(e):0.##}, ninja skill XP x{XpMul(e):0.##}. Stored max chakra {max:0.#} (cap {chakra?.MaxCap(e):0.#}). " +
                $"JutsuRequiresShinobiClass: {lockText}. Shinobi Arsenal recipes: {(ClassOf(e) == ClassCode ? "yes" : "no")}.");
        }
    }
}
