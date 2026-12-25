using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>Builds the stat lines (chakra, range, damage, duration, cooldown, how to learn) shown in jutsu tooltips.</summary>
    public static class JutsuTooltip
    {
        /// <summary>Short number: no decimals from 10 up, otherwise at most one.</summary>
        static string N(float v) => v.ToString(v >= 10 ? "0" : "0.#");
        static string Pct(float v) => $"{100 * v:0}%";

        /// <summary>Tooltip lines for an ability at the entity's current proficiency, joined with newlines.</summary>
        public static string Describe(ShinobiConfig cfg, Entity e, NinjaAbility a)
        {
            if (cfg == null || e == null || a == null)
            {
                return "";
            }
            List<string> lines = new List<string>();
            // Continuous abilities show their per-second drain.
            float drain = ((a.Kind == AbilityKind.Continuous) ? AbilitySystem.DrainPerSecond(cfg, e, a) : 0f);
            // Branch perk multiplier applied to the costs of cast ninjutsu below.
            float ninjutsuCostMul = PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
            // Every nature's bolt shares one tooltip layout ("#bolt").
            switch (AbilitySystem.IsBolt(a.Code) ? "#bolt" : a.Code)
            {
                case AbilitySystem.WaterWalking:
                    Add("Chakra", N(drain) + " per second while standing on water");
                    Add("Target", "Self");
                    Add("Effect", "Walk on water");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case AbilitySystem.TreeClimbing:
                    Add("Chakra", N(drain) + " per second while climbing");
                    Add("Target", "Self");
                    Add("Effect", $"Climb walls at {N(cfg.TreeClimbingWalkSpeedMultiplier)}× ladder speed ({N(cfg.TreeClimbingRunSpeedMultiplier)}× sprinting)");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case AbilitySystem.ChakraRunning:
                    {
                        float sprintBonus = ((e is EntityPlayer player) ? ChakraRunningPatch.Bonus(cfg, player) : cfg.ChakraRunningSpeedBonus);
                        Add("Chakra", N(drain) + " per second while sprinting");
                        Add("Target", "Self");
                        Add("Effect", "+" + Pct(sprintBonus) + " sprint speed (walking unchanged)");
                        Add("Lasts", "Until switched off or out of chakra");
                        break;
                    }
                case AbilitySystem.Kawarimi:
                    {
                        int tier = ProficiencySystem.GetTier(e, a.Code);
                        float cost = cfg.KawarimiChakraCost * ProficiencySystem.CostMul(e, a.Code) * ninjutsuCostMul;
                        Add("Chakra", N(cost) + " per cast");
                        Add("Target", "Self");
                        Add("Effect", "Cancels the next hit; a log takes your place and you reappear " + N(cfg.KawarimiDistance + cfg.KawarimiDistancePerTier * (float)tier) + " blocks away");
                        Add("Lasts", "Ready for " + N(JutsuMods.KawarimiWindow(cfg, e, tier)) + " s, no upkeep");
                        Add("Cooldown", N(cfg.KawarimiCooldown * JutsuMods.CooldownMul(e, a.Code)) + " s");
                        break;
                    }
                case AbilitySystem.Bunshin:
                    {
                        int tier = ProficiencySystem.GetTier(e, a.Code);
                        int cloneCount = Math.Clamp(1 + tier / 2, 1, 3);
                        float cost = cfg.BunshinChakraPerClone * (float)cloneCount * ProficiencySystem.CostMul(e, a.Code) * ninjutsuCostMul;
                        Add("Chakra", $"{N(cost)} per cast ({cloneCount} clone{((cloneCount == 1) ? "" : "s")})");
                        Add("Target", "Around you");
                        Add("Effect", "Illusory copies; an attack on you may hit a clone instead (they deal no damage)");
                        Add("Lasts", N((cfg.BunshinSeconds + cfg.BunshinSecondsPerTier * (float)tier) * JutsuMods.DurationMul(e, a.Code)) + " s, no upkeep");
                        Add("Cooldown", N(cfg.BunshinCooldown * JutsuMods.CooldownMul(e, a.Code)) + " s");
                        break;
                    }
                case AbilitySystem.Henge:
                    {
                        float drainCost = cfg.HengeChakraPerSecond * ProficiencySystem.CostMul(e, a.Code) * ninjutsuCostMul;
                        Add("Chakra", N(cfg.HengeChakraCost) + " to transform, then " + N(drainCost) + " per second");
                        Add("Target", "Self, copying a creature or object within 24 blocks");
                        Add("Lasts", "Until you press the key again or run out of chakra");
                        break;
                    }
                case "#bolt":
                    {
                        string nature = a.Nature;
                        if (nature == null || cfg.Bolts == null || !cfg.Bolts.TryGetValue(nature, out var boltConfig) || boltConfig == null)
                        {
                            break;
                        }
                        BoltStats stats = AbilitySystem.BuildBoltStats(e, nature, a.Code, boltConfig);
                        Add("Nature", NatureSystem.Get(nature)?.Name ?? nature);
                        DescribeProjectile(lines, stats, 1);
                        break;
                    }
                case EarthBurrow.Burrow:
                    Add("Chakra", N(drain) + " per second while underground; nothing while standing on the surface");
                    Add("Effect", "Sink into the ground and move through it at " + Pct(EarthBurrow.Speed(cfg, e)) + " speed, leaving it untouched. Steer by looking; Space rises, Sneak sinks");
                    Add("Passes", EarthBurrow.CanPassStone(cfg, e) ? "Soil, sand, gravel, stone and ore" : "Soil, sand and gravel (stone and ore at Adept)");
                    Add("Senses", "Within " + N(cfg.BurrowSenseDepth) + " blocks of the surface, outlines of anyone above you within " + N(EarthBurrow.SenseRange(cfg, e)) + " blocks (gold = in Headhunter reach)");
                    if (cfg.BurrowBlockedRange > 0) Add("Shows", "Blocks within " + cfg.BurrowBlockedRange + " of you that you can't pass, outlined in red");
                    Add("Lasts", "Until you come out of the ground, press again to surface, or run out of chakra");
                    break;
                case EarthBurrow.Headhunter:
                    Add("Chakra", N(EarthBurrow.Cost(cfg, e)) + " per cast");
                    Add("Needs", "Underground Displacement: you must be burrowing beneath the target");
                    Add("Target", "The nearest creature or player standing on ground you can pass, within " + N(EarthBurrow.Reach(cfg, e)) + " blocks sideways and " + N(cfg.HeadhunterMaxDepth) + " blocks above your head");
                    Add("Effect", "Buried up to the neck: can't move. You climb out beside them. A buried player can struggle with any jutsu key");
                    Add("Lasts", N(EarthBurrow.HoldSeconds(cfg, e)) + " s on creatures, " + N(EarthBurrow.PlayerHoldSeconds(cfg, e)) + " s on players");
                    Add("Cooldown", N(EarthBurrow.Cooldown(cfg, e)) + " s");
                    break;
                case WorldJutsu.Tsuufuuka:
                    Add("Chakra", N(drain) + " per second while on");
                    Add("Range", N(WorldJutsu.FlameReach(cfg, e)) + " blocks: the block you look at");
                    Add("Effect", "Heats metal there by " + N(WorldJutsu.HeatPerSecond(cfg, e)) + " °C a second, up to " + N(WorldJutsu.MaxHeat(cfg, e)) + " °C; lights firepits, forges and torches; melts snow and ice");
                    Add("Lasts", "Until switched off, out of chakra, or " + N(WorldJutsu.FlameSeconds(cfg, e)) + " s");
                    break;
                case WorldJutsu.Kaikon:
                    {
                        int size = WorldJutsu.TillRadius(cfg, e) * 2 + 1;
                        Add("Chakra", N(WorldJutsu.TillCost(cfg, e)) + " per cast");
                        Add("Target", "The ground you look at, within " + N(WorldJutsu.TillReach(cfg, e)) + " blocks");
                        Add("Effect", "Soil in a " + size + " x " + size + " patch becomes farmland that keeps its fertility"
                            + (WorldJutsu.NutrientRestore(cfg, e) > 0 ? "; farmland there gets " + N(WorldJutsu.NutrientRestore(cfg, e)) + " nutrient points back, up to its natural level" : ""));
                        Add("Cooldown", N(WorldJutsu.TillCooldown(cfg, e)) + " s");
                        break;
                    }
                case EarthJutsu.OreSense:
                    Add("Chakra", N(drain) + " per second while ore is in range");
                    Add("Range", N(EarthJutsu.SenseRange(cfg, e)) + " blocks around you");
                    Add("Effect", "Nearby ore glows through stone");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case EarthJutsu.StoneMining:
                    {
                        float blockCost = cfg.StoneMiningChakraPerBlock * ProficiencySystem.CostMul(e, a.Code) * ninjutsuCostMul;
                        Add("Chakra", N(drain) + " per second while breaking a block, plus " + N(blockCost) + " per block broken; nothing while idle");
                        Add("Target", "Stone, ore, soil, sand and gravel you break by hand");
                        Add("Effect", "Bare hands mine like a copper pickaxe and dig like a copper shovel, at " + Pct(EarthJutsu.MiningSpeedMul(cfg, e)) + " of their speed");
                        Add("Lasts", "Until switched off or out of chakra");
                        break;
                    }
                case ChakraSenseSystem.SenseCode:
                    Add("Chakra", N(drain) + " per second while on");
                    Add("Range", N(Math.Max(cfg.SenseChakraStartRange, SkillSystem.GetLevel(e, SkillSystem.ChakraControl) * cfg.SenseChakraRangePerLevel)) + " blocks (Chakra Control level / 2.5)");
                    Add("Effect", "Shows nearby chakra signatures and lingering jutsu traces: Faint = something is near, Moderate = direction, Strong = distance, Overwhelming = exact spot. Names only for signatures you are familiar with");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case SwimmingJutsu.Code:
                    Add("Chakra", N(drain) + " per second while in water (free on land)");
                    Add("Target", "Self");
                    Add("Effect", "Swim " + Pct(SwimmingJutsu.SpeedBonus(cfg, e)) + " faster, diving and surfacing too");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case MedicalJutsu.MysticalPalm:
                    {
                        float healPerSecond = MedicalJutsu.HealPerSecond(cfg, e);
                        float chakraPerHealth = MedicalJutsu.ChakraPerHealth(cfg, e);
                        Add("Chakra", N(chakraPerHealth) + " per point of health healed (" + N(healPerSecond * chakraPerHealth) + " per second); nothing while no one needs healing");
                        Add("Target", "The creature or player you face within " + N(MedicalJutsu.Reach(cfg, e)) + " blocks, else yourself");
                        Add("Effect", $"Heals {N(healPerSecond)} health per second ({N(healPerSecond * cfg.MysticalPalmSelfHealShare)} on yourself, at {N(chakraPerHealth / cfg.MysticalPalmSelfHealShare)} chakra per point)");
                        Add("Lasts", "Until switched off or out of chakra");
                        break;
                    }
                case DoutaJutsu.Code:
                    Add("Chakra", N(DoutaJutsu.Cost(cfg, e)) + " per cast");
                    Add("Target", "Self");
                    Add("Effect", "Other players see another jutsu's seals instead of yours (sneak while casting: blurred, unreadable seals)");
                    Add("Lasts", "Your next jutsu's seals, or " + N(DoutaJutsu.Seconds(cfg, e)) + " seconds");
                    Add("Cooldown", N(DoutaJutsu.Cooldown(cfg, e)) + " s");
                    break;
                case WindJutsu.Kamaitachi:
                    {
                        int treesPerCast = WindJutsu.TreesPerCast(cfg, e);
                        Add("Chakra", N(WindJutsu.Cost(cfg, e, WindJutsu.Kamaitachi)) + " per cast");
                        Add("Area", $"A fan {N(WindJutsu.CutRange(cfg, e))} blocks long and {N(WindJutsu.CutHalfAngle(cfg, e) * 2f)} degrees wide in front of you");
                        Add("Damage", N(WindJutsu.CutDamage(cfg, e)) + " to each creature or player in it");
                        Add("Effect", "Cuts grass, flowers, ferns and reeds (crops are spared; tall grass gives dry grass like a scythe)" + ((treesPerCast > 0) ? $"; fells {treesPerCast} tree{((treesPerCast == 1) ? "" : "s")} whose trunk is in the swath" : "; fells trees from Adept"));
                        Add("Cooldown", N(WindJutsu.Cooldown(cfg, e, WindJutsu.Kamaitachi)) + " s");
                        break;
                    }
                case WindJutsu.DaiTatsumaki:
                    Add("Chakra", N(WindJutsu.Cost(cfg, e, WindJutsu.DaiTatsumaki)) + " per cast");
                    Add("Range", N(WindJutsu.TornadoRange(cfg, e)) + " blocks where you aim");
                    Add("Area", $"A tornado {N(WindJutsu.TornadoRadius(cfg, e))} blocks wide each way and {N(WindJutsu.TornadoHeight(cfg, e))} tall, lasting {N(WindJutsu.TornadoSeconds(cfg, e))} s");
                    Add("Damage", N(WindJutsu.TornadoDamage(cfg, e)) + " per second to each creature or player inside");
                    Add("Effect", "Pulls creatures in, lifts and spins them, flings them out at the end; players are cut but not lifted");
                    Add("Cooldown", N(WindJutsu.Cooldown(cfg, e, WindJutsu.DaiTatsumaki)) + " s");
                    break;
                case WindJutsu.Ichijin:
                    Add("Chakra", N(WindJutsu.Cost(cfg, e, WindJutsu.Ichijin)) + " per cast");
                    Add("Range", N(WindJutsu.GustRange(cfg, e)) + " blocks where you aim");
                    Add("Effect", $"A boat with its sails raised is driven forward like {N(WindJutsu.GustSailPower(cfg, e))} extra full sails for {N(WindJutsu.GustSeconds(cfg, e))} seconds; creatures in the gust are blown back");
                    Add("Cooldown", N(WindJutsu.Cooldown(cfg, e, WindJutsu.Ichijin)) + " s");
                    break;
                case ShadowPossession.Code:
                    Add("Chakra", N(ShadowPossession.Cost(cfg, e)) + " per cast, then " + N(ShadowPossession.Drain(cfg, e)) + " per second while holding (more for big creatures)");
                    Add("Range", $"{N(ShadowPossession.Range(cfg, e))} blocks along the ground in good light ({Pct(cfg.ShadowDuskRangeMul)} at dawn and dusk, {Pct(cfg.ShadowNoonRangeMul)} at noon, {N(cfg.ShadowDarkRange)} in the dark)");
                    Add("Target", "The creature or player you look at; walls in the way stop the shadow");
                    Add("Effect", "Held: they can't move or attack on their own and copy your steps and turns. Damage to either of you hits the other too (not at Master). A held player can struggle with any jutsu key");
                    Add("Lasts", $"Up to {N(ShadowPossession.HoldSeconds(cfg, e))} s on creatures; players {N(cfg.ShadowPlayerMinSeconds + (float)ProficiencySystem.GetTier(e, ShadowPossession.Code))} s or more if you have more chakra than them. Press again to let go");
                    Add("Cooldown", N(ShadowPossession.Cooldown(cfg, e)) + " s");
                    break;
                case Summoning.Code:
                    {
                        string maxSize = Summoning.MaxSize(cfg, e);
                        string contract = Summoning.GetContract(e);
                        Add("Contract", (contract == null) ? "None signed yet: sign a summoning contract scroll in blood" : (Summoning.NameOf(contract) + "s"));
                        Add("Chakra", $"{N(Summoning.Cost(cfg, e, maxSize))} to call a {maxSize} one (small: {N(Summoning.Cost(cfg, e, "small"))}); nothing more while it stays");
                        Add("Summon", "Biggest you can call: " + maxSize + " (medium at Apprentice, large at Expert). Sneak while casting for a small one. Bites for " + N(Summoning.BiteDamage(cfg, e, maxSize)));
                        Add("Lasts", N(Summoning.Seconds(cfg, e)) + " s, until it is defeated, or until you press the key again");
                        Add("Cooldown", N(Summoning.Cooldown(cfg, e)) + " s");
                        break;
                    }
                case HiddenMistJutsu.Code:
                    Add("Chakra", N(HiddenMistJutsu.Cost(cfg, e)) + " per cast");
                    Add("Area", N(HiddenMistJutsu.Radius(cfg, e)) + " blocks around where you stand, " + N(HiddenMistJutsu.Height(cfg, e)) + " blocks high; it stays put");
                    Add("Effect", "Thick mist: anyone inside can barely see, and creatures inside lose their target and can't sense anything in it. You see further through your own mist; the Byakugan sees through it");
                    Add("Lasts", N(HiddenMistJutsu.Seconds(cfg, e)) + " seconds in calm air; wind breaks it up faster");
                    Add("Cooldown", N(HiddenMistJutsu.Cooldown(cfg, e)) + " s");
                    break;
                case TerrainJutsu.EarthWall:
                    Add("Chakra", N(TerrainJutsu.Cost(cfg, e, TerrainJutsu.EarthWall)) + " per cast");
                    Add("Area", $"A wall {TerrainJutsu.WallWidth(cfg, e)} wide and {TerrainJutsu.WallHeight(cfg, e)} high, {Math.Max(1, cfg.EarthWallDistance)} blocks in front of you; it follows the ground");
                    Add("Effect", "Raises a wall of stone made of the rock around and under it (a mix of rock gives a mixed wall). Fills only open space; never touches chests or claimed land");
                    Add("Lasts", N(TerrainJutsu.WallSeconds(cfg, e)) + " seconds, then the wall sinks back; broken wall blocks drop nothing");
                    Add("Cooldown", N(TerrainJutsu.Cooldown(cfg, e, TerrainJutsu.EarthWall)) + " s");
                    break;
                case TerrainJutsu.WaterWave:
                    Add("Chakra", N(TerrainJutsu.Cost(cfg, e, TerrainJutsu.WaterWave)) + " per cast");
                    Add("Area", $"A wave {TerrainJutsu.WaveWidth(cfg, e)} wide and {TerrainJutsu.WaveHeight(cfg, e)} high rolling {N(TerrainJutsu.WaveRange(cfg, e))} blocks forward along the ground");
                    Add("Damage", N(TerrainJutsu.WaveDamage(cfg, e)) + " to each creature or player it reaches, once");
                    Add("Effect", "Sweeps everyone it catches along with it and puts out fires; the water drains away behind the wave");
                    Add("Cooldown", N(TerrainJutsu.Cooldown(cfg, e, TerrainJutsu.WaterWave)) + " s");
                    break;
                case Sharingan.Code:
                    Add("Chakra", N(drain) + " per second while on, plus " + N(cfg.SharinganEvadeChakraCost) + " for each attack you slip");
                    Add("Target", "Self");
                    Add("Effect", $"{Pct(Sharingan.EvadeChance(cfg, e))} chance to slip an attack from in front; sees through Hand Motion Confusion; genjutsu hold you {Pct(cfg.SharinganGenjutsuTakenMul)} as long and Kai costs {Pct(cfg.SharinganKaiCostMul)}");
                    Add("Mimicry", "Each jutsu you watch counts as " + N(Sharingan.WitnessSpeed(cfg, e)) + " sightings" + (cfg.SharinganWitnessSecret ? "; Secret jutsu can be learned by watching" : ""));
                    Add("Lasts", "Until switched off or out of chakra; one eye technique at a time");
                    break;
                case ClanJutsu.Shikyaku:
                    Add("Chakra", N(drain) + " per second while moving or fighting");
                    Add("Target", "Self");
                    Add("Effect", $"+{Pct(ClanJutsu.ShikyakuSpeed(cfg, e))} movement speed; bare hands hit for +{N(cfg.ShikyakuClawDamage + cfg.ShikyakuClawPerTier * (float)ProficiencySystem.GetTier(e, a.Code))} (claws); smell everything alive within {N(ClanJutsu.ScentRange(cfg, e))} blocks (amber glow)");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                case ClanJutsu.CalorieControl:
                    Add("Chakra", "None: makes " + N(ClanJutsu.CalorieChakraPerSecond(cfg, e)) + " chakra per second");
                    Add("Satiety", N(ClanJutsu.CalorieSatietyPerChakra(cfg, e)) + " per point of chakra made; stops at " + N(cfg.CalorieMinSatiety) + " satiety");
                    Add("Effect", "Works while your chakra isn't full, even right after fighting or casting (when normal regeneration pauses)");
                    Add("Lasts", "Until switched off");
                    break;
                case ClanJutsu.Shinranshin:
                    Add("Chakra", N(ClanJutsu.ShinranshinCost(cfg, e)) + " per cast (nothing if no one is there)");
                    Add("Range", "The creature or player you look at, up to " + N(ClanJutsu.ShinranshinRange(cfg, e)) + " blocks");
                    Add("Effect", "A creature walks to whatever is nearest to it (never you) and attacks it; a player can't use jutsu and moves very slowly");
                    Add("Lasts", N(ClanJutsu.ShinranshinSeconds(cfg, e)) + " s on creatures, " + N(ClanJutsu.ShinranshinPlayerSeconds(cfg, e)) + " s on players");
                    Add("Cooldown", N(ClanJutsu.ShinranshinCooldown(cfg, e)) + " s");
                    break;
                case ClanJutsu.SaikoDenshin:
                    Add("Chakra", N(ClanJutsu.MindCost(cfg, e)) + " per message");
                    Add("Range", "Any player within " + N(ClanJutsu.MindRange(cfg, e)) + " blocks");
                    Add("Effect", "Opens a window to send them a private message; they can answer with /mind reply for " + N(cfg.SaikoDenshinReplySeconds) + " s. Also /mind <player> <message>");
                    Add("Cooldown", N(ClanJutsu.MindCooldown(cfg, e)) + " s");
                    break;
                case AirSupplyJutsu.Code:
                    Add("Chakra", N(drain) + " per second while you'd be out of breath (underwater or buried)");
                    Add("Target", "Self");
                    Add("Effect", "Never run out of breath, underwater or buried");
                    Add("Lasts", "Until switched off or out of chakra");
                    break;
                default:
                    {
                        VisionMode vision = VisionJutsu.Get(a.Code);
                        if (vision != null)
                        {
                            float nightVision = VisionJutsu.NightVision(cfg, e, vision);
                            Add("Chakra", vision.SensesLife ? (N(drain) + " per second while on") : (N(drain) + " per second while in the dark"));
                            if (vision.SensesLife)
                            {
                                Add("Range", N(VisionJutsu.SenseRange(cfg, e, vision)) + " blocks around you, through walls");
                                Add("Effect", "See creatures' life force (green healthy, red hurt) and players' chakra (brighter blue = more); look at one for exact numbers");
                            }
                            else
                            {
                                Add("Target", "Self");
                            }
                            if (nightVision > 0f)
                            {
                                string label = (vision.SensesLife ? "Also" : "Effect");
                                string visionName;
                                if (vision.Code == VisionJutsu.CatEyes)
                                {
                                    visionName = "Darkvision";
                                }
                                else
                                {
                                    visionName = (vision.SensesLife ? "Slight night vision" : "Low-light vision");
                                }
                                Add(label, visionName + ": darkness looks brighter (" + Pct(nightVision) + " night vision; the night vision device is 80%)");
                            }
                            Add("Lasts", "Until switched off or out of chakra; one vision at a time");
                            break;
                        }
                        if (FuinSeals.Is(a.Code))
                        {
                            FuinjutsuSystem.Describe(lines, cfg, e, a.Code);
                            break;
                        }
                        GenjutsuDef genjutsu = Genjutsu.Get(a.Code);
                        if (genjutsu != null)
                        {
                            DescribeGenjutsu(lines, cfg, e, genjutsu);
                            break;
                        }
                        TaijutsuDef taijutsu = TaijutsuTechniques.Get(a.Code);
                        if (taijutsu != null)
                        {
                            DescribeTaijutsu(lines, cfg, e, taijutsu);
                            break;
                        }
                        BeatdownVariant beatdown = ElementalBeatdown.Get(a.Code);
                        if (beatdown != null)
                        {
                            DescribeBeatdown(lines, cfg, e, beatdown);
                            break;
                        }
                        ClanNinjutsuDef clanNinjutsu = ClanNinjutsu.Get(a.Code);
                        if (clanNinjutsu != null)
                        {
                            ClanNinjutsu.Describe(lines, cfg, e, clanNinjutsu);
                            break;
                        }
                        ElementalJutsuDef elemental = ElementalJutsu.Get(a.Code);
                        if (elemental != null)
                        {
                            DescribeElemental(lines, cfg, e, elemental);
                        }
                        break;
                    }
            }
            // How this jutsu is learned, and its ND20 rank (= unlock level).
            string learnLine = LearnLine(e, a);
            if (learnLine != null) lines.Add(learnLine);
            return string.Join("\n", lines);
            void Add(string heading, string detail)
            {
                if (!string.IsNullOrEmpty(detail))
                {
                    lines.Add(heading + ": " + detail);
                }
            }
        }

        /// <summary>Tooltip lines for a jutsu code, including bolt codes and the passive Chakra Leaping.</summary>
        public static string DescribeJutsu(ShinobiConfig cfg, Entity e, string jutsuCode)
        {
            if (cfg == null || e == null || jutsuCode == null)
            {
                return "";
            }
            if (jutsuCode.StartsWith("bolt-"))
            {
                string nature = jutsuCode.Substring(5);
                if (cfg.Bolts == null || !cfg.Bolts.TryGetValue(nature, out var boltConfig) || boltConfig == null)
                {
                    return "";
                }
                List<string> lines = new List<string>();
                DescribeProjectile(lines, AbilitySystem.BuildBoltStats(e, nature, jutsuCode, boltConfig), 1);
                return string.Join("\n", lines);
            }
            if (jutsuCode == ChakraLeaping.Code)
            {
                float safe = ChakraLeaping.SafeBlocks(cfg, e);
                return $"Safe fall: {N(safe)} blocks. Falls up to {N(safe)} blocks never hurt; longer falls hurt as if they were {N(safe)} blocks shorter.\n" + $"Each mastery rank adds {N(cfg.ChakraLeapingBlocksPerTier)} blocks (Beginner: {N(cfg.ChakraLeapingSafeBlocks)}).\n" + "Chakra: " + N(ChakraLeaping.ChakraPerBlock(cfg, e)) + " per block cushioned (only the part of a fall that would hurt)\nTarget: Self (always on)\n" + $"Leap: double-tap jump and hold. Full leap {N(ChakraSystem.LeapCostFor(cfg, e, 1f))} chakra; height grows with mastery\n" + DescribeBranchLeap(cfg, e) + "Lasts: Passive";
            }
            return Describe(cfg, e, AbilitySystem.Get(jutsuCode));
        }

        private static string DescribeBranchLeap(ShinobiConfig cfg, Entity e)
        {
            if (!cfg.BranchLeapEnabled) return "";
            BranchLeapRules.Reach reach = BranchLeapRules.ReachOf(cfg, e);
            return $"Branch leap: press jump in mid-air while looking at a marked tree limb, hold to keep going, Sneak to drop. Reach {N(reach.Sideways)} blocks, {N(reach.Up)} up, {N(reach.Down)} down. {N(BranchLeapRules.Cost(cfg, e, false))} chakra, {N(BranchLeapRules.Cost(cfg, e, true))} while fighting\n";
        }

        private static void DescribeBeatdown(List<string> lines, ShinobiConfig cfg, Entity e, BeatdownVariant v)
        {
            lines.Add("Chakra: " + N(ElementalBeatdown.Cost(cfg, e, v)) + " per cast");
            lines.Add("Natures: " + ElementalBeatdown.NaturesText(v) + ((v.Bloodline != null) ? (" (" + KekkeiGenkai.NameOf(v.Bloodline) + ")") : ""));
            lines.Add("Area: Cone " + N(ElementalBeatdown.Length(cfg, e, v)) + " blocks long in front of you (as wide at the end as it is long)");
            lines.Add($"Damage: {N(ElementalBeatdown.Damage(cfg, e, v))} {v.Descriptor.ToLowerInvariant()} to everything in the cone ({N(ElementalBeatdown.Dice(cfg, e, v))}d6 in ND20 terms, up to {v.MaxDice}d6 at Master)");
            lines.Add("Cooldown: " + N(ElementalBeatdown.Cooldown(cfg, e, v)) + " s");
        }

        private static void DescribeGenjutsu(List<string> lines, ShinobiConfig cfg, Entity e, GenjutsuDef g)
        {
            if (StarterGenjutsu.Describe(lines, cfg, e, g)) return;
            float creatureSeconds = Genjutsu.Duration(cfg, e, g);
            float playerSeconds = creatureSeconds * cfg.GenjutsuPlayerDurationMul;
            lines.Add("Chakra: " + N(Genjutsu.Cost(cfg, e, g)) + " per cast (nothing if no one is caught)");
            if (g.Area)
            {
                lines.Add("Range: Every creature and player within " + N(Genjutsu.Reach(cfg, e, g)) + " blocks of you");
            }
            else
            {
                lines.Add("Range: The creature or player you look at, up to " + N(Genjutsu.Reach(cfg, e, g)) + " blocks, in sight");
            }
            lines.Add("Type: " + JutsuTags.TypeLine(JutsuCatalog.Get(g.Code)));
            lines.Add(g.Effect switch
            {
                GenjutsuEffect.Terror => "Effect: Frozen with fear: creatures stop moving and attacking; players are rooted and can't use jutsu",
                GenjutsuEffect.Dread => "Effect: Dread: the victim deals " + Pct(cfg.FrightDamageCut) + " less damage",
                _ => "Effect: Blinded: creatures lose track of everyone and wander; players see only darkness",
            });
            if (g.Gaze)
            {
                lines.Add((PerkSystem.GetRank(e, PerkSystem.HiddenGaze) > 0) ? "Gaze: works even on ninjas who look away (Hidden Gaze)" : "Gaze: another ninja must be looking at you to be caught");
            }
            lines.Add($"Lasts: {N(creatureSeconds)} s on creatures, about {N(playerSeconds)} s on players (less vs higher Genjutsu); each hit halves the time left; players can break it with Kai ({N(cfg.GenjutsuReleaseChakraCost)} chakra)");
            lines.Add("Cooldown: " + N(Genjutsu.Cooldown(cfg, e, g)) + " s");
        }

        /// <summary>Lines for a projectile jutsu; <paramref name="count"/> above 1 shows the damage per projectile.</summary>
        static void DescribeProjectile(List<string> lines, BoltStats s, int count)
        {
            lines.Add($"Chakra: {N(s.ChakraCost)} per cast");
            lines.Add($"Range: {N(s.Range)} blocks{(s.Gravity > 0 ? ", arcing" : "")}{(s.Pierce ? ", pierces through enemies" : "")}");
            string dmg = count > 1 ? $"{count} × {N(s.Damage)}" : N(s.Damage);
            lines.Add($"Damage: {dmg}");
            var fx = new List<string>();
            if (s.ChainDamage > 0) fx.Add($"jumps to a second target within {N(s.ChainRange)} blocks for {N(s.ChainDamage)}");
            if (s.SlowAmount >= 1f && s.SlowSeconds > 0) fx.Add($"stuns for {N(s.SlowSeconds)} s");
            else if (s.SlowAmount > 0 && s.SlowSeconds > 0) fx.Add($"slows by {Pct(s.SlowAmount)} for {N(s.SlowSeconds)} s");
            if (s.Knockback >= 1f) fx.Add("strong knockback");
            else if (s.Knockback >= 0.5f) fx.Add("knockback");
            if (s.Ignite) fx.Add("sets the target on fire");
            if (s.Extinguish) fx.Add("puts out fire");
            if (fx.Count > 0) lines.Add("Effect: " + Capital(string.Join(", ", fx)));
            lines.Add("Lasts: Instant");
            lines.Add($"Cooldown: {N(s.Cooldown)} s");
        }

        private static void DescribeElemental(List<string> lines, ShinobiConfig cfg, Entity e, ElementalJutsuDef j)
        {
            if (cfg.ElementalJutsu != null && cfg.ElementalJutsu.TryGetValue(j.Code, out var jutsuConfig) && jutsuConfig != null)
            {
                switch (j.Kind)
                {
                    case ElementalKind.Projectile:
                        {
                            BoltStats stats = AbilitySystem.BuildBoltStats(e, j.Nature, j.Code, jutsuConfig);
                            ElementalJutsuSystem.ApplyRangeBand(e, j, jutsuConfig, stats);
                            DescribeProjectile(lines, stats, 1);
                            lines.Insert(lines.Count - 2, "Target: The creature you aim at (it can dodge)");
                            break;
                        }
                    case ElementalKind.Ray:
                        {
                            BoltStats stats = AbilitySystem.BuildBoltStats(e, j.Nature, j.Code, jutsuConfig);
                            ElementalJutsuSystem.ApplyRangeBand(e, j, jutsuConfig, stats);
                            DescribeProjectile(lines, stats, 1);
                            lines.Insert(lines.Count - 2, "Target: Ray, an instant line that hits the first creature on it");
                            break;
                        }
                    case ElementalKind.Volley:
                        {
                            BoltStats stats = AbilitySystem.BuildBoltStats(e, j.Nature, j.Code, jutsuConfig);
                            ElementalJutsuSystem.ApplyRangeBand(e, j, jutsuConfig, stats);
                            int count = ElementalJutsuSystem.SpreadCount(e, j, stats);
                            DescribeProjectile(lines, stats, count);
                            lines.Insert(lines.Count - 2, $"Target: {count} shots, each at a creature in front of you (they can dodge)");
                            break;
                        }
                    case ElementalKind.Spread:
                        {
                            BoltStats stats = AbilitySystem.BuildBoltStats(e, j.Nature, j.Code, jutsuConfig);
                            int count = ElementalJutsuSystem.SpreadCount(e, j, stats);
                            DescribeProjectile(lines, stats, count);
                            // Goes before the Lasts and Cooldown lines.
                            lines.Insert(lines.Count - 2, $"Spread: fan of {count} over {N(2f * stats.SpreadDegrees)}°");
                            break;
                        }
                    case ElementalKind.Shield:
                        {
                            BoltStats stats = ElementalJutsuSystem.ScaleShield(e, j, jutsuConfig);
                            lines.Add("Chakra: " + N(stats.ChakraCost) + " per cast");
                            lines.Add("Target: Self");
                            lines.Add($"Effect: Blocks {Pct(stats.FirstHitReduction)} of the first hit, then {Pct(stats.DamageReduction)} of damage from attacks");
                            lines.Add("Lasts: " + N(stats.Duration) + " s, no upkeep");
                            lines.Add("Cooldown: " + N(stats.Cooldown) + " s");
                            break;
                        }
                    case ElementalKind.Eruption:
                        {
                            BoltStats stats = AbilitySystem.BuildBoltStats(e, j.Nature, j.Code, jutsuConfig);
                            lines.Add("Chakra: " + N(stats.ChakraCost) + " per cast");
                            lines.Add($"Range: Ground up to {N(stats.Range)} blocks away, {N(stats.Radius)} block blast radius");
                            lines.Add($"Damage: {N(stats.Damage)} to everything in the blast (+{Pct(stats.ProneBonus)} vs slowed or stunned)");
                            if (cfg.EarthSplitSpireSeconds > 0) lines.Add("Leaves: Spires of solid rock around the spot for " + N(cfg.EarthSplitSpireSeconds) + " s");
                            lines.Add("Lasts: Instant");
                            lines.Add("Cooldown: " + N(stats.Cooldown) + " s");
                            break;
                        }
                }
            }
        }

        private static void DescribeTaijutsu(List<string> lines, ShinobiConfig cfg, Entity e, TaijutsuDef t)
        {
            TaijutsuStats stats = TaijutsuSystem.Scaled(cfg, e, t);
            if (stats == null)
            {
                return;
            }
            switch (t.Kind)
            {
                case TaijutsuKind.Stance:
                    {
                        lines.Add((t.Code == TaijutsuTechniques.Shouja) ? ("Chakra: " + N(stats.DrainPerSecond) + " per second while fighting or moving") : ("Chakra: " + N(stats.DrainPerSecond) + " per second while fighting"));
                        if (t.Code == TaijutsuTechniques.Juuken || t.Code == TaijutsuTechniques.JuukenNidan)
                        {
                            lines.Add($"Palms: bare-handed hits deal +{Pct(stats.DamageBonus)}; players lose {N(stats.ChakraDamage)} chakra per hit, creatures slow by {Pct(stats.SlowAmount)} for {N(stats.SlowSeconds)} s. Needs the Byakugan on");
                        }
                        if (stats.SatietyPerSecond > 0f)
                        {
                            lines.Add("Satiety: " + N(stats.SatietyPerSecond) + " per second while fighting");
                        }
                        lines.Add("Target: Self (one stance at a time)");
                        List<string> effects = new List<string>();
                        if (stats.DamageBonus > 0f)
                        {
                            effects.Add("+" + Pct(stats.DamageBonus) + " melee damage");
                        }
                        if (stats.DamageTakenCut > 0f)
                        {
                            effects.Add(Pct(stats.DamageTakenCut) + " less damage from attacks");
                        }
                        if (stats.SpeedBonus != 0f)
                        {
                            effects.Add(((stats.SpeedBonus > 0f) ? "+" : "") + Pct(stats.SpeedBonus) + " movement speed");
                        }
                        if (effects.Count > 0)
                        {
                            lines.Add("Effect: " + Capital(string.Join(", ", effects)));
                        }
                        lines.Add("Lasts: Until switched off or out of chakra");
                        break;
                    }
                case TaijutsuKind.Strike:
                    {
                        lines.Add("Chakra: " + N(stats.ChakraCost) + " per use");
                        if (stats.SatietyCost > 0f)
                        {
                            lines.Add("Satiety: " + N(stats.SatietyCost) + " per use");
                        }
                        string target;
                        if (t.BareHandsOnly)
                        {
                            target = "Target: Your next bare-handed melee hit";
                        }
                        else
                        {
                            target = t.ThrownOnly ? "Target: Your next thrown kunai, shuriken, senbon or fuma hit" : "Target: Your next hit (melee, arrow or thrown weapon)";
                        }
                        lines.Add(target);
                        List<string> damageParts = new List<string>();
                        if (stats.DamageBonus > 0f || stats.Damage > 0f)
                        {
                            damageParts.Add(((stats.DamageBonus > 0f) ? ("+" + Pct(stats.DamageBonus) + " damage") : "") + ((stats.Damage > 0f) ? (((stats.DamageBonus > 0f) ? " and " : "") + "+" + N(stats.Damage) + " damage") : ""));
                        }
                        if (stats.SlowAmount > 0f && stats.SlowSeconds > 0f)
                        {
                            damageParts.Add($"slows by {Pct(stats.SlowAmount)} for {N(stats.SlowSeconds)} s");
                        }
                        if (stats.FollowUpBonus > 0f)
                        {
                            damageParts.Add("your next hit within " + N(stats.FollowUpSeconds) + " s deals +" + Pct(stats.FollowUpBonus));
                        }
                        if (stats.Knockback >= 0.5f)
                        {
                            damageParts.Add("knockback");
                        }
                        if (damageParts.Count > 0)
                        {
                            lines.Add("Damage: " + Capital(string.Join(", ", damageParts)));
                        }
                        lines.Add("Lasts: Readied for " + N(cfg.StrikeReadySeconds) + " s or until you hit");
                        lines.Add("Cooldown: " + N(stats.Cooldown) + " s");
                        break;
                    }
                case TaijutsuKind.Instant:
                    lines.Add("Chakra: " + N(stats.ChakraCost) + " per use");
                    if (stats.SatietyCost > 0f)
                    {
                        lines.Add("Satiety: " + N(stats.SatietyCost) + " per use");
                    }
                    if (t.Code == TaijutsuTechniques.Renken)
                    {
                        int shurikenCount = Math.Min(5, 1 + ProficiencySystem.GetTier(e, t.Code));
                        lines.Add($"Range: A fan of {shurikenCount} shuriken from your inventory, thrown where you look");
                        lines.Add("Damage: Each shuriken's normal thrown damage");
                    }
                    else if (stats.Distance > 0f)
                    {
                        lines.Add("Range: Dash " + N(stats.Distance) + " blocks forward");
                        if (stats.Damage > 0f)
                        {
                            lines.Add("Damage: " + N(stats.Damage) + " to everything in the path" + ((stats.Knockback >= 0.5f) ? ", knockback" : ""));
                        }
                    }
                    else if (t.Code == TaijutsuTechniques.HakkeKuushou)
                    {
                        lines.Add("Range: The target you face, up to " + N(stats.Range) + " blocks");
                        lines.Add($"Damage: {N(stats.Damage)}, strong knockback; players lose {N(stats.ChakraDamage)} chakra");
                    }
                    else if (t.Code == TaijutsuTechniques.Tenkuushou)
                    {
                        lines.Add("Range: The target you face, up to " + N(stats.Range) + " blocks");
                        lines.Add($"Damage: {N(stats.Damage)}, very strong knockback, +{N(stats.SlamDamage)} if it slams into a wall; players lose {N(stats.ChakraDamage)} chakra");
                    }
                    else if (t.Code == TaijutsuTechniques.Kuuhekishou)
                    {
                        lines.Add($"Area: Cone {N(stats.Range)} blocks in front of you");
                        lines.Add($"Damage: {N(stats.Damage)} to everything in the cone, knockback; players lose {N(stats.ChakraDamage)} chakra");
                    }
                    else if (t.Code == TaijutsuTechniques.KeiketsuKyuujo)
                    {
                        lines.Add("Target: Another player you face, within " + N(stats.Range) + " blocks (not yourself)");
                        lines.Add($"Effect: Their chakra comes back {Pct(stats.RegenBonus)} faster while they meditate, for {N(stats.Seconds / 60f)} min");
                    }
                    else if (t.Code == TaijutsuTechniques.IgekiHissatsu)
                    {
                        lines.Add("Range: The target in front of you, within " + N(stats.Range) + " blocks");
                        lines.Add("Chakra and damage: by the target's tenketsu damage (Sixty-Four Palms adds 64, 128 Palms 128; heals after " + N(cfg.TenketsuHealSeconds) + " s)");
                        lines.Add("  0-9: 6 chakra, 7.4 damage that never kills; 10-50: 18, 17.2; 51-99: 21, 22.1; 100-199: 24, 29.4; 200-359: 27, 36.8; 360+: 30, 49. Players also lose chakra from 10 up");
                    }
                    else if (t.Code == TaijutsuTechniques.Soushiken)
                    {
                        lines.Add($"Effect: For {N(stats.Seconds)} s your Gentle Fist palms deal +{Pct(stats.DamageBonus)} and players lose {N(stats.ChakraDamage)} more chakra per palm");
                    }
                    else if (t.Code == TaijutsuTechniques.Rokujuuyon || t.Code == TaijutsuTechniques.Hyakunijuuhachi)
                    {
                        lines.Add("Range: The target in front of you, within " + N(stats.Range) + " blocks");
                        lines.Add($"Damage: {stats.Hits} palms × {N(stats.Damage)}; players lose {N(stats.ChakraDamage)} chakra per palm");
                        lines.Add($"Effect: Players' chakra points close for {N(stats.Seconds)} s (toggles end, no jutsu); creatures are left reeling for {N(stats.Seconds)} s");
                    }
                    else
                    {
                        lines.Add("Range: Everything within " + N(stats.Radius) + " blocks of you");
                        List<string> damageParts = new List<string> { N(stats.Damage) ?? "" };
                        if (stats.SlowAmount > 0f && stats.SlowSeconds > 0f)
                        {
                            damageParts.Add($"slows by {Pct(stats.SlowAmount)} for {N(stats.SlowSeconds)} s");
                        }
                        if (stats.Knockback >= 0.5f)
                        {
                            damageParts.Add("knockback");
                        }
                        lines.Add("Damage: " + string.Join(", ", damageParts));
                        if (t.Code == TaijutsuTechniques.Kaiten)
                        {
                            lines.Add("Effect: Attacks bounce off you for " + N(stats.Seconds) + " s; arrows and thrown weapons fly back, jutsu projectiles break");
                        }
                    }
                    if (t.Requires != null)
                    {
                        lines.Add("Needs: " + ((t.Requires == TaijutsuTechniques.Juuken) ? "a Gentle Fist stance (Jūken or Nidan Dachi)" : (JutsuCatalog.Get(t.Requires)?.Romaji ?? t.Requires)) + " active");
                    }
                    if (JutsuPrereqs.Text(t.Code) is string prereqs)
                    {
                        lines.Add("Requires: " + prereqs);
                    }
                    lines.Add("Lasts: Instant");
                    lines.Add("Cooldown: " + N(stats.Cooldown) + " s");
                    break;
            }
        }

        /// <summary>The "Learn:" line, or null when the entity already knows the jutsu outright.</summary>
        private static string LearnLine(Entity e, NinjaAbility a)
        {
            if (JutsuLearning.KnowsExplicitly(e, a.Code)) return null;
            string skill = SkillSystem.Skills.FirstOrDefault(s => s.Code == a.Skill)?.Name ?? a.Skill;
            string lvl = a.UnlockLevel <= 0 ? "" : $" at {skill} {a.UnlockLevel}";
            string extra = JutsuRanks.RequiresText(a.Code, a.Skill) is string r ? $" (also {r})" : "";
            switch (JutsuRanks.PathOf(a.Code))
            {
                case JutsuPath.Rank1: return a.UnlockLevel <= 0 ? null : $"Learn: known by everyone{lvl}";
                case JutsuPath.OwnNature: return $"Learn: known{lvl} if it is your nature";
                case JutsuPath.Pool: return $"Learn: level-up offer{lvl}{extra}, or a teacher or scroll";
                case JutsuPath.Clan: return $"Learn: clan technique{lvl}{extra}";
                case JutsuPath.Bloodline: return "Learn: comes with the bloodline";
                default: return $"Learn: teacher or scroll{lvl}{extra}";
            }
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
