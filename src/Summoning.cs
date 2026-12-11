using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Summoning Technique (Kuchiyose no Jutsu): the contract animals and sizes, the player's contract attribute, and
    /// the mastery-scaled numbers. The summon itself is <see cref="EntitySummon"/>, cast by <see cref="SummoningSystem"/>.
    /// </summary>
    public static class Summoning
    {
        public const string Code = "kuchiyose";

        /// <summary>Watched attribute on the player holding the animal code of the signed contract.</summary>
        public const string ContractAttr = "shinobiarts:contract";

        /// <summary>Ability contract requirement that any signed contract satisfies.</summary>
        public const string AnyContract = "any";

        public const string Snake = "snake";

        /// <summary>Contract animals; only those marked Ready have summon entities in the game.</summary>
        public static readonly (string Code, string Name, string Clan, bool Ready)[] Animals = new (string, string, string, bool)[3]
        {
            (Snake, "Snake", "the snakes of Ryūchi Cave", true),
            ("toad", "Toad", "the toads of Mount Myōboku", false),
            ("slug", "Slug", "the slugs of Shikkotsu Forest", false)
        };

        /// <summary>Summon sizes from smallest to largest; the index is used to step down when chakra is short.</summary>
        public static readonly string[] Sizes = new string[3] { "small", "medium", "large" };

        /// <summary>Display name of a contract animal, or the code itself when it is unknown.</summary>
        public static string NameOf(string animal)
        {
            return Animals.FirstOrDefault(((string Code, string Name, string Clan, bool Ready) a) => a.Code == animal).Name ?? animal;
        }

        /// <summary>Jutsu catalog entry for Summoning.</summary>
        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Code,
                English = "Summoning Technique",
                Romaji = "Kuchiyose no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Fuinjutsu,
                NeedsSeals = true
            };
        }

        /// <summary>Ability definition for Summoning; it needs a signed contract instead of a skill level.</summary>
        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Code,
                Name = "Summoning",
                Skill = SkillSystem.Fuinjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Contract = AnyContract
            };
        }

        /// <summary>Text shown in the handbook for what mastery improves, or null for other codes.</summary>
        public static string Improves(string code)
        {
            if (!(code == Code))
            {
                return null;
            }
            return "bigger summons (medium at Apprentice, large at Expert), they stay longer, shorter cooldown, cheaper; seals become automatic at Adept";
        }

        /// <summary>The animal code of the entity's signed contract, or null when it has none.</summary>
        public static string GetContract(Entity e)
        {
            string contract = e?.WatchedAttributes.GetString(ContractAttr);
            if (!string.IsNullOrEmpty(contract))
            {
                return contract;
            }
            return null;
        }

        /// <summary>
        /// True when the entity meets an ability's contract requirement: no requirement, test mode, any contract for
        /// <see cref="AnyContract"/>, or else the exact animal.
        /// </summary>
        public static bool HasContract(Entity e, string needed)
        {
            if (needed == null || TestMode.On(e))
            {
                return true;
            }
            string contract = GetContract(e);
            if (contract != null)
            {
                if (!(needed == AnyContract))
                {
                    return needed == contract;
                }
                return true;
            }
            return false;
        }

        /// <summary>Sets the entity's contract animal; null or empty removes the contract.</summary>
        public static void SetContract(Entity e, string animal)
        {
            if (e != null)
            {
                if (string.IsNullOrEmpty(animal))
                {
                    e.WatchedAttributes.RemoveAttribute(ContractAttr);
                }
                else
                {
                    e.WatchedAttributes.SetString(ContractAttr, animal);
                }
            }
        }

        /// <summary>Chakra cost multiplier from mastery, the Fūinjutsu branch perks and the summon cost perk.</summary>
        private static float Eff(Entity e)
        {
            return ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.Fuinjutsu) * FuinjutsuPerks.SummonCostMul(e);
        }

        /// <summary>The configured numbers for a summon size, or the defaults when the config has none.</summary>
        public static SummonSizeTuning Tuning(ShinobiConfig cfg, string size)
        {
            if (cfg.SummonSizes == null || !cfg.SummonSizes.TryGetValue(size, out var tuning) || tuning == null)
            {
                return new SummonSizeTuning();
            }
            return tuning;
        }

        /// <summary>The largest size the entity's mastery (plus perk bonus tiers) allows.</summary>
        public static string MaxSize(ShinobiConfig cfg, Entity e)
        {
            int tier = ProficiencySystem.GetTier(e, Code) + FuinjutsuPerks.BonusTiers(e, Code);
            string result = Sizes[0];
            string[] sizes = Sizes;
            foreach (string size in sizes)
            {
                if (tier >= Tuning(cfg, size).MinTier)
                {
                    result = size;
                }
            }
            return result;
        }

        public static float Cost(ShinobiConfig cfg, Entity e, string size)
        {
            return Tuning(cfg, size).ChakraCost * Eff(e);
        }

        /// <summary>How long a summon stays before it returns home.</summary>
        public static float Seconds(ShinobiConfig cfg, Entity e)
        {
            return (cfg.SummonSeconds + cfg.SummonSecondsPerTier * ProficiencySystem.GetTier(e, Code)) * FuinjutsuPerks.SummonSecondsMul(e);
        }

        public static float Cooldown(ShinobiConfig cfg, Entity e)
        {
            return cfg.SummonCooldown * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, Code)) * FuinjutsuPerks.SummonCooldownMul(e);
        }

        public static float BiteDamage(ShinobiConfig cfg, Entity e, string size)
        {
            return Tuning(cfg, size).BiteDamage * ProficiencySystem.Power(e, Code) * FuinjutsuPerks.SummonBiteMul(e);
        }

        /// <summary>Entity code of a summon, e.g. <c>summonsnake-medium</c>.</summary>
        public static string EntityCode(string animal, string size)
        {
            return "summon" + animal + "-" + size;
        }
    }

    /// <summary>
    /// Server side of Summoning: casts and dismisses summons (one per owner), sends them home when their time runs
    /// out, remembers who the owner last fought so the summon can join in, and adds <c>/shinobi contract</c>.
    /// </summary>
    public class SummoningSystem : ModSystem
    {
        private ICoreServerAPI sapi;

        private static SummoningSystem instance;

        private readonly Dictionary<long, EntitySummon> byOwner = new Dictionary<long, EntitySummon>();

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        // Owner entity id to the entity the owner last hit or was hit by, and when.
        private readonly Dictionary<long, (long Id, long Ms)> ownerFoe = new Dictionary<long, (long, long)>();

        private ShinobiConfig Config => sapi.ModLoader.GetModSystem<ChakraSystem>().Config;

        public static SummoningSystem Instance => instance;

        public override double ExecuteOrder()
        {
            return 0.4;
        }

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntitySummon.ClassName, typeof(EntitySummon));
            api.RegisterItemClass(ItemSummoningContract.ClassName, typeof(ItemSummoningContract));
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            api.Event.RegisterGameTickListener(Tick, 500);
            api.Event.PlayerDisconnect += (IServerPlayer p) =>
            {
                Dismiss(p?.Entity, poof: false, null);
            };
            api.Event.PlayerDeath += (IServerPlayer p, DamageSource ds) =>
            {
                Dismiss(p?.Entity, poof: true, null);
            };
            RegisterCommand(api);
            FuinjutsuPerks.RegisterCommand(api);
        }

        public override void Dispose()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        /// <summary>
        /// Casting with a summon out sends it home. Otherwise summons the contract animal at the largest size mastery
        /// allows (the smallest while sneaking), stepping down while chakra is short.
        /// </summary>
        public void Cast(IServerPlayer player, ToggleAbilityPacket packet)
        {
            EntityPlayer caster = player.Entity;
            ShinobiConfig config = Config;
            bool testMode = TestMode.On(caster);
            long now = sapi.World.ElapsedMilliseconds;
            if (byOwner.TryGetValue(caster.EntityId, out var existing) && existing.Alive)
            {
                Dismiss(caster, poof: true, "Your summon returns home.");
                return;
            }
            string animal = Summoning.GetContract(caster);
            if ((animal == null) & testMode)
            {
                animal = Summoning.Snake;
            }
            if (animal == null)
            {
                player.SendIngameError("shinobiarts-nocontract", "You have not signed a summoning contract.");
                return;
            }
            if (!Summoning.Animals.FirstOrDefault(((string Code, string Name, string Clan, bool Ready) a) => a.Code == animal).Ready)
            {
                player.SendIngameError("shinobiarts-nocontract", "The " + Summoning.NameOf(animal).ToLowerInvariant() + " summons are not in the game yet.");
                return;
            }
            if (!testMode && lastCastMs.TryGetValue(player.PlayerUID, out var lastMs) && now - lastMs < Summoning.Cooldown(config, caster) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", "Summoning is not ready yet.");
                return;
            }
            // Start from the largest allowed size (the smallest while sneaking) and step down while chakra is short.
            int maxIndex;
            if (!caster.Controls.Sneak && caster.ServerControls is not { Sneak: true })
            {
                maxIndex = Array.IndexOf(Summoning.Sizes, Summoning.MaxSize(config, caster));
            }
            else
            {
                maxIndex = 0;
            }
            int sizeIndex = maxIndex;
            ChakraSystem chakra = sapi.ModLoader.GetModSystem<ChakraSystem>();
            while (sizeIndex > 0 && !testMode && ChakraSystem.GetCurrent(caster) < Summoning.Cost(config, caster, Summoning.Sizes[sizeIndex]))
            {
                sizeIndex--;
            }
            string size = Summoning.Sizes[Math.Max(0, sizeIndex)];
            EntityProperties entityType = sapi.World.GetEntityType(new AssetLocation(ChakraSystem.ChannelName, Summoning.EntityCode(animal, size)));
            if (entityType == null)
            {
                sapi.Logger.Error("[shinobiarts] summon entity type {0} missing", Summoning.EntityCode(animal, size));
                return;
            }
            Vec3d spot = SpawnSpot(caster);
            if (spot == null)
            {
                player.SendIngameError("shinobiarts-noroom", "There is no room for your summon here.");
                return;
            }
            if (!chakra.TrySpendExact(caster, Summoning.Cost(config, caster, size), config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[player.PlayerUID] = now;
            JutsuCooldowns.Start(player, Summoning.Code, Summoning.Cooldown(config, caster));
            EntitySummon summon = (EntitySummon)sapi.World.ClassRegistry.CreateEntity(entityType);
            summon.Owner = caster;
            summon.Size = size;
            summon.ExpireMs = now + (long)(Summoning.Seconds(config, caster) * 1000f);
            summon.Tuning = Summoning.Tuning(config, size);
            summon.BiteDamage = Summoning.BiteDamage(config, caster, size);
            summon.WatchedAttributes.SetLong(EntitySummon.OwnerAttr, caster.EntityId);
            summon.WatchedAttributes.SetString(EntitySummon.OwnerNameAttr, player.PlayerName);
            summon.Pos.SetPos(spot);
            summon.Pos.Yaw = caster.Pos.Yaw;
            sapi.World.SpawnEntity(summon);
            EntityBehaviorHealth health = summon.GetBehavior<EntityBehaviorHealth>();
            if (health != null)
            {
                health.BaseMaxHealth = summon.Tuning.Health * FuinjutsuPerks.SummonHealthMul(caster);
                health.UpdateMaxHealth();
                health.Health = health.MaxHealth;
            }
            byOwner[caster.EntityId] = summon;
            EntitySummon.Smoke(sapi.World, spot, size switch
            {
                "large" => 2.5,
                _ => size == "medium" ? 1.5 : 0.8,
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), spot.X, spot.Y, spot.Z, null, randomizePitch: true, 24f);
            // Fuinjutsu Adept speeds up Fūinjutsu XP and Kuchiyose mastery.
            FuinjutsuPerks.GiveXp(sapi, caster, config.SummonCastXp);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, Summoning.Code, config.ProficiencyPerBoltCast * FuinjutsuPerks.XpMul(caster));
            player.SendMessage(0, $"You summon a {size} {Summoning.NameOf(animal).ToLowerInvariant()} for {Summoning.Seconds(config, caster):0} seconds. Press the jutsu key again to send it back.", EnumChatType.Notification);
        }

        /// <summary>
        /// Where the summon appears: on solid ground 2.5 or 1.5 blocks in front of the caster (searching a few blocks
        /// up and down), else at the caster's own feet.
        /// </summary>
        private Vec3d SpawnSpot(EntityPlayer e)
        {
            IBlockAccessor blockAccessor = sapi.World.BlockAccessor;
            Vec3f view = e.Pos.GetViewVector();
            Vec3d forward = new Vec3d(view.X, 0.0, view.Z);
            if (forward.Length() < 0.1)
            {
                forward.Set(0.0, 0.0, 1.0);
            }
            forward.Normalize();
            BlockPos probe = new BlockPos(e.Pos.Dimension);
            double[] distances = new double[3] { 2.5, 1.5, 0.0 };
            foreach (double distance in distances)
            {
                double x = e.Pos.X + forward.X * distance;
                double z = e.Pos.Z + forward.Z * distance;
                for (int dy = 2; dy >= -3; dy--)
                {
                    // Free block with a solid block below it.
                    int y = (int)Math.Floor(e.Pos.Y) + dy;
                    if (Solid(blockAccessor, probe.Set((int)Math.Floor(x), y - 1, (int)Math.Floor(z))) && !Solid(blockAccessor, probe.Set((int)Math.Floor(x), y, (int)Math.Floor(z))))
                    {
                        return new Vec3d(x, y, z);
                    }
                }
            }
            return e.Pos.XYZ;
        }

        /// <summary>True when the block at <paramref name="p"/> has any collision box.</summary>
        internal static bool Solid(IBlockAccessor ba, BlockPos p)
        {
            Cuboidf[] boxes = ba.GetBlock(p)?.GetCollisionBoxes(ba, p);
            if (boxes != null)
            {
                return boxes.Length != 0;
            }
            return false;
        }

        /// <summary>Every 500 ms: forgets summons that died or lost their owner, and sends home those whose time is up.</summary>
        private void Tick(float dt)
        {
            if (byOwner.Count == 0)
            {
                return;
            }
            long now = sapi.World.ElapsedMilliseconds;
            KeyValuePair<long, EntitySummon>[] entries = byOwner.ToArray();
            for (int i = 0; i < entries.Length; i++)
            {
                KeyValuePair<long, EntitySummon> entry = entries[i];
                EntitySummon summon = entry.Value;
                EntityPlayer owner = summon?.Owner;
                if (summon == null || !summon.Alive || owner == null || !owner.Alive)
                {
                    if (summon != null && summon.Alive)
                    {
                        summon.Poof();
                    }
                    byOwner.Remove(entry.Key);
                }
                else if (now > summon.ExpireMs)
                {
                    Tell(owner, "Your summon's time is up and it returns home.");
                    summon.Poof();
                    byOwner.Remove(entry.Key);
                }
            }
        }

        private void Tell(Entity owner, string msg)
        {
            ((owner as EntityPlayer)?.Player as IServerPlayer)?.SendMessage(0, msg, EnumChatType.Notification);
        }

        /// <summary>
        /// Removes the owner's summon, in a puff of smoke when <paramref name="poof"/> is set, and tells the owner
        /// <paramref name="message"/> when it is not null.
        /// </summary>
        public void Dismiss(Entity owner, bool poof, string message)
        {
            if (owner == null || !byOwner.TryGetValue(owner.EntityId, out var summon))
            {
                return;
            }
            byOwner.Remove(owner.EntityId);
            if (summon != null && summon.Alive)
            {
                if (poof)
                {
                    summon.Poof();
                }
                else
                {
                    summon.Die(EnumDespawnReason.Removed);
                }
            }
            if (message != null)
            {
                Tell(owner, message);
            }
        }

        public bool HasSummon(Entity owner)
        {
            if (owner != null && byOwner.TryGetValue(owner.EntityId, out var summon) && summon != null)
            {
                return summon.Alive;
            }
            return false;
        }

        /// <summary>
        /// Damage multiplier for a hit: summon and owner never hurt each other (0), and the Might of the Summoner perk
        /// raises the damage of a summon and of an owner whose summon is out. Also records the owner's foe.
        /// </summary>
        public static float OnDamage(Entity victim, Entity attacker)
        {
            SummoningSystem system = instance;
            if (system == null || victim == null || attacker == null)
            {
                return 1f;
            }
            if (attacker is EntitySummon attackingSummon && attackingSummon.OwnerId == victim.EntityId)
            {
                return 0f;
            }
            if (victim is EntitySummon victimSummon && victimSummon.OwnerId == attacker.EntityId)
            {
                return 0f;
            }
            // Remember who an owner with a summon out fights, so the summon can join in (see OwnerFoe).
            long now = system.sapi.World.ElapsedMilliseconds;
            if (victim is EntityPlayer && system.byOwner.ContainsKey(victim.EntityId) && attacker is not EntitySummon)
            {
                system.ownerFoe[victim.EntityId] = (attacker.EntityId, now);
            }
            if (attacker is EntityPlayer && system.byOwner.ContainsKey(attacker.EntityId) && victim is not EntitySummon)
            {
                system.ownerFoe[attacker.EntityId] = (victim.EntityId, now);
            }
            // Might of the Summoner: the owner (while the summon is out) and the summon hit harder.
            if (attacker is EntitySummon mightSummon)
            {
                return (mightSummon.Owner != null) ? FuinjutsuPerks.MightMul(mightSummon.Owner) : 1f;
            }
            if (attacker is EntityPlayer && system.HasSummon(attacker))
            {
                return FuinjutsuPerks.MightMul(attacker);
            }
            return 1f;
        }

        /// <summary>
        /// The entity the summon's owner fought within the last <c>SummonFoeMemorySeconds</c>, if it is still alive,
        /// or null.
        /// </summary>
        public Entity OwnerFoe(EntitySummon s)
        {
            if (s.Owner == null || !ownerFoe.TryGetValue(s.Owner.EntityId, out var foe))
            {
                return null;
            }
            if (sapi.World.ElapsedMilliseconds - foe.Ms > Config.SummonFoeMemorySeconds * 1000f)
            {
                return null;
            }
            Entity foeEntity = sapi.World.GetEntityById(foe.Id);
            if (foeEntity == null || !foeEntity.Alive || foeEntity == s.Owner || foeEntity == s)
            {
                return null;
            }
            return foeEntity;
        }

        /// <summary>Adds <c>/shinobi contract &lt;player&gt; [animal|none]</c> to show or set a player's contract.</summary>
        private void RegisterCommand(ICoreServerAPI api)
        {
            IChatCommand shinobiCommand = api.ChatCommands.Get(ShinobiClass.ClassCode);
            if (shinobiCommand == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi contract is unavailable.");
                return;
            }
            CommandArgumentParsers parsers = api.ChatCommands.Parsers;
            shinobiCommand.BeginSubCommand("contract").WithDescription("contract <player> [snake|toad|slug|none]: show or set a player's summoning contract (one per player).").WithArgs(parsers.Word("player"), parsers.OptionalWord("animal"))
                .HandleWith((TextCommandCallingArgs a) =>
                {
                    string name = a[0] as string;
                    IServerPlayer target = api.World.AllOnlinePlayers.FirstOrDefault((IPlayer x) => string.Equals(x.PlayerName, name, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;
                    if (target?.Entity == null)
                    {
                        return TextCommandResult.Error("No online player named " + name + ".");
                    }
                    string animal = (a[1] as string)?.Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(animal))
                    {
                        string contract = Summoning.GetContract(target.Entity);
                        return TextCommandResult.Success(target.PlayerName + "'s summoning contract: " + ((contract == null) ? "none" : Summoning.NameOf(contract)) + ".");
                    }
                    if (animal == "none" || animal == "clear")
                    {
                        Dismiss(target.Entity, poof: true, null);
                        Summoning.SetContract(target.Entity, null);
                        return TextCommandResult.Success(target.PlayerName + " no longer has a summoning contract.");
                    }
                    if (!Summoning.Animals.Any(((string Code, string Name, string Clan, bool Ready) x) => x.Code == animal))
                    {
                        return TextCommandResult.Error("Unknown animal. Use snake, toad, slug or none.");
                    }
                    // A new contract sends any current summon home first.
                    Dismiss(target.Entity, poof: true, null);
                    Summoning.SetContract(target.Entity, animal);
                    return TextCommandResult.Success(target.PlayerName + " is now bound by the " + Summoning.NameOf(animal).ToLowerInvariant() + " contract.");
                })
                .EndSubCommand();
        }
    }

    /// <summary>
    /// A summoned animal. On the server it follows its owner, attacks whatever attacked it or the owner's recent foe,
    /// and teleports back to the owner when stuck or too far away; it never hurts its owner and vanishes in smoke
    /// instead of dying. On the client it plays idle, move and bite animations.
    /// </summary>
    public class EntitySummon : EntityAgent
    {
        public const string ClassName = "ShinobiSummon";

        /// <summary>Watched attribute: entity id of the owner.</summary>
        public const string OwnerAttr = "shinobiarts:summoner";

        /// <summary>Watched attribute: owner's player name, shown in the summon's name.</summary>
        public const string OwnerNameAttr = "shinobiarts:summonername";

        /// <summary>Watched attribute: server time of the last bite, so clients play the bite animation.</summary>
        public const string BiteAttr = "shinobiarts:bite";

        public EntityPlayer Owner;

        public string Size = "small";

        public long ExpireMs;

        public SummonSizeTuning Tuning = new SummonSizeTuning();

        public float BiteDamage = 2f;

        private bool gone;

        private long targetId;

        private long lastBiteMs;

        private long stuckSinceMs = -1L;

        private double lastDistToGoal = double.MaxValue;

        private long nextThinkMs;

        private Entity goal;

        private bool goalIsFoe;

        private Vec3d lastClientPos;

        private double smoothedSpeed;

        private string clientAnim;

        private long seenBite;

        public long OwnerId => WatchedAttributes.GetLong(OwnerAttr, 0L);

        public override bool StoreWithChunk => false;

        public override bool IsInteractable => true;

        /// <summary>Body scale for the size, used for reach, follow distance and smoke.</summary>
        private float Scale
        {
            get
            {
                if (!(Size == "large"))
                {
                    if (!(Size == "medium"))
                    {
                        return 0.5f;
                    }
                    return 1f;
                }
                return 2.2f;
            }
        }

        public override string GetName()
        {
            string ownerName = WatchedAttributes.GetString(OwnerNameAttr);
            string name = base.GetName();
            if (!string.IsNullOrEmpty(ownerName))
            {
                return ownerName + "'s " + name;
            }
            return name;
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side == EnumAppSide.Client)
            {
                ClientAnimate(dt);
            }
            else if (!gone && Alive)
            {
                if (Owner == null || !Owner.Alive)
                {
                    Poof();
                }
                else
                {
                    ServerThink();
                }
            }
        }

        /// <summary>
        /// Server movement and attacks. Every 250 ms it picks a goal (its own target, else the owner's foe, within aggro
        /// range; else the owner); every tick it walks toward the goal, regroups when stuck, and bites a foe in reach.
        /// </summary>
        private void ServerThink()
        {
            SummoningSystem system = SummoningSystem.Instance;
            ShinobiConfig config = Api.ModLoader.GetModSystem<ChakraSystem>().Config;
            long now = World.ElapsedMilliseconds;
            if (now >= nextThinkMs)
            {
                nextThinkMs = now + 250;
                Entity foe = null;
                if (targetId != 0L)
                {
                    // Keep the target only while it is alive and near the owner.
                    Entity target = World.GetEntityById(targetId);
                    if (target != null && target.Alive && target.Pos.DistanceTo(Owner.Pos.XYZ) < config.SummonLeashRange)
                    {
                        foe = target;
                    }
                    else
                    {
                        targetId = 0L;
                    }
                }
                if (foe == null)
                {
                    foe = system?.OwnerFoe(this);
                }
                if (foe != null && foe.Pos.DistanceTo(Pos.XYZ) > config.SummonAggroRange)
                {
                    foe = null;
                }
                goal = foe ?? Owner;
                goalIsFoe = foe != null;
            }
            double distToOwner = Pos.DistanceTo(Owner.Pos.XYZ);
            if (distToOwner > config.SummonLeashRange || Pos.Dimension != Owner.Pos.Dimension)
            {
                Regroup();
                return;
            }
            Entity goalEntity = goal ?? Owner;
            double dx = goalEntity.Pos.X - Pos.X;
            double dz = goalEntity.Pos.Z - Pos.Z;
            double flatDist = Math.Sqrt(dx * dx + dz * dz);
            double biteReach = Tuning.BiteReach(Scale, SelectionBox, goalEntity.SelectionBox);
            // Close in to bite a foe; keep a little distance from the owner.
            double stopDist = goalIsFoe ? (biteReach * 0.8) : (2.0 + 1.5 * Scale);
            if (flatDist > stopDist)
            {
                float yaw = (float)Math.Atan2(dx, dz);
                TurnTowards(yaw);
                double speed = Tuning.MoveSpeed * GlobalConstants.OverallSpeedMultiplier * ((flatDist > 8.0) ? 1.5 : 1.0);
                Controls.WalkVector.Set(Math.Sin(yaw) * speed, 0.0, Math.Cos(yaw) * speed);
                Controls.Forward = true;
                // Stuck when the distance has not shrunk by 0.3 blocks for SummonStuckSeconds: give up the foe and
                // regroup with the owner when it is not right next to them.
                if (flatDist < lastDistToGoal - 0.3)
                {
                    lastDistToGoal = flatDist;
                    stuckSinceMs = now;
                }
                else if (stuckSinceMs < 0)
                {
                    stuckSinceMs = now;
                }
                else if (now - stuckSinceMs > config.SummonStuckSeconds * 1000f)
                {
                    if (goalIsFoe)
                    {
                        targetId = 0L;
                        goal = Owner;
                        goalIsFoe = false;
                    }
                    if (distToOwner > 4.0)
                    {
                        Regroup();
                    }
                    stuckSinceMs = now;
                    lastDistToGoal = double.MaxValue;
                }
            }
            else
            {
                Controls.WalkVector.Set(0.0, 0.0, 0.0);
                Controls.Forward = false;
                lastDistToGoal = double.MaxValue;
                stuckSinceMs = -1L;
                if (goalIsFoe)
                {
                    TurnTowards((float)Math.Atan2(dx, dz));
                }
            }
            if (goalIsFoe && goalEntity.Alive && flatDist <= biteReach && Math.Abs(goalEntity.Pos.Y - Pos.Y) < 1.5 + Scale && now - lastBiteMs > config.SummonBiteSeconds * 1000f)
            {
                lastBiteMs = now;
                WatchedAttributes.SetLong(BiteAttr, now);
                goalEntity.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Entity,
                    SourceEntity = this,
                    Type = EnumDamageType.PiercingAttack,
                    DamageTier = (Size == "large") ? 3 : ((!(Size == "medium")) ? 1 : 2),
                    KnockbackStrength = KnockbackCompat.Strength(Tuning.BiteKnockback)
                }, BiteDamage);
                World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), Pos.X, Pos.Y, Pos.Z, null, randomizePitch: true, 12f, 0.5f);
            }
        }

        /// <summary>Turns toward <paramref name="yaw"/> by at most 0.35 radians.</summary>
        private void TurnTowards(float yaw)
        {
            float delta = GameMath.AngleRadDistance(Pos.Yaw, yaw);
            float maxTurn = 0.35f;
            Pos.Yaw += GameMath.Clamp(delta, 0f - maxTurn, maxTurn);
        }

        /// <summary>Teleports behind the owner (or onto the owner when that spot is solid), with smoke at both ends, and drops the foe.</summary>
        private void Regroup()
        {
            Smoke(World, Pos.XYZ, 0.8 + Scale * 0.5);
            EntityPos ownerPos = Owner.Pos;
            double behind = -1.5 - Scale;
            double x = ownerPos.X + Math.Sin(ownerPos.Yaw) * behind;
            double z = ownerPos.Z + Math.Cos(ownerPos.Yaw) * behind;
            IBlockAccessor blockAccessor = World.BlockAccessor;
            BlockPos p = new BlockPos((int)Math.Floor(x), (int)Math.Floor(ownerPos.Y), (int)Math.Floor(z), ownerPos.Dimension);
            if (SummoningSystem.Solid(blockAccessor, p))
            {
                x = ownerPos.X;
                z = ownerPos.Z;
            }
            TeleportToDouble(x, ownerPos.Y, z);
            Smoke(World, new Vec3d(x, ownerPos.Y, z), 0.8 + Scale * 0.5);
            targetId = 0L;
            goal = Owner;
            goalIsFoe = false;
            stuckSinceMs = -1L;
            lastDistToGoal = double.MaxValue;
        }

        /// <summary>Ignores damage from the owner; anything else that hurts the summon becomes its target.</summary>
        public override bool ReceiveDamage(DamageSource src, float damage)
        {
            if (World.Side == EnumAppSide.Server)
            {
                Entity attacker = src?.CauseEntity ?? src?.SourceEntity;
                if (attacker != null && attacker.EntityId == OwnerId)
                {
                    return false;
                }
                if (attacker != null && attacker != this && attacker.Alive)
                {
                    targetId = attacker.EntityId;
                }
            }
            return base.ReceiveDamage(src, damage);
        }

        /// <summary>A summon killed on the server vanishes in smoke instead of leaving a corpse.</summary>
        public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
        {
            if (World.Side == EnumAppSide.Server && reason == EnumDespawnReason.Death && !gone)
            {
                Poof();
            }
            else
            {
                base.Die(reason, damageSourceForDeath);
            }
        }

        /// <summary>Removes the summon with a puff of smoke and a sound (only once).</summary>
        public void Poof()
        {
            if (!gone)
            {
                gone = true;
                Smoke(World, Pos.XYZ, 0.8 + Scale * 0.6);
                World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), Pos.X, Pos.Y, Pos.Z, null, randomizePitch: true, 16f, 0.7f);
                base.Die(EnumDespawnReason.Removed);
            }
        }

        /// <summary>A cloud of white summoning smoke whose size and particle count grow with <paramref name="radius"/>.</summary>
        public static void Smoke(IWorldAccessor world, Vec3d at, double radius)
        {
            float r = (float)radius;
            world.SpawnParticles(new SimpleParticleProperties((int)(30f * r), (int)(45f * r), ColorUtil.ToRgba(200, 230, 230, 230), at.AddCopy(0f - r, 0f, 0f - r), at.AddCopy(r, r * 1.5, r), new Vec3f(-0.8f, 0f, -0.8f), new Vec3f(0.8f, 0.8f, 0.8f), 1.4f, -0.03f, 0.7f, 1.6f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
            });
        }

        /// <summary>
        /// Client: picks idle or move from the smoothed ground speed, and plays the bite animation when the server
        /// reports a new bite through <see cref="BiteAttr"/>.
        /// </summary>
        private void ClientAnimate(float dt)
        {
            Vec3d pos = Pos.XYZ;
            if (lastClientPos != null && dt > 0f)
            {
                double dx = pos.X - lastClientPos.X;
                double dz = pos.Z - lastClientPos.Z;
                double speed = Math.Sqrt(dx * dx + dz * dz) / dt;
                smoothedSpeed += (speed - smoothedSpeed) * Math.Min(1f, dt * 8f);
            }
            lastClientPos = pos;
            string anim = (smoothedSpeed < 0.4) ? "idle" : "move";
            if (anim != clientAnim)
            {
                if (clientAnim != null)
                {
                    AnimManager?.StopAnimation(clientAnim);
                }
                clientAnim = anim;
            }
            ClientAnims.Play(this, anim);
            long biteMs = WatchedAttributes.GetLong(BiteAttr, 0L);
            if (biteMs != 0L && biteMs != seenBite)
            {
                seenBite = biteMs;
                AnimManager?.StopAnimation("attack");
                ClientAnims.Play(this, "attack");
            }
        }
    }

    /// <summary>
    /// A summoning contract scroll. Right-click signs it in blood (costs health): the player is bound to that animal
    /// for good, and the scroll keeps the signer's name so nobody else can sign it.
    /// </summary>
    public class ItemSummoningContract : Item
    {
        public const string ClassName = "ShinobiSummoningContract";

        private string Animal => Variant?["animal"] ?? Summoning.Snake;

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent)
            {
                return;
            }
            // Shift-click on a block keeps the default behaviour (placing the item).
            if (byEntity.Controls.ShiftKey && blockSel != null)
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
                return;
            }
            handling = EnumHandHandling.PreventDefault;
            if (byEntity.World.Side != EnumAppSide.Server || byEntity is not EntityPlayer signer)
            {
                return;
            }
            IServerPlayer serverPlayer = signer.Player as IServerPlayer;
            ShinobiConfig config = byEntity.World.Api.ModLoader.GetModSystem<ChakraSystem>().Config;
            string animal = Animal;
            string animalName = Summoning.NameOf(animal).ToLowerInvariant();
            string signedBy = slot.Itemstack?.Attributes?.GetString("signedBy");
            if (!string.IsNullOrEmpty(signedBy) && signedBy != signer.Player?.PlayerName)
            {
                serverPlayer?.SendIngameError("shinobiarts-contract", "This contract already bears " + signedBy + "'s name in blood. Find an unsigned one.");
                return;
            }
            string contract = Summoning.GetContract(signer);
            if (contract == animal)
            {
                serverPlayer?.SendMessage(0, "Your name is already written in the " + animalName + " contract.", EnumChatType.Notification);
                return;
            }
            if (contract != null)
            {
                serverPlayer?.SendIngameError("shinobiarts-contract", "You are already bound to the " + Summoning.NameOf(contract).ToLowerInvariant() + "s. A ninja can sign only one summoning contract.");
                return;
            }
            if (config.SummonContractBloodCost > 0f)
            {
                signer.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Internal,
                    Type = EnumDamageType.Injury
                }, config.SummonContractBloodCost);
            }
            Summoning.SetContract(signer, animal);
            var animalEntry = Summoning.Animals.FirstOrDefault(((string Code, string Name, string Clan, bool Ready) a) => a.Code == animal);
            serverPlayer?.SendMessage(0, "You sign the contract in your own blood. You are now bound to " + (animalEntry.Clan ?? animalName) + ". You can now use Summoning (Kuchiyose no Jutsu, Fūinjutsu); assign it in Ninja Arts > Jutsu > Hotbar.", EnumChatType.Notification);
            byEntity.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), signer, null, randomizePitch: true, 8f, 0.6f);
            slot.Itemstack.Attributes.SetString("signedBy", signer.Player?.PlayerName ?? "?");
            slot.MarkDirty();
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            string signedBy = inSlot?.Itemstack?.Attributes?.GetString("signedBy");
            if (!string.IsNullOrEmpty(signedBy))
            {
                dsc.AppendLine($"Signed by {signedBy}.");
            }
            dsc.AppendLine("Right-click to sign it in blood. You can sign only one summoning contract.");
        }
    }

    /// <summary>Configurable numbers for one summon size (config <c>SummonSizes</c>).</summary>
    public class SummonSizeTuning
    {
        /// <summary>Mastery tier needed to summon this size.</summary>
        public int MinTier;

        public float ChakraCost = 5f;

        public float Health = 10f;

        public float BiteDamage = 3f;

        public float BiteKnockback = 0.2f;

        public float MoveSpeed = 0.04f;
    }

    /// <summary>Extension methods for <see cref="SummonSizeTuning"/>.</summary>
    public static class SummonSizeTuningExt
    {
        /// <summary>How close (flat distance) the summon must be to bite: both half-widths plus a reach that grows with scale.</summary>
        public static double BiteReach(this SummonSizeTuning t, float scale, Cuboidf self, Cuboidf other)
        {
            return (((double?)self?.XSize) ?? 0.5) / 2.0 + (((double?)other?.XSize) ?? 0.6) / 2.0 + 0.6 + 0.7 * scale;
        }
    }
}
