using ProtoBuf;

namespace ShinobiArts
{
    /// <summary>Server -> client: play a one-off jutsu effect (an impact, or an arc between two points).</summary>
    [ProtoContract]
    public class JutsuFxPacket
    {
        [ProtoMember(1)] public JutsuFxKind Kind;
        [ProtoMember(2)] public double X;
        [ProtoMember(3)] public double Y;
        [ProtoMember(4)] public double Z;
        [ProtoMember(5)] public double ToX;
        [ProtoMember(6)] public double ToY;
        [ProtoMember(7)] public double ToZ;
        /// <summary>True when the bolt hit a creature or player rather than a wall or the end of its range.</summary>
        [ProtoMember(8)] public bool Hit;
    }
}
