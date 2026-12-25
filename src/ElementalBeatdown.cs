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
    /// One variant of Godai Taigeki: Shodan Jutsu (Elemental Beatdown: Rank One Technique).
    /// Each variant is its own jutsu (own code, mastery, seals), as ND20 Redux says.
    /// </summary>
    public class BeatdownVariant
    {
        public string Code;
        public string Romaji;
        public string English;
        /// <summary>Natures the user must know. One for the five basic natures, two (or three for Dust) for a release.</summary>
        public string[] Natures;
        /// <summary>Nature Kekkei Genkai the user must hold, or null for the five basic natures.</summary>
        public string Bloodline;
        /// <summary>Element descriptor: the nature for the five basic natures, the release itself for releases (e.g. "Ice", "Scorch").</summary>
        public string Descriptor;
        /// <summary>ND20 empower maximum in d6 (the damage reached at Master).</summary>
        public int MaxDice;
        public EnumDamageType DamageType;
        /// <summary>True when the variant is listed in ND20 Redux; false for the releases we added.</summary>
        public bool FromNd20;
        /// <summary>Particle colours (inner, outer) as RGBA bytes.</summary>
        public int[] Color1, Color2;
        public bool Cubes;
        public string Sound;
        public string Description;
        public string[] CanonSeals;

        public string Nature => Natures[0];
    }

    /// <summary>Tuning for the Elemental Beatdown family (config section "ElementalBeatdown").</summary>
    public class BeatdownConfig
    {
        /// <summary>ND20: 2d6 base damage.</summary>
        public int BaseDice = 2;
        /// <summary>Damage per base die. ND20 average 3.5 x 0.7, the same scale the other ninjutsu use (2d6 Hisen = 5).</summary>
        public float DamagePerBaseDie = 2.45f;
        /// <summary>Damage per die gained through mastery (ND20 empower dice). Smaller than a base die because Vintage Story health does not grow with level.</summary>
        public float DamagePerMasteryDie = 0.875f;
        /// <summary>ND20 cost 2 chakra x 1.5.</summary>
        public float ChakraCost = 3f;
        public float Cooldown = 1.5f;
        /// <summary>Close range, mod rule: 10 ft (2 blocks) at Beginner, +10 ft (2 blocks) per mastery tier, so 12 blocks at Master (see JutsuRange).</summary>
        public float CloseRangeAtBeginner = 2f;
        public float CloseRangePerTier = 2f;
        /// <summary>D20 cone: as wide at the end as it is long, so about 26.6 degrees each side.</summary>
        public float ConeHalfAngle = 26.6f;
        /// <summary>Extra share of damage when the target's first nature loses to one of the variant's natures (players only).</summary>
        public bool UseNatureAdvantage = true;
    }

    public static class ElementalBeatdown
    {
        public const string Rank = "C";
        /// <summary>Ninjutsu level at which a player's own-nature Beatdown variants open (ND20 rank of Godai Taigeki Shodan).
        /// The player is prompted automatically when they reach it.</summary>
        public const int UnlockLevel = 3;

        static int[] C(int r, int g, int b) => new[] { r, g, b };

        public static readonly BeatdownVariant[] All =
        {
            // ---- ND20 Redux variants (Godai Taigeki: Shodan Jutsu, p160) ----
            new BeatdownVariant { Code = "denha", Romaji = "Raiton: Denha no Jutsu", English = "Static Burst Technique",
                Natures = new[] { NatureSystem.Lightning }, Descriptor = "Electric", MaxDice = 10, DamageType = EnumDamageType.Electricity, FromNd20 = true,
                Color1 = C(230, 235, 255), Color2 = C(150, 170, 255), Sound = "sounds/effect/swoosh",
                Description = "Breathes out a crackling cone of lightning that shocks everything in front of you." },
            new BeatdownVariant { Code = "doronami", Romaji = "Doton: Doronami no Jutsu", English = "Mud Wave Technique",
                Natures = new[] { NatureSystem.Earth }, Descriptor = "Earth", MaxDice = 8, DamageType = EnumDamageType.BluntAttack, FromNd20 = true,
                Color1 = C(120, 95, 70), Color2 = C(90, 75, 55), Cubes = true, Sound = "sounds/effect/rockslide",
                Description = "Spews a cone of heavy mud and grit that batters everything in front of you." },
            new BeatdownVariant { Code = "goukakyuu", Romaji = "Katon: Gōkakyū no Jutsu", English = "Grand Fireball Technique",
                Natures = new[] { NatureSystem.Fire }, Descriptor = "Fire", MaxDice = 10, DamageType = EnumDamageType.Fire, FromNd20 = true,
                Color1 = C(255, 200, 60), Color2 = C(255, 90, 20), Sound = "sounds/torch-ignite",
                CanonSeals = new[] { "Snake", "Ram", "Monkey", "Boar", "Horse", "Tiger" },
                Description = "Breathes out a great cone of fire that burns everything in front of you." },
            new BeatdownVariant { Code = "gufuuran", Romaji = "Fūton: Gufūran no Jutsu", English = "Tornado Slicer Technique",
                Natures = new[] { NatureSystem.Wind }, Descriptor = "Wind", MaxDice = 10, DamageType = EnumDamageType.SlashingAttack, FromNd20 = true,
                Color1 = C(210, 255, 225), Color2 = C(150, 230, 180), Sound = "sounds/effect/swoosh",
                Description = "Exhales a cone of cutting wind that slices everything in front of you." },
            new BeatdownVariant { Code = "mizurappa", Romaji = "Suiton: Mizurappa", English = "Crushing Water Wave",
                Natures = new[] { NatureSystem.Water }, Descriptor = "Water", MaxDice = 8, DamageType = EnumDamageType.BluntAttack, FromNd20 = true,
                Color1 = C(90, 160, 255), Color2 = C(200, 230, 255), Sound = "sounds/environment/largesplash1",
                Description = "Spits a crushing cone of water that pounds everything in front of you." },
            new BeatdownVariant { Code = "hyoukaimen", Romaji = "Hyōton: Hyōkaimen no Jutsu", English = "Ice Crusher Technique",
                Natures = new[] { NatureSystem.Water, NatureSystem.Wind }, Bloodline = KekkeiGenkai.Ice, Descriptor = "Ice", MaxDice = 8, DamageType = EnumDamageType.Frost, FromNd20 = true,
                Color1 = C(220, 245, 255), Color2 = C(160, 210, 240), Cubes = true, Sound = "sounds/block/ice",
                Description = "Breathes out a cone of freezing air and ice shards that chills everything in front of you." },

            // ---- Releases ND20 does not list, added the same way (canon pairings from Narutopedia) ----
            new BeatdownVariant { Code = "sashiki", Romaji = "Mokuton: Sashiki no Jutsu", English = "Cutting Technique",
                Natures = new[] { NatureSystem.Earth, NatureSystem.Water }, Bloodline = KekkeiGenkai.Wood, Descriptor = "Wood", MaxDice = 8, DamageType = EnumDamageType.PiercingAttack,
                Color1 = C(150, 110, 60), Color2 = C(90, 140, 60), Cubes = true, Sound = "sounds/block/planks",
                Description = "Grows a burst of wooden spikes that shoot out in a cone, piercing everything in front of you." },
            new BeatdownVariant { Code = "youkai", Romaji = "Yōton: Yōkai no Jutsu", English = "Melting Apparition Technique",
                Natures = new[] { NatureSystem.Fire, NatureSystem.Earth }, Bloodline = KekkeiGenkai.Lava, Descriptor = "Lava", MaxDice = 9, DamageType = EnumDamageType.Fire,
                Color1 = C(255, 120, 20), Color2 = C(150, 40, 10), Cubes = true, Sound = "sounds/block/lava",
                Description = "Spits a cone of molten lava that scorches everything in front of you." },
            new BeatdownVariant { Code = "koumu", Romaji = "Futton: Kōmu no Jutsu", English = "Skilled Mist Technique",
                Natures = new[] { NatureSystem.Fire, NatureSystem.Water }, Bloodline = KekkeiGenkai.Boil, Descriptor = "Boil", MaxDice = 9, DamageType = EnumDamageType.Acid,
                Color1 = C(230, 240, 200), Color2 = C(180, 200, 150), Sound = "sounds/effect/extinguish1",
                Description = "Exhales a cone of corrosive mist that eats away at everything in front of you." },
            new BeatdownVariant { Code = "raiunkuuha", Romaji = "Ranton: Raiunkūha", English = "Thunder Cloud Inner Wave",
                Natures = new[] { NatureSystem.Lightning, NatureSystem.Water }, Bloodline = KekkeiGenkai.Storm, Descriptor = "Storm", MaxDice = 9, DamageType = EnumDamageType.Electricity,
                Color1 = C(255, 255, 255), Color2 = C(120, 140, 200), Sound = "sounds/effect/swoosh",
                Description = "Breathes out a wave of storm cloud laced with flowing lightning that shocks everything in front of you." },
            // Magnet (Iron Sand Drizzle) and Explosion (Impact) variants are not added yet: those releases are not enabled.
            new BeatdownVariant { Code = "kajousatsu", Romaji = "Shakuton: Kajōsatsu", English = "Extremely Steaming Murder",
                Natures = new[] { NatureSystem.Fire, NatureSystem.Wind }, Bloodline = KekkeiGenkai.Scorch, Descriptor = "Scorch", MaxDice = 10, DamageType = EnumDamageType.Heat,
                Color1 = C(255, 240, 220), Color2 = C(255, 130, 110), Sound = "sounds/torch-ignite",
                Description = "Breathes out a cone of searing heat that dries out and burns everything in front of you." },
            new BeatdownVariant { Code = "genkaihakuri", Romaji = "Jinton: Genkai Hakuri no Jutsu", English = "Detachment of the Primitive World Technique",
                Natures = new[] { NatureSystem.Fire, NatureSystem.Wind, NatureSystem.Earth }, Bloodline = KekkeiGenkai.Dust, Descriptor = "Dust", MaxDice = 9, DamageType = EnumDamageType.Injury,
                Color1 = C(255, 255, 255), Color2 = C(200, 220, 230), Sound = "sounds/effect/translocate-active",
                Description = "Releases a cone of dust-release chakra that tears apart everything in front of you at the smallest level." },
        };

        static Dictionary<string, BeatdownVariant> byCode;

        public static BeatdownVariant Get(string code)
        {
            if (code == null) return null;
            byCode ??= All.ToDictionary(v => v.Code);
            return byCode.TryGetValue(code, out var v) ? v : null;
        }

        public static bool Is(string code) => Get(code) != null;

        /// <summary>The basic-nature variant for a nature, e.g. fire -> goukakyuu.</summary>
        public static BeatdownVariant ForNature(string nature) => All.FirstOrDefault(v => v.Bloodline == null && v.Nature == nature);

        /// <summary>The release variant for a nature Kekkei Genkai, e.g. ice -> hyoukaimen.</summary>
        public static BeatdownVariant ForBloodline(string bloodline) => All.FirstOrDefault(v => v.Bloodline == bloodline);

        /// <summary>Old placeholder bolt code (0.63.2 and earlier) that this variant replaces, or null.</summary>
        public static string ReplacesBolt(BeatdownVariant v) => v.Bloodline == null ? "bolt-" + v.Nature : null;

        // ---------------- Numbers ----------------

        static BeatdownConfig Tuning(ShinobiConfig cfg) => cfg?.ElementalBeatdown ?? new BeatdownConfig();

        public static int Tier(Entity e, string code)
            => Math.Clamp(ProficiencySystem.GetTier(e, code) + PerkSystem.BonusTiers(e, code), 0, ProficiencySystem.TierNames.Length - 1);

        static int MaxTier => ProficiencySystem.TierNames.Length - 1;

        /// <summary>Dice at this mastery rank: from 2d6 at Beginner up to the variant's empower maximum at Master.</summary>
        public static float Dice(ShinobiConfig cfg, Entity e, BeatdownVariant v)
        {
            var t = Tuning(cfg);
            int max = Math.Max(t.BaseDice, v.MaxDice);
            return t.BaseDice + (max - t.BaseDice) * Tier(e, v.Code) / (float)MaxTier;
        }

        public static float Damage(ShinobiConfig cfg, Entity e, BeatdownVariant v)
        {
            var t = Tuning(cfg);
            float extraDice = Dice(cfg, e, v) - t.BaseDice;
            float dmg = t.BaseDice * t.DamagePerBaseDie + extraDice * t.DamagePerMasteryDie;
            // Ninjutsu perks: Chakra Density, and the Power perk of the best matching nature.
            return dmg * JutsuMods.DamageMul(e, v.Code, v.Natures.FirstOrDefault());
        }

        public static float Length(ShinobiConfig cfg, Entity e, BeatdownVariant v)
        {
            var t = Tuning(cfg);
            float len = t.CloseRangeAtBeginner + t.CloseRangePerTier * Tier(e, v.Code);
            return len * JutsuMods.ReachMul(e, v.Code);
        }

        public static float Cost(ShinobiConfig cfg, Entity e, BeatdownVariant v)
            => Tuning(cfg).ChakraCost * ProficiencySystem.CostMul(e, v.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e, BeatdownVariant v)
            => Tuning(cfg).Cooldown * JutsuMods.CooldownMul(e, v.Code);

        public static float HalfAngle(ShinobiConfig cfg) => GameMath.Clamp(Tuning(cfg).ConeHalfAngle, 5f, 80f);

        public static string NaturesText(BeatdownVariant v) => string.Join(" + ", v.Natures.Select(n => NatureSystem.Get(n)?.Name ?? n));

        public static string Improves(string code)
            => Is(code) ? "more damage (up to the ND20 empower maximum at Master), longer cone (up to 6 blocks), cheaper; seals become automatic at Adept" : null;

        // ---------------- Registration ----------------

        public static IEnumerable<JutsuInfo> CatalogEntries() => All.Select(v => new JutsuInfo
        {
            Code = v.Code,
            English = v.English,
            Romaji = v.Romaji,
            Rank = Rank,
            Skill = SkillSystem.Ninjutsu,
            NeedsSeals = true,
            Element = v.Nature,
            CanonSeals = v.CanonSeals,
            Subtypes = v.Bloodline == null ? new[] { v.Nature } : v.Natures.Append(v.Bloodline).ToArray(),
            // Releases carry the release as their element descriptor (Ice, Wood, Lava, Boil, Storm, Scorch, Dust).
            Descriptors = (v.Bloodline != null ? ShinobiArts.Descriptors.ForRelease(v.Bloodline) : ShinobiArts.Descriptors.FromNd20(v.Descriptor)) is string d ? new[] { d } : Array.Empty<string>(),
        });

        public static IEnumerable<NinjaAbility> AbilityEntries() => All.Select(v => new NinjaAbility
        {
            Code = v.Code,
            Name = v.Romaji,
            Skill = SkillSystem.Ninjutsu,
            UnlockLevel = UnlockLevel,
            Kind = AbilityKind.Temporary,
            DefaultSlot = 0,
            // Basic natures gate on the nature; releases gate on the bloodline (which checks its natures too).
            Nature = v.Bloodline == null ? v.Nature : null,
            Bloodline = v.Bloodline,
        });

        public static IEnumerable<KeyValuePair<string, string>> Descriptions()
            => All.Select(v => new KeyValuePair<string, string>(v.Code, v.Description));
    }

    /// <summary>Casts the Elemental Beatdown cones (server side).</summary>
    public class ElementalBeatdownSystem : ModSystem
    {
        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;
        ProficiencySystem prof;
        readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        ShinobiConfig Config => chakra.Config;

        public override double ExecuteOrder() => 0.08;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Event.PlayerNowPlaying += p => { MigrateBoltMastery(p.Entity); AnnounceUnlocked(p, firstRunSilent: true); };
            skills.OnXpGained += (e, skill, xp, oldLevel, newLevel) =>
            {
                if (newLevel > oldLevel && skill == SkillSystem.Ninjutsu && e is EntityPlayer { Player: IServerPlayer sp }) AnnounceUnlocked(sp, firstRunSilent: oldLevel >= ElementalBeatdown.UnlockLevel);
            };
            // Natures and nature Kekkei Genkai can be gained at any time (attunement, admin grant): check now and then.
            api.Event.RegisterGameTickListener(_ =>
            {
                foreach (var pl in api.World.AllOnlinePlayers) if (pl is IServerPlayer sp && sp.ConnectionState == EnumClientState.Playing) AnnounceUnlocked(sp, firstRunSilent: true);
            }, 5000);
        }

        const string AnnouncedKey = "shinobiarts:beatdownannounced";

        /// <summary>
        /// Elemental Beatdown variants are not learned through offers. When a player can first use one
        /// (Ninjutsu level reached and the nature or bloodline known), they are told on screen and in chat.
        /// On a player's first join with 0.65.0 the variants they can already use are marked as told, silently.
        /// </summary>
        public void AnnounceUnlocked(IServerPlayer sp, bool firstRunSilent)
        {
            var e = sp?.Entity;
            if (e == null || TestMode.On(e)) return;
            bool first = e.WatchedAttributes[AnnouncedKey] == null;
            var told = new HashSet<string>((e.WatchedAttributes.GetStringArray(AnnouncedKey) ?? Array.Empty<string>()));
            var fresh = new List<BeatdownVariant>();
            foreach (var v in ElementalBeatdown.All)
            {
                if (told.Contains(v.Code)) continue;
                var a = AbilitySystem.Get(v.Code);
                if (a == null || !AbilitySystem.IsUnlocked(e, a)) continue;
                told.Add(v.Code);
                fresh.Add(v);
            }
            if (!first && fresh.Count == 0) return;
            e.WatchedAttributes.SetStringArray(AnnouncedKey, told.ToArray());
            if (first && firstRunSilent) return;
            foreach (var v in fresh)
            {
                sapi.SendIngameDiscovery(sp, "shinobiarts-beatdown-" + v.Code, "New jutsu: " + v.Romaji);
                sp.SendMessage(GlobalConstants.CurrentChatGroup,
                    $"You can now use {v.Romaji} ({v.English}), the {ElementalBeatdown.NaturesText(v)} Elemental Beatdown. It is on your jutsu bar if a slot was free, and in the Ninja Arts window (K).",
                    EnumChatType.Notification);
            }
        }

        /// <summary>Admin/test: forget which Elemental Beatdown variants a player was told about.</summary>
        public static void ResetAnnounced(Entity e) => e?.WatchedAttributes.SetStringArray(AnnouncedKey, Array.Empty<string>());

        /// <summary>
        /// The placeholder bolts (bolt-fire, ...) were removed in 0.64.0. Their mastery points
        /// move to the matching Elemental Beatdown variant once, if that variant has none yet.
        /// </summary>
        public static void MigrateBoltMastery(EntityPlayer e)
        {
            var tree = e?.WatchedAttributes.GetTreeAttribute("shinobiarts:skills");
            if (tree == null) return;
            bool changed = false;
            foreach (var v in ElementalBeatdown.All)
            {
                string old = ElementalBeatdown.ReplacesBolt(v);
                if (old == null) continue;
                float pts = tree.GetFloat("prof-" + old);
                if (pts <= 0f) continue;
                if (tree.GetFloat("prof-" + v.Code) < pts) tree.SetFloat("prof-" + v.Code, pts);
                tree.RemoveAttribute("prof-" + old);
                changed = true;
            }
            if (changed) e.WatchedAttributes.MarkPathDirty("shinobiarts:skills");
        }

        public void Cast(IServerPlayer player, BeatdownVariant v, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            long now = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + v.Code;
            float cooldown = ElementalBeatdown.Cooldown(Config, e, v);
            if (!TestMode.On(e) && lastCastMs.TryGetValue(key, out long last) && now - last < cooldown * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", v.Romaji + " is not ready yet.");
                return;
            }
            if (!chakra.TrySpendExact(e, ElementalBeatdown.Cost(Config, e, v), Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, v.Code, cooldown);

            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();

            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            float length = ElementalBeatdown.Length(Config, e, v);
            double cosHalf = Math.Cos(ElementalBeatdown.HalfAngle(Config) * GameMath.DEG2RAD);

            Effects(v, eye, dir, length, e);

            float damage = ElementalBeatdown.Damage(Config, e, v);
            bool anyHit = false;
            var victims = sapi.World.GetEntitiesAround(eye, length + 2, length + 2,
                x => x != e && x.Alive && x.IsInteractable && x is not EntityElementBolt);
            foreach (var target in victims)
            {
                // Aim at the middle of the target's body.
                Vec3d mid = target.Pos.XYZ.Add(0, (target.CollisionBox?.Y2 ?? 1f) * 0.5, 0);
                Vec3d to = mid - eye;
                double dist = to.Length();
                double reach = length + (target.CollisionBox?.Width ?? 0.6f) * 0.5;
                if (dist > reach || dist < 0.01) continue;
                if ((to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / dist < cosHalf) continue;
                if (Blocked(eye, mid)) continue;

                float hit = damage;
                if (Config.ElementalBeatdown?.UseNatureAdvantage != false && target is EntityPlayer)
                {
                    string def = NatureSystem.GetPrimary(target);
                    if (v.Natures.Any(n => NatureSystem.Beats(n, def)))
                        hit *= 1f + Config.PvpAdvantageBonus * (PerkSystem.GetRank(e, "elementalharmony") > 0 ? 2f : 1f);
                }
                target.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Player,
                    SourceEntity = e,
                    CauseEntity = e,
                    SourcePos = eye,
                    Type = v.DamageType,
                    KnockbackStrength = KnockbackCompat.Strength(0.2f)
                }, hit);
                anyHit = true;
            }

            skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltCastXp);
            prof.Add(e, v.Code, Config.ProficiencyPerBoltCast);
            if (anyHit)
            {
                skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                prof.Add(e, v.Code, Config.ProficiencyPerBoltHit);
            }
        }

        /// <summary>True when a solid block sits between the two points (a cone needs line of effect).</summary>
        bool Blocked(Vec3d from, Vec3d to) => JutsuAim.Blocked(sapi.World, from, to);

        void Effects(BeatdownVariant v, Vec3d eye, Vec3d dir, float length, Entity caster)
        {
            Vec3d start = eye + dir * 0.6;
            Vec3d farCentre = eye + dir * length;
            float halfAngle = (float)ElementalBeatdown.HalfAngle(Config);
            // Katon and Raiton (the plain Fire and Lightning variants): flames or forked lightning drawn by the
            // effects renderer on each client. Releases keep their particles for now.
            string look = v.Bloodline == null && JutsuFxSystem.HasLook(v.Nature) ? v.Nature : null;
            if (look != null) JutsuFxSystem.SendCone(sapi, look, v.Code, start, farCentre, halfAngle);
            else ConeParticles(sapi.World, v, start, farCentre, halfAngle);
            IPlayer casterPlayer = (caster as EntityPlayer)?.Player;
            // Suiton: Mizurappa puts out fires along the cone, like rain, and waters farmland and quenches metal it reaches.
            if (v.Bloodline == null && v.Nature == NatureSystem.Water)
            {
                double tan = Math.Tan(halfAngle * GameMath.DEG2RAD);
                for (int i = 1; i <= 4; i++)
                {
                    double along = length * i / 4.0;
                    WaterDouse.Around(sapi.World, eye + dir * along, (float)Math.Max(1.5, along * tan), casterPlayer);
                }
            }
            // Katon: Gōkakyū melts snow and ice along the cone and lights what the config allows.
            if (v.Bloodline == null && v.Nature == NatureSystem.Fire)
            {
                double tan = Math.Tan(halfAngle * GameMath.DEG2RAD);
                for (int i = 1; i <= 4; i++)
                {
                    double along = length * i / 4.0;
                    var at = eye + dir * along;
                    float radius = (float)Math.Max(1.5, along * tan);
                    if (FireIgnite.AnyOn(Config)) FireIgnite.Around(sapi.World, Config, at, radius, caster, Config.FireJutsuMaxFires);
                    if (Config.FireJutsuMeltsSnow) SnowMelt.Around(sapi.World, at, radius, casterPlayer);
                }
            }
            if (v.Sound != null)
                sapi.World.PlaySoundAt(new AssetLocation("game", v.Sound), eye.X, eye.Y, eye.Z, null, true, 24f);
        }

        /// <summary>
        /// The cone of particles every variant used before the effects renderer: still the look for the variants it
        /// does not draw, and its fallback on clients where it is off.
        /// </summary>
        public static void ConeParticles(IWorldAccessor world, BeatdownVariant v, Vec3d start, Vec3d farCentre, float halfAngleDeg)
        {
            Vec3d dir = farCentre - start;
            float length = (float)dir.Length() + 0.6f;
            dir.Normalize();
            int c1 = ColorUtil.ToRgba(255, v.Color1[2], v.Color1[1], v.Color1[0]);
            int c2 = ColorUtil.ToRgba(220, v.Color2[2], v.Color2[1], v.Color2[0]);
            float speed = Math.Max(4f, length * 3.2f);
            float spread = (float)Math.Tan(halfAngleDeg * GameMath.DEG2RAD) * speed;
            var model = v.Cubes ? EnumParticleModel.Cube : EnumParticleModel.Quad;
            for (int i = 0; i < 2; i++)
            {
                var p = new SimpleParticleProperties(
                    i == 0 ? 60 : 35, i == 0 ? 80 : 50, i == 0 ? c1 : c2,
                    start.AddCopy(-0.15, -0.15, -0.15), start.AddCopy(0.15, 0.15, 0.15),
                    new Vec3f((float)(dir.X * speed) - spread, (float)(dir.Y * speed) - spread, (float)(dir.Z * speed) - spread),
                    new Vec3f((float)(dir.X * speed) + spread, (float)(dir.Y * speed) + spread, (float)(dir.Z * speed) + spread),
                    0.32f, v.Cubes ? 0.2f : -0.02f, i == 0 ? 0.35f : 0.6f, i == 0 ? 0.8f : 1.3f, model);
                p.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, i == 0 ? 0.6f : 1.4f);
                p.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -180f);
                if (v.DamageType == EnumDamageType.Fire || v.DamageType == EnumDamageType.Electricity || v.DamageType == EnumDamageType.Heat)
                    p.VertexFlags = 200;
                world.SpawnParticles(p);
            }
        }
    }
}
