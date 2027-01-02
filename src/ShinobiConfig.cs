using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Server tuning of Shinobi Arts, stored as shinobiarts.json in the game's ModConfig folder. Missing keys take the
    /// defaults below; Load clamps a few values and Migrate updates untouched old defaults.
    /// </summary>
    public class ShinobiConfig
    {
        /// <summary>Version of the file's defaults; Migrate brings older files up to CurrentConfigVersion.</summary>
        public int ConfigVersion;

        public const int CurrentConfigVersion = 9;

        public float LeapDoubleTapSeconds = 0.35f;

        public float LeapForwardSpeed = 0.18f;

        public float LeapMaxHeightMultiplier = 4f;

        public float LeapFullChakraCost = 5f;

        public float ChakraStartingMax = 10f;

        /// <summary>Server switch: when true, only players of the Shinobi character class can use or train the
        /// ninja arts (jutsu locked, no ninja skill XP, chakra stays empty). Off by default: every class may train.</summary>
        public bool JutsuRequiresShinobiClass = false;

        public float ChakraMaxCap = 200f;

        public float LeapChakraGrowth = 0.01f;

        public float ChakraRegenPerSecond = 0.05f;

        public float ChakraRegenPerChakraControlLevel = 0.004f;

        public float ChakraRegenCombatDelaySeconds = 10f;

        /// <summary>XP needed for level L is SkillXpBase x L x L (times the skill's XpRequiredMultiplier).
        /// 50 gives level 50 in about 100 hours.</summary>
        public float SkillXpBase = 50f;

        /// <summary>Skill XP per point of chakra a cast spends (paid when the jutsu is cast). Hits pay their own
        /// XP on top (BoltHitXp, GenjutsuXpPerVictim, TaijutsuTechniqueHitXp). Fūinjutsu casts use FuinCastXp instead.</summary>
        public float CastXpPerChakra = 1f;

        /// <summary>Server difficulty per skill: scales the XP every level needs. 1.0 = the standard curve
        /// (level 50 in about 100 hours), 2.0 = twice the XP, 0.5 = half. Skill level requirements do not change.
        /// Keys: ninjutsu, taijutsu, genjutsu, chakracontrol, fuinjutsu.</summary>
        public Dictionary<string, float> XpRequiredMultiplier = DefaultXpRequiredMultiplier();

        public static Dictionary<string, float> DefaultXpRequiredMultiplier() => new Dictionary<string, float>
        {
            [SkillSystem.Ninjutsu] = 1f,
            [SkillSystem.Taijutsu] = 1f,
            [SkillSystem.Genjutsu] = 1f,
            [SkillSystem.ChakraControl] = 1f,
            [SkillSystem.Fuinjutsu] = 1f,
        };

        /// <summary>Enforce the rules of jutsu descriptors (Armed needs a weapon in hand, Punch needs empty hands,
        /// Kick is blocked while your legs are held, Grapple needs a free hand, one Armor technique at a time).</summary>
        public bool EnforceDescriptorRules = true;

        public int SkillMaxLevel = 50;

        public int AbilityPointsPerLevel = 2;

        /// <summary>Max health every Taijutsu level adds for good (0.3 = +15 at level 50).</summary>
        public float MaxHealthPerTaijutsuLevel = 0.3f;

        /// <summary>Max health every level of the other four skills adds for good (0.1 = +5 at level 50, each).</summary>
        public float MaxHealthPerOtherSkillLevel = 0.1f;

        /// <summary>Toughness perk: max health per rank.</summary>
        public float ToughnessHealthPerRank = 2f;

        public float ChakraControlShareOfOtherSkills = 0.1f;

        /// <summary>Skill XP per full charged leap, paid to Chakra Control. The name is kept so existing config files still apply.</summary>
        public float LeapTaijutsuXp = 1f;

        public float MeditationStillSeconds = 10f;

        public float MeditationRegenMultiplier = 5f;

        public float MeditationXpPerSecond = 0.1f;

        public float WaterWalkingChakraPerSecond = 0.5f;

        public float WaterWalkingXpPerSecond = 0.35f;

        /// <summary>Water Walking: a player in the water rises onto the surface on their own when their feet are at most this many blocks under it (0 = off).</summary>
        public float WaterWalkingRiseDepth = 2f;

        /// <summary>Water Walking: holding Jump in the water rises onto the surface from up to this many blocks under it.</summary>
        public float WaterWalkingRiseJumpDepth = 8f;

        /// <summary>Water Walking: upward speed while rising to the surface (blocks per tick, vanilla jump is about 0.1).</summary>
        public float WaterWalkingRiseSpeed = 0.09f;

        /// <summary>Water Walking footsteps: flat ripple rings spread on the water at each step (client-side look only).</summary>
        public bool WaterRippleRings = true;

        /// <summary>Water Walking footsteps: small water droplets kick up at each step, more when sprinting, a big splash on landing.</summary>
        public bool WaterRippleSplashes = true;

        /// <summary>Water Walking footsteps: soft splash sound at each step.</summary>
        public bool WaterRippleSound = true;

        /// <summary>Water Walking footsteps: volume of the step sound (0..1).</summary>
        public float WaterRippleSoundVolume = 0.35f;

        /// <summary>Water Walking footsteps: a faint ripple every couple of seconds while standing still on the water.</summary>
        public bool WaterRippleIdle = true;

        /// <summary>Water Walking footsteps: show other players' ripples within this many blocks.</summary>
        public float WaterRippleRange = 32f;

        /// <summary>Water Walking footsteps: how much smaller the ripples get at Master (0.4 = 40% smaller), for a lighter step with better chakra control.</summary>
        public float WaterRippleMasteryReduction = 0.4f;

        /// <summary>Water Walking footsteps: height of the rings above the drawn water surface, in blocks (raise it if rings hide under the water, lower it if they float).</summary>
        public float WaterRippleHeightOffset = 0.015f;

        public float TreeClimbingChakraPerSecond = 0.5f;

        public float TreeClimbingXpPerSecond = 0.35f;

        /// <summary>Tree Climbing: speed on walls compared with the same movement on flat ground (1 = the same). Mastery adds up to 25%.</summary>
        public float WallRunSpeedMultiplier = 1f;

        /// <summary>Tree Climbing: sideways speed of a kick off a wall, in blocks per 1/60 s (sprinting on the ground is about 0.11).</summary>
        public float WallKickSpeed = 0.2f;

        /// <summary>Tree Climbing: how much faster a kick off a wall is while sprinting.</summary>
        public float WallKickSprintMultiplier = 1.25f;

        /// <summary>Tree Climbing: upward speed of a kick off a wall compared with a normal jump.</summary>
        public float WallKickHeightMultiplier = 1.2f;

        /// <summary>Tree Climbing: a hit of at least this much damage knocks a player off a wall.</summary>
        public float WallRunBreakDamage = 3f;

        public float ContinuousChakraGrowthPerSecond = 0.001f;

        public float ChakraRunningSpeedBonus = 0.5f;

        public float ChakraRunningChakraPerSecond = 0.6f;

        public float ChakraRunningXpPerSecond = 0.35f;

        public float SealSecondsPerSeal = 1.2f;

        public float SealExtraSecondsPerTier = 0.3f;

        public int AutoSealTier = 3;

        public float FizzleCostShare = 0.5f;

        public float SealDisplayRange = 24f;

        public bool ShowSealIcons = true;

        public float DoutaChakraCost = 2f;

        public float DoutaSeconds = 10f;

        public float DoutaSecondsPerTier = 2f;

        public float DoutaCooldown = 15f;

        public float DoutaCooldownCutPerTier = 1.5f;

        public float HiddenMistChakraCost = 4f;

        public float HiddenMistCooldown = 45f;

        public float HiddenMistSeconds = 60f;

        public float HiddenMistRadius = 15f;

        public float HiddenMistHeight = 9f;

        /// <summary>Hidden Mist: radius gained per mastery tier, as a share of HiddenMistRadius (0.2 = twice as wide at Master).</summary>
        public float HiddenMistRadiusPerTier = 0.2f;

        /// <summary>Hidden Mist: height gained per mastery tier, as a share of HiddenMistHeight.</summary>
        public float HiddenMistHeightPerTier = 0.15f;

        /// <summary>
        /// Fire jutsu (fire bolts, Katon: Gōkakyū, Gout of Fire) set flammable blocks (grass, leaves, wood, planks,
        /// hay) alight where they land. Off by default. How far the fire spreads follows the world's own fire spread setting.
        /// </summary>
        public bool FireJutsuIgnitesBlocks = false;

        /// <summary>Fire jutsu light firepits, forges, ovens, torches, coal piles and kilns they reach (without setting anything else alight).</summary>
        public bool FireJutsuLightsFires = true;

        /// <summary>Fire jutsu melt snow layers, the snow on plants and ground, and lake ice they reach.</summary>
        public bool FireJutsuMeltsSnow = true;

        /// <summary>Water jutsu cool hot metal they reach (anvil work items, casts in molds, ingots on the ground), like water from a bucket.</summary>
        public bool WaterJutsuQuenches = true;

        /// <summary>Water jutsu water the farmland they reach.</summary>
        public bool WaterJutsuWatersFarmland = true;

        /// <summary>How much one water hit waters farmland, in seconds of pouring from a watering can (2 s soaks dry farmland).</summary>
        public float WaterJutsuFarmlandWatering = 1.5f;

        /// <summary>Katon: Tsuufuuka (Gout of Fire): chakra per second while the flame burns.</summary>
        public float TsuufuukaChakraPerSecond = 0.5f;

        public float TsuufuukaXpPerSecond = 0.25f;

        /// <summary>Gout of Fire: how far the flame reaches from the mouth, in blocks.</summary>
        public float TsuufuukaReach = 3f;

        /// <summary>Gout of Fire: longest the flame burns before it ends by itself (ND20: up to 10 rounds).</summary>
        public float TsuufuukaMaxSeconds = 60f;

        /// <summary>Gout of Fire: whether the flame heats metal on the block it plays on.</summary>
        public bool TsuufuukaHeatsMetal = true;

        /// <summary>Gout of Fire: degrees Celsius a second added to metal at Beginner.</summary>
        public float TsuufuukaHeatPerSecond = 40f;

        /// <summary>Gout of Fire: degrees Celsius a second added to metal at Master.</summary>
        public float TsuufuukaHeatPerSecondAtMaster = 90f;

        /// <summary>
        /// Gout of Fire: hottest the flame makes metal, per mastery tier (Beginner, Novice, Apprentice, Adept, Expert, Master).
        /// Metal can be worked at half its melting point: copper about 542 °C, tin bronze 475 °C, iron 741 °C, steel 751 °C.
        /// </summary>
        public float[] TsuufuukaMaxTempByTier = new float[6] { 550f, 575f, 600f, 650f, 800f, 1100f };

        /// <summary>Gout of Fire: fire damage a second to a creature right in front of the flame (ND20: 1 a round).</summary>
        public float TsuufuukaDamage = 1f;

        /// <summary>Doton: Kaikon (Land Cultivation): chakra per cast.</summary>
        public float KaikonChakraCost = 3f;

        public float KaikonCooldown = 3f;

        /// <summary>Land Cultivation: how far away the aimed ground may be, in blocks.</summary>
        public float KaikonReach = 5f;

        /// <summary>Land Cultivation: blocks from the aimed spot to the edge of the tilled square at Beginner (1 = 3 x 3).</summary>
        public float KaikonRadius = 1f;

        /// <summary>Land Cultivation: the same at Master (3 = 7 x 7).</summary>
        public float KaikonRadiusAtMaster = 3f;

        /// <summary>Land Cultivation at Master: nutrient points given back to each farmland block per cast, never above its natural level.</summary>
        public float KaikonMasterNutrientRestore = 8f;

        /// <summary>Radius around a fire bolt's impact that can catch fire, in blocks.</summary>
        public float FireJutsuIgniteRadius = 1.5f;

        /// <summary>Most fires one fire bolt impact (or one stretch of the Gōkakyū cone) starts.</summary>
        public int FireJutsuMaxFires = 4;

        public float HiddenMistCalmWind = 0.3f;

        public float HiddenMistWindFade = 4f;

        public float HiddenMistFogDensity = 0.3f;

        public float HiddenMistFogMin = 0.2f;

        public float HiddenMistCasterFogShare = 0.35f;

        public float HiddenMistByakuganFogShare = 0.1f;

        public float KamaitachiChakraCost = 6f;

        public float KamaitachiCooldown = 6f;

        public float KamaitachiRange = 9f;

        public float KamaitachiRangeAtMaster = 15f;

        public float KamaitachiHalfAngle = 40f;

        public float KamaitachiHalfAngleAtMaster = 55f;

        public int KamaitachiDepthBelow = 2;

        public int KamaitachiHeightAbove = 3;

        public float KamaitachiDamage = 4f;

        public float KamaitachiKnockback = 0.6f;

        public float KnockbackDistanceScale = 1f;

        public int KamaitachiFellTreesTier = 3;

        public int KamaitachiTreesAtAdept = 1;

        public int KamaitachiTreesPerTierAbove = 1;

        public int KamaitachiMaxTreeBlocks = 2000;

        /// <summary>Kamaitachi cuts crops it reaches, at any stage (they drop what the crop drops at that stage).</summary>
        public bool KamaitachiCutsCrops = true;

        /// <summary>Kamaitachi cuts berry bushes it reaches, with their drops.</summary>
        public bool KamaitachiCutsBushes = true;

        /// <summary>Kazegama (Wind Scythe): fells the first grown tree its blade reaches.</summary>
        public bool KazegamaFellsTrees = true;

        /// <summary>Kazegama: biggest tree it fells at Beginner, in blocks (logs and leaves).</summary>
        public int KazegamaTreeBlocks = 150;

        /// <summary>Kazegama: biggest tree it fells at Master.</summary>
        public int KazegamaTreeBlocksAtMaster = 1000;

        public bool KamaitachiScytheDrops = true;

        public string[] KamaitachiExtraPlantPrefixes = new string[4] { "flower-", "fern-", "tallfern", "tallplant-" };

        public string[] KamaitachiExcludePlantPrefixes = new string[0];

        public float IchijinChakraCost = 3f;

        /// <summary>Ichijin: air a gust blows into a lit forge in its path, like the game's bellows (one bellows stroke is 0.2; a forge takes up to 0.64).</summary>
        public float IchijinBellowsAir = 0.65f;

        public float IchijinCooldown = 4f;

        public float IchijinRange = 18f;

        public float IchijinHalfAngle = 20f;

        public float IchijinSailBoost = 2.5f;

        public float IchijinSailSeconds = 8f;

        public float IchijinCreaturePush = 0.6f;

        /// <summary>Fūton: Dai Tatsumaki no Jutsu (Great Tornado). ND20 Redux p.152: Rank 7 (B), cost 8.</summary>
        /// <summary>Earth Split leaves its rock spires standing as real stone blocks for this many seconds (0 = no blocks, only the look).</summary>
        public float EarthSplitSpireSeconds = 8f;
        /// <summary>Most blocks one Earth Split's spires may place.</summary>
        public int EarthSplitMaxSpireBlocks = 48;

        public float TornadoChakraCost = 8f;

        public float TornadoCooldown = 14f;

        /// <summary>How far away the tornado can be raised, in blocks (Long range).</summary>
        public float TornadoRange = 18f;

        /// <summary>Funnel radius at Beginner and at Master, in blocks (ND20: 20 ft radius = 6 blocks at full strength).</summary>
        public float TornadoRadius = 2.5f;

        public float TornadoRadiusAtMaster = 4.5f;

        /// <summary>Funnel height, in blocks.</summary>
        public float TornadoHeight = 9f;

        /// <summary>How long the tornado lasts at Beginner and at Master, in seconds.</summary>
        public float TornadoSeconds = 4f;

        public float TornadoSecondsAtMaster = 8f;

        /// <summary>Damage each second to every creature or player inside the funnel (ND20 3d6+3d4 over the whole cast).</summary>
        public float TornadoDamagePerSecond = 2.5f;

        /// <summary>How far outside the funnel creatures are pulled in, as a multiple of its radius.</summary>
        public float TornadoPullRange = 2.2f;

        /// <summary>Strength of the pull, swirl and lift on creatures (1 = default).</summary>
        public float TornadoStrength = 1f;

        /// <summary>How fast the tornado drifts on along your aim, in blocks per second.</summary>
        public float TornadoDriftSpeed = 1.2f;

        /// <summary>The tornado tears up grass, flowers and reeds under it (what Kamaitachi cuts).</summary>
        public bool TornadoTearsPlants = true;

        public float EarthWallChakraCost = 12f;

        public float EarthWallCooldown = 20f;

        public int EarthWallWidth = 5;

        public int EarthWallHeight = 4;

        public int EarthWallWidthAtMaster = 9;

        public int EarthWallHeightAtMaster = 6;

        public int EarthWallDistance = 2;

        public float EarthWallSeconds = 40f;

        public int EarthWallStoneSearchRadius = 4;

        public int EarthWallStoneSearchDepth = 8;

        public string EarthWallFallbackBlock = "game:rock-granite";
        /// <summary>
        /// The block Earth-Style Wall and Earth Split's spires are made of: the mod's brown anime-style jutsu rock, so
        /// jutsu stone is easy to tell from the world's. Empty = the natural stone found under the spot, as before.
        /// </summary>
        public string EarthJutsuRockBlock = "shinobiarts:jutsurock";

        public float WaterWaveChakraCost = 10f;

        public float WaterWaveCooldown = 15f;

        public int WaterWaveWidth = 7;

        public int WaterWaveHeight = 3;

        public int WaterWaveWidthAtMaster = 11;

        public int WaterWaveHeightAtMaster = 4;

        public float WaterWaveRange = 16f;

        public float WaterWaveRangeAtMaster = 28f;

        public float WaterWaveSpeed = 9f;

        public float WaterWaveDamage = 7f;

        /// <summary>Water Colliding Wave uproots grass, crops, berry bushes and small trees in its path and sweeps their drops along.</summary>
        public bool WaterWaveUproots = true;

        /// <summary>Water Colliding Wave: biggest tree it uproots at Beginner, in blocks (logs and leaves).</summary>
        public int WaterWaveTreeBlocks = 60;

        /// <summary>Water Colliding Wave: biggest tree it uproots at Master.</summary>
        public int WaterWaveTreeBlocksAtMaster = 400;

        public float WaterWaveCarrySpeed = 0.16f;

        public float WaterWaveTrailSeconds = 0.8f;

        public string WaterWaveBlock = "game:rapidwater";

        public bool HandSealAnimation = true;

        public float AutoSealSecondsPerSeal = 0.07f;

        public bool NinjaRunAnimation = true;

        public bool NinjaRunFirstPersonArms = true;

        /// <summary>Your own yawns, stretches and other idle animations show in first person. Third person always shows them.</summary>
        public bool FirstPersonIdleAnimations = true;

        /// <summary>While airborne and moving, the legs hold a leap pose for the direction of travel instead of cycling the walk or sprint.</summary>
        public bool LeapPoseAnimation = true;

        /// <summary>Walking or sprinting back or sideways without forward plays backstep and sidestep leg cycles.</summary>
        public bool DirectionalWalkAnimation = true;

        public float KawarimiChakraCost = 3f;

        public float KawarimiCooldown = 4f;

        public float KawarimiWindowSeconds = 10f;

        public float KawarimiWindowPerTier = 0.5f;

        public float KawarimiDistance = 7f;

        public float KawarimiDistancePerTier = 0.5f;

        public float BunshinChakraPerClone = 1.5f;

        public float BunshinCooldown = 5f;

        public float BunshinSeconds = 30f;

        public float BunshinSecondsPerTier = 15f;

        /// <summary>Bunshin: the caster swaps to a random free spot among their clones, so the real one isn't always in the middle.</summary>
        public bool BunshinShuffleCaster = true;

        public float HengeChakraCost = 2f;

        public float HengeChakraPerSecond = 0.3f;

        public float FallDamageFreeBlocks = 20f;

        public float ChakraLeapingSafeBlocks = 15f;

        public float ChakraLeapingBlocksPerTier = 5f;

        public float ChakraLeapingChakraPerBlock = 0.2f;

        public float ChakraLeapingLeapCostCutPerTier = 0.1f;

        public float ChakraLeapingXpPerBlock = 0.1f;

        public float ChakraLeapingProficiencyPerBlock = 1f;

        /// <summary>Branch leaping (part of Chakra Leaping): leaping from tree limb to tree limb.</summary>
        public bool BranchLeapEnabled = true;

        /// <summary>Furthest branch leap at Beginner, in blocks sideways, and what each mastery rank adds.</summary>
        public float BranchLeapSideways = 8f;

        public float BranchLeapSidewaysPerTier = 2f;

        /// <summary>Highest limb a branch leap reaches at Beginner, in blocks over the feet, and what each mastery rank adds.</summary>
        public float BranchLeapUp = 4f;

        public float BranchLeapUpPerTier = 1f;

        /// <summary>Lowest limb a branch leap goes to, in blocks under the feet.</summary>
        public float BranchLeapDown = 10f;

        /// <summary>How far from the middle of the view a limb may be to be chosen, in degrees.</summary>
        public float BranchLeapAimDegrees = 35f;

        public float BranchLeapChakraCost = 0.8f;

        public float BranchLeapMinCost = 0.1f;

        /// <summary>While trading blows a branch leap costs this many times as much, and at least BranchLeapFightMinCost.</summary>
        public float BranchLeapFightCostMultiplier = 2f;

        public float BranchLeapFightMinCost = 1f;

        /// <summary>A player counts as fighting for this long after hitting or being hit.</summary>
        public float BranchLeapFightSeconds = 10f;

        /// <summary>A hit of at least this much damage knocks a player out of a branch leap.</summary>
        public float BranchLeapBreakDamage = 3f;

        public float BranchLeapChakraGrowth = 0.003f;

        public float BranchLeapXp = 0.25f;

        public float BranchLeapProficiency = 0.25f;

        public float FallDamageReduction = 0.8f;

        public int SecondNatureNinjutsuLevel = 5;

        public int ThirdNatureNinjutsuLevel = 13;

        public float AttunementSecondsToLearn = 600f;

        public int WindAttuneHeightAboveSea = 60;

        public float PvpAdvantageBonus = 0.25f;

        public float BoltCastXp = 0f;

        public float BoltHitXp = 6f;

        public float BoltChakraGrowth = 0.02f;

        /// <summary>Tuning of the placeholder elemental bolts. Not used by any jutsu (see ElementalBeatdown); kept so existing config files still load.</summary>
        public Dictionary<string, BoltStats> Bolts = new Dictionary<string, BoltStats>
        {
            ["fire"] = new BoltStats
            {
                ChakraCost = 4f,
                Cooldown = 1.5f,
                Damage = 6f,
                Speed = 25f,
                Range = 60f,
                Knockback = 0.2f,
                Ignite = true
            },
            ["water"] = new BoltStats
            {
                ChakraCost = 3f,
                Cooldown = 1.2f,
                Damage = 4f,
                Speed = 22f,
                Range = 45f,
                Knockback = 1.6f,
                SlowAmount = 0.4f,
                SlowSeconds = 3f,
                Extinguish = true
            },
            ["earth"] = new BoltStats
            {
                ChakraCost = 5f,
                Cooldown = 2f,
                Damage = 8f,
                Speed = 18f,
                Range = 30f,
                StraightSeconds = 0.7f,
                Gravity = 8f,
                Knockback = 0.6f,
                SlowAmount = 0.7f,
                SlowSeconds = 1f
            },
            ["wind"] = new BoltStats
            {
                ChakraCost = 3f,
                Cooldown = 1f,
                Damage = 3.5f,
                Speed = 38f,
                Range = 80f,
                Knockback = 0.4f,
                Pierce = true
            },
            ["lightning"] = new BoltStats
            {
                ChakraCost = 5f,
                Cooldown = 2f,
                Damage = 5f,
                Speed = 80f,
                Range = 40f,
                ChainDamage = 3f,
                ChainRange = 6f,
                SlowAmount = 1f,
                SlowSeconds = 1f
            }
        };

        public Dictionary<string, BoltStats> ElementalJutsu = ShinobiArts.ElementalJutsu.DefaultStats();

        /// <summary>Godai Taigeki: Shodan Jutsu (Elemental Beatdown rank one) cones.</summary>
        public BeatdownConfig ElementalBeatdown = new BeatdownConfig();

        public float StrikeReadySeconds = 5f;

        public float BareFistDamagePerLevel = 0.1f;

        public float TaijutsuMeleeHitXp = 0.35f;

        public float BareHandXpMultiplier = 1.5f;

        public float TaijutsuUseXp = 0f;

        public float TaijutsuTechniqueHitXp = 4f;

        public float StanceXpPerSecond = 0.25f;

        public float StanceInCombatSeconds = 8f;

        public Dictionary<string, TaijutsuStats> Taijutsu = TaijutsuTechniques.DefaultStats();

        /// <summary>Seconds until tenketsu damage from the Sixty-Four / 128 Palms heals (read by Igeki Hissatsu).</summary>
        public float TenketsuHealSeconds = 120f;

        /// <summary>Clan ninjutsu (Yuki Hyōton, Hoshigaki sharks). Missing entries are filled from defaults.</summary>
        public Dictionary<string, ClanNinjutsuStats> ClanNinjutsu = ShinobiArts.ClanNinjutsu.DefaultStats();

        public float OreSenseChakraPerSecond = 0.3f;

        public float OreSenseXpPerSecond = 0.25f;

        public float OreSenseRangeAtBeginner = 4f;

        public float OreSenseRangeAtMaster = 12f;

        public float OreSenseScanSeconds = 1f;

        public int OreSenseGlowAlpha = 110;

        public float StoneMiningChakraPerSecond = 0.1f;

        public float StoneMiningChakraPerBlock = 0.25f;

        public float StoneMiningXpPerSecond = 0.05f;

        public float StoneMiningXpPerBlock = 0.3f;

        public float StoneMiningProficiencyPerBlock = 0.5f;

        public string StoneMiningSpeedOf = "game:pickaxe-copper";

        public string StoneMiningDigSpeedOf = "game:shovel-copper";

        public float StoneMiningSpeedAtMaster = 2f;

        public int StoneMiningTierBonusAtMaster = 1;

        public float StoneMiningFallbackStoneSpeed = 3f;

        public float StoneMiningFallbackOreSpeed = 3f;

        public float OwlEyesChakraPerSecond = 0.1f;

        public float OwlEyesXpPerSecond = 0.25f;

        public int NightEyesInUseBelowLight = 12;

        public float OwlEyesNightVisionAtBeginner = 0.25f;

        public float OwlEyesNightVisionAtMaster = 0.45f;

        public float CatEyesChakraPerSecond = 0.2f;

        public float CatEyesXpPerSecond = 0.25f;

        public float CatEyesNightVisionAtBeginner = 0.5f;

        public float CatEyesNightVisionAtMaster = 0.75f;

        public float ByakuganChakraPerSecond = 0.4f;

        public float ByakuganXpPerSecond = 0.25f;

        public float ByakuganRangeAtBeginner = 16f;

        public float ByakuganRangeAtMaster = 48f;

        public float ByakuganNightVisionAtBeginner = 0.15f;

        public float ByakuganNightVisionAtMaster = 0.3f;

        public float ByakuganScanSeconds = 0.25f;

        public int ByakuganGlowAlpha = 90;

        public float ByakuganFocusDegrees = 6f;

        public bool DoujutsuEyes = true;

        public float AirSupplyChakraPerSecond = 0.2f;

        public float AirSupplyXpPerSecond = 0.25f;

        public float ChakraSwimChakraPerSecond = 0.3f;

        public float ChakraSwimXpPerSecond = 0.35f;

        public float ChakraSwimSpeedBonus = 0.8f;

        public float MysticalPalmHealPerSecond = 0.6f;

        public float MysticalPalmSelfHealShare = 0.5f;

        public float MysticalPalmChakraPerHealth = 1f;

        public float MysticalPalmReach = 2.5f;

        public float MysticalPalmAimCos = 0.8f;

        public float MysticalPalmXpPerHealth = 1f;

        public float HellViewingChakraCost = 3f;

        public float HellViewingCooldown = 12f;

        public float HellViewingSeconds = 6f;

        public float HellViewingRange = 16f;

        public float HellViewingAimDegrees = 6f;

        public float DarknessChakraCost = 8f;

        public float DarknessCooldown = 40f;

        public float DarknessSeconds = 10f;

        public float DarknessRadius = 10f;

        public float FrightChakraCost = 3f;

        public float FrightCooldown = 10f;

        public float FrightSeconds = 8f;

        public float FrightRange = 3f;

        public float FrightDamageCut = 0.15f;

        public float BodyBindChakraCost = 3f;

        public float BodyBindCooldown = 8f;

        public float BodyBindSeconds = 1.5f;

        public float BodyBindRange = 6f;

        public float GenjutsuPlayerDurationMul = 0.4f;

        public float GenjutsuResistPerLevel = 0.1f;

        public float GenjutsuTimeLeftOnHit = 0.5f;

        public float GenjutsuReleaseChakraCost = 3f;

        public float GenjutsuCastXp = 0f;

        public float GenjutsuXpPerVictim = 4f;

        // ---- Starter genjutsu (StarterGenjutsu.cs). "per tier" = per mastery tier above Beginner (0..5). ----
        /// <summary>Ikaku (Intimidation, ND20 p.131).</summary>
        public float IkakuChakraCost = 2f;
        public float IkakuCooldown = 20f;
        public float IkakuRadius = 6f;
        public float IkakuRadiusPerTier = 2f;
        public float IkakuSeconds = 10f;
        public float IkakuSecondsPerTier = 4f;
        /// <summary>Max health of a creature Ikaku cows from Beginner (wolf-sized); bigger ones need Adept.</summary>
        public float IkakuSmallMaxHealth = 15f;
        /// <summary>Max health Ikaku can ever cow (bosses above this always resist).</summary>
        public float IkakuLargeMaxHealth = 60f;
        public float IkakuFleeSpeed = 0.06f;
        /// <summary>Shitsukentō (Disorientation, ND20 p.140).</summary>
        public float ShitsukentouChakraCost = 2f;
        public float ShitsukentouCooldown = 8f;
        public float ShitsukentouRange = 4f;
        public float ShitsukentouRangePerTier = 2f;
        public float ShitsukentouSeconds = 2f;
        public float ShitsukentouSecondsPerTier = 0.4f;
        /// <summary>From Expert, a dazed creature forgets its target for this long after the daze.</summary>
        public float ShitsukentouForgetSeconds = 6f;
        /// <summary>Shōgenzō (Minor Illusion, ND20 p.141).</summary>
        public float ShougenzouChakraCost = 3f;
        public float ShougenzouCooldown = 15f;
        public float ShougenzouRange = 2f;
        public float ShougenzouRangePerTier = 2f;
        public int ShougenzouBlocks = 1;
        public float ShougenzouSeconds = 60f;
        public float ShougenzouSecondsPerTier = 48f;
        /// <summary>Kuchijōzu (Diplomacy, ND20 p.133).</summary>
        public float KuchijouzuChakraCost = 2f;
        public float KuchijouzuCooldown = 60f;
        public float KuchijouzuRange = 3f;
        public float KuchijouzuDiscount = 0.05f;
        public float KuchijouzuDiscountPerTier = 0.03f;
        /// <summary>How long the discount waits for your trade (or, from Adept, covers every trade).</summary>
        public float KuchijouzuSeconds = 60f;
        /// <summary>Shikisosō (Demotivation, ND20 p.139).</summary>
        public float ShikisosouChakraCost = 2f;
        public float ShikisosouCooldown = 12f;
        public float ShikisosouRange = 6f;
        public float ShikisosouRangePerTier = 6f;
        public float ShikisosouDamageCut = 0.15f;
        public float ShikisosouDamageCutPerTier = 0.05f;
        /// <summary>How long the weakened hit waits to be used.</summary>
        public float ShikisosouSeconds = 60f;
        /// <summary>Shinheki (Mind Rend, ND20 p.140).</summary>
        public float ShinhekiChakraCost = 3f;
        public float ShinhekiCooldown = 10f;
        public float ShinhekiRange = 6f;
        public float ShinhekiRangePerTier = 2f;
        public float ShinhekiStrain = 2f;
        public float ShinhekiStrainPerTier = 0.8f;
        public float ShinhekiDazeSeconds = 1f;
        /// <summary>Jukusui (Sleep, ND20 p.132).</summary>
        public float JukusuiChakraCost = 3f;
        public float JukusuiCooldown = 20f;
        public float JukusuiRange = 2.5f;
        public float JukusuiSlowSeconds = 3f;
        public float JukusuiSlowSecondsPerTier = -0.4f;
        public float JukusuiSleepSeconds = 10f;
        public float JukusuiSleepSecondsPerTier = 6f;
        /// <summary>Mist Servant (Kasumi Jūsha no Jutsu, Narutopedia).</summary>
        public float MistServantChakraCost = 4f;
        public float MistServantCooldown = 25f;
        public float MistServantSeconds = 8f;
        public float MistServantSecondsPerTier = 2.4f;
        public float MistServantLureRadius = 12f;
        public float MistServantLureSpeed = 0.05f;
        /// <summary>From Adept, how far away a creature you look at can be for the servants to go after it.</summary>
        public float MistServantTargetRange = 16f;

        // ---- Non-lethal strain (StrainSystem.cs) ----
        /// <summary>Strain drains by this much per second.</summary>
        public float StrainDecayPerSecond = 0.5f;

        // Painted seals (Fuinjutsu): how close a painting must be to the glyph, within 1 pixel.
        public float FuinSealRecall = 0.8f;
        public float FuinSealPrecision = 0.75f;
        // Starter Fuinjutsu (ND20 costs)
        public float LockSealChakraCost = 3f;
        public float LockReleaseChakraCost = 1f;
        public float FlowingWaterChakraCost = 4f;
        public float EnergyAnchorChakraCost = 2f;
        public float StorageSealChakraCost = 4f;
        public float StorageReleaseChakraCost = 1f;
        public float StrengtheningChakraCost = 6f;
        public float FuinCooldown = 3f;
        public float FuinCastXp = 8f;

        // ---- Chakra signatures, traces, sensing (ND20 Redux v1.30 p.10-11) ----
        public float SenseChakraRangePerLevel = 0.4f;
        public float SenseChakraStartRange = 1f;   // 1 block to start with
        public float SenseChakraChakraPerSecond = 0.05f;
        public float SenseChakraXpPerSecond = 0.25f;
        public int SenseMaxEntries = 8;
        public float TraceHoursFaint = 3f;
        public float TraceHoursModerate = 6f;
        public float TraceHoursStrong = 12f;
        public float TraceHoursOverwhelming = 24f;
        public double TraceMergeHours = 0.25;
        public double TraceMergeDistance = 2.5;
        public int MaxChakraTraces = 3000;
        public float SuppressFirstSeconds = 15f;
        public float SuppressNextSeconds = 30f;
        public float SuppressFreeCostPerLevel = 0.1f;
        public float SuppressXpPerStep = 2f;
        public float FamiliarityRange = 8f;
        public float FamiliarMetSeconds = 60f;
        public float FamiliarAcquaintSeconds = 600f;
        public float FamiliarIntimateSeconds = 7200f;
        public float SeeChakraRange = 32f;
        public float SeeChakraTraceRange = 16f;
        public float ElementalSealChakraCost = 4f;
        public float ElementalSealReadChakraCost = 1f;
        public float CancellationChakraCost = 2f;
        public float MessageCarrierChakraCost = 4f;
        public float StrainKnockoutSecondsCreature = 12f;
        public float StrainKnockoutSecondsPlayer = 6f;

        // ---- Underground Displacement (burrowing) and Headhunter ----
        /// <summary>Chakra per second while underground.</summary>
        public float BurrowChakraPerSecond = 0.3f;
        public float BurrowXpPerSecond = 0.25f;
        /// <summary>Move speed underground (game fly speed multiplier) at Beginner and at Master.</summary>
        public float BurrowSpeedAtBeginner = 0.5f;
        public float BurrowSpeedAtMaster = 1.0f;
        /// <summary>Proficiency tier from which stone and ore can be passed (3 = Adept).</summary>
        public int BurrowStoneTier = 3;
        /// <summary>Block materials anyone burrowing can pass (game EnumBlockMaterial names).</summary>
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> BurrowMaterials = new List<string> { "Soil", "Sand", "Gravel", "Snow" };
        /// <summary>How deep (blocks) you sink when the jutsu starts.</summary>
        public float BurrowSinkDepth = 2f;
        /// <summary>How far up to look for a place to come out (blocks).</summary>
        public int BurrowSurfaceSearch = 48;
        /// <summary>Sense who stands above you when the top of your head is at most this many blocks under the surface.</summary>
        public float BurrowSenseDepth = 3f;
        /// <summary>Sideways range (blocks) of that sense at Beginner, plus <see cref="BurrowSenseRangePerTier"/> per mastery tier.</summary>
        public float BurrowSenseRange = 5f;
        public float BurrowSenseRangePerTier = 1f;
        /// <summary>While burrowing, blocks within this many blocks of you that you can't pass are outlined in red (0 = off).</summary>
        public int BurrowBlockedRange = 2;
        /// <summary>Underground fog (dark and close).</summary>
        public float BurrowFogDensity = 0.6f;
        public float BurrowFogMin = 0.75f;

        public float HeadhunterChakraCost = 4f;
        public float HeadhunterCooldown = 12f;
        /// <summary>Sideways reach (blocks) at Beginner, plus this per tier.</summary>
        public float HeadhunterReach = 2f;
        public float HeadhunterReachPerTier = 0.25f;
        /// <summary>Most blocks between the top of your head and the target's feet.</summary>
        public float HeadhunterMaxDepth = 4f;
        /// <summary>How far above the ground the buried target's eyes stay.</summary>
        public float HeadhunterHeadAbove = 0.25f;
        public float HeadhunterHoldSeconds = 8f;
        public float HeadhunterHoldPerTier = 2f;
        public float HeadhunterPlayerSeconds = 3f;
        public float HeadhunterPlayerPerTier = 1f;
        public float HeadhunterStruggleChakraCost = 2f;
        public float HeadhunterStruggleSeconds = 1.5f;
        /// <summary>Creatures taller or wider than this (blocks) are too big to bury.</summary>
        public float HeadhunterMaxHeight = 2.2f;
        public float HeadhunterMaxWidth = 1.6f;
        public float HeadhunterCastXp = 0f;

        public float ShadowChakraCost = 4f;

        public float ShadowCostPerSize = 2f;

        public float ShadowHoldChakraPerSecond = 0.4f;

        public float ShadowCooldown = 15f;

        public float ShadowRange = 9f;

        public float ShadowRangePerTier = 1.5f;

        public float ShadowExtendSpeed = 10f;

        public float ShadowAimDegrees = 8f;

        public int ShadowMinLight = 7;

        public float ShadowDarkRange = 1.5f;

        public float ShadowDuskRangeMul = 1.5f;

        public float ShadowNoonRangeMul = 0.75f;

        public float ShadowHoldSeconds = 15f;

        public float ShadowPlayerMinSeconds = 3f;

        public float ShadowChakraPerExtraSecond = 2f;

        public float ShadowStruggleChakraCost = 3f;

        public float ShadowStruggleSeconds = 1.5f;

        public bool ShadowShareDamage = true;

        public float ShadowCastXp = 0f;

        public float ShadowXpPerSecond = 0.3f;

        public float SharinganChakraPerSecond = 0.35f;

        public float SharinganXpPerSecond = 0.25f;

        public float SharinganEvadeChance = 0.08f;

        public float SharinganEvadeChancePerTier = 0.03f;

        public float SharinganEvadeChakraCost = 1.5f;

        public float SharinganEvadeConeDegrees = 70f;

        public float SharinganGenjutsuTakenMul = 0.5f;

        public float SharinganKaiCostMul = 0.5f;

        public float SharinganWitnessSpeed = 2f;

        public float SharinganWitnessSpeedPerTier = 0.5f;

        public bool SharinganWitnessSecret = true;

        public float SharinganGenjutsuChakraCost = 3f;

        public float SharinganGenjutsuCooldown = 15f;

        public float SharinganGenjutsuSeconds = 5f;

        public float SharinganGenjutsuRange = 15f;

        public float ShikyakuChakraPerSecond = 0.25f;

        public float ShikyakuXpPerSecond = 0.25f;

        public float ShikyakuSpeedBonus = 0.15f;

        public float ShikyakuSpeedPerTier = 0.03f;

        public float ShikyakuClawDamage = 2f;

        public float ShikyakuClawPerTier = 0.5f;

        public float ShikyakuScentRange = 20f;

        public float ShikyakuScentPerTier = 4f;

        public float CalorieChakraPerSecond = 0.4f;

        public float CalorieChakraPerSecondPerTier = 0.08f;

        public float CalorieSatietyPerChakra = 20f;

        public float CalorieMinSatiety = 150f;

        public float CalorieXpPerSecond = 0.25f;

        public float ShinranshinChakraCost = 6f;

        public float ShinranshinCooldown = 25f;

        public float ShinranshinSeconds = 10f;

        public float ShinranshinPlayerSeconds = 3f;

        public float ShinranshinPlayerSlow = 0.6f;

        public float ShinranshinRange = 12f;

        public float ShinranshinAimDegrees = 8f;

        public float ShinranshinSeekRange = 16f;

        public float ShinranshinMoveSpeed = 4f;

        public float ShinranshinHitSeconds = 1.2f;

        public float ShinranshinCreatureDamage = 3f;

        public float SaikoDenshinChakraCost = 2f;

        public float SaikoDenshinCooldown = 5f;

        public float SaikoDenshinRange = 200f;

        public float SaikoDenshinRangePerTier = 100f;

        public float SaikoDenshinReplySeconds = 60f;

        public Dictionary<string, SummonSizeTuning> SummonSizes = new Dictionary<string, SummonSizeTuning>
        {
            ["small"] = new SummonSizeTuning
            {
                MinTier = 0,
                ChakraCost = 4f,
                Health = 8f,
                BiteDamage = 2f,
                BiteKnockback = 0.1f,
                MoveSpeed = 0.035f
            },
            ["medium"] = new SummonSizeTuning
            {
                MinTier = 2,
                ChakraCost = 8f,
                Health = 18f,
                BiteDamage = 4f,
                BiteKnockback = 0.25f,
                MoveSpeed = 0.04f
            },
            ["large"] = new SummonSizeTuning
            {
                MinTier = 4,
                ChakraCost = 14f,
                Health = 40f,
                BiteDamage = 7f,
                BiteKnockback = 0.5f,
                MoveSpeed = 0.045f
            }
        };

        public float SummonSeconds = 60f;

        public float SummonSecondsPerTier = 15f;

        public float SummonCooldown = 20f;

        public float SummonContractBloodCost = 2f;

        public float SummonLeashRange = 24f;

        public float SummonAggroRange = 16f;

        public float SummonFoeMemorySeconds = 12f;

        public float SummonStuckSeconds = 4f;

        public float SummonBiteSeconds = 1.2f;

        public float SummonCastXp = 8f;

        public float ProficiencyMasterPoints = 1500f;

        public Dictionary<string, float> ProficiencyMasterPointsByRank = new Dictionary<string, float>
        {
            ["E"] = 600f,
            ["D"] = 1000f,
            ["C"] = 1500f,
            ["B"] = 2500f,
            ["A"] = 4000f,
            ["S"] = 6000f
        };

        public float ProficiencyPowerAtBeginner = 0.75f;

        public float ProficiencyPowerAtMaster = 1.25f;

        public float MovementCostAtBeginner = 1f;

        public float MovementCostAtMaster = 0.05f;

        public float BoltCostAtBeginner = 1.1f;

        public float BoltCostAtMaster = 0.8f;

        public float ProficiencyGainMultiplier = 1f;

        public float ProficiencyPerLeap = 1f;

        public float ProficiencyPerBoltCast = 1f;

        public float ProficiencyPerBoltHit = 1f;

        public float ProficiencyPerActiveSecond = 0.2f;

        public float FocusedBreathRegenPerRank = 0.01f;

        public float DeepReservesMaxPerRank = 3f;

        public float QuietMindSecondsPerRank = 3f;

        public float LightFootingDrainCutPerRank = 0.15f;

        public float StillWatersRegenMultiplier = 8f;

        public float SpringLegsHeightPerRank = 0.5f;

        public float QuickGatherForwardPerRank = 0.2f;

        public float EfficientLeapCostCutPerRank = 0.15f;

        public float CloudStepHeight = 1f;

        public TemporaryBlocksConfig TemporaryBlocks = new TemporaryBlocksConfig();

        public float HudOffsetX;

        public float HudOffsetY = -27f;

        /// <summary>
        /// Brings a config file from an older ConfigVersion up to date. Each step changes a value only while it still
        /// holds the old default, so values a server owner set by hand are kept.
        /// </summary>
        private static void Migrate(ShinobiConfig cfg)
        {
            if (cfg.ConfigVersion >= 9)
            {
                return;
            }
            if (cfg.ConfigVersion < 5)
            {
                // Config version 5 (0.65.0): faster XP curve (level 100 in about 120 hours). Only an untouched old default is changed.
                Swap5(ref cfg.SkillXpBase, 50f, 12f);
            }
            if (cfg.ConfigVersion < 2)
            {
                if (cfg.Bolts != null)
                {
                    if (cfg.Bolts.TryGetValue("lightning", out var lightning) && lightning != null)
                    {
                        Swap(ref lightning.ChakraCost, 6f, 5f);
                    }
                    if (cfg.Bolts.TryGetValue("water", out var water) && water != null)
                    {
                        Swap(ref water.Damage, 3f, 4f);
                    }
                    if (cfg.Bolts.TryGetValue("earth", out var earth) && earth != null)
                    {
                        Swap(ref earth.Damage, 9f, 8f);
                    }
                }
                Swap(ref cfg.ProficiencyPerActiveSecond, 0.1f, 0.2f);
            }
            if (cfg.ConfigVersion < 3)
            {
                Swap3(ref cfg.MeditationRegenMultiplier, 1.5f, 5f);
                Swap3(ref cfg.StillWatersRegenMultiplier, 2f, 8f);
                Swap3(ref cfg.FocusedBreathRegenPerRank, 0.1f, 0.01f);
            }
            if (cfg.ConfigVersion < 4 && Math.Abs(cfg.KawarimiWindowSeconds - 2f) < 0.0001f)
            {
                cfg.KawarimiWindowSeconds = 10f;
            }
            if (cfg.ConfigVersion < 6)
            {
                // Config version 6: back to the old 50 x L^2 curve, skills cap at 50 (was 100), 2 ability points per
                // level, per-level effects doubled, and every XP source retuned to about 1,250 XP per hour of steady use
                // (level 50 in about 100 hours). Casts now pay XP per chakra spent (CastXpPerChakra), so the flat
                // per-cast amounts drop to 0. Only untouched old defaults change.
                if (Math.Abs(cfg.SkillXpBase - 12f) < 0.0001f || Math.Abs(cfg.SkillXpBase - 50f) < 0.0001f) cfg.SkillXpBase = 50f;
                Swap(ref cfg.ChakraRegenPerChakraControlLevel, 0.002f, 0.004f);
                Swap(ref cfg.BareFistDamagePerLevel, 0.05f, 0.1f);
                Swap(ref cfg.GenjutsuResistPerLevel, 0.05f, 0.1f);
                Swap(ref cfg.SenseChakraRangePerLevel, 0.2f, 0.4f);
                Swap(ref cfg.SuppressFreeCostPerLevel, 0.05f, 0.1f);
                Swap(ref cfg.WaterWalkingXpPerSecond, 0.5f, 0.35f);
                Swap(ref cfg.TreeClimbingXpPerSecond, 0.5f, 0.35f);
                Swap(ref cfg.ChakraRunningXpPerSecond, 0.5f, 0.35f);
                Swap(ref cfg.ChakraSwimXpPerSecond, 0.3f, 0.35f);
                Swap(ref cfg.MeditationXpPerSecond, 0.2f, 0.1f);
                Swap(ref cfg.TaijutsuMeleeHitXp, 1f, 0.35f);
                Swap(ref cfg.StanceXpPerSecond, 0.3f, 0.25f);
                Swap(ref cfg.ByakuganXpPerSecond, 0.2f, 0.25f);
                Swap(ref cfg.OwlEyesXpPerSecond, 0.1f, 0.25f);
                Swap(ref cfg.CatEyesXpPerSecond, 0.15f, 0.25f);
                Swap(ref cfg.OreSenseXpPerSecond, 0.2f, 0.25f);
                Swap(ref cfg.SharinganXpPerSecond, 0.2f, 0.25f);
                Swap(ref cfg.AirSupplyXpPerSecond, 0.15f, 0.25f);
                Swap(ref cfg.ShikyakuXpPerSecond, 0.15f, 0.25f);
                Swap(ref cfg.CalorieXpPerSecond, 0.15f, 0.25f);
                Swap(ref cfg.BurrowXpPerSecond, 0.2f, 0.25f);
                Swap(ref cfg.SenseChakraXpPerSecond, 0.3f, 0.25f);
                Swap(ref cfg.BoltCastXp, 2f, 0f);
                Swap(ref cfg.BoltHitXp, 3f, 6f);
                Swap(ref cfg.GenjutsuCastXp, 2f, 0f);
                Swap(ref cfg.GenjutsuXpPerVictim, 1f, 4f);
                Swap(ref cfg.ShadowCastXp, 2f, 0f);
                Swap(ref cfg.HeadhunterCastXp, 2f, 0f);
                Swap(ref cfg.TaijutsuUseXp, 1f, 0f);
                Swap(ref cfg.TaijutsuTechniqueHitXp, 2f, 4f);
                Swap(ref cfg.FuinCastXp, 3f, 8f);
                Swap(ref cfg.SummonCastXp, 2f, 8f);
                if (cfg.SkillMaxLevel == 100) cfg.SkillMaxLevel = 50;
                if (cfg.AbilityPointsPerLevel == 1) cfg.AbilityPointsPerLevel = 2;
                if (cfg.SecondNatureNinjutsuLevel == 10) cfg.SecondNatureNinjutsuLevel = 5;
                if (cfg.ThirdNatureNinjutsuLevel == 25) cfg.ThirdNatureNinjutsuLevel = 13;
            }
            if (cfg.ConfigVersion < 7)
            {
                // Config version 7 (0.96.0): Underground Displacement senses 5 blocks around at Beginner, +1 per mastery tier.
                Swap(ref cfg.BurrowSenseRange, 8f, 5f);
            }
            if (cfg.ConfigVersion < 8 && cfg.BurrowStoneTier == 5)
            {
                // Config version 8 (0.99.4): Underground Displacement passes stone from Adept (was Master).
                cfg.BurrowStoneTier = 3;
            }
            if (cfg.ConfigVersion < 9)
            {
                // Config version 9 (0.103.0): Kamaitachi cuts crops by default.
                cfg.KamaitachiCutsCrops = true;
            }
            cfg.ConfigVersion = 9;
            static void Swap5(ref float v, float oldDefault, float newDefault)
            {
                if (Math.Abs(v - oldDefault) < 0.0001f)
                {
                    v = newDefault;
                }
            }
            static void Swap(ref float v, float oldDefault, float newDefault)
            {
                if (Math.Abs(v - oldDefault) < 0.0001f)
                {
                    v = newDefault;
                }
            }
            static void Swap3(ref float v, float oldDefault, float newDefault)
            {
                if (Math.Abs(v - oldDefault) < 0.0001f)
                {
                    v = newDefault;
                }
            }
        }

        /// <summary>
        /// Reads the config file (defaults when it is missing or unreadable), clamps values, migrates old files, fills
        /// in missing table entries from the defaults, and writes the result back.
        /// </summary>
        public static ShinobiConfig Load(ICoreAPI api, string file)
        {
            ShinobiConfig cfg = null;
            try
            {
                cfg = api.LoadModConfig<ShinobiConfig>(file);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", file, ex.Message);
            }
            if (cfg == null)
            {
                cfg = new ShinobiConfig();
            }
            cfg.LeapDoubleTapSeconds = Math.Max(0.1f, cfg.LeapDoubleTapSeconds);
            cfg.LeapMaxHeightMultiplier = Math.Max(1f, cfg.LeapMaxHeightMultiplier);
            cfg.LeapFullChakraCost = Math.Max(0f, cfg.LeapFullChakraCost);
            cfg.WallRunSpeedMultiplier = Math.Clamp(cfg.WallRunSpeedMultiplier, 0.1f, 3f);
            cfg.WallKickSpeed = Math.Clamp(cfg.WallKickSpeed, 0.05f, 0.6f);
            cfg.WallKickSprintMultiplier = Math.Clamp(cfg.WallKickSprintMultiplier, 1f, 2f);
            cfg.WallKickHeightMultiplier = Math.Clamp(cfg.WallKickHeightMultiplier, 0.5f, 3f);
            cfg.BranchLeapSideways = Math.Clamp(cfg.BranchLeapSideways, 3f, 24f);
            cfg.BranchLeapSidewaysPerTier = Math.Clamp(cfg.BranchLeapSidewaysPerTier, 0f, 4f);
            cfg.BranchLeapUp = Math.Clamp(cfg.BranchLeapUp, 1f, 16f);
            cfg.BranchLeapUpPerTier = Math.Clamp(cfg.BranchLeapUpPerTier, 0f, 4f);
            cfg.BranchLeapDown = Math.Clamp(cfg.BranchLeapDown, 1f, 24f);
            cfg.BranchLeapAimDegrees = Math.Clamp(cfg.BranchLeapAimDegrees, 5f, 90f);
            cfg.BranchLeapChakraCost = Math.Max(0f, cfg.BranchLeapChakraCost);
            cfg.BranchLeapMinCost = Math.Max(0f, cfg.BranchLeapMinCost);
            cfg.BranchLeapFightCostMultiplier = Math.Max(1f, cfg.BranchLeapFightCostMultiplier);
            cfg.BranchLeapFightMinCost = Math.Max(0f, cfg.BranchLeapFightMinCost);
            cfg.ChakraStartingMax = Math.Max(1f, cfg.ChakraStartingMax);
            cfg.ChakraMaxCap = Math.Max(cfg.ChakraStartingMax, cfg.ChakraMaxCap);
            cfg.LeapChakraGrowth = Math.Max(0f, cfg.LeapChakraGrowth);
            cfg.ChakraRegenPerSecond = Math.Max(0f, cfg.ChakraRegenPerSecond);
            cfg.ChakraRegenCombatDelaySeconds = Math.Max(0f, cfg.ChakraRegenCombatDelaySeconds);
            cfg.KnockbackDistanceScale = Math.Max(0f, cfg.KnockbackDistanceScale);
            KnockbackCompat.Scale = cfg.KnockbackDistanceScale;
            Migrate(cfg);
            // Files saved before 0.105.6 repeat these entries once per game start.
            cfg.BurrowMaterials = (cfg.BurrowMaterials ?? new List<string>()).Distinct().ToList();
            cfg.TemporaryBlocks ??= new TemporaryBlocksConfig();
            cfg.TemporaryBlocks.Clamp();
            cfg.SkillXpBase = Math.Max(0.01f, cfg.SkillXpBase);
            cfg.MaxHealthPerTaijutsuLevel = Math.Max(0f, cfg.MaxHealthPerTaijutsuLevel);
            cfg.MaxHealthPerOtherSkillLevel = Math.Max(0f, cfg.MaxHealthPerOtherSkillLevel);
            cfg.ToughnessHealthPerRank = Math.Max(0f, cfg.ToughnessHealthPerRank);
            if (cfg.XpRequiredMultiplier == null)
            {
                cfg.XpRequiredMultiplier = DefaultXpRequiredMultiplier();
            }
            foreach (KeyValuePair<string, float> entry in DefaultXpRequiredMultiplier())
            {
                if (!cfg.XpRequiredMultiplier.TryGetValue(entry.Key, out var multiplier) || multiplier <= 0f)
                {
                    cfg.XpRequiredMultiplier[entry.Key] = entry.Value;
                }
            }
            if (cfg.ElementalBeatdown == null)
            {
                cfg.ElementalBeatdown = new BeatdownConfig();
            }
            cfg.ElementalJutsu ??= ShinobiArts.ElementalJutsu.DefaultStats();
            foreach (KeyValuePair<string, BoltStats> entry in ShinobiArts.ElementalJutsu.DefaultStats())
            {
                if (!cfg.ElementalJutsu.ContainsKey(entry.Key) || cfg.ElementalJutsu[entry.Key] == null)
                {
                    cfg.ElementalJutsu[entry.Key] = entry.Value;
                }
            }
            cfg.Taijutsu ??= TaijutsuTechniques.DefaultStats();
            foreach (KeyValuePair<string, TaijutsuStats> entry in TaijutsuTechniques.DefaultStats())
            {
                if (!cfg.Taijutsu.ContainsKey(entry.Key) || cfg.Taijutsu[entry.Key] == null)
                {
                    cfg.Taijutsu[entry.Key] = entry.Value;
                }
            }
            // Config files from before 0.66.0 have no tenketsu damage (0) for the palm flurries.
            if (cfg.Taijutsu.TryGetValue(TaijutsuTechniques.Rokujuuyon, out var palms64) && palms64 != null && palms64.Tenketsu <= 0f)
            {
                palms64.Tenketsu = 64f;
            }
            if (cfg.ClanNinjutsu == null)
            {
                cfg.ClanNinjutsu = ShinobiArts.ClanNinjutsu.DefaultStats();
            }
            foreach (KeyValuePair<string, ClanNinjutsuStats> entry in ShinobiArts.ClanNinjutsu.DefaultStats())
            {
                if (!cfg.ClanNinjutsu.ContainsKey(entry.Key) || cfg.ClanNinjutsu[entry.Key] == null)
                {
                    cfg.ClanNinjutsu[entry.Key] = entry.Value;
                }
            }
            api.StoreModConfig(cfg, file);
            return cfg;
        }
    }
}
