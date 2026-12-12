using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Support for the optional Japanese Architecture mod (mod id <c>japanesearchitecture</c>) and its
    /// fork Insulated Japanese Architecture (mod id <c>insuljapanesearchi</c>).
    /// <para>
    /// The fork insulates its own walls, names its lacquers and turns off the offset Shoji double door,
    /// so only the rush-mat tatami recipe fix is patched for it. Its Toro recipe is left as the fork makes it.
    /// </para>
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

        /// <summary>Mod id of Insulated Japanese Architecture, a fork with its own asset domain.</summary>
        public const string InsulatedModId = "insuljapanesearchi";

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
                .WithDescription("compat: which supported mods are installed and which Shinobi Arts fixes are active for them.")
                .HandleWith(OnCompat)
                .EndSubCommand();
        }

        private TextCommandResult OnCompat(TextCommandCallingArgs args)
        {
            var sb = new StringBuilder();
            Mod original = sapi.ModLoader.GetMod(ModId);
            Mod insulated = sapi.ModLoader.GetMod(InsulatedModId);
            if (original == null && insulated == null)
            {
                sb.Append("Japanese Architecture: not installed. Its fixes are switched off.");
                return TextCommandResult.Success(sb.ToString());
            }
            if (original != null)
            {
                sb.Append("Japanese Architecture ").Append(original.Info.Version).Append(": installed.");

                Block[] walls = sapi.World.Blocks
                    .Where(b => b?.Code?.Domain == ModId && b.HasBehavior<BlockBehaviorThinWallRetention>())
                    .ToArray();
                string[] wallTypes = walls.Select(b => b.FirstCodePart()).Distinct().OrderBy(c => c).ToArray();
                sb.Append("\nRoom sealing on tall thin walls: ")
                    .Append(walls.Length == 0 ? "NOT active" : $"active on {walls.Length} blocks ({string.Join(", ", wallTypes)})");
                AppendRecipeFixes(sb, ModId);
            }
            if (insulated != null)
            {
                if (sb.Length > 0)
                {
                    sb.Append("\n");
                }
                sb.Append("Insulated Japanese Architecture ").Append(insulated.Info.Version).Append(": installed.");
                sb.Append("\nRoom sealing: handled by the mod itself.");
                sb.Append("\nTatami from a rush mat: ").Append(HasRecipeWithIngredient(InsulatedModId, "tatamihalf", "rushmat") ? "craftable" : "missing");
            }
            return TextCommandResult.Success(sb.ToString());
        }

        private void AppendRecipeFixes(StringBuilder sb, string domain)
        {
            sb.Append("\nToro lantern recipe: ").Append(RecipeOutputSize(domain, "toro") is int toro ? $"makes {toro}" : "not found");
            sb.Append("\nTatami from a rush mat: ").Append(HasRecipeWithIngredient(domain, "tatamihalf", "rushmat") ? "craftable" : "missing");
        }

        /// <summary>Output stack size of the first grid recipe that makes a block of <paramref name="domain"/> whose code starts with <paramref name="codeStart"/>.</summary>
        private int? RecipeOutputSize(string domain, string codeStart)
        {
            GridRecipe recipe = sapi.World.GridRecipes.FirstOrDefault(r =>
                r.Output?.Code?.Domain == domain && r.Output.Code.Path.StartsWith(codeStart + "-"));
            return recipe?.Output.Quantity;
        }

        private bool HasRecipeWithIngredient(string domain, string outputStart, string ingredientPath)
        {
            return sapi.World.GridRecipes.Any(r =>
                r.Output?.Code?.Domain == domain
                && r.Output.Code.Path.StartsWith(outputStart + "-")
                && r.ResolvedIngredients != null
                && r.ResolvedIngredients.Any(i => i?.Code?.Path == ingredientPath));
        }
    }
}
