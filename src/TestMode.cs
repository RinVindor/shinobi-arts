using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Admin test mode (/shinobi test &lt;player&gt; on|off). While on, the player ignores
    /// chakra costs and drains (and stays full), hand seals, cooldowns and every unlock
    /// requirement (skill level, nature, bloodline), so new jutsu can be tried freely.
    /// Stored on the player (saved and synced), so the client skips seals too.
    /// Physical needs stay (empty hands, ground to stand on, room to dash).
    /// </summary>
    public static class TestMode
    {
        public const string AttrKey = "shinobiarts:testmode";

        public static bool On(Entity e) => e?.WatchedAttributes.GetBool(AttrKey) ?? false;
    }
}
