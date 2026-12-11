using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Save migration (0.60.2): old canon headbands (leaf, sand, mist, cloud, stone, and their -slashed forms) no longer exist.
    /// The game keeps them as "unknown" items that still carry their code, so they are turned into plain blanks
    /// in a player's inventories when they join, or on demand with /sa headband fixinv. This replaces an
    /// earlier remaps.json, because the game's item remap cannot merge many old codes into one new code
    /// (each remap dropped the previous id, leaving invalid items).
    /// </summary>
    public partial class HeadbandSystem
    {
        static readonly Regex CanonHeadband = new Regex(
            @"^(hitaiate|hitaiatestyle)-(blue|black|red)-(leaf|sand|mist|cloud|stone)(-slashed)?(-(eye|top|neck|arm|waist))?$");

        /// <summary>Plain-headband code for an old canon headband code, or null.</summary>
        public static string PlainCodeForCanon(AssetLocation code)
        {
            if (code == null || code.Domain != "shinobiarts") return null;
            var m = CanonHeadband.Match(code.Path);
            if (!m.Success) return null;
            string cloth = m.Groups[2].Value;
            string wear = m.Groups[6].Success ? m.Groups[6].Value : "forehead";
            return HitaiateEngravingSystem.CodeFor(cloth, "plain", wear);
        }

        /// <summary>Turns old canon headbands in a player's inventories into plain blanks. Returns how many stacks changed.</summary>
        public int ConvertCanonHeadbands(IServerPlayer player)
        {
            int changed = 0;
            var invs = player?.InventoryManager?.Inventories;
            if (invs == null) return 0;
            foreach (var inv in invs.Values)
            {
                if (inv == null || inv.ClassName == "creative") continue;
                int count;
                try { count = inv.Count; } catch { continue; }
                for (int i = 0; i < count; i++)
                {
                    ItemSlot slot;
                    try { slot = inv[i]; } catch { continue; }
                    var stack = slot?.Itemstack;
                    var coll = stack?.Collectible;
                    if (coll == null) continue;
                    string plain = PlainCodeForCanon(coll.Code);
                    if (plain == null) continue;
                    var item = sapi.World.GetItem(new AssetLocation("shinobiarts", plain));
                    if (item == null) continue;
                    slot.Itemstack = new ItemStack(item, stack.StackSize);
                    slot.MarkDirty();
                    changed++;
                }
            }
            if (changed > 0)
                sapi.Logger.Notification("[shinobiarts] Turned {0} old canon headband stack(s) of {1} into plain blanks.", changed, player.PlayerName);
            return changed;
        }
    }
}
