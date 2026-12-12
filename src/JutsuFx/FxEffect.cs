namespace ShinobiArts
{
    /// <summary>One live effect drawn by <see cref="JutsuFxSystem"/> (client only).</summary>
    public abstract class FxEffect
    {
        /// <summary>Client time (ms) when the effect was added; set by the system.</summary>
        internal long StartMs;

        /// <summary>Adds this frame's sprites to the batch. Returns false once the effect has finished.</summary>
        public abstract bool Render(FxBatch batch, float ageMs);
    }
}
