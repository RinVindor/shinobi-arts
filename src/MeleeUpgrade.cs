using System.Text;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Game 1.23 added precise melee hit detection (the "ObbMeleeSweep" collectible behavior, active when the
    /// world option "Precise combat physics" is on). Game 1.22 crashes on an unknown behavior, so the kunai's
    /// JSON can't list it directly. On the server, before item types are read, this adds the behavior to the
    /// kunai only when the running game has it. The server sends item behaviors to clients, so this is enough.
    /// </summary>
    public class MeleeUpgradeSystem : ModSystem
    {
        static readonly string[] Weapons = { "shinobiarts:itemtypes/ninjatools/kunai.json" };

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

        // After JSON patches (0.05), before item types are loaded (0.2).
        public override double ExecuteOrder() => 0.1;

        public override void AssetsLoaded(ICoreAPI api)
        {
            if (api.ClassRegistry.GetCollectibleBehaviorClass("ObbMeleeSweep") == null) return; // game 1.22

            foreach (var path in Weapons)
            {
                var asset = api.Assets.TryGet(new AssetLocation(path));
                if (asset == null) continue;
                try
                {
                    var root = JObject.Parse(asset.ToText());
                    var behaviors = root["behaviors"] as JArray ?? new JArray();
                    foreach (var b in behaviors)
                        if ((string)b["name"] == "ObbMeleeSweep") goto next; // already there
                    // Same settings as the vanilla 1.23 knife.
                    behaviors.Add(JObject.FromObject(new
                    {
                        name = "ObbMeleeSweep",
                        properties = new { attachmentPoint = "RightHand", autoFit = true, grow = new[] { 0, 0, 0 }, reach = 0, maxHitsPerSwing = 1 }
                    }));
                    root["behaviors"] = behaviors;
                    asset.Data = Encoding.UTF8.GetBytes(root.ToString());
                }
                catch (System.Exception ex)
                {
                    api.Logger.Warning("[shinobiarts] Could not add precise melee to {0}: {1}", path, ex.Message);
                }
            next:;
            }
        }
    }
}
