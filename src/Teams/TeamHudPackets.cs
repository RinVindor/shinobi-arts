using System.Collections.Generic;
using ProtoBuf;

namespace ShinobiArts
{
    public enum TeammateState
    {
        Present,
        Dead,
        Offline
    }

    /// <summary>One stat of one teammate, with both its word and its numbers so each player can choose.</summary>
    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class TeamHudStat
    {
        public string Name;
        public string Word;
        public float Current;
        public float Max;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class TeamHudMember
    {
        public string Uid;
        /// <summary>The player's real name, also while they are disguised.</summary>
        public string Name;
        public TeammateState State;
        public List<TeamHudStat> Stats = new();
    }

    /// <summary>Server to one player: the condition of everyone else on their team. Sent when something in it changes.</summary>
    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class TeamHudPacket
    {
        public List<TeamHudMember> Members = new();
    }
}
