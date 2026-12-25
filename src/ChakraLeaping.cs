using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Chakra Leaping (Chakra Control passive): higher, further leaps and a chakra cushion on landing. Falls up to the safe
    /// distance (15 blocks + 5 per mastery rank by default) never hurt; longer falls hurt as if that much shorter. Costs
    /// chakra per block past the vanilla damage threshold; with no chakra there is no cushion. Admin test: /sa leaping.
    /// </summary>
    public class ChakraLeaping : ModSystem
    {
        public const string Code = "chakraleaping";

        private const string HarmonyId = "shinobiarts.chakraleaping";

        private static ShinobiConfig cfg;

        private static ICoreServerAPI sapi;


        public static JutsuInfo CatalogEntry()
        {
            return new JutsuInfo
            {
                Code = ChakraLeaping.Code,
                English = "Chakra Leaping",
                Rank = "D",
                Skill = SkillSystem.ChakraControl
            };
        }

        public static string Improves(string code)
        {
            if (!(code == Code))
            {
                return null;
            }
            return $"higher and further leaps; longer and higher branch leaps; +{cfg?.ChakraLeapingBlocksPerTier ?? 5f:0.#} blocks of safe fall per rank ({cfg?.ChakraLeapingSafeBlocks ?? 15f:0.#} at Beginner); cheaper chakra per landing and per leap";
        }

        public static float SafeBlocks(ShinobiConfig c, Entity e)
        {
            return Math.Max(0f, c.ChakraLeapingSafeBlocks + c.ChakraLeapingBlocksPerTier * ProficiencySystem.GetTier(e, Code));
        }

        /// <summary>One line for the Jutsu tab row tooltip: the safe fall at the player's current rank.</summary>
        public static string SafeFallLine(ShinobiConfig c, Entity e)
        {
            if (c == null || e == null) return null;
            float safe = SafeBlocks(c, e);
            return $"Your safe fall now: {safe:0.#} blocks ({ProficiencySystem.TierNames[Math.Clamp(ProficiencySystem.GetTier(e, Code), 0, ProficiencySystem.TierNames.Length - 1)]}). Falls up to that never hurt; longer falls hurt as if {safe:0.#} blocks shorter. +{c.ChakraLeapingBlocksPerTier:0.#} blocks per mastery rank.";
        }

        public static float LeapCostMul(ShinobiConfig c, Entity e)
        {
            return Math.Clamp(1f - c.ChakraLeapingLeapCostCutPerTier * ProficiencySystem.GetTier(e, Code), 0f, 1f);
        }

        public static float ChakraPerBlock(ShinobiConfig c, Entity e)
        {
            return c.ChakraLeapingChakraPerBlock * ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl);
        }

        public override bool ShouldLoad(EnumAppSide forSide)
        {
            return true;
        }

        public override double ExecuteOrder()
        {
            return 0.07;
        }

        private static readonly object patchLock = new object();

        private static int patchUsers;

        private static Harmony sharedHarmony;

        private static ILogger clientLog;

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            if (api.Side == EnumAppSide.Client)
            {
                clientLog = api.Logger;
            }
            // Patch on both sides (the client runs its own fall check for the hurt flash). In singleplayer
            // client and server share one process, so patch once and count users.
            lock (patchLock)
            {
                if (patchUsers++ == 0)
                {
                    Type type = AccessTools.TypeByName("Vintagestory.GameContent.EntityBehaviorHealth");
                    MethodInfo methodInfo = ((type == null) ? null : AccessTools.Method(type, "OnFallToGround"));
                    if (methodInfo == null)
                    {
                        api.Logger.Error("[shinobiarts] Could not find fall damage code; Chakra Leaping won't cushion falls.");
                        return;
                    }
                    sharedHarmony = new Harmony(HarmonyId);
                    sharedHarmony.Patch(methodInfo, new HarmonyMethod(typeof(ChakraLeaping), "Prefix"));
                }
            }
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            // /shinobi is created by AdminCommands (later ExecuteOrder), so add the subcommand once every mod has started.
            api.Event.SaveGameLoaded += () => RegisterCommand(api);
            api.Event.PlayerJoin += MergeOldLeap;
        }

        /// <summary>
        /// Save migration: Enhanced Leap ("leap") was merged into Chakra Leaping in 0.79.0. On join, a player who
        /// trained the old leap keeps the better of the two masteries on Chakra Leaping; the old entry is removed.
        /// </summary>
        private static void MergeOldLeap(IServerPlayer player)
        {
            try
            {
                EntityPlayer e = player?.Entity;
                ITreeAttribute tree = e?.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey);
                const string oldKey = "prof-" + ProficiencySystem.OldLeap;
                if (tree == null || !tree.HasAttribute(oldKey)) return;
                float oldPts = tree.GetFloat(oldKey);
                string newKey = "prof-" + Code;
                float newPts = tree.GetFloat(newKey);
                if (oldPts > newPts) tree.SetFloat(newKey, oldPts);
                tree.RemoveAttribute(oldKey);
                e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
                sapi?.Logger.Notification($"[shinobiarts] {player.PlayerName}: Enhanced Leap mastery ({oldPts:0.#}) merged into Chakra Leaping ({newPts:0.#} -> {Math.Max(oldPts, newPts):0.#}).");
            }
            catch (Exception ex)
            {
                sapi?.Logger.Warning("[shinobiarts] Could not merge Enhanced Leap mastery: " + ex.Message);
            }
        }

        /// <summary>
        /// Vanilla takes Math.Abs(lastTerrainContact.Y - Pos.Y) as the fall height, so lowering the start point by more
        /// than the real drop would give a negative height that Abs turns back into a fall. The start point therefore
        /// moves down by at most the real drop, so falls within the safe distance never hurt
        /// and longer falls count as that many blocks shorter.
        /// </summary>
        public static double CushionBlocks(double drop, float safeBlocks, double paidFraction)
        {
            if (drop <= 0.0 || safeBlocks <= 0f || paidFraction <= 0.0)
            {
                return 0.0;
            }
            return Math.Min(drop, safeBlocks) * Math.Clamp(paidFraction, 0.0, 1.0);
        }

        /// <summary>Players to tell what the cushion did on their next landing (set by /sa leaping).</summary>
        private static readonly System.Collections.Generic.HashSet<long> reportNext = new System.Collections.Generic.HashSet<long>();

        /// <summary>
        /// Returns false (skip vanilla) when the whole fall is cushioned, so the game never even starts a fall hit
        /// (otherwise the red hurt flash shows on landings that deal no damage). Partly cushioned falls still run vanilla
        /// with the shortened height and hurt for the part past the safe distance.
        /// </summary>
        private static bool Prefix(EntityBehavior __instance, ref Vec3d lastTerrainContact, double withYMotion)
        {
            try
            {
                if (__instance.entity is not EntityPlayer player || player.World == null || lastTerrainContact == null || cfg == null)
                {
                    return true;
                }
                if (player.World.Side == EnumAppSide.Client)
                {
                    // The client runs its own copy of the vanilla fall check and plays the red hurt flash from it
                    // (no health is lost, the server decides that). Cushion that copy the same way so the flash matches
                    // what the server does. Read-only here: chakra is spent and XP given on the server only.
                    return ClientPrefix(player, ref lastTerrainContact, withYMotion);
                }
                if (sapi == null || !player.Alive || !player.Properties.FallDamage || player.ServerControls.Gliding || (!JutsuLearning.Knows(player, Code) && !TestMode.On(player)))
                {
                    return true;
                }
                bool report = reportNext.Remove(player.EntityId) || watching.Contains(player.EntityId);
                double drop = lastTerrainContact.Y - player.Pos.Y;
                double threshold = player.Stats.GetBlended("fallDamageThreshold");
                double harmless = 3.5 * threshold;
                if (drop < harmless || withYMotion > -0.19 * threshold)
                {
                    if (report && drop >= 1.0) Tell(player, $"Chakra Leaping: {drop:0.#} block fall was harmless anyway, nothing cushioned.");
                    return true;
                }
                if (BranchLeapServer.IsLandingFree(player, drop))
                {
                    // The leap was paid for at takeoff.
                    if (report) Tell(player, $"Branch leap: {drop:0.#} block drop, soft landing.");
                    return false;
                }
                float safe = SafeBlocks(cfg, player);
                if (safe <= 0f)
                {
                    return true;
                }
                // Chakra is only paid for the part of the cushion that would have hurt.
                double hurtingBlocks = Math.Min(drop, safe) - harmless;
                double paid = 1.0;
                if (hurtingBlocks > 0.0)
                {
                    float perBlock = ChakraPerBlock(cfg, player);
                    if (perBlock > 0f)
                    {
                        float cost = (float)(hurtingBlocks * perBlock);
                        float spent = sapi.ModLoader.GetModSystem<ChakraSystem>().Spend(player, cost, cfg.LeapChakraGrowth);
                        paid = (cost > 0f) ? Math.Clamp(spent / cost, 0f, 1f) : 1.0;
                    }
                }
                double cushion = CushionBlocks(drop, safe, paid);
                if (cushion <= 0.0)
                {
                    if (report) Tell(player, $"Chakra Leaping: {drop:0.#} block fall, no chakra left so nothing was cushioned.");
                    return true;
                }
                double trained = Math.Max(0.0, hurtingBlocks) * paid;
                if (trained > 0.0)
                {
                    sapi.ModLoader.GetModSystem<SkillSystem>()?.AddSkillUse(player, SkillSystem.ChakraControl, (float)(cfg.ChakraLeapingXpPerBlock * trained));
                    sapi.ModLoader.GetModSystem<ProficiencySystem>()?.Add(player, Code, (float)(cfg.ChakraLeapingProficiencyPerBlock * trained));
                }
                double left = drop - cushion;
                bool fullyCushioned = left < harmless;
                if (report)
                {
                    Tell(player, $"Chakra Leaping: fell {drop:0.#} blocks, cushioned {cushion:0.#} (safe {safe:0.#}, paid {paid * 100:0}%), landed like a {left:0.#} block fall" + (fullyCushioned ? " (no damage, fall hit skipped)." : "."));
                }
                if (fullyCushioned)
                {
                    return false;
                }
                lastTerrainContact = new Vec3d(lastTerrainContact.X, lastTerrainContact.Y - cushion, lastTerrainContact.Z);
            }
            catch (Exception ex)
            {
                sapi?.Logger.Warning("[shinobiarts] Chakra Leaping: {0}", ex.Message);
            }
            return true;
        }

        private static bool ClientPrefix(EntityPlayer e, ref Vec3d lastTerrainContact, double withYMotion)
        {
            try
            {
                if (!e.Alive || !e.Properties.FallDamage || e.Controls.Gliding || (!JutsuLearning.Knows(e, Code) && !TestMode.On(e)))
                {
                    return true;
                }
                double drop = lastTerrainContact.Y - e.Pos.Y;
                double threshold = e.Stats.GetBlended("fallDamageThreshold");
                double harmless = 3.5 * threshold;
                if (drop < harmless || withYMotion > -0.19 * threshold)
                {
                    return true;
                }
                float safe = SafeBlocks(cfg, e);
                if (safe <= 0f)
                {
                    return true;
                }
                double paid = 1.0;
                double hurtingBlocks = Math.Min(drop, safe) - harmless;
                if (hurtingBlocks > 0.0 && !TestMode.On(e))
                {
                    float cost = (float)(hurtingBlocks * ChakraPerBlock(cfg, e));
                    float have = e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey)?.GetFloat("current") ?? 0f;
                    paid = (cost > 0f) ? Math.Clamp(have / cost, 0f, 1f) : 1.0;
                }
                double cushion = CushionBlocks(drop, safe, paid);
                if (cushion <= 0.0)
                {
                    return true;
                }
                bool full = drop - cushion < harmless;
                clientLog?.Debug("[shinobiarts] Chakra Leaping (client): fell {0:0.#}, cushioned {1:0.#}{2}", drop, cushion, full ? ", hurt flash skipped" : "");
                if (full)
                {
                    return false;
                }
                lastTerrainContact = new Vec3d(lastTerrainContact.X, lastTerrainContact.Y - cushion, lastTerrainContact.Z);
            }
            catch
            {
            }
            return true;
        }

        /// <summary>Players who asked /sa leaping ... watch: every landing and every hit they take is reported in chat.</summary>
        private static readonly System.Collections.Generic.HashSet<long> watching = new System.Collections.Generic.HashSet<long>();

        private static readonly System.Collections.Generic.HashSet<long> watchHooked = new System.Collections.Generic.HashSet<long>();

        private static void HookWatch(EntityPlayer e)
        {
            if (!watchHooked.Add(e.EntityId)) return;
            Vintagestory.GameContent.EntityBehaviorHealth health = e.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>();
            if (health == null) return;
            health.onDamaged += (float dmg, DamageSource src) =>
            {
                try
                {
                    if (watching.Contains(e.EntityId) && src != null && src.Type != EnumDamageType.Heal)
                    {
                        string from = src.SourceEntity?.Code?.ToShortString() ?? src.CauseEntity?.Code?.ToShortString() ?? src.SourceBlock?.Code?.ToShortString() ?? "-";
                        Tell(e, $"Hit: {dmg:0.###} damage, source {src.Source}, type {src.Type}, from {from}.");
                    }
                }
                catch
                {
                }
                return dmg;
            };
        }

        private static void Tell(EntityPlayer e, string msg)
        {
            (e.Player as IServerPlayer)?.SendMessage(GlobalConstants.CurrentChatGroup, msg, EnumChatType.Notification);
        }

        /// <summary>
        /// /sa leaping &lt;player&gt; [height]: show the player's Chakra Leaping numbers; with a height, lift them that many
        /// blocks straight up so they fall, and report what the cushion did when they land.
        /// </summary>
        private static void RegisterCommand(ICoreServerAPI api)
        {
            IChatCommand root = api.ChatCommands.Get(ShinobiClass.ClassCode);
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi leaping is unavailable.");
                return;
            }
            CommandArgumentParsers parsers = api.ChatCommands.Parsers;
            root.BeginSubCommand("leaping")
                .WithDescription("leaping <player> [height|watch]: 'watch' toggles a chat report of every landing and every hit the player takes. Otherwise: show Chakra Leaping safe fall, mastery tier and chakra cost. With a height (4-200), lift the player that many blocks to drop-test it; the landing result is shown to them.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("height"))
                .HandleWith(OnLeapingCommand)
                .EndSubCommand();
        }

        private static TextCommandResult OnLeapingCommand(TextCommandCallingArgs args)
        {
            string name = (args[0] as string)?.Trim();
            IServerPlayer target = null;
            foreach (IPlayer pl in sapi.World.AllOnlinePlayers)
            {
                if (string.Equals(pl.PlayerName, name, StringComparison.OrdinalIgnoreCase))
                {
                    target = pl as IServerPlayer;
                    break;
                }
            }
            EntityPlayer e = target?.Entity;
            if (e == null)
            {
                return TextCommandResult.Error("No online player named '" + name + "'.");
            }
            bool knows = JutsuLearning.Knows(e, Code) || TestMode.On(e);
            int tier = ProficiencySystem.GetTier(e, Code);
            float safe = SafeBlocks(cfg, e);
            double harmless = 3.5 * e.Stats.GetBlended("fallDamageThreshold");
            float chakraNow = e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey)?.GetFloat("current") ?? 0f;
            string info = $"{target.PlayerName}: Chakra Leaping {(knows ? "known" : "NOT known (no cushion)")}, mastery tier {tier}, safe fall {safe:0.#} blocks ({cfg.ChakraLeapingSafeBlocks:0.#} + {cfg.ChakraLeapingBlocksPerTier:0.#} per tier), {ChakraPerBlock(cfg, e):0.##} chakra per block past {harmless:0.#}, chakra now {chakraNow:0.#}" + (TestMode.On(e) ? " (test mode: free)" : "") + ".";
            string h = (args.ArgCount > 1) ? (args[1] as string) : null;
            if (string.IsNullOrEmpty(h))
            {
                return TextCommandResult.Success(info);
            }
            if (string.Equals(h, "watch", StringComparison.OrdinalIgnoreCase))
            {
                if (watching.Remove(e.EntityId))
                {
                    return TextCommandResult.Success(info + " Watch off.");
                }
                watching.Add(e.EntityId);
                HookWatch(e);
                return TextCommandResult.Success(info + " Watch on: every landing and every hit they take is shown to them. Run it again to stop.");
            }
            if (!double.TryParse(h, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var height) || height < 4.0 || height > 200.0)
            {
                return TextCommandResult.Error("Height must be a number from 4 to 200.");
            }
            reportNext.Add(e.EntityId);
            e.TeleportToDouble(e.Pos.X, e.Pos.Y + height, e.Pos.Z);
            double expectCushion = CushionBlocks(height, safe, 1.0);
            return TextCommandResult.Success(info + $" Lifted {height:0.#} blocks; with enough chakra it should land like a {height - expectCushion:0.#} block fall" + ((height - expectCushion < harmless) ? " (no damage)." : "."));
        }

        public override void Dispose()
        {
            if (sapi != null) sapi.Event.PlayerJoin -= MergeOldLeap;
            lock (patchLock)
            {
                if (patchUsers > 0 && --patchUsers == 0)
                {
                    sharedHarmony?.UnpatchAll(HarmonyId);
                    sharedHarmony = null;
                }
            }
        }
    }

    public class ChakraRunningPatch : ModSystem
    {
        private const string HarmonyId = "shinobiarts.chakrarunning";

        private static readonly object patchLock = new object();

        private static int patchUsers;

        private static Harmony harmony;

        private static ShinobiConfig cfg;

        public override double ExecuteOrder()
        {
            return 0.07;
        }

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            lock (patchLock)
            {
                if (patchUsers++ == 0)
                {
                    MethodInfo methodInfo = AccessTools.Method(typeof(EntityPlayer), "GetWalkSpeedMultiplier");
                    if (methodInfo == null)
                    {
                        api.Logger.Error("[shinobiarts] Chakra Running: GetWalkSpeedMultiplier not found; sprint boost off.");
                        return;
                    }
                    harmony = new Harmony(HarmonyId);
                    harmony.Patch(methodInfo, null, new HarmonyMethod(typeof(ChakraRunningPatch), "Postfix"));
                }
            }
        }

        public static bool Sprinting(EntityPlayer e)
        {
            EntityControls entityControls = e?.ServerControls;
            if (entityControls != null && entityControls.Sprint && entityControls.TriesToMove && !entityControls.Sneak && !entityControls.IsFlying && !entityControls.IsClimbing && !e.Swimming)
            {
                return e.MountedOn == null;
            }
            return false;
        }

        public static float Bonus(ShinobiConfig c, EntityPlayer e)
        {
            return c.ChakraRunningSpeedBonus * ProficiencySystem.Power(e, AbilitySystem.ChakraRunning) * (1f + 0.1f * PerkSystem.GetRank(e, PerkSystem.FleetFoot));
        }

        private static void Postfix(EntityPlayer __instance, ref double __result)
        {
            try
            {
                if (cfg != null && __instance != null && __instance.Alive && AbilitySystem.IsActive(__instance, AbilitySystem.ChakraRunning) && Sprinting(__instance))
                {
                    __result *= 1.0 + Math.Max(0f, Bonus(cfg, __instance));
                }
            }
            catch
            {
            }
        }

        public override void Dispose()
        {
            lock (patchLock)
            {
                if (patchUsers > 0 && --patchUsers == 0)
                {
                    harmony?.UnpatchAll(HarmonyId);
                    harmony = null;
                }
            }
        }
    }
}
