using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Starter genjutsu. Eight jutsu that give the Genjutsu line
    /// something to train from level 4. Their definitions join Genjutsu.All (catalog, abilities,
    /// hotbar); casting comes here from GenjutsuSystem.Cast. The lasting effects (daze, sleep,
    /// knockout, ignore, flee, lure) are new GenjutsuEffect values handled by GenjutsuSystem.
    ///
    /// Sources (every jutsu cites an ND20 Redux v1.30 page or a Narutopedia link):
    ///   Ikaku no Jutsu (Intimidation)            ND20 Redux v1.30 p.131, rank 1 (E)
    ///   Shitsukentō no Jutsu (Disorientation)     ND20 Redux v1.30 p.140, rank 1 (D)
    ///   Shōgenzō no Jutsu (Minor Illusion)        ND20 Redux v1.30 p.141, rank 2 (D)
    ///   Kuchijōzu no Jutsu (Diplomacy)            ND20 Redux v1.30 p.133, rank 2 (D)
    ///   Shikisosō no Jutsu (Demotivation)         ND20 Redux v1.30 p.139, rank 3 (D)
    ///   Shinheki no Jutsu (Mind Rend)             ND20 Redux v1.30 p.140, rank 2 (C)
    ///   Jukusui no Jutsu (Sleep)                  ND20 Redux v1.30 p.132, rank 3 (C)
    ///   Kasumi Jūsha no Jutsu (Mist Servant)      https://naruto.fandom.com/wiki/Mist_Servant_Technique (D)
    /// Unlock level = ND20 rank number x 4; Mist Servant (no ND20 entry) 4.
    /// </summary>
    public static class StarterGenjutsu
    {
        public const string Ikaku = "ikaku";
        public const string Shitsukentou = "shitsukentou";
        public const string Shougenzou = "shougenzou";
        public const string Kuchijouzu = "kuchijouzu";
        public const string Shikisosou = "shikisosou";
        public const string Shinheki = "shinheki";
        public const string Jukusui = "jukusui";
        public const string MistServant = "kasumijuusha";

        /// <summary>WatchedAttribute: Kuchijōzu discount "traderEntityId|fraction|all".</summary>
        public const string DiscountKey = "shinobiarts:kuchijouzu";
        /// <summary>WatchedAttribute: block code memorised for Shōgenzō with a sneak-cast.</summary>
        public const string LookKey = "shinobiarts:shougenzoulook";

        public static readonly GenjutsuDef[] Defs =
        {
            // Source: ND20 Redux v1.30 p.131. Components C, S (no hand seals).
            new GenjutsuDef { Code = Ikaku, English = "Intimidation Technique", Romaji = "Ikaku no Jutsu", Rank = "E", NeedsSeals = false,
                Effect = GenjutsuEffect.Ignore, Area = true, UnlockLevel = 0,
                Improves = "wider and longer; cows bears and drifters from Adept; weak creatures flee at Master; shorter cooldown, cheaper" },
            // Source: ND20 Redux v1.30 p.140. Components C, H.
            new GenjutsuDef { Code = Shitsukentou, English = "Disorientation Technique", Romaji = "Shitsukentō no Jutsu", Rank = "D", NeedsSeals = true,
                Effect = GenjutsuEffect.Daze, UnlockLevel = 0,
                Improves = "reaches further, dazes longer; from Expert a dazed creature forgets its target; shorter cooldown, cheaper" },
            // Source: ND20 Redux v1.30 p.141. Components H.
            new GenjutsuDef { Code = Shougenzou, English = "Minor Illusion Technique", Romaji = "Shōgenzō no Jutsu", Rank = "D", NeedsSeals = true,
                Effect = GenjutsuEffect.Darkness, UnlockLevel = 8,
                Improves = "more fake blocks that last longer; hides small objects from Apprentice; uses your memorised look from Adept; cheaper" },
            // Source: ND20 Redux v1.30 p.133. Components C (no hand seals). Doujutsu subtype.
            new GenjutsuDef { Code = Kuchijouzu, English = "Diplomacy Technique", Romaji = "Kuchijōzu no Jutsu", Rank = "D", NeedsSeals = false,
                Effect = GenjutsuEffect.Dread, UnlockLevel = 8,
                Improves = "bigger discount; from Adept it covers every trade with that trader for a minute; cheaper" },
            // Source: ND20 Redux v1.30 p.139. Components C, H.
            new GenjutsuDef { Code = Shikisosou, English = "Demotivation Technique", Romaji = "Shikisosō no Jutsu", Rank = "D", NeedsSeals = true,
                Effect = GenjutsuEffect.Dread, UnlockLevel = 12,
                Improves = "reaches much further, weakens the hit more; lasts two hits from Expert; shorter cooldown, cheaper" },
            // Source: ND20 Redux v1.30 p.140. Components C, S (no hand seals). Doujutsu subtype.
            new GenjutsuDef { Code = Shinheki, English = "Mind Rend Technique", Romaji = "Shinheki no Jutsu", Rank = "C", NeedsSeals = false,
                Effect = GenjutsuEffect.Daze, UnlockLevel = 8,
                Improves = "reaches further and strains the mind harder; shorter cooldown, cheaper" },
            // Source: ND20 Redux v1.30 p.132. Components C, H.
            new GenjutsuDef { Code = Jukusui, English = "Sleep Technique", Romaji = "Jukusui no Jutsu", Rank = "C", NeedsSeals = true,
                Effect = GenjutsuEffect.Sleep, UnlockLevel = 12,
                Improves = "falls asleep sooner and sleeps longer; shorter cooldown, cheaper" },
            // Source: https://naruto.fandom.com/wiki/Mist_Servant_Technique (D-rank; no hand seals listed there or in ND20).
            new GenjutsuDef { Code = MistServant, English = "Mist Servant Technique", Romaji = "Kasumi Jūsha no Jutsu", Rank = "D", NeedsSeals = false,
                Effect = GenjutsuEffect.Lure, UnlockLevel = 0,
                Improves = "more servants that last longer; from Adept they go after a creature you look at; shorter cooldown, cheaper" },
        };

        static readonly HashSet<string> codes = new(Defs.Select(d => d.Code));

        public static bool Is(string code) => code != null && codes.Contains(code);

        /// <summary>Mastery tier 0..5 including perk bonus tiers.</summary>
        public static int Tier(Entity e, string code) => Math.Clamp(ProficiencySystem.GetTier(e, code) + PerkSystem.BonusTiers(e, code), 0, ProficiencySystem.MaxTier);

        public static float? BaseCost(ShinobiConfig c, string code) => code switch
        {
            Ikaku => c.IkakuChakraCost,
            Shitsukentou => c.ShitsukentouChakraCost,
            Shougenzou => c.ShougenzouChakraCost,
            Kuchijouzu => c.KuchijouzuChakraCost,
            Shikisosou => c.ShikisosouChakraCost,
            Shinheki => c.ShinhekiChakraCost,
            Jukusui => c.JukusuiChakraCost,
            MistServant => c.MistServantChakraCost,
            _ => null
        };

        public static float? BaseCooldown(ShinobiConfig c, string code) => code switch
        {
            Ikaku => c.IkakuCooldown,
            Shitsukentou => c.ShitsukentouCooldown,
            Shougenzou => c.ShougenzouCooldown,
            Kuchijouzu => c.KuchijouzuCooldown,
            Shikisosou => c.ShikisosouCooldown,
            Shinheki => c.ShinhekiCooldown,
            Jukusui => c.JukusuiCooldown,
            MistServant => c.MistServantCooldown,
            _ => null
        };

        // ---- per-tier numbers (used by the casts and by the tooltip), with the genjutsu duration, reach and area perks ----
        public static float IkakuRadius(ShinobiConfig c, Entity e) => (c.IkakuRadius + c.IkakuRadiusPerTier * Tier(e, Ikaku)) * JutsuMods.AreaMul(e, Ikaku);
        public static float IkakuSeconds(ShinobiConfig c, Entity e) => (c.IkakuSeconds + c.IkakuSecondsPerTier * Tier(e, Ikaku)) * JutsuMods.DurationMul(e, Ikaku);
        public static float ShitsukentouRange(ShinobiConfig c, Entity e) => (c.ShitsukentouRange + c.ShitsukentouRangePerTier * Tier(e, Shitsukentou)) * JutsuMods.ReachMul(e, Shitsukentou);
        public static float ShitsukentouSeconds(ShinobiConfig c, Entity e) => (c.ShitsukentouSeconds + c.ShitsukentouSecondsPerTier * Tier(e, Shitsukentou)) * JutsuMods.DurationMul(e, Shitsukentou);
        public static float ShougenzouRange(ShinobiConfig c, Entity e) => (c.ShougenzouRange + c.ShougenzouRangePerTier * Tier(e, Shougenzou)) * JutsuMods.ReachMul(e, Shougenzou);
        public static int ShougenzouBlocks(ShinobiConfig c, Entity e) => c.ShougenzouBlocks + Tier(e, Shougenzou);
        public static float ShougenzouSeconds(ShinobiConfig c, Entity e) => (c.ShougenzouSeconds + c.ShougenzouSecondsPerTier * Tier(e, Shougenzou)) * JutsuMods.DurationMul(e, Shougenzou);
        public static float KuchijouzuDiscount(ShinobiConfig c, Entity e) => Math.Clamp(c.KuchijouzuDiscount + c.KuchijouzuDiscountPerTier * Tier(e, Kuchijouzu), 0f, 0.9f);
        public static float ShikisosouRange(ShinobiConfig c, Entity e) => (c.ShikisosouRange + c.ShikisosouRangePerTier * Tier(e, Shikisosou)) * JutsuMods.ReachMul(e, Shikisosou);
        public static float ShikisosouCut(ShinobiConfig c, Entity e) => Math.Clamp(c.ShikisosouDamageCut + c.ShikisosouDamageCutPerTier * Tier(e, Shikisosou), 0f, 0.9f);
        public static int ShikisosouHits(Entity e) => Tier(e, Shikisosou) >= 4 ? 2 : 1;
        public static float ShinhekiRange(ShinobiConfig c, Entity e) => (c.ShinhekiRange + c.ShinhekiRangePerTier * Tier(e, Shinheki)) * JutsuMods.ReachMul(e, Shinheki);
        public static float ShinhekiStrain(ShinobiConfig c, Entity e) => c.ShinhekiStrain + c.ShinhekiStrainPerTier * Tier(e, Shinheki);
        public static float JukusuiSlow(ShinobiConfig c, Entity e) => Math.Max(0.5f, c.JukusuiSlowSeconds + c.JukusuiSlowSecondsPerTier * Tier(e, Jukusui));
        public static float JukusuiSleep(ShinobiConfig c, Entity e) => (c.JukusuiSleepSeconds + c.JukusuiSleepSecondsPerTier * Tier(e, Jukusui)) * JutsuMods.DurationMul(e, Jukusui);
        public static int MistServants(Entity e) => Math.Min(4, 1 + (Tier(e, MistServant) + 1) / 2);
        public static float MistServantSeconds(ShinobiConfig c, Entity e) => (c.MistServantSeconds + c.MistServantSecondsPerTier * Tier(e, MistServant)) * JutsuMods.DurationMul(e, MistServant);

        static string N(float v) => v.ToString(v >= 10 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture);
        static string Pct(float v) => Math.Round(v * 100f).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";

        /// <summary>Hover tooltip lines (JutsuTooltip.DescribeGenjutsu). Returns false for other genjutsu.</summary>
        public static bool Describe(List<string> lines, ShinobiConfig c, Entity e, GenjutsuDef g)
        {
            if (!Is(g.Code)) return false;
            float pm = c.GenjutsuPlayerDurationMul;
            lines.Add("Chakra: " + N(Genjutsu.Cost(c, e, g)) + " per cast");
            switch (g.Code)
            {
                case Ikaku:
                    lines.Add("Range: Creatures within " + N(IkakuRadius(c, e)) + " blocks of you");
                    lines.Add("Effect: They hesitate and lose interest in their targets" + (Tier(e, Ikaku) >= 5 ? "; weak ones run away" : ""));
                    lines.Add("Cows: " + (Tier(e, Ikaku) >= 3 ? "wolf-sized creatures, bears and drifters" : "wolf-sized creatures (bears and drifters from Adept)"));
                    lines.Add("Lasts: " + N(IkakuSeconds(c, e)) + " s");
                    break;
                case Shitsukentou:
                    lines.Add("Range: The creature or player you look at, up to " + N(ShitsukentouRange(c, e)) + " blocks");
                    lines.Add("Effect: Dazed: creatures stop; a player's screen swims and any jutsu key only breaks it (Kai)" + (Tier(e, Shitsukentou) >= 4 ? "; a creature then forgets who it was chasing" : ""));
                    lines.Add("Lasts: " + N(ShitsukentouSeconds(c, e)) + " s (about " + N(ShitsukentouSeconds(c, e) * pm) + " s on players)");
                    break;
                case Shougenzou:
                    lines.Add("Range: The spot you look at, up to " + N(ShougenzouRange(c, e)) + " blocks");
                    lines.Add("Effect: Up to " + ShougenzouBlocks(c, e) + " fake blocks that other players see but can walk through; touching one reveals it. Creatures ignore them");
                    lines.Add("Look: copies the most common block around the spot" + (Tier(e, Shougenzou) >= 3 ? ", or the look you memorised (sneak-cast on a block)" : "; your memorised look from Adept"));
                    lines.Add("Covers: doorways" + (Tier(e, Shougenzou) >= 2 ? ", chests, item frames and other small objects" : " (small objects from Apprentice)"));
                    lines.Add("Lasts: " + N(ShougenzouSeconds(c, e) / 60f) + " min");
                    break;
                case Kuchijouzu:
                    lines.Add("Range: The trader you look at, up to " + N(c.KuchijouzuRange) + " blocks");
                    lines.Add("Effect: " + Pct(KuchijouzuDiscount(c, e)) + " off " + (Tier(e, Kuchijouzu) >= 3 ? "every trade with that trader" : "your next trade with that trader"));
                    lines.Add("Lasts: " + N(c.KuchijouzuSeconds) + " s");
                    break;
                case Shikisosou:
                    lines.Add("Range: The creature or player you look at, up to " + N(ShikisosouRange(c, e)) + " blocks");
                    lines.Add("Effect: Their next " + (ShikisosouHits(e) > 1 ? ShikisosouHits(e) + " hits deal " : "hit deals ") + Pct(ShikisosouCut(c, e)) + " less damage");
                    lines.Add("Lasts: until used, up to " + N(c.ShikisosouSeconds) + " s");
                    break;
                case Shinheki:
                    lines.Add("Range: The creature or player you look at, up to " + N(ShinhekiRange(c, e)) + " blocks");
                    lines.Add("Effect: " + N(ShinhekiStrain(c, e)) + " strain (non-lethal: knocks out when it reaches their health) and a " + N(c.ShinhekiDazeSeconds) + " s daze, the daze once per in-game day per target");
                    break;
                case Jukusui:
                    lines.Add("Range: Touch, up to " + N(c.JukusuiRange) + " blocks");
                    lines.Add("Effect: The target slows for " + N(JukusuiSlow(c, e)) + " s, then sleeps " + N(JukusuiSleep(c, e)) + " s (about " + N(JukusuiSleep(c, e) * pm) + " s for players). Any damage wakes it");
                    break;
                case MistServant:
                    lines.Add("Effect: " + MistServants(e) + " illusory servant" + (MistServants(e) > 1 ? "s" : "") + " that draw hostile creatures within " + N(c.MistServantLureRadius) + " blocks" + (Tier(e, MistServant) >= 3 ? "; they go after a creature you look at" : ""));
                    lines.Add("Lasts: " + N(MistServantSeconds(c, e)) + " s");
                    break;
            }
            lines.Add("Type: " + JutsuTags.TypeLine(JutsuCatalog.Get(g.Code)));
            lines.Add("Cooldown: " + N(Genjutsu.Cooldown(c, e, g)) + " s");
            return true;
        }
    }

    /// <summary>Server casts of the starter genjutsu, plus the Kuchijōzu trader patch (both sides).</summary>
    public class StarterGenjutsuSystem : ModSystem
    {
        class Demotivation { public int Hits; public float Cut; public long UntilMs; }
        class Drowsy { public Entity V; public Entity Caster; public long SleepAtMs; public float SleepSeconds; public float Health; }
        class Discount { public long UntilMs; public long TraderId; }

        const string HarmonyId = "shinobiarts.kuchijouzu";
        static bool patched;
        static StarterGenjutsuSystem instance;

        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;
        ProficiencySystem prof;
        GenjutsuSystem genjutsu;

        readonly Dictionary<string, long> lastCastMs = new();
        readonly Dictionary<long, Demotivation> demotivated = new();
        readonly Dictionary<long, double> mindRendDay = new();
        readonly List<Drowsy> drowsy = new();
        readonly Dictionary<long, Discount> discounts = new();
        readonly Dictionary<long, List<EntityShadowClone>> servants = new();
        readonly Dictionary<long, List<EntityIllusionBlock>> illusions = new();

        ShinobiConfig Config => chakra.Config;

        public override double ExecuteOrder() => 0.09;

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntityIllusionBlock.ClassName, typeof(EntityIllusionBlock));
            if (!patched)
            {
                patched = true;
                try { KuchijouzuPatch.Apply(new Harmony(HarmonyId)); }
                catch (Exception ex) { api.Logger.Error("[shinobiarts] Kuchijouzu trader patch failed, the discount won't apply: {0}", ex); }
            }
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            api.RegisterEntityRendererClass(EntityIllusionBlock.RendererName, typeof(IllusionBlockRenderer));
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            genjutsu = api.ModLoader.GetModSystem<GenjutsuSystem>();
            api.Event.RegisterGameTickListener(Tick, 100);
            api.Event.PlayerJoin += p => { ClearDiscount(p.Entity); p.Entity?.Stats.Remove("walkspeed", "shinobiarts-jukusui"); };
        }

        public override void Dispose()
        {
            if (patched && sapi != null)
            {
                // Server and client share the process in single player: leave the patch for whoever is still running.
            }
            instance = null;
        }

        // ---------------- damage hook (TaijutsuSystem.DamagePrefix) ----------------

        /// <summary>Shikisosō: the next hit(s) of a demotivated attacker deal less damage. Uses up a hit.</summary>
        public static float DamageDealtMul(Entity attacker)
        {
            var s = instance;
            if (s == null || attacker == null || !s.demotivated.TryGetValue(attacker.EntityId, out var d)) return 1f;
            if (s.sapi.World.ElapsedMilliseconds > d.UntilMs) { s.demotivated.Remove(attacker.EntityId); return 1f; }
            if (--d.Hits <= 0) s.demotivated.Remove(attacker.EntityId);
            return 1f - d.Cut;
        }

        // ---------------- casting ----------------

        public void Cast(IServerPlayer player, GenjutsuDef g, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            long now = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + g.Code;
            bool sneak = e.Controls.Sneak || (e.ServerControls?.Sneak ?? false);

            // Shōgenzō sneak-cast memorises a look: free, no cooldown.
            if (g.Code == StarterGenjutsu.Shougenzou && sneak)
            {
                MemoriseLook(player, packet);
                return;
            }

            if (!TestMode.On(e) && lastCastMs.TryGetValue(key, out long last) && now - last < Genjutsu.Cooldown(Config, e, g) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", g.English + " is not ready yet.");
                return;
            }

            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();

            // Each cast returns how many it caught (0 = nothing, no chakra spent), or -1 after its own error.
            Func<int> act = g.Code switch
            {
                StarterGenjutsu.Ikaku => () => CastIkaku(player, g),
                StarterGenjutsu.Shitsukentou => () => CastShitsukentou(player, g, dir),
                StarterGenjutsu.Shougenzou => () => CastShougenzou(player, g, dir),
                StarterGenjutsu.Kuchijouzu => () => CastKuchijouzu(player, g, dir),
                StarterGenjutsu.Shikisosou => () => CastShikisosou(player, g, dir),
                StarterGenjutsu.Shinheki => () => CastShinheki(player, g, dir),
                StarterGenjutsu.Jukusui => () => CastJukusui(player, g, dir),
                StarterGenjutsu.MistServant => () => CastMistServant(player, g, dir),
                _ => () => -1
            };

            // Spend first only where the cast always does something (Mist Servant, Shōgenzō); the
            // targeted ones check their target first and spend inside Spend().
            int caught = act();
            if (caught <= 0) return;

            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, g.Code, Genjutsu.Cooldown(Config, e, g));
            Vec3d at = e.Pos.XYZ;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), at.X, at.Y, at.Z, null, true, 12f, 0.6f);
            skills.AddSkillUse(e, "genjutsu", Config.GenjutsuCastXp + Config.GenjutsuXpPerVictim * caught);
            prof.Add(e, g.Code, Config.ProficiencyPerBoltCast + Config.ProficiencyPerBoltHit * caught);
        }

        bool Spend(IServerPlayer player, GenjutsuDef g)
        {
            if (chakra.TrySpendExact(player.Entity, Genjutsu.Cost(Config, player.Entity, g), Config.BoltChakraGrowth)) return true;
            player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
            return false;
        }

        float OnTarget(Entity caster, Entity v, float seconds, GenjutsuDef g)
            => (v is EntityPlayer ? seconds * Genjutsu.PlayerMul(Config, caster, v, g) : seconds)
               * PerkSystem.GenjutsuTakenMul(v) * Sharingan.GenjutsuTakenMul(Config, v);

        Entity LookedAt(EntityPlayer e, Vec3d dir, float range, System.Func<Entity, bool> extra = null)
        {
            var v = genjutsu.FindLookedAt(e, dir, range, Config.HellViewingAimDegrees);
            return v != null && (extra == null || extra(v)) ? v : null;
        }

        // ---- Ikaku (Intimidation) ----
        int CastIkaku(IServerPlayer player, GenjutsuDef g)
        {
            var e = player.Entity;
            int tier = StarterGenjutsu.Tier(e, g.Code);
            var victims = genjutsu.FindAround(e, StarterGenjutsu.IkakuRadius(Config, e))
                .Where(v => v is not EntityPlayer && CanCow(v, tier)).ToList();
            if (victims.Count == 0) { player.SendIngameError("shinobiarts-notarget", "No creature nearby that you can cow."); return 0; }
            if (!Spend(player, g)) return 0;
            float secs = StarterGenjutsu.IkakuSeconds(Config, e);
            foreach (var v in victims)
            {
                bool flee = tier >= 5 && SizeOf(v) == 0;
                float s = OnTarget(e, v, secs, g);
                genjutsu.ApplyEffect(v, flee ? GenjutsuEffect.Flee : GenjutsuEffect.Ignore, s, e, fleeFrom: e.Pos.XYZ);
            }
            return victims.Count;
        }

        /// <summary>0 = wolf-sized, 1 = bears, drifters and the like, 2 = too big to cow.</summary>
        int SizeOf(Entity v)
        {
            string path = v.Code?.Path ?? "";
            float max = v.GetBehavior<EntityBehaviorHealth>()?.MaxHealth ?? 0f;
            if (path.Contains("eidolon") || path.Contains("erel") || max > Config.IkakuLargeMaxHealth) return 2;
            if (path.Contains("drifter") || path.Contains("bowtorn") || path.Contains("shiver") || path.Contains("bear") || max > Config.IkakuSmallMaxHealth) return 1;
            return 0;
        }

        bool CanCow(Entity v, int tier)
        {
            int size = SizeOf(v);
            return size == 0 || (size == 1 && tier >= 3);
        }

        // ---- Shitsukentō (Disorientation) ----
        int CastShitsukentou(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var v = LookedAt(e, dir, StarterGenjutsu.ShitsukentouRange(Config, e));
            if (v == null) { player.SendIngameError("shinobiarts-notarget", "No one there to disorient."); return 0; }
            if (!Spend(player, g)) return 0;
            bool forget = StarterGenjutsu.Tier(e, g.Code) >= 4 && v is not EntityPlayer;
            genjutsu.ApplyEffect(v, GenjutsuEffect.Daze, OnTarget(e, v, StarterGenjutsu.ShitsukentouSeconds(Config, e), g), e,
                after: forget ? GenjutsuEffect.Ignore : (GenjutsuEffect?)null, afterSeconds: forget ? Config.ShitsukentouForgetSeconds : 0f);
            return 1;
        }

        // ---- Kuchijōzu (Diplomacy) ----
        int CastKuchijouzu(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            Entity trader = null;
            double best = Math.Cos(12 * Math.PI / 180);
            foreach (var v in sapi.World.GetEntitiesAround(eye, Config.KuchijouzuRange + 1, Config.KuchijouzuRange + 1, x => x.Alive && IsTrader(x)))
            {
                Vec3d to = v.Pos.XYZ.Add(0, v.SelectionBox.Y2 / 2f, 0) - eye;
                double len = to.Length();
                if (len > Config.KuchijouzuRange + 0.5 || len < 0.01) continue;
                double dot = (to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / len;
                if (dot > best) { best = dot; trader = v; }
            }
            if (trader == null) { player.SendIngameError("shinobiarts-notarget", "Look at a trader to use this."); return 0; }
            if (!Spend(player, g)) return 0;
            bool all = StarterGenjutsu.Tier(e, g.Code) >= 3;
            float pct = StarterGenjutsu.KuchijouzuDiscount(Config, e);
            discounts[e.EntityId] = new Discount { TraderId = trader.EntityId, UntilMs = sapi.World.ElapsedMilliseconds + (long)(Config.KuchijouzuSeconds * 1000) };
            e.WatchedAttributes.SetString(StarterGenjutsu.DiscountKey,
                trader.EntityId + "|" + pct.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (all ? "all" : "one"));
            player.SendIngameError("shinobiarts-kuchijouzu", "The trader warms to you: " + Math.Round(pct * 100) + "% off " + (all ? "every trade for a minute." : "your next trade."));
            return 1;
        }

        static bool IsTrader(Entity v)
        {
            for (Type t = v.GetType(); t != null; t = t.BaseType) if (t.Name == "EntityTradingHumanoid") return true;
            return false;
        }

        /// <summary>Called by the trader patch after a successful trade (server).</summary>
        internal static void OnTraded(Entity buyer)
        {
            if (buyer == null) return;
            string v = buyer.WatchedAttributes.GetString(StarterGenjutsu.DiscountKey);
            if (v != null && v.EndsWith("|one")) ClearDiscount(buyer);
        }

        static void ClearDiscount(Entity e)
        {
            if (e == null) return;
            instance?.discounts.Remove(e.EntityId);
            if (e.WatchedAttributes.HasAttribute(StarterGenjutsu.DiscountKey)) e.WatchedAttributes.RemoveAttribute(StarterGenjutsu.DiscountKey);
        }

        // ---- Shikisosō (Demotivation) ----
        int CastShikisosou(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var v = LookedAt(e, dir, StarterGenjutsu.ShikisosouRange(Config, e));
            if (v == null) { player.SendIngameError("shinobiarts-notarget", "No one there to demotivate."); return 0; }
            if (!Spend(player, g)) return 0;
            demotivated[v.EntityId] = new Demotivation
            {
                Hits = StarterGenjutsu.ShikisosouHits(e),
                Cut = StarterGenjutsu.ShikisosouCut(Config, e),
                UntilMs = sapi.World.ElapsedMilliseconds + (long)(Config.ShikisosouSeconds * 1000)
            };
            if (v is EntityPlayer vp && vp.Player is IServerPlayer vsp)
                vsp.SendIngameError("shinobiarts-genjutsu", "Genjutsu! A wave of doubt drains your will to fight.");
            return 1;
        }

        // ---- Shinheki (Mind Rend) ----
        int CastShinheki(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var v = LookedAt(e, dir, StarterGenjutsu.ShinhekiRange(Config, e));
            if (v == null) { player.SendIngameError("shinobiarts-notarget", "No one there to strike."); return 0; }
            if (!Spend(player, g)) return 0;
            double today = sapi.World.Calendar.TotalDays;
            bool knocked = StrainSystem.Add(v, StarterGenjutsu.ShinhekiStrain(Config, e), e);
            if (!knocked && (!mindRendDay.TryGetValue(v.EntityId, out double day) || today - day >= 1.0))
            {
                mindRendDay[v.EntityId] = today;
                genjutsu.ApplyEffect(v, GenjutsuEffect.Daze, Config.ShinhekiDazeSeconds, e);
            }
            sapi.World.SpawnParticles(new SimpleParticleProperties(12, 18, ColorUtil.ToRgba(180, 150, 80, 200),
                v.Pos.XYZ.AddCopy(-0.3, v.SelectionBox.Y2 * 0.8, -0.3), v.Pos.XYZ.AddCopy(0.3, v.SelectionBox.Y2 + 0.1, 0.3),
                new Vec3f(-0.3f, 0.1f, -0.3f), new Vec3f(0.3f, 0.5f, 0.3f), 0.6f, -0.02f, 0.4f, 0.8f, EnumParticleModel.Quad));
            return 1;
        }

        // ---- Jukusui (Sleep) ----
        int CastJukusui(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var v = LookedAt(e, dir, Config.JukusuiRange);
            if (v == null) { player.SendIngameError("shinobiarts-notarget", "Touch the one you want to put to sleep."); return 0; }
            if (!Spend(player, g)) return 0;
            drowsy.RemoveAll(d => d.V == v);
            float slow = StarterGenjutsu.JukusuiSlow(Config, e);
            drowsy.Add(new Drowsy
            {
                V = v,
                Caster = e,
                SleepAtMs = sapi.World.ElapsedMilliseconds + (long)(slow * 1000),
                SleepSeconds = OnTarget(e, v, StarterGenjutsu.JukusuiSleep(Config, e), g),
                Health = v.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0f
            });
            if (v is EntityPlayer vp)
            {
                vp.Stats.Set("walkspeed", "shinobiarts-jukusui", -0.5f);
                if (vp.Player is IServerPlayer vsp) vsp.SendIngameError("shinobiarts-genjutsu", "Genjutsu! Your eyelids grow heavy...");
            }
            return 1;
        }

        // ---- Shōgenzō (Minor Illusion) ----
        BlockSelection RayBlock(EntityPlayer e, Vec3d dir, float range)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            BlockSelection bs = null;
            EntitySelection es = null;
            sapi.World.RayTraceForSelection(eye, eye.AddCopy(dir.X * range, dir.Y * range, dir.Z * range), ref bs, ref es,
                null, x => false);
            return bs;
        }

        void MemoriseLook(IServerPlayer player, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();
            var bs = RayBlock(e, dir, 8f);
            Block b = bs == null ? null : sapi.World.BlockAccessor.GetBlock(bs.Position);
            if (b == null || b.Id == 0) { player.SendIngameError("shinobiarts-notarget", "Look at a block to memorise its look."); return; }
            e.WatchedAttributes.SetString(StarterGenjutsu.LookKey, b.Code.ToString());
            player.SendIngameError("shinobiarts-shougenzou", "You memorise the look of " + b.GetPlacedBlockName(sapi.World, bs.Position) + ".");
        }

        int CastShougenzou(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var ba = sapi.World.BlockAccessor;
            int tier = StarterGenjutsu.Tier(e, g.Code);
            var bs = RayBlock(e, dir, StarterGenjutsu.ShougenzouRange(Config, e));
            if (bs == null) { player.SendIngameError("shinobiarts-notarget", "Look at a doorway, wall or object, closer."); return 0; }

            Block hit = ba.GetBlock(bs.Position);
            BlockPos start;
            if (IsDoor(hit) || (tier >= 2 && !IsFull(hit))) start = bs.Position.Copy();   // cover the door or the small object
            else start = bs.Position.AddCopy(bs.Face);                                     // the space in front of the face
            if (!CanHold(ba.GetBlock(start)) && start != bs.Position) { player.SendIngameError("shinobiarts-notarget", "There's no room for an illusion there."); return 0; }

            // The look: your memorised block from Adept, else the most common full block around the spot.
            Block look = null;
            string mem = e.WatchedAttributes.GetString(StarterGenjutsu.LookKey);
            if (tier >= 3 && mem != null) look = sapi.World.GetBlock(new AssetLocation(mem));
            look ??= CommonNeighbour(start, hit);
            if (look == null || look.Id == 0) { player.SendIngameError("shinobiarts-notarget", "Nothing solid around that spot to copy."); return 0; }

            // A small wall patch: the spot, above it, then to each side (across your view).
            BlockFacing side = BlockFacing.HorizontalFromAngle((float)Math.Atan2(dir.X, dir.Z) + GameMath.PIHALF);
            var spots = new List<BlockPos> { start, start.UpCopy(), start.AddCopy(side), start.AddCopy(side.Opposite), start.AddCopy(side).Up(), start.AddCopy(side.Opposite).Up() };
            int max = StarterGenjutsu.ShougenzouBlocks(Config, e);
            var chosen = new List<BlockPos>();
            foreach (var p in spots)
            {
                if (chosen.Count >= max) break;
                Block b = ba.GetBlock(p);
                bool ok = p == start ? (CanHold(b) || IsDoor(b) || (tier >= 2 && !IsFull(b))) : (CanHold(b) || IsDoor(b));
                if (ok) chosen.Add(p);
            }
            if (chosen.Count == 0) return 0;
            if (!Spend(player, g)) return 0;

            DismissIllusions(e);
            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "illusionblock"));
            if (type == null) { sapi.Logger.Error("[shinobiarts] illusionblock entity type missing"); return 0; }
            long until = sapi.World.ElapsedMilliseconds + (long)(StarterGenjutsu.ShougenzouSeconds(Config, e) * 1000);
            var list = new List<EntityIllusionBlock>();
            foreach (var p in chosen)
            {
                var ent = (EntityIllusionBlock)sapi.World.ClassRegistry.CreateEntity(type);
                ent.ExpireMs = until;
                ent.CasterId = e.EntityId;
                ent.Pos.SetPos(p.X + 0.5, p.Y, p.Z + 0.5);
                ent.WatchedAttributes.SetString("blockCode", look.Code.ToString());
                sapi.World.SpawnEntity(ent);
                list.Add(ent);
            }
            illusions[e.EntityId] = list;
            return 1;
        }

        static bool IsDoor(Block b) => b != null && b.Id != 0 && ((b.Code?.Path?.Contains("door") ?? false) || (b.Class?.Contains("Door") ?? false));
        static bool IsFull(Block b) => b != null && b.Id != 0 && b.SideSolid.All;
        static bool CanHold(Block b) => b == null || b.Id == 0 || b.Replaceable >= 6000;

        Block CommonNeighbour(BlockPos at, Block skip)
        {
            var ba = sapi.World.BlockAccessor;
            var counts = new Dictionary<int, int>();
            Block best = null; int bestN = 0;
            for (int dy = -1; dy <= 2; dy++)
                foreach (var f in BlockFacing.ALLFACES)
                {
                    Block b = ba.GetBlock(at.AddCopy(f).Add(0, dy, 0));
                    if (!IsFull(b) || (skip != null && b.Id == skip.Id && !IsFull(skip))) continue;
                    counts.TryGetValue(b.Id, out int n);
                    counts[b.Id] = ++n;
                    if (n > bestN) { bestN = n; best = b; }
                }
            return best;
        }

        void DismissIllusions(Entity e)
        {
            if (!illusions.TryGetValue(e.EntityId, out var list)) return;
            foreach (var i in list) if (i != null && i.Alive) i.Die(EnumDespawnReason.Removed);
            illusions.Remove(e.EntityId);
        }

        // ---- Mist Servant ----
        int CastMistServant(IServerPlayer player, GenjutsuDef g, Vec3d dir)
        {
            var e = player.Entity;
            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "clone"));
            if (type == null) { sapi.Logger.Error("[shinobiarts] clone entity type missing"); return 0; }
            int tier = StarterGenjutsu.Tier(e, g.Code);
            Entity target = tier >= 3
                ? genjutsu.FindLookedAt(e, dir, Config.MistServantTargetRange, Config.HellViewingAimDegrees * 2)
                : null;
            if (target is EntityPlayer) target = null;
            if (!Spend(player, g)) return 0;

            DismissServants(e, true);
            int n = StarterGenjutsu.MistServants(e);
            float secs = StarterGenjutsu.MistServantSeconds(Config, e);
            double yaw = Math.Atan2(dir.X, dir.Z);
            var list = new List<EntityShadowClone>();
            for (int i = 0; i < n; i++)
            {
                double lateral = (i - (n - 1) / 2.0) * 1.6;
                double fx = Math.Sin(yaw), fz = Math.Cos(yaw);   // forward
                double sx = fz, sz = -fx;                           // to the side
                var c = (EntityShadowClone)sapi.World.ClassRegistry.CreateEntity(type);
                c.Caster = e;
                c.Anchored = true;
                c.FollowTarget = target;
                c.ExpireMs = sapi.World.ElapsedMilliseconds + (long)(secs * 1000);
                c.Pos.SetPos(e.Pos.X + fx * 2.5 + sx * lateral, e.Pos.Y, e.Pos.Z + fz * 2.5 + sz * lateral);
                c.Pos.Yaw = (float)yaw;
                if (e.WatchedAttributes.HasAttribute("skinConfig")) c.WatchedAttributes["skinConfig"] = e.WatchedAttributes["skinConfig"].Clone();
                c.WatchedAttributes.SetLong("casterId", e.EntityId);
                sapi.World.SpawnEntity(c);
                Mist(c.Pos.XYZ, 30);
                list.Add(c);
            }
            servants[e.EntityId] = list;

            // Hostile creatures nearby chase the nearest servant instead of you.
            int lured = 0;
            foreach (var v in sapi.World.GetEntitiesAround(e.Pos.XYZ, Config.MistServantLureRadius, Config.MistServantLureRadius * 0.6f,
                         v => v is not EntityPlayer && genjutsu.CanCatch(e, v) && (v == target || IsHostile(v))))
            {
                var near = list.OrderBy(c => c.Pos.SquareDistanceTo(v.Pos.XYZ)).First();
                if (genjutsu.ApplyEffect(v, GenjutsuEffect.Lure, OnTarget(e, v, secs, g), e, lureTo: near)) lured++;
            }
            return Math.Max(1, lured);
        }

        static bool IsHostile(Entity v)
        {
            var tm = v.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (tm?.AllTasks == null) return false;
            foreach (var t in tm.AllTasks)
            {
                string n = t?.GetType().Name ?? "";
                if (n.Contains("MeleeAttack") || n.Contains("SeekEntity")) return true;
            }
            return false;
        }

        void DismissServants(Entity e, bool poof)
        {
            if (!servants.TryGetValue(e.EntityId, out var list)) return;
            foreach (var c in list) if (c != null && c.Alive) { if (poof) c.Poof(); else c.Die(EnumDespawnReason.Removed); }
            servants.Remove(e.EntityId);
        }

        void Mist(Vec3d at, int count)
        {
            sapi.World.SpawnParticles(new SimpleParticleProperties(count, count + 10, ColorUtil.ToRgba(110, 215, 225, 230),
                at.AddCopy(-0.6, 0, -0.6), at.AddCopy(0.6, 1.9, 0.6), new Vec3f(-0.15f, 0f, -0.15f), new Vec3f(0.15f, 0.2f, 0.15f),
                1.6f, -0.005f, 0.8f, 1.8f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.0f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -80f)
            });
        }

        // ---------------- tick ----------------

        int mistTick;

        void Tick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;

            // Jukusui: slow, then sleep; any damage in the meantime breaks it.
            for (int i = drowsy.Count - 1; i >= 0; i--)
            {
                var d = drowsy[i];
                var v = d.V;
                float hp = v?.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0f;
                bool hurt = hp < d.Health - 0.01f;
                if (v == null || !v.Alive || hurt || now >= d.SleepAtMs)
                {
                    drowsy.RemoveAt(i);
                    if (v is EntityPlayer vp) vp.Stats.Remove("walkspeed", "shinobiarts-jukusui");
                    if (v != null && v.Alive && !hurt) genjutsu.ApplyEffect(v, GenjutsuEffect.Sleep, d.SleepSeconds, d.Caster);
                    continue;
                }
                d.Health = Math.Max(d.Health, hp);
                if (v is not EntityPlayer) v.Pos.Motion.Set(v.Pos.Motion.X * 0.4, v.Pos.Motion.Y, v.Pos.Motion.Z * 0.4);
            }

            if (++mistTick % 5 != 0) return; // the rest twice a second

            // Kuchijōzu windows run out.
            if (discounts.Count > 0)
                foreach (var kv in discounts.ToList())
                    if (now > kv.Value.UntilMs) { discounts.Remove(kv.Key); ClearDiscount(sapi.World.GetEntityById(kv.Key)); }

            // Mist around the servants; forget ones that are gone.
            foreach (var kv in servants.ToList())
            {
                kv.Value.RemoveAll(c => c == null || !c.Alive);
                if (kv.Value.Count == 0) { servants.Remove(kv.Key); continue; }
                foreach (var c in kv.Value) Mist(c.Pos.XYZ, 4);
            }

            // Illusions run out.
            foreach (var kv in illusions.ToList())
            {
                kv.Value.RemoveAll(x => x == null || !x.Alive);
                if (kv.Value.Count == 0) illusions.Remove(kv.Key);
            }

            if (demotivated.Count > 0)
                foreach (var kv in demotivated.ToList()) if (now > kv.Value.UntilMs) demotivated.Remove(kv.Key);
        }
    }

    /// <summary>
    /// Kuchijōzu: lowers the trader's total cost while the buyer holds a discount for that trader.
    /// Patched by name (the trader lives in VSSurvivalMod, which the mod doesn't reference).
    /// Both sides: the client shows the lower total, the server charges it.
    /// </summary>
    static class KuchijouzuPatch
    {
        [ThreadStatic] static Entity buyer;
        static FieldInfo traderField;

        public static void Apply(Harmony h)
        {
            Type inv = AccessTools.TypeByName("Vintagestory.GameContent.InventoryTrader");
            if (inv == null) return;
            traderField = AccessTools.Field(inv, "traderEntity");
            h.Patch(AccessTools.Method(inv, "GetTotalCost"), postfix: new HarmonyMethod(typeof(KuchijouzuPatch), nameof(CostPostfix)));
            var tryBuy = AccessTools.Method(inv, "TryBuySell");
            if (tryBuy != null)
                h.Patch(tryBuy, prefix: new HarmonyMethod(typeof(KuchijouzuPatch), nameof(BuyPrefix)), postfix: new HarmonyMethod(typeof(KuchijouzuPatch), nameof(BuyPostfix)));
        }

        static void BuyPrefix(IPlayer __0) { buyer = __0?.Entity; }

        static void BuyPostfix(object __instance, object __result)
        {
            try
            {
                if (__result != null && __result.ToString() == "Success" && (__instance as InventoryBase)?.Api?.Side == EnumAppSide.Server)
                    StarterGenjutsuSystem.OnTraded(buyer);
            }
            finally { buyer = null; }
        }

        static void CostPostfix(InventoryBase __instance, ref int __result)
        {
            if (__result <= 0) return;
            try
            {
                var trader = traderField?.GetValue(__instance) as Entity;
                if (trader == null) return;
                Entity who = buyer;
                if (who == null && __instance.Api is ICoreClientAPI capi) who = capi.World.Player?.Entity;
                if (who == null) who = OnlyTrader(trader);
                string v = who?.WatchedAttributes.GetString(StarterGenjutsu.DiscountKey);
                if (string.IsNullOrEmpty(v)) return;
                var parts = v.Split('|');
                if (parts.Length < 2 || parts[0] != trader.EntityId.ToString()) return;
                if (!float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pct)) return;
                __result = Math.Max(1, (int)Math.Ceiling(__result * (1f - pct)));
            }
            catch { }
        }

        /// <summary>Server, outside a trade: the one player the trader is dealing with, if just one.</summary>
        static Entity OnlyTrader(Entity trader)
        {
            var f = AccessTools.Field(trader.GetType(), "interactingWithPlayer");
            if (f?.GetValue(trader) is System.Collections.IList list && list.Count == 1) return list[0] as Entity;
            return null;
        }
    }
}
