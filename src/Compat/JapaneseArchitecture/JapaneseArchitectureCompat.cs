using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Support for the optional Japanese Architecture mod (mod id <c>japanesearchitecture</c>).
    /// <para>
    /// The fixes themselves are JSON patches in <c>patches/compat/japanesearchitecture/</c>, each
    /// guarded by <c>dependsOn</c> so they do nothing when that mod is not installed. This system
    /// registers the one behaviour those patches need and the <c>/shinobi compat</c> test command.
    /// </para>
    /// </summary>
    public class JapaneseArchitectureCompat : ModSystem
    {
        /// <summary>Mod id of Japanese Architecture.</summary>
        public const string ModId = "japanesearchitecture";

        private ICoreServerAPI sapi;

        public override double ExecuteOrder() => 0.3;

        public override void Start(ICoreAPI api)
        {
            api.RegisterBlockBehaviorClass(BlockBehaviorThinWallRetention.ClassName, typeof(BlockBehaviorThinWallRetention));
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            IChatCommand root = api.ChatCommands.Get(ShinobiClass.ClassCode);
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi compat is unavailable.");
                return;
            }
            root.BeginSubCommand("compat")
                .WithDescription("compat: which supported mods are installed and which Shinobi Arts fixes are active for them. compat room: the room you stand in (exits, walls, small room), to check that Japanese Architecture walls seal a room.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("room"))
                .HandleWith(OnCompat)
                .EndSubCommand();
        }

        private TextCommandResult OnCompat(TextCommandCallingArgs args)
        {
            string mode = (args[0] as string)?.Trim().ToLowerInvariant();
            if (mode == "room")
            {
                return DescribeRoom(args.Caller.Player as IServerPlayer);
            }
            if (!string.IsNullOrEmpty(mode))
            {
                return TextCommandResult.Error("Use /shinobi compat or /shinobi compat room.");
            }

            var sb = new StringBuilder();
            Mod mod = sapi.ModLoader.GetMod(ModId);
            if (mod == null)
            {
                sb.Append("Japanese Architecture: not installed. Its fixes are switched off.");
                return TextCommandResult.Success(sb.ToString());
            }
            sb.Append("Japanese Architecture ").Append(mod.Info.Version).Append(": installed.");

            Block[] walls = sapi.World.Blocks
                .Where(b => b?.Code?.Domain == ModId && b.HasBehavior<BlockBehaviorThinWallRetention>())
                .ToArray();
            string[] wallTypes = walls.Select(b => b.FirstCodePart()).Distinct().OrderBy(c => c).ToArray();
            sb.Append("\nRoom sealing on tall thin walls: ")
                .Append(walls.Length == 0 ? "NOT active" : $"active on {walls.Length} blocks ({string.Join(", ", wallTypes)})");

            sb.Append("\nToro lantern recipe: ").Append(RecipeOutputSize("toro") is int toro ? $"makes {toro}" : "not found");
            sb.Append("\nTatami from a rush mat: ").Append(HasRecipeWithIngredient("tatamihalf", "rushmat") ? "craftable" : "missing");
            return TextCommandResult.Success(sb.ToString());
        }

        /// <summary>Output stack size of the first grid recipe that makes a Japanese Architecture block whose code starts with <paramref name="codeStart"/>.</summary>
        private int? RecipeOutputSize(string codeStart)
        {
            GridRecipe recipe = sapi.World.GridRecipes.FirstOrDefault(r =>
                r.Output?.Code?.Domain == ModId && r.Output.Code.Path.StartsWith(codeStart + "-"));
            return recipe?.Output.Quantity;
        }

        private bool HasRecipeWithIngredient(string outputStart, string ingredientPath)
        {
            return sapi.World.GridRecipes.Any(r =>
                r.Output?.Code?.Domain == ModId
                && r.Output.Code.Path.StartsWith(outputStart + "-")
                && r.ResolvedIngredients != null
                && r.ResolvedIngredients.Any(i => i?.Code?.Path == ingredientPath));
        }

        private TextCommandResult DescribeRoom(IServerPlayer player)
        {
            if (player?.Entity == null)
            {
                return TextCommandResult.Error("Run this in game, standing inside the room.");
            }
            RoomRegistry rooms = sapi.ModLoader.GetModSystem<RoomRegistry>();
            BlockPos pos = player.Entity.Pos.AsBlockPos.UpCopy();
            Room room = rooms?.GetRoomForPosition(pos);
            if (room == null)
            {
                return TextCommandResult.Error("No room data here yet. Step out and back in, then try again.");
            }
            bool sealedRoom = room.ExitCount == 0;
            var sb = new StringBuilder();
            sb.Append(sealedRoom ? "Enclosed room." : "Not enclosed: heat escapes through " + room.ExitCount + " open face(s).");
            sb.Append("\nSize: ").Append(room.Location == null ? "?" : $"{room.Location.SizeX} x {room.Location.SizeY} x {room.Location.SizeZ}");
            sb.Append(room.IsSmallRoom ? " (small room: counts as a cellar)" : "");
            sb.Append($"\nWalls: {room.CoolingWallCount} cooling (stone, soil), {room.NonCoolingWallCount} other");
            sb.Append($"\nSkylight: {room.SkylightCount} light, {room.NonSkylightCount} dark");
            return TextCommandResult.Success(sb.ToString());
        }
    }
}
