using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Continuous abilities are toggles that drain chakra while on; temporary ones are single casts.</summary>
    public enum AbilityKind
    {
        Continuous,
        Temporary
    }

    /// <summary>One jutsu or ability a player can put on the jutsu bar, with the skill, level, nature, bloodline, clan and contract it needs.</summary>
    public class NinjaAbility
    {
        public string Code;

        public string Name;

        public string Skill;

        public int UnlockLevel;

        public AbilityKind Kind;

        /// <summary>Jutsu bar slot (1 to 10) the ability starts in.</summary>
        public int DefaultSlot;

        public string Nature;

        public string Bloodline;

        public string Clan;

        public string Contract;
    }

    /// <summary>
    /// The list of all ninja abilities, their unlock rules and chakra costs, the server side of
    /// casting and toggling them, and the client hotkeys (Shift+1 to Shift+0) with hand seals.
    /// </summary>
    public class AbilitySystem : ModSystem
    {
        /// <summary>Watched-attribute tree holding which continuous abilities are switched on.</summary>
        public const string ActiveAttrKey = "shinobiarts:active";

        public const string WaterWalking = "waterwalking";

        public const string TreeClimbing = "treeclimbing";

        /// <summary>
        /// Old single "Elemental Bolt" key (cast the active nature's bolt). Jutsu bar layouts saved
        /// before 0.63.2 use it; every known nature now has its own bolt ability ("bolt-fire", ...).
        /// Kept only so those layouts can be moved over.
        /// </summary>
        public const string LegacyElementalBolt = "elementalbolt";

        /// <summary>
        /// Code of the placeholder bolt of a nature. Saves from before 0.64.0 hold jutsu bar slots and
        /// mastery under these codes; the Elemental Beatdown variants replace them.
        /// </summary>
        public static string BoltAbility(string nature) => ProficiencySystem.Bolt(nature);

        public static bool IsBolt(string code) => code != null && code.StartsWith("bolt-");

        public const string ChakraRunning = "chakrarunning";

        public const string Kawarimi = "kawarimi";

        public const string Henge = "henge";

        public const string Bunshin = "bunshin";

        public static readonly NinjaAbility[] Abilities = new NinjaAbility[6]
        {
            new NinjaAbility
            {
                Code = WaterWalking,
                Name = "Water Walking",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 1
            },
            new NinjaAbility
            {
                Code = TreeClimbing,
                Name = "Tree Climbing",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 2
            },
            new NinjaAbility
            {
                Code = ChakraRunning,
                Name = "Chakra Running",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 5
            },
            new NinjaAbility
            {
                Code = Kawarimi,
                Name = "Kawarimi no Jutsu",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 6
            },
            new NinjaAbility
            {
                Code = Henge,
                Name = "Henge no Jutsu",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 7
            },
            new NinjaAbility
            {
                Code = Bunshin,
                Name = "Bunshin no Jutsu",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 8
            }
        }.Concat(ElementalBeatdown.AbilityEntries()).Concat(ElementalJutsu.AbilityEntries()).Concat(TaijutsuTechniques.AbilityEntries()).Concat(EarthJutsu.AbilityEntries()).Concat(EarthBurrow.AbilityEntries())
            .Concat(VisionJutsu.AbilityEntries())
            .Concat(AirSupplyJutsu.AbilityEntries())
            .Append(SwimmingJutsu.AbilityEntry())
            .Append(ChakraSenseSystem.AbilityEntry())
            .Concat(MedicalJutsu.AbilityEntries())
            .Concat(Genjutsu.AbilityEntries())
            .Concat(DoutaJutsu.AbilityEntries())
            .Concat(HiddenMistJutsu.AbilityEntries())
            .Concat(WindJutsu.AbilityEntries())
            .Concat(WorldJutsu.AbilityEntries())
            .Concat(TerrainJutsu.AbilityEntries())
            .Concat(ShadowPossession.AbilityEntries())
            .Concat(ClanJutsu.AbilityEntries())
            .Concat(ClanNinjutsu.AbilityEntries())
            .Concat(Summoning.AbilityEntries())
            .Concat(FuinSeals.AbilityEntries())
            .Select(JutsuRanks.Apply)   // unlock level = ND20 rank
            .ToArray();

        private static Dictionary<string, NinjaAbility> abilityByCode;

        private ChakraSystem chakra;

        private SkillSystem skills;

        private ProficiencySystem prof;

        private ICoreServerAPI sapi;

        private ICoreClientAPI capi;

        private static ShinobiConfig instanceConfig;

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        private static readonly GlKeys[] SlotKeys = new GlKeys[10]
        {
            GlKeys.Number1,
            GlKeys.Number2,
            GlKeys.Number3,
            GlKeys.Number4,
            GlKeys.Number5,
            GlKeys.Number6,
            GlKeys.Number7,
            GlKeys.Number8,
            GlKeys.Number9,
            GlKeys.Number0
        };


        private SealWeaving weaving;
        ShinobiConfig Config => chakra.Config;
        /// <summary>Ability by code (dictionary lookup; the first entry for a code wins).</summary>
        public static NinjaAbility Get(string code)
        {
            if (code == null) return null;
            if (abilityByCode == null)
            {
                var map = new System.Collections.Generic.Dictionary<string, NinjaAbility>();
                foreach (var a in Abilities) if (a.Code != null) map.TryAdd(a.Code, a);
                abilityByCode = map;
            }
            return abilityByCode.TryGetValue(code, out var ab) ? ab : null;
        }
        /// <summary>The ability whose default slot is <paramref name="slot"/>.</summary>
        public static NinjaAbility InSlot(int slot) => Abilities.FirstOrDefault(a => a.DefaultSlot == slot);

        public static bool IsActive(Entity e, string code)
        {
            return e?.WatchedAttributes.GetTreeAttribute(ActiveAttrKey)?.GetBool(code) == true;
        }

        /// <summary>True when the entity has the nature, bloodline, clan and contract the ability needs (always in test mode).</summary>
        public static bool HasNature(Entity e, NinjaAbility a)
        {
            if (!TestMode.On(e))
            {
                if ((a.Nature == null || NatureSystem.GetKnown(e).Contains(a.Nature)) && KekkeiGenkai.Has(e, a.Bloodline) && ClanHooks.InClan(e, a.Clan))
                {
                    return Summoning.HasContract(e, a.Contract);
                }
                return false;
            }
            return true;
        }

        /// <summary>True when the entity may use the ability: not class-locked, requirements and level met, prerequisites known, and learned.</summary>
        public static bool IsUnlocked(Entity e, NinjaAbility a)
        {
            if (!TestMode.On(e))
            {
                if (!ShinobiClass.IsLocked(e) && HasNature(e, a) && LevelOk(e, a) && JutsuPrereqs.Missing(e, a.Code) == null)
                {
                    return JutsuLearning.Knows(e, a.Code);
                }
                return false;
            }
            return true;
        }

        /// <summary>The skill level gate (rank number), skipped for a jutsu the player has already learned.</summary>
        public static bool LevelOk(Entity e, NinjaAbility a)
        {
            return SkillSystem.GetLevel(e, a.Skill) >= a.UnlockLevel || JutsuLearning.KnowsExplicitly(e, a.Code);
        }

        /// <summary>Player-facing text explaining why the ability is locked.</summary>
        public static string LockReason(Entity e, NinjaAbility a)
        {
            if (ShinobiClass.IsLocked(e))
            {
                return ShinobiClass.LockReason;
            }
            if (!KekkeiGenkai.Has(e, a.Bloodline))
            {
                return "Needs the " + KekkeiGenkai.NameOf(a.Bloodline) + " bloodline (Kekkei Genkai).";
            }
            if (!ClanHooks.InClan(e, a.Clan))
            {
                return "Only members of the " + ClanHooks.NameOf(a.Clan) + " clan can use this.";
            }
            if (!Summoning.HasContract(e, a.Contract))
            {
                return "Needs a signed summoning contract (sign a contract scroll in blood).";
            }
            if (!HasNature(e, a))
            {
                return "Needs the " + (NatureSystem.Get(a.Nature)?.Name ?? a.Nature) + " nature.";
            }
            if (LevelOk(e, a) && JutsuPrereqs.Missing(e, a.Code) is string prereq)
            {
                return prereq;
            }
            string notLearned = JutsuLearning.NotLearnedReason(e, a.Code);
            if (notLearned != null)
            {
                return notLearned;
            }
            return $"Unlocks at {SkillName(a.Skill)} level {a.UnlockLevel}.";
        }

        public override double ExecuteOrder() => 0.07;

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntityElementBolt.ClassName, typeof(EntityElementBolt));
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            instanceConfig = chakra.Config;
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<ToggleAbilityPacket>(OnTogglePacket);
            api.Event.RegisterGameTickListener(OnServerTick, 500);
            api.Event.PlayerJoin += p => ClearActive(p.Entity);
            api.Event.PlayerDeath += (p, src) => ClearActive(p.Entity);
        }

        /// <summary>The entity's active-abilities tree, created when missing.</summary>
        static ITreeAttribute ActiveTree(Entity e)
        {
            var tree = e.WatchedAttributes.GetTreeAttribute(ActiveAttrKey);
            if (tree == null)
            {
                tree = new TreeAttribute();
                e.WatchedAttributes[ActiveAttrKey] = tree;
            }
            return tree;
        }

        /// <summary>Server (admin): switches off every toggle and forgets this player's cooldowns.</summary>
        public void AdminClear(IServerPlayer player)
        {
            ClearActive(player.Entity);
            string prefix = player.PlayerUID + "/";
            foreach (var k in lastCastMs.Keys.Where(k => k.StartsWith(prefix)).ToList()) lastCastMs.Remove(k);
        }

        void ClearActive(Entity e)
        {
            if (e == null) return;
            e.WatchedAttributes[ActiveAttrKey] = new TreeAttribute();
            e.WatchedAttributes.MarkPathDirty(ActiveAttrKey);
        }

        /// <summary>Server: switches a continuous ability off (used by systems that run their own upkeep).</summary>
        public void Deactivate(Entity e, string code) { if (e != null && IsActive(e, code)) SetActive(e, code, false); }

        void SetActive(Entity e, string code, bool on)
        {
            ActiveTree(e).SetBool(code, on);
            e.WatchedAttributes.MarkPathDirty(ActiveAttrKey);
        }

        /// <summary>Server: a jutsu key press from a client. Handles it, then grants cast XP and counts the jutsu as performed.</summary>
        private void OnTogglePacket(IServerPlayer player, ToggleAbilityPacket packet)
        {
            EntityPlayer playerEntity = player?.Entity;
            float current = ChakraSystem.GetCurrent(playerEntity);
            NinjaAbility ability = Get(packet?.Ability);
            bool wasActive = ability != null && playerEntity != null && IsActive(playerEntity, ability.Code);
            // Chakra spent by this cast leaves a trace of this jutsu.
            ChakraSenseSystem.BeginContext(ability?.Code, ability?.Nature ?? JutsuCatalog.Get(ability?.Code ?? "")?.Element);
            try { HandleToggle(player, packet); }
            finally { ChakraSenseSystem.EndContext(); }
            if (ability == null || playerEntity == null || packet.Fizzle)
            {
                return;
            }
            // Casts train their skill by the chakra they spend (Fūinjutsu pays its own cast XP).
            float spentNow = current - ChakraSystem.GetCurrent(playerEntity);
            if (spentNow > 0.001f && Config.CastXpPerChakra > 0f && ability.Skill != SkillSystem.Fuinjutsu)
            {
                skills.AddSkillUse(playerEntity, ability.Skill, spentNow * Config.CastXpPerChakra);
            }
            // The jutsu counts as performed (for learning by use) when a cast spent chakra, or was allowed
            // in test mode, or when this packet switched a toggle on. A cast that spent chakra leaves the
            // block at once; every other path must pass the checks below.
            do
            {
                bool performed;
                if (ability.Kind != AbilityKind.Continuous)
                {
                    if (ChakraSystem.GetCurrent(playerEntity) < current - 0.001f) break;
                    if (!TestMode.On(playerEntity)) return;
                    performed = IsUnlocked(playerEntity, ability);
                }
                else
                {
                    if (wasActive) return;
                    performed = IsActive(playerEntity, ability.Code);
                }
                if (!performed) return;
            }
            while (false);
            sapi.ModLoader.GetModSystem<JutsuLearning>()?.OnJutsuPerformed(player, JutsuCodeFor(ability, playerEntity));
        }

        /// <summary>Server: checks a key press (struggles, locks, seals, descriptor rules) and switches a toggle or casts.</summary>
        private void HandleToggle(IServerPlayer player, ToggleAbilityPacket packet)
        {
            EntityPlayer entity = player.Entity;
            NinjaAbility ability = Get(packet?.Ability);
            if (entity == null || !entity.Alive || ability == null || sapi.ModLoader.GetModSystem<GenjutsuSystem>().TryRelease(player))
            {
                return;
            }
            ShadowPossessionSystem shadowSys = sapi.ModLoader.GetModSystem<ShadowPossessionSystem>();
            if (shadowSys.TryStruggle(player))
            {
                return;
            }
            // Buried by Headhunter: any jutsu key is a struggle too.
            EarthBurrowSystem burrowSys = sapi.ModLoader.GetModSystem<EarthBurrowSystem>();
            if (burrowSys.TryStruggle(player))
            {
                return;
            }
            if (ability.Code == ShadowPossession.Code && shadowSys.IsCasting(entity))
            {
                shadowSys.LetGo(player);
                return;
            }
            if (!IsUnlocked(entity, ability))
            {
                player.SendIngameError("shinobiarts-locked", ability.Name + ": " + LockReason(entity, ability));
                return;
            }
            // Switching a toggle off is always allowed; the checks below only stop casting or switching on.
            bool turningOff = ability.Kind == AbilityKind.Continuous && IsActive(entity, ability.Code);
            if (!turningOff)
            {
                string sealedReason = ClanJutsuSystem.BlockedReason(entity);
                if (sealedReason != null)
                {
                    player.SendIngameError("shinobiarts-sealed", sealedReason);
                    return;
                }
            }
            if (!turningOff)
            {
                string requiredStance = TaijutsuTechniques.Get(ability.Code)?.Requires;
                if (requiredStance != null && TaijutsuTechniques.IsStance(ability.Code) && !IsActive(entity, requiredStance))
                {
                    player.SendIngameError("shinobiarts-requires", ability.Name + " needs " + (JutsuCatalog.Get(requiredStance)?.Romaji ?? requiredStance) + " active first.");
                    return;
                }
            }
            if (!turningOff)
            {
                // Descriptor rules (Armed, Punch, Kick, Grapple).
                string blocked = DescriptorRules.BlockedReason(Config, entity, JutsuCodeFor(ability, entity));
                if (blocked != null)
                {
                    player.SendIngameError("shinobiarts-descriptor", blocked);
                    return;
                }
            }
            if (ability.Code == Henge)
            {
                sapi.ModLoader.GetModSystem<HengeSystem>().ToggleOff(player);
                return;
            }
            string code = JutsuCodeFor(ability, entity);
            JutsuInfo info = JutsuCatalog.Get(code);
            bool switchingOff = ability.Kind == AbilityKind.Continuous && IsActive(entity, ability.Code);
            if (info != null && info.NeedsSeals && !switchingOff && !TestMode.On(entity) && ProficiencySystem.GetTier(entity, code) < JutsuMods.AutoSealTier(Config, entity))
            {
                if (packet.Fizzle)
                {
                    chakra.Spend(entity, CostOf(entity, ability) * Config.FizzleCostShare, 0f);
                    return;
                }
                if (!packet.Woven)
                {
                    player.SendIngameError("shinobiarts-seals", "Form the hand seals for " + info.DisplayName + " first.");
                    return;
                }
            }
            if (ability.Kind == AbilityKind.Continuous)
            {
                bool turningOn = !IsActive(entity, ability.Code);
                if (turningOn && ChakraSystem.GetCurrent(entity) < DrainPerSecond(entity, ability) * 0.5f)
                {
                    player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                    return;
                }
                // Underground Displacement: sink in when switched on, come up when switched off.
                if (ability.Code == EarthBurrow.Burrow)
                {
                    if (turningOn && !burrowSys.TryStart(player)) return;
                    if (!turningOn && !burrowSys.TrySurface(player)) return;
                }
                SetActive(entity, ability.Code, turningOn);
                if (turningOn)
                {
                    // Only one [Armor] technique at a time.
                    foreach (string armor in DescriptorRules.ArmorToEnd(entity, ability.Code))
                    {
                        SetActive(entity, armor, on: false);
                    }
                }
                if (turningOn && TaijutsuTechniques.IsStance(ability.Code))
                {
                    foreach (TaijutsuDef stance in TaijutsuTechniques.Stances)
                    {
                        if (stance.Code != ability.Code && IsActive(entity, stance.Code))
                        {
                            SetActive(entity, stance.Code, on: false);
                        }
                    }
                }
                if (!turningOn || !VisionJutsu.Is(ability.Code))
                {
                    return;
                }
                VisionMode[] modes = VisionJutsu.Modes;
                foreach (VisionMode mode in modes)
                {
                    if (mode.Code != ability.Code && IsActive(entity, mode.Code))
                    {
                        SetActive(entity, mode.Code, on: false);
                    }
                }
            }
            else
            {
                CastTemporary(player, ability, packet);
            }
        }

        /// <summary>Server: casts a single-use jutsu by handing it to the system that owns it.</summary>
        private void CastTemporary(IServerPlayer player, NinjaAbility ability, ToggleAbilityPacket packet)
        {
            EntityPlayer e = player.Entity;
            long elapsedMilliseconds = sapi.World.ElapsedMilliseconds;
            string cooldownKey = player.PlayerUID + "/" + ability.Code;
            if (ability.Code == Kawarimi || ability.Code == Bunshin)
            {
                float cooldownSeconds = ((ability.Code == Kawarimi) ? Config.KawarimiCooldown : Config.BunshinCooldown) * JutsuMods.CooldownMul(e, ability.Code);
                if (!TestMode.On(e) && lastCastMs.TryGetValue(cooldownKey, out var lastCastAt) && (float)(elapsedMilliseconds - lastCastAt) < cooldownSeconds * 1000f)
                {
                    return;
                }
                if (!chakra.TrySpendExact(e, CostOf(e, ability), Config.BoltChakraGrowth))
                {
                    player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                    return;
                }
                lastCastMs[cooldownKey] = elapsedMilliseconds;
                JutsuCooldowns.Start(player, ability.Code, cooldownSeconds);
                AcademyJutsuSystem academy = sapi.ModLoader.GetModSystem<AcademyJutsuSystem>();
                if (ability.Code == Kawarimi)
                {
                    academy.PrimeSubstitution(player);
                }
                else
                {
                    academy.SummonClones(player);
                }
                prof.Add(e, ability.Code, Config.ProficiencyPerBoltCast);
                skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltCastXp);
                return;
            }
            if (ability.Code == TerrainJutsu.EarthWall || ability.Code == TerrainJutsu.WaterWave)
            {
                TerrainJutsuSystem terrain = sapi.ModLoader.GetModSystem<TerrainJutsuSystem>();
                if (ability.Code == TerrainJutsu.EarthWall)
                {
                    terrain.CastEarthWall(player);
                }
                else
                {
                    terrain.CastWaterWave(player);
                }
                return;
            }
            if (WindJutsu.Is(ability.Code))
            {
                WindJutsuSystem wind = sapi.ModLoader.GetModSystem<WindJutsuSystem>();
                if (ability.Code == WindJutsu.Kamaitachi)
                {
                    wind.CastKamaitachi(player, packet);
                }
                else if (ability.Code == WindJutsu.DaiTatsumaki)
                {
                    wind.CastTornado(player, packet);
                }
                else
                {
                    wind.CastIchijin(player, packet);
                }
                return;
            }
            if (ability.Code == WorldJutsu.Kaikon)
            {
                sapi.ModLoader.GetModSystem<WorldJutsuSystem>().CastKaikon(player);
                return;
            }
            if (ability.Code == EarthBurrow.Headhunter)
            {
                sapi.ModLoader.GetModSystem<EarthBurrowSystem>().CastHeadhunter(player);
                return;
            }
            if (ability.Code == ShadowPossession.Code)
            {
                sapi.ModLoader.GetModSystem<ShadowPossessionSystem>().Cast(player, packet);
                return;
            }
            if (ability.Code == Summoning.Code)
            {
                sapi.ModLoader.GetModSystem<SummoningSystem>().Cast(player, packet);
                return;
            }
            if (FuinSeals.Is(ability.Code))
            {
                sapi.ModLoader.GetModSystem<FuinjutsuSystem>().Cast(player, ability.Code, packet);
                return;
            }
            if (ability.Code == HiddenMistJutsu.Code)
            {
                sapi.ModLoader.GetModSystem<HiddenMistSystem>().Cast(player);
                return;
            }
            if (ability.Code == DoutaJutsu.Code)
            {
                sapi.ModLoader.GetModSystem<DoutaSystem>().Cast(player);
                return;
            }
            if (ClanJutsu.Is(ability.Code))
            {
                sapi.ModLoader.GetModSystem<ClanJutsuSystem>().Cast(player, ability.Code, packet);
                return;
            }
            GenjutsuDef genjutsu = Genjutsu.Get(ability.Code);
            if (genjutsu != null)
            {
                sapi.ModLoader.GetModSystem<GenjutsuSystem>().Cast(player, genjutsu, packet);
                return;
            }
            TaijutsuDef taijutsu = TaijutsuTechniques.Get(ability.Code);
            if (taijutsu != null)
            {
                sapi.ModLoader.GetModSystem<TaijutsuSystem>().Use(player, taijutsu, packet);
                return;
            }
            BeatdownVariant beatdown = ElementalBeatdown.Get(ability.Code);
            if (beatdown != null)
            {
                sapi.ModLoader.GetModSystem<ElementalBeatdownSystem>().Cast(player, beatdown, packet);
                return;
            }
            ClanNinjutsuDef clanNinjutsu = ClanNinjutsu.Get(ability.Code);
            if (clanNinjutsu != null)
            {
                sapi.ModLoader.GetModSystem<ClanNinjutsuSystem>().Cast(player, clanNinjutsu, packet);
                return;
            }
            ElementalJutsuDef elemental = ElementalJutsu.Get(ability.Code);
            if (elemental != null)
            {
                sapi.ModLoader.GetModSystem<ElementalJutsuSystem>().Cast(player, elemental, packet);
            }
            else
            {
                // Nature bolt (bolt-fire, ...): a projectile of the ability's nature.
                if (!IsBolt(ability.Code))
                {
                    return;
                }
                string active = ability.Nature;
                if (active == null)
                {
                    player.SendIngameError("shinobiarts-nonature", "Choose your chakra nature first.");
                }
                else
                {
                    if (!Config.Bolts.TryGetValue(active, out var boltConfig) || boltConfig == null)
                    {
                        return;
                    }
                    string jutsu = ProficiencySystem.Bolt(active);
                    BoltStats stats = BuildBoltStats(e, active, jutsu, boltConfig);
                    cooldownKey = cooldownKey + "/" + active;
                    if (!TestMode.On(e) && lastCastMs.TryGetValue(cooldownKey, out var lastBoltAt) && (float)(elapsedMilliseconds - lastBoltAt) < stats.Cooldown * 1000f)
                    {
                        return;
                    }
                    if (!chakra.TrySpendExact(e, stats.ChakraCost, Config.BoltChakraGrowth))
                    {
                        player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                        return;
                    }
                    lastCastMs[cooldownKey] = elapsedMilliseconds;
                    JutsuCooldowns.Start(player, ability.Code, stats.Cooldown);
                    Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
                    if (dir.Length() < 0.5)
                    {
                        dir = e.Pos.GetViewVector().ToVec3d();
                    }
                    dir.Normalize();
                    Vec3d spawnPos = e.Pos.XYZ.Add(e.LocalEyePos).Add(dir * 0.8);
                    EntityProperties entityType = sapi.World.GetEntityType(new AssetLocation(ChakraSystem.ChannelName, "elementbolt"));
                    if (entityType == null)
                    {
                        sapi.Logger.Error("[shinobiarts] elementbolt entity type missing");
                        return;
                    }
                    EntityElementBolt bolt = (EntityElementBolt)sapi.World.ClassRegistry.CreateEntity(entityType);
                    bolt.Element = active;
                    bolt.Caster = e;
                    bolt.Tuning = stats;
                    bolt.PvpAdvantageBonus = Config.PvpAdvantageBonus * ((PerkSystem.GetRank(e, PerkSystem.ElementalHarmony) > 0) ? 2f : 1f);
                    bolt.Velocity = dir * stats.Speed;
                    bolt.OnHitEntity = (Entity _) =>
                    {
                        skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                        prof.Add(e, jutsu, Config.ProficiencyPerBoltHit);
                    };
                    bolt.Pos.SetPos(spawnPos);
                    bolt.Pos.Motion.Set(bolt.Velocity.X / 60.0, bolt.Velocity.Y / 60.0, bolt.Velocity.Z / 60.0);
                    sapi.World.SpawnEntity(bolt);
                    string sound = ((active == NatureSystem.Fire) ? "sounds/torch-ignite" : "sounds/effect/swoosh");
                    sapi.World.PlaySoundAt(new AssetLocation("game", sound), spawnPos.X, spawnPos.Y, spawnPos.Z, null, randomizePitch: true, 16f);
                    skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltCastXp);
                    prof.Add(e, jutsu, Config.ProficiencyPerBoltCast);
                }
            }
        }
        /// <summary>
        /// A projectile jutsu's tuning after proficiency (stronger, faster, cheaper, quicker to
        /// recast) and Ninjutsu perks (general tree, then the element's subtree).
        /// </summary>
        public static BoltStats BuildBoltStats(Entity e, string element, string jutsu, BoltStats baseStats)
        {
            float power = ProficiencySystem.Power(e, jutsu);
            var stats = baseStats.Clone();
            stats.Damage *= power;
            stats.ChainDamage *= power;
            stats.Speed *= 0.5f + 0.5f * power;
            stats.Cooldown *= Math.Max(0.2f, 2f - power);
            stats.ChakraCost *= ProficiencySystem.CostMul(e, jutsu) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

            int Rank(string perk) => PerkSystem.GetRank(e, perk);
            // Swift Seals, Long Reach, Chakra Density and the nature's Power perk.
            stats.Cooldown *= JutsuMods.CooldownMul(e, jutsu);
            stats.Range *= JutsuMods.ReachMul(e, jutsu);
            float dmgBonus = JutsuMods.DamageMul(e, jutsu, element);
            stats.Damage *= dmgBonus;
            stats.ChainDamage *= dmgBonus;
            int special = Rank(PerkSystem.ElementSpecial(element));
            switch (element)
            {
                case NatureSystem.Fire: stats.Speed *= 1f + 0.15f * special; break;
                case NatureSystem.Water: stats.Knockback *= 1f + 0.30f * special; break;
                case NatureSystem.Earth: stats.SlowSeconds += 0.5f * special; break;
                case NatureSystem.Wind: stats.Range *= 1f + 0.25f * special; break;
                case NatureSystem.Lightning: stats.ChainRange += 3f * special; stats.ChainDamage *= 1f + 0.25f * special; break;
            }
            return stats;
        }

        private float DrainPerSecond(Entity e, NinjaAbility a)
        {
            return DrainPerSecond(Config, e, a);
        }

        /// <summary>Chakra per second a continuous ability costs while in use.</summary>
        public static float DrainPerSecond(ShinobiConfig Config, Entity e, NinjaAbility a)
        {
            string code = a.Code;
            switch (code)
            {
                case WaterWalking:
                    if (PerkSystem.InnateControlHolds(e)) return 0f;
                    return Config.WaterWalkingChakraPerSecond * ProficiencySystem.CostMul(e, WaterWalking) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl);
                case TreeClimbing:
                    if (PerkSystem.InnateControlHolds(e)) return 0f;
                    return Config.TreeClimbingChakraPerSecond * ProficiencySystem.CostMul(e, TreeClimbing) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl);
                case ChakraRunning:
                    return Config.ChakraRunningChakraPerSecond * ProficiencySystem.CostMul(e, ChakraRunning) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl); // Control Efficiency covers running
                case WorldJutsu.Tsuufuuka:
                    return WorldJutsu.FlameDrain(Config, e);
                default:
                    if (!TaijutsuTechniques.IsStance(a.Code))
                    {
                        if (!(code == EarthJutsu.OreSense))
                        {
                            if (code == EarthBurrow.Burrow)
                            {
                                return EarthBurrow.Drain(Config, e);
                            }
                            if (code == EarthJutsu.StoneMining)
                            {
                                return Config.StoneMiningChakraPerSecond * ProficiencySystem.CostMul(e, EarthJutsu.StoneMining) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
                            }
                            if (!VisionJutsu.Is(a.Code))
                            {
                                switch (code)
                                {
                                    case AirSupplyJutsu.Code:
                                        return AirSupplyJutsu.DrainPerSecond(Config, e);
                                    case SwimmingJutsu.Code:
                                        return SwimmingJutsu.DrainPerSecond(Config, e);
                                    case ChakraSenseSystem.SenseCode:
                                        return ChakraSenseSystem.DrainPerSecond(Config, e);
                                    case MedicalJutsu.MysticalPalm:
                                        return MedicalJutsu.DrainPerSecond(Config, e);
                                    default:
                                        if (ClanJutsu.Is(a.Code))
                                        {
                                            return ClanJutsu.DrainPerSecond(Config, e, a.Code);
                                        }
                                        return 0f;
                                }
                            }
                            return VisionJutsu.DrainPerSecond(Config, e, a.Code);
                        }
                        return Config.OreSenseChakraPerSecond * ProficiencySystem.CostMul(e, EarthJutsu.OreSense) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
                    }
                    return TaijutsuSystem.StanceDrain(Config, e, a.Code);
            }
        }

        /// <summary>Skill XP per second a continuous ability gives while in use.</summary>
        private float XpPerSecond(NinjaAbility a)
        {
            string code = a.Code;
            switch (code)
            {
                case WaterWalking:
                    return Config.WaterWalkingXpPerSecond;
                case TreeClimbing:
                    return Config.TreeClimbingXpPerSecond;
                case ChakraRunning:
                    return Config.ChakraRunningXpPerSecond;
                case WorldJutsu.Tsuufuuka:
                    return Config.TsuufuukaXpPerSecond;
                default:
                    if (!TaijutsuTechniques.IsStance(a.Code))
                    {
                        if (!(code == EarthJutsu.OreSense))
                        {
                            if (code == EarthBurrow.Burrow)
                            {
                                return Config.BurrowXpPerSecond;
                            }
                            if (code == EarthJutsu.StoneMining)
                            {
                                return Config.StoneMiningXpPerSecond;
                            }
                            if (!VisionJutsu.Is(a.Code))
                            {
                                if (!(code == AirSupplyJutsu.Code))
                                {
                                    if (code == SwimmingJutsu.Code)
                                    {
                                        return Config.ChakraSwimXpPerSecond;
                                    }
                                    if (code == ChakraSenseSystem.SenseCode)
                                    {
                                        return Config.SenseChakraXpPerSecond;
                                    }
                                    if (ClanJutsu.Is(a.Code))
                                    {
                                        return ClanJutsu.XpPerSecond(Config, a.Code);
                                    }
                                    return 0f;
                                }
                                return Config.AirSupplyXpPerSecond;
                            }
                            return VisionJutsu.XpPerSecond(Config, a.Code);
                        }
                        return Config.OreSenseXpPerSecond;
                    }
                    return Config.StanceXpPerSecond;
            }
        }

        /// <summary>Server, twice a second: charges chakra (and satiety for stances) for every toggle in use, and grants its XP and proficiency.</summary>
        private void OnServerTick(float dt)
        {
            IPlayer[] players = sapi.World.AllOnlinePlayers;
            foreach (IPlayer player in players)
            {
                EntityPlayer entity = player.Entity;
                if (entity == null)
                {
                    continue;
                }
                UpdateRunSpeed(entity);
                NinjaAbility[] abilities = Abilities;
                foreach (NinjaAbility ability in abilities)
                {
                    if (ability.Kind != AbilityKind.Continuous || !IsActive(entity, ability.Code) || MedicalJutsu.Is(ability.Code) || (entity.Alive && !InUse(entity, ability.Code)))
                    {
                        continue;
                    }
                    float amount = DrainPerSecond(entity, ability) * dt;
                    bool paid;
                    ChakraSenseSystem.BeginContext(ability.Code, ability.Nature ?? JutsuCatalog.Get(ability.Code)?.Element, DrainPerSecond(entity, ability));
                    try { paid = entity.Alive && chakra.TrySpendExact(entity, amount, Config.ContinuousChakraGrowthPerSecond * dt); }
                    finally { ChakraSenseSystem.EndContext(); }
                    if (!paid)
                    {
                        SetActive(entity, ability.Code, on: false);
                        (player as IServerPlayer)?.SendIngameError("shinobiarts-nochakra", "Out of chakra. " + ability.Name + " ended.");
                        continue;
                    }
                    float satietyCost = (TaijutsuTechniques.IsStance(ability.Code) ? (TaijutsuSystem.StanceSatietyDrain(Config, entity, ability.Code) * dt) : 0f);
                    if (satietyCost > 0f && !SatietyCost.TrySpend(entity, satietyCost))
                    {
                        SetActive(entity, ability.Code, on: false);
                        (player as IServerPlayer)?.SendIngameError("shinobiarts-hungry", "Too hungry. " + ability.Name + " ended.");
                    }
                    else
                    {
                        skills.AddSkillUse(entity, ability.Skill, XpPerSecond(ability) * dt);
                        prof.Add(entity, ability.Code, Config.ProficiencyPerActiveSecond * dt);
                    }
                }
            }
        }

        /// <summary>True while a switched-on toggle is actually doing something, so it costs chakra.</summary>
        public static bool InUse(EntityPlayer e, string code)
        {
            switch (code)
            {
                case SwimmingJutsu.Code:
                    return SwimmingJutsu.InWater(e);
                case AirSupplyJutsu.Code:
                    return AirSupplySystem.NeedsAir(e);
                case TaijutsuTechniques.YaseiKuma:
                case TaijutsuTechniques.Juuken:
                case TaijutsuTechniques.JuukenNidan:
                case TaijutsuTechniques.Baika:
                    return TaijutsuSystem.InCombat(e);
                case ClanJutsu.Shikyaku:
                    if (!TaijutsuSystem.InCombat(e))
                    {
                        return ToggleUseSystem.Reported(e, code);
                    }
                    return true;
                case ClanJutsu.CalorieControl:
                    return ClanJutsu.CalorieInUse(instanceConfig, e);
                case Sharingan.Code:
                    return true;
                case TaijutsuTechniques.Shouja:
                    if (!TaijutsuSystem.InCombat(e))
                    {
                        return ToggleUseSystem.Reported(e, code);
                    }
                    return true;
                case VisionJutsu.Byakugan:
                    return true;
                case ChakraSenseSystem.SenseCode:
                    return true;
                case WorldJutsu.Tsuufuuka:
                    return true;
                case EarthBurrow.Burrow:
                    return EarthBurrowSystem.InUse(e);
                case ChakraRunning:
                    return ChakraRunningPatch.Sprinting(e);
                default:
                    return ToggleUseSystem.Reported(e, code);
            }
        }

        /// <summary>Clears any leftover "shinobiarts-run" walk-speed modifier; chakra running speed is applied by <see cref="ChakraRunningPatch"/>.</summary>
        private void UpdateRunSpeed(EntityPlayer e)
        {
            EntityFloatStats walkSpeed = e.Stats.Find("walkspeed");
            if (walkSpeed != null && walkSpeed.ValuesByKey.ContainsKey("shinobiarts-run"))
            {
                e.Stats.Remove("walkspeed", "shinobiarts-run");
            }
        }

        /// <summary>The jutsu code an ability trains and is catalogued under (the ability code itself).</summary>
        public static string JutsuCodeFor(NinjaAbility a, Entity e)
        {
            return a.Code;
        }

        /// <summary>Chakra cost of one cast; for toggles, four seconds of drain.</summary>
        private float CostOf(Entity e, NinjaAbility a)
        {
            float branchCostMul = PerkSystem.BranchCostMul(e, a.Skill);
            BeatdownVariant beatdown = ElementalBeatdown.Get(a.Code);
            if (beatdown != null)
            {
                return ElementalBeatdown.Cost(Config, e, beatdown);
            }
            ClanNinjutsuDef clanNinjutsu = ClanNinjutsu.Get(a.Code);
            if (clanNinjutsu != null)
            {
                return ClanNinjutsu.Cost(Config, e, clanNinjutsu);
            }
            if (IsBolt(a.Code))
            {
                if (a.Nature == null || !Config.Bolts.TryGetValue(a.Nature, out var bolt) || bolt == null)
                {
                    return 0f;
                }
                return bolt.ChakraCost * ProficiencySystem.CostMul(e, a.Code) * branchCostMul;
            }
            switch (a.Code)
            {
                case Kawarimi:
                    return Config.KawarimiChakraCost * ProficiencySystem.CostMul(e, Kawarimi) * branchCostMul;
                case Bunshin:
                    {
                        int cloneCount = sapi.ModLoader.GetModSystem<AcademyJutsuSystem>().CloneCountFor(e);
                        return Config.BunshinChakraPerClone * cloneCount * ProficiencySystem.CostMul(e, Bunshin) * branchCostMul;
                    }
                case MedicalJutsu.MysticalPalm:
                case EarthJutsu.StoneMining:
                case EarthBurrow.Burrow:
                case AirSupplyJutsu.Code:
                case SwimmingJutsu.Code:
                case EarthJutsu.OreSense:
                case ChakraSenseSystem.SenseCode:
                case WorldJutsu.Tsuufuuka:
                    return DrainPerSecond(e, a) * 4f;
                case WorldJutsu.Kaikon:
                    return WorldJutsu.TillCost(Config, e);
                case HiddenMistJutsu.Code:
                    return HiddenMistJutsu.Cost(Config, e);
                case ClanJutsu.Shikyaku:
                case ClanJutsu.SaikoDenshin:
                case ClanJutsu.CalorieControl:
                case ClanJutsu.Shinranshin:
                    return ClanJutsu.CastCost(Config, e, a.Code);
                case ShadowPossession.Code:
                    return ShadowPossession.Cost(Config, e);
                case EarthBurrow.Headhunter:
                    return EarthBurrow.Cost(Config, e);
                case Summoning.Code:
                    return Summoning.Cost(Config, e, Summoning.MaxSize(Config, e));
                case FuinSeals.LockSeal:
                case FuinSeals.LockRelease:
                case FuinSeals.FlowingWater:
                case FuinSeals.EnergyAnchor:
                case FuinSeals.StorageSeal:
                case FuinSeals.Strengthening:
                case FuinSeals.ElementalSeal:
                case FuinSeals.Cancellation:
                case FuinSeals.MessageCarrier:
                    return FuinjutsuSystem.Cost(Config, e, a.Code);
                case WindJutsu.Ichijin:
                case WindJutsu.Kamaitachi:
                case WindJutsu.DaiTatsumaki:
                    return WindJutsu.Cost(Config, e, a.Code);
                case TerrainJutsu.EarthWall:
                case TerrainJutsu.WaterWave:
                    return TerrainJutsu.Cost(Config, e, a.Code);
                default:
                    {
                        if (VisionJutsu.Is(a.Code))
                        {
                            return DrainPerSecond(e, a) * 4f;
                        }
                        GenjutsuDef genjutsu = Genjutsu.Get(a.Code);
                        if (genjutsu != null)
                        {
                            return Genjutsu.Cost(Config, e, genjutsu);
                        }
                        ElementalJutsuDef elemental = ElementalJutsu.Get(a.Code);
                        if (elemental == null)
                        {
                            return 0f;
                        }
                        return sapi.ModLoader.GetModSystem<ElementalJutsuSystem>().CostOf(e, elemental);
                    }
            }
        }

        static string SkillName(string code) => SkillSystem.Skills.FirstOrDefault(s => s.Code == code)?.Name ?? code;

        /// <summary>Key label for a jutsu bar slot, e.g. "Shift+3".</summary>
        public static string SlotKeyLabel(int slot) => "Shift+" + (slot == 10 ? "0" : slot.ToString());

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            for (int i = 0; i < SlotKeys.Length; i++)
            {
                int slot = i + 1;
                string hotkeyCode = "shinobiarts-slot" + slot;
                api.Input.RegisterHotKey(hotkeyCode, "Ninja ability " + slot, SlotKeys[i], HotkeyType.CharacterControls, altPressed: false, ctrlPressed: false, shiftPressed: true);
                api.Input.SetHotKeyHandler(hotkeyCode, (KeyCombination _) => OnSlotKey(slot));
            }
            weaving = new SealWeaving(api, Config);
            CastingApi.ResetEvents(); // drop listeners left over from a previous world
        }

        /// <summary>Client: a jutsu bar key.</summary>
        private bool OnSlotKey(int slot)
        {
            NinjaAbility ability = JutsuLoadout.InSlot(slot);
            if (ability == null)
            {
                capi.TriggerIngameError(this, "shinobiarts-empty", "No ninja ability on " + SlotKeyLabel(slot) + " yet.");
                return true;
            }
            ClientTryStart(ability);
            return true;
        }

        /// <summary>The client's hand-seal weave (null on the server).</summary>
        internal SealWeaving Weaving => weaving;

        /// <summary>
        /// Client: Kai. While caught in a genjutsu, any jutsu request is taken by the server as an
        /// attempt to break it, so one is sent with a basic ability's code.
        /// </summary>
        internal bool ClientBreakGenjutsu()
        {
            if (capi?.World.Player?.Entity == null || !Genjutsu.IsCaught(capi.World.Player.Entity)) return false;
            chakra.ClientSendToggle(Kawarimi);
            return true;
        }

        /// <summary>
        /// Client: what a jutsu bar key does for an ability. Starts the hand-seal weave when seals are
        /// needed (or forms them at once from the auto-seal tier), otherwise sends the toggle. Returns
        /// false only when a weave is already running.
        /// </summary>
        internal bool ClientTryStart(NinjaAbility ability)
        {
            if (weaving.Active)
            {
                return false;
            }
            if (Genjutsu.IsCaught(capi.World.Player.Entity))
            {
                chakra.ClientSendToggle(ability.Code);
                return true;
            }
            if (ShadowPossession.IsHeld(capi.World.Player.Entity) || EarthBurrow.IsBuried(capi.World.Player.Entity) || (ability.Code == ShadowPossession.Code && ShadowPossession.IsOut(capi.World.Player.Entity)))
            {
                chakra.ClientSendToggle(ability.Code);
                return true;
            }
            HengeSystem henge = capi.ModLoader.GetModSystem<HengeSystem>();
            if (ability.Code == Henge && HengeSystem.IsDisguised(capi.World.Player.Entity))
            {
                chakra.ClientSendToggle(Henge);
                return true;
            }
            EntityPlayer entity = capi.World.Player.Entity;
            string code = JutsuCodeFor(ability, entity);
            JutsuInfo info = JutsuCatalog.Get(code);
            int tier = ProficiencySystem.GetTier(entity, code);
            bool alreadyOn = ability.Kind == AbilityKind.Continuous && IsActive(entity, ability.Code);
            if (info != null && info.NeedsSeals && !alreadyOn && IsUnlocked(entity, ability) && !TestMode.On(entity) && tier < JutsuMods.AutoSealTier(Config, entity))
            {
                weaving.Begin(info, tier, () =>
                {
                    if (ability.Code == Henge)
                    {
                        henge.ClientChoose();
                    }
                    else
                    {
                        chakra.ClientSendToggle(ability.Code, woven: true);
                    }
                }, () =>
                {
                    chakra.ClientSendToggle(ability.Code, woven: false, fizzle: true);
                });
                return true;
            }
            if (info != null && info.NeedsSeals && !alreadyOn && IsUnlocked(entity, ability))
            {
                capi.ModLoader.GetModSystem<NinjaAnimations>()?.PlayFastSeals(info.Seals.Length);
                capi.ModLoader.GetModSystem<SealDisplay>()?.Report(info.Code, info.Seals, info.Seals.Length, 1);
                if (info.Seals.Length > 0) SealWeaving.PlaySealSound(capi);
            }
            if (ability.Code == Henge)
            {
                henge.ClientChoose();
                return true;
            }
            if (ability.Code == ClanJutsu.SaikoDenshin)
            {
                if (IsUnlocked(entity, ability))
                {
                    capi.ModLoader.GetModSystem<ClanJutsuSystem>()?.OpenMindDialog();
                }
                else
                {
                    capi.TriggerIngameError(this, "shinobiarts-locked", ability.Name + ": " + LockReason(entity, ability));
                }
                return true;
            }
            chakra.ClientSendToggle(ability.Code, info?.NeedsSeals ?? false);
            return true;
        }
    }
}
