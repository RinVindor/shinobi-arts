using System.Collections.Generic;
using ProtoBuf;

namespace ShinobiArts
{
    // Village Hall: the window that manages a player's village, clan and home.
    // The server sends a snapshot of everything the player may see while the window is open;
    // buttons send the same chat commands a player could type, so every rule is checked in one place.

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallOpenPacket
    {
        public bool Open;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallActionPacket
    {
        public string Command;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallResultPacket
    {
        public string Message;
        public bool Ok;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallMember
    {
        public string Uid;
        public string Name;
        /// <summary>Village: 0 Member, 1 Advisor, 2 Kage. Clan: 0 Member, 1 Elder, 2 Head. Home: 0 Visitor, 1 Resident, 2 Co-owner, 3 Owner.</summary>
        public int Rank;
        public string RankName;
        public bool Online;
        public string LastSeen;
        /// <summary>Clan name (village roster) or home label (clan roster).</summary>
        public string Extra;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallPending
    {
        public string Name;
        /// <summary>"invite" (sent by the village or clan) or "request" (the player asked to join).</summary>
        public string Kind;
        public string When;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallParcel
    {
        public int Id;
        /// <summary>0 clan land, 1 home, 2 communal.</summary>
        public int Kind;
        public int ClanId;
        public int ParentId;
        public string Label;
        public string OwnerName;
        public int MinX, MinZ, MaxX, MaxZ;
        public bool DoorsOpen;
        /// <summary>The viewer may rename / change doors / issue or cancel passes (communal), or manage (home owner).</summary>
        public bool CanManage;
        /// <summary>The viewer may take this parcel back.</summary>
        public bool CanRevoke;
        public string GrantedBy;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallClanRow
    {
        public int Id;
        public string Name;
        public string Head;
        public int Members;
        public int Online;
        public int LandParcels;
        public int Homes;
        public string Heritage;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallMotion
    {
        public int Id;
        public string Title;
        public string ByName;
        public string Closes;
        public int Yes;
        public int No;
        public int Voters;
        /// <summary>0 not voted, 1 yes, 2 no.</summary>
        public int MyVote;
        public bool CanVote;
        public bool CanCancel;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallTally
    {
        public string Name;
        public int Votes;
    }

    /// <summary>A leader vote (Kage or clan head).</summary>
    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallSuccession
    {
        public bool Open;
        public bool Forced;
        public string Closes;
        public int Voters;
        public string VoterText;
        public bool CanVote;
        public string MyVote;
        public List<HallTally> Tally = new();
        /// <summary>Why no vote is open, or how it opens.</summary>
        public string Info;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallVillage
    {
        public int Id;
        public string Name;
        public string Kage;
        public int MyRank;
        public string Founded;
        public int MinX, MinZ, MaxX, MaxZ;
        public string Centre;
        public bool Approved;
        public bool MembersCanBuild, OutsidersUseDoors, OutsidersUseBlocks;
        public bool KageSetsOutsiderAccess;
        public bool ClanHead;
        public List<HallMember> Members = new();
        public List<HallPending> Pending = new();
        public List<HallClanRow> Clans = new();
        public List<HallParcel> Parcels = new();
        public List<HallMotion> Motions = new();
        public HallSuccession Succession = new();
        public List<string> Log = new();
        public List<string> Issuers = new();
        public bool CanAppointIssuers;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallClan
    {
        public int Id;
        public string Name;
        public string Head;
        public int MyRank;
        public string Founded;
        public string Heritage;
        public bool MembersCanBuild, VillagersUseDoors, VillagersUseBlocks;
        public List<HallMember> Members = new();
        public List<HallPending> Pending = new();
        public List<HallMotion> Motions = new();
        public HallSuccession Succession = new();
        public List<string> Log = new();
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallHome
    {
        public int ParcelId;
        public string Label;
        public string ClanName;
        public string OwnerName;
        public string GrantedBy;
        public string Granted;
        public int MinX, MinZ, MaxX, MaxZ;
        /// <summary>The viewer's household rank: 0 Visitor, 1 Resident, 2 Co-owner, 3 Owner.</summary>
        public int MyRank;
        public bool DoorsOpen, ClanDoors, ClanBlocks;
        public List<HallMember> Household = new();
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallVillageListing
    {
        public string Name;
        public string Kage;
        public int Members;
        public int Online;
        public bool InvitedMe;
        public bool AskedByMe;
        public bool Approved;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class HallSnapshot
    {
        public string ClanCmd;
        public string ParcelCmd;
        public HallVillage Village;
        public HallClan Clan;
        public List<HallHome> Homes = new();
        public List<HallVillageListing> Villages = new();
        public List<string> ClanInvites = new();
        /// <summary>Online players outside the viewer's village (invite picker).</summary>
        public List<string> OnlineOutsiders = new();
        /// <summary>Online villagers outside the viewer's clan (clan invite picker).</summary>
        public List<string> OnlineVillagersNoClan = new();
        public bool HasSelection;
        public string SelectionText;

        // Team and Ally tabs
        public string TeamCmd;
        public string AllyCmd;
        public int MaxTeamSize;
        public bool LeadsTeam;
        /// <summary>The viewer's team, themselves included; empty when they are on none.</summary>
        public List<HallMember> Team = new();
        /// <summary>Personal allies who are not on the viewer's team.</summary>
        public List<HallMember> Allies = new();
        /// <summary>Open requests: "request" waits for the viewer's answer, "invite" was sent by the viewer.</summary>
        public List<HallPending> TeamRequests = new();
        public List<HallPending> AllyRequests = new();
        /// <summary>Everyone else online (name search).</summary>
        public List<string> OnlineOthers = new();

        public int MinVillageSize, MaxVillageSize, DefaultVillageSize;
    }
}
