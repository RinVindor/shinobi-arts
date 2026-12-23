using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// An NPC shinobi (first kind: rogue ninja from the rogue camps). Built on the game's player bot, so it has the
    /// player's body, skin parts, worn gear and held-item animations. Its fighting is done by <see cref="NpcBrain"/>
    /// on the server; everything it needs to remember is kept in the "shinobiarts:npc" watched attribute tree,
    /// so it is saved with the chunk.
    /// </summary>
    public class EntityShinobiNpc : EntityPlayerBot
    {
        public const string ClassName = "ShinobiNpc";
        public const string TreeKey = "shinobiarts:npc";

        public NpcBrain Brain;
        bool campChecked;
        static readonly Random rand = new Random();

        ITreeAttribute Tree
        {
            get
            {
                if (WatchedAttributes.GetTreeAttribute(TreeKey) is ITreeAttribute tree) return tree;
                var created = new TreeAttribute();
                WatchedAttributes[TreeKey] = created;
                return created;
            }
        }

        /// <summary>"genin" or "chunin", from the entity's variant.</summary>
        public string Rank => Code?.EndVariant() == NpcLoadout.Chunin ? NpcLoadout.Chunin : NpcLoadout.Genin;
        public bool IsChunin => Rank == NpcLoadout.Chunin;

        public string Nature
        {
            get => Tree.GetString("nature");
            set { Tree.SetString("nature", value); WatchedAttributes.MarkPathDirty(TreeKey); }
        }

        /// <summary>The rogue camp this NPC belongs to, or -1 for one spawned on its own.</summary>
        public int CampId
        {
            get => Tree.GetInt("camp", -1);
            set => Tree.SetInt("camp", value);
        }

        public bool IsLeader
        {
            get => Tree.GetBool("leader");
            set => Tree.SetBool("leader", value);
        }

        /// <summary>Where the NPC lives (its camp's fire); it wanders around it and walks back after a chase.</summary>
        public Vec3d Home
        {
            get => Tree.HasAttribute("homex") ? new Vec3d(Tree.GetDouble("homex"), Tree.GetDouble("homey"), Tree.GetDouble("homez")) : null;
            set
            {
                Tree.SetDouble("homex", value.X);
                Tree.SetDouble("homey", value.Y);
                Tree.SetDouble("homez", value.Z);
            }
        }

        public float Chakra
        {
            get => Tree.GetFloat("chakra");
            set => Tree.SetFloat("chakra", value);
        }

        public int Kunai { get => Tree.GetInt("kunai"); set => Tree.SetInt("kunai", value); }
        public int Shuriken { get => Tree.GetInt("shuriken"); set => Tree.SetInt("shuriken", value); }
        public int SmokeBombs { get => Tree.GetInt("smoke"); set => Tree.SetInt("smoke", value); }
        public string ToolMetal { get => Tree.GetString("metal"); set => Tree.SetString("metal", value); }

        public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkindex3d)
        {
            // The skin system reads its list of skin parts from the entity's attributes. Use the player's own list,
            // so the NPC gets exactly the skin, hair and eye choices this game version gives players.
            if (properties.Attributes?["skinnableParts"].Exists != true)
            {
                var playerType = api.World.GetEntityType(new AssetLocation("game", "player"));
                if (playerType?.Attributes != null) properties.Attributes = playerType.Attributes;
            }
            base.Initialize(properties, api, chunkindex3d);
            if (api.Side == EnumAppSide.Server) Brain = new NpcBrain(this);
        }

        public override void OnEntitySpawn()
        {
            base.OnEntitySpawn();
            if (World.Side != EnumAppSide.Server || Tree.GetBool("dressed")) return;
            var cfg = NpcSystem.Config;
            if (string.IsNullOrEmpty(Nature)) Nature = NpcLoadout.RandomNature(rand);
            NpcLoadout.RandomLook(this, rand);
            NpcLoadout.Dress(this, rand);
            Chakra = IsChunin ? cfg.ChuninChakra : cfg.GeninChakra;
            if (Home == null) Home = Pos.XYZ;
            var health = GetBehavior<EntityBehaviorHealth>();
            if (health != null)
            {
                health.BaseMaxHealth = IsChunin ? cfg.ChuninHealth : cfg.GeninHealth;
                health.UpdateMaxHealth();
                health.Health = health.MaxHealth;
            }
            SetNameTag();
            Tree.SetBool("dressed", true);
            WatchedAttributes.MarkPathDirty(TreeKey);
        }

        /// <summary>Server: the name shown when looked at, e.g. "Rogue Chunin (Fire)".</summary>
        void SetNameTag()
        {
            var tag = GetBehavior<EntityBehaviorNameTag>();
            if (tag == null) return;
            string nature = Nature;
            string natureName = string.IsNullOrEmpty(nature) ? "" : " (" + char.ToUpperInvariant(nature[0]) + nature.Substring(1) + ")";
            tag.SetName((IsLeader ? "Rogue Chunin leader" : IsChunin ? "Rogue Chunin" : "Rogue Genin") + natureName);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side != EnumAppSide.Server || !Alive) return;
            if (!campChecked)
            {
                campChecked = true;
                if (NpcSystem.Instance?.Camps?.IsRetired(CampId) == true)
                {
                    Die(EnumDespawnReason.Removed);
                    return;
                }
            }
            Brain?.Tick(dt);
        }

        public override bool ReceiveDamage(DamageSource damageSource, float damage)
        {
            if (World.Side == EnumAppSide.Server && Alive && Brain != null && Brain.TryDodge(damageSource, damage)) return false;
            bool hurt = base.ReceiveDamage(damageSource, damage);
            if (hurt && World.Side == EnumAppSide.Server) Brain?.OnHurt(damageSource);
            return hurt;
        }

        public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource damageSourceForDeath = null)
        {
            if (World.Side == EnumAppSide.Server && Alive && reason == EnumDespawnReason.Death)
            {
                Brain?.OnDeath();
                NpcLoadout.DropLoot(this, rand, NpcSystem.Config);
                NpcSystem.Instance?.Camps?.OnMemberDied(this);
            }
            base.Die(reason, damageSourceForDeath);
        }
    }
}
