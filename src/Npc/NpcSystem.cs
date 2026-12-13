using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// NPC shinobi: registers the NPC entity class, loads its settings (shinobiarts-npc.json), runs the rogue camps
    /// and the /sa npc admin commands.
    /// </summary>
    public class NpcSystem : ModSystem
    {
        public static NpcSystem Instance { get; private set; }
        public static NpcConfig Config { get; private set; } = new NpcConfig();

        ICoreServerAPI sapi;
        public RogueCamps Camps { get; private set; }

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntityShinobiNpc.ClassName, typeof(EntityShinobiNpc));
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            Instance = this;
            Config = NpcConfig.Load(api);
            Camps = new RogueCamps(api);
            // After the /shinobi root command exists.
            api.Event.SaveGameLoaded += () => NpcCommands.Register(api, this);
        }

        /// <summary>
        /// Server: creates and spawns an NPC shinobi. <paramref name="rank"/> is "genin" or "chunin"; a null nature
        /// picks one at random; <paramref name="campId"/> -1 for one that belongs to no camp (it then calls
        /// <paramref name="home"/> home, or where it stands).
        /// </summary>
        public EntityShinobiNpc SpawnNpc(string rank, Vec3d at, string nature, int campId, bool leader, Vec3d home = null)
        {
            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "roguenin-" + rank));
            if (type == null)
            {
                sapi.Logger.Error("[shinobiarts] NPC entity type roguenin-{0} missing", rank);
                return null;
            }
            if (sapi.World.ClassRegistry.CreateEntity(type) is not EntityShinobiNpc npc) return null;
            npc.Pos.SetPos(at);
            npc.Pos.Yaw = (float)(sapi.World.Rand.NextDouble() * GameMath.TWOPI);
            if (nature != null) npc.Nature = nature;
            npc.CampId = campId;
            npc.IsLeader = leader;
            npc.Home = home ?? at;
            sapi.World.SpawnEntity(npc);
            return npc;
        }

        public override void Dispose()
        {
            if (Instance == this) Instance = null;
        }
    }
}
