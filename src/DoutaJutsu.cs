using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Dōta no Jutsu (Hand Motion Confusion): catalog data, costs and the active illusion state.</summary>
    public static class DoutaJutsu
    {
        public const string Code = "douta";

        public const string AttrKey = "shinobiarts:douta";

        public const string Confusion = "confusion";

        public const string Blur = "blur";

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Code,
                English = "Hand Motion Confusion Technique",
                Romaji = "Dōta no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Genjutsu
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Code,
                Name = "Hand Motion Confusion",
                Skill = SkillSystem.Genjutsu,
                UnlockLevel = 3,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0
            };
        }

        public static string Improves(string code)
            => code == Code ? "lasts longer, shorter cooldown, cheaper" : null;

        public static float Cost(ShinobiConfig cfg, Entity e)
            => cfg.DoutaChakraCost * ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.Genjutsu)
               * PerkSystem.TagCostMul(e, Code);

        public static float Seconds(ShinobiConfig cfg, Entity e)
            => (cfg.DoutaSeconds + cfg.DoutaSecondsPerTier * ProficiencySystem.GetTier(e, Code)) * PerkSystem.GenjutsuDurationMul(e, Code);

        public static float Cooldown(ShinobiConfig cfg, Entity e)
            => Math.Max(1f, (cfg.DoutaCooldown - cfg.DoutaCooldownCutPerTier * ProficiencySystem.GetTier(e, Code)) * PerkSystem.GenjutsuCooldownMul(e));

        /// <summary>How many jutsu one cast covers (Extend Technique: two).</summary>
        public static int Covers(Entity e) => PerkSystem.GetRank(e, PerkSystem.ExtendTechnique) > 0 ? 2 : 1;

        /// <summary>The active mode ("confusion" or "blur"), or null when off or expired.</summary>
        public static string ActiveMode(Entity e, long nowMs)
        {
            var tree = e?.WatchedAttributes.GetTreeAttribute(AttrKey);
            if (tree == null) return null;
            if (tree.GetLong("until") < nowMs) return null;
            string mode = tree.GetString("mode");
            return string.IsNullOrEmpty(mode) ? null : mode;
        }
    }

    /// <summary>Server side of Dōta no Jutsu: casting, and disguising the seals other players see.</summary>
    public class DoutaSystem : ModSystem
    {
        private ICoreServerAPI sapi;

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        private readonly Dictionary<string, (string actual, string decoy)> decoys = new Dictionary<string, (string, string)>();

        private static readonly string[] Academy = new string[3] { AbilitySystem.Bunshin, AbilitySystem.Henge, AbilitySystem.Kawarimi };
        ShinobiConfig Config => sapi.ModLoader.GetModSystem<ChakraSystem>().Config;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.PlayerLeave += p => { decoys.Remove(p.PlayerUID); lastCastMs.Remove(p.PlayerUID); };
        }

        /// <summary>Casts Dōta no Jutsu: sneaking picks blur, otherwise confusion (seals that look like another jutsu).</summary>
        public void Cast(IServerPlayer player)
        {
            EntityPlayer entity = player.Entity;
            ShinobiConfig config = Config;
            long nowMs = sapi.World.ElapsedMilliseconds;
            if (!TestMode.On(entity) && lastCastMs.TryGetValue(player.PlayerUID, out var lastMs) && nowMs - lastMs < DoutaJutsu.Cooldown(config, entity) * 1000f)
            {
                return;
            }
            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(entity, DoutaJutsu.Cost(config, entity), config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[player.PlayerUID] = nowMs;
            JutsuCooldowns.Start(player, DoutaJutsu.Code, DoutaJutsu.Cooldown(config, entity));
            // Sneaking while casting picks blur.
            string mode = entity switch
            {
                _ when !entity.Controls.Sneak && entity.ServerControls is not { Sneak: true } => DoutaJutsu.Confusion,
                _ => DoutaJutsu.Blur
            };
            TreeAttribute tree = new TreeAttribute();
            tree.SetString("mode", mode);
            tree.SetLong("until", nowMs + (long)(DoutaJutsu.Seconds(config, entity) * 1000f));
            tree.SetInt("uses", DoutaJutsu.Covers(entity));
            entity.WatchedAttributes[DoutaJutsu.AttrKey] = tree;
            entity.WatchedAttributes.MarkPathDirty(DoutaJutsu.AttrKey);
            decoys.Remove(player.PlayerUID);
            player.SendMessage(GlobalConstants.GeneralChatGroup, ((mode == DoutaJutsu.Blur) ? "Your hands blur: the next seals you form can't be read." : "Your hands lie: the next seals you form will look like another jutsu.") + ((DoutaJutsu.Covers(entity) > 1) ? $" (covers your next {DoutaJutsu.Covers(entity)} jutsu)" : ""), EnumChatType.Notification);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(entity, DoutaJutsu.Code, config.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(entity, SkillSystem.Genjutsu, config.BoltCastXp);
        }

        /// <summary>A disguised jutsu finished: ends the illusion, or keeps it for the next one (Extend Technique).</summary>
        void End(IServerPlayer player)
        {
            decoys.Remove(player.PlayerUID);
            var tree = player.Entity.WatchedAttributes.GetTreeAttribute(DoutaJutsu.AttrKey);
            int left = (tree?.GetInt("uses", 1) ?? 1) - 1;
            if (tree != null && left > 0)
            {
                tree.SetInt("uses", left);
                player.Entity.WatchedAttributes.MarkPathDirty(DoutaJutsu.AttrKey);
                return;
            }
            player.Entity.WatchedAttributes.RemoveAttribute(DoutaJutsu.AttrKey);
        }

        /// <summary>True when the viewer's active Sharingan sees through the disguise.</summary>
        public static bool SeesThrough(IServerPlayer viewer)
        {
            if (viewer?.Entity != null)
            {
                return Sharingan.IsOn(viewer.Entity);
            }
            return false;
        }

        /// <summary>
        /// The packet other players should see for these seals: the real one, or a
        /// disguised copy while Dōta no Jutsu is on. Ends the illusion once the
        /// sequence is finished or fizzles.
        /// </summary>
        public SealShowPacket Disguise(IServerPlayer from, string jutsuCode, SealShowPacket real)
        {
            var e = from.Entity;
            string mode = DoutaJutsu.ActiveMode(e, sapi.World.ElapsedMilliseconds);
            if (mode == null) { decoys.Remove(from.PlayerUID); return real; }

            var fake = new SealShowPacket { Total = real.Total, State = real.State, EntityId = real.EntityId };
            string[] decoySeals = mode == DoutaJutsu.Confusion ? DecoyFor(from, jutsuCode, real.Total) : null;
            if (decoySeals == null || decoySeals.Length == 0)
            {
                fake.Seals = Enumerable.Repeat(SealIconRenderer.BlurIndex, real.Seals.Length).ToArray();
            }
            else
            {
                int shown = real.State == SealDisplay.Done || real.Total <= 0
                    ? decoySeals.Length
                    : Math.Clamp((int)Math.Round(real.Seals.Length * (double)decoySeals.Length / real.Total), 1, decoySeals.Length);
                fake.Seals = decoySeals.Take(shown).Select(HandSeals.IndexOf).ToArray();
                fake.Total = decoySeals.Length;
            }

            if (real.State != SealDisplay.Weaving) End(from);
            return fake;
        }

        /// <summary>Seals of a known jutsu with a seal count close to the real one; the pick is kept for the whole sequence.</summary>
        string[] DecoyFor(IServerPlayer from, string actual, int count)
        {
            if (decoys.TryGetValue(from.PlayerUID, out var d) && d.actual == actual)
                return JutsuCatalog.Get(d.decoy)?.Seals;

            var e = from.Entity;
            var known = JutsuCatalog.All
                .Where(j => j.NeedsSeals && j.Code != actual && j.Seals.Length > 0
                    && (Academy.Contains(j.Code) || ProficiencySystem.GetPoints(e, j.Code) > 0))
                .ToList();
            if (known.Count == 0) return null;

            int best = known.Min(j => Math.Abs(j.Seals.Length - count));
            var closest = known.Where(j => Math.Abs(j.Seals.Length - count) == best).ToList();
            var pick = closest[sapi.World.Rand.Next(closest.Count)];
            decoys[from.PlayerUID] = (actual, pick.Code);
            return pick.Seals;
        }
    }
}
