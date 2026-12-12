using ProtoBuf;

namespace ShinobiArts
{
    /// <summary>What a <see cref="JutsuFxPacket"/> asks the clients to draw.</summary>
    public enum JutsuFxKind
    {
        /// <summary>A bolt hit something or ran out of range at From.</summary>
        Impact = 0,
        /// <summary>Lightning jumping from From to To.</summary>
        Chain = 1,
        /// <summary>An Elemental Beatdown cone from From to To (the cone's far centre); Size is the half angle in degrees.</summary>
        Cone = 2,
        /// <summary>A Ray jutsu from From to To; HitSomething when it struck a creature.</summary>
        Ray = 3,
        /// <summary>A tornado standing at From and drifting to To over Duration seconds; Size is its radius, Height its height.</summary>
        Tornado = 4
    }

    /// <summary>Server -> client: play a jutsu effect. Sent only to players near it.</summary>
    [ProtoContract]
    public class JutsuFxPacket
    {
        [ProtoMember(1)] public JutsuFxKind Kind;
        /// <summary>Nature of the look (NatureSystem.Fire or NatureSystem.Lightning).</summary>
        [ProtoMember(2)] public string Element;
        [ProtoMember(3)] public double FromX;
        [ProtoMember(4)] public double FromY;
        [ProtoMember(5)] public double FromZ;
        [ProtoMember(6)] public double ToX;
        [ProtoMember(7)] public double ToY;
        [ProtoMember(8)] public double ToZ;
        [ProtoMember(9)] public float Size;
        /// <summary>Impact and Ray: it hit an entity. Cone: unused.</summary>
        [ProtoMember(10)] public bool HitSomething;
        /// <summary>Cone: the Beatdown variant code, so clients without the renderer can draw its particles.</summary>
        [ProtoMember(11)] public string Code;
        /// <summary>Tornado: how long it lasts, in seconds. Earth Split: how long its spires stand.</summary>
        [ProtoMember(12)] public float Duration;
        /// <summary>Tornado: funnel height in blocks.</summary>
        [ProtoMember(13)] public float Height;
        /// <summary>Earth Split: the rock spires placed as real blocks, as (x, ground-top y, z, height) groups; Duration is how long they stand.</summary>
        [ProtoMember(14)] public int[] Columns;
        /// <summary>Earth Split: the stone the spires are made of.</summary>
        [ProtoMember(15)] public int BlockId;
    }
}
