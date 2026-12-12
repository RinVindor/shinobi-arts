namespace ShinobiArts
{
    /// <summary>Models the effects renderer can draw. Each is a game item tessellated once on first use.</summary>
    public enum FxModel
    {
        /// <summary>The mod's iron shuriken (item shinobiarts:shuriken-iron), lying flat in its shape file.</summary>
        Shuriken,
        /// <summary>A shark made of water for Suikōdan (item shinobiarts:fx-shark, drawn by tools/gen_fx_shark.py), snout along +Z.</summary>
        Shark
    }
}
