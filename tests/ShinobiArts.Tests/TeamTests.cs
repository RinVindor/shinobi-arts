using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Xunit;

namespace ShinobiArts.Tests
{
    public class TeamTests
    {
        readonly HashSet<string> online = new HashSet<string> { "A", "B", "C", "D", "E", "F", "G" };
        readonly List<string> told = new List<string>();
        readonly TeamConfig config = new TeamConfig();
        TeamBook book;
        long now = TimeSpan.FromDays(1000).Ticks;

        public TeamTests() => book = NewBook(new TeamSaveData());

        TeamBook NewBook(TeamSaveData data) => new TeamBook(data, config, online.Contains, (uid, message) => told.Add(uid + ": " + message));

        // Test players use their UID as their name.
        BondResult Ask(string from, string to, BondKind kind = BondKind.Team) => book.Ask(kind, from, from, to, to, now++);
        BondResult Accept(string who, string from, BondKind kind = BondKind.Team, bool leave = false) => book.Accept(kind, who, who, from, from, leave, now++);

        void Join(string leader, params string[] others)
        {
            foreach (string other in others)
            {
                Assert.True(Ask(leader, other).Ok);
                Assert.True(Accept(other, leader).Ok);
            }
        }

        [Fact]
        public void AnAcceptedRequestStartsATeamLedByWhoAsked()
        {
            Join("A", "B");
            Assert.True(book.SameTeam("A", "B"));
            Assert.True(book.SameTeam("B", "A"));
            Assert.Equal("A", book.TeamOf("B").LeaderUid);
            Assert.Empty(book.Data.Requests);
        }

        [Fact]
        public void NothingHappensBeforeTheRequestIsAccepted()
        {
            Ask("A", "B");
            Assert.False(book.SameTeam("A", "B"));
            Assert.Null(book.TeamOf("A"));
        }

        [Fact]
        public void ATeamHoldsSixPlayers()
        {
            Join("A", "B", "C", "D", "E");
            Assert.True(Ask("A", "F").Ok);
            Assert.True(Ask("B", "G").Ok);
            Assert.True(Accept("F", "A").Ok);
            Assert.False(Accept("G", "B").Ok);
            Assert.False(Ask("A", "H").Ok);
            Assert.Equal(6, book.TeamOf("A").Members.Count);
        }

        [Fact]
        public void AnyMemberCanAddPlayers()
        {
            Join("A", "B");
            Join("B", "C");
            Assert.True(book.SameTeam("A", "C"));
        }

        [Fact]
        public void LeavingFreesAPlayerAtOnceAndTellsOfflineTeammatesAtLogin()
        {
            Join("A", "B", "C");
            online.Remove("C");
            Assert.True(book.Leave("B", "B").Ok);
            Join("D", "B");
            Assert.True(book.SameTeam("D", "B"));
            Assert.False(book.SameTeam("C", "B"));
            Assert.Equal(new[] { "B left your team." }, book.Login("C", "C"));
            Assert.Empty(book.Login("C", "C"));
        }

        [Fact]
        public void TheLongestStandingMemberTakesOverFromALeavingLeader()
        {
            Join("A", "B", "C");
            book.Leave("A", "A");
            Assert.Equal("B", book.TeamOf("C").LeaderUid);
        }

        [Fact]
        public void ATeamOfOneEnds()
        {
            Join("A", "B");
            book.Leave("B", "B");
            Assert.Null(book.TeamOf("A"));
            Assert.Empty(book.Data.Teams);
        }

        [Fact]
        public void JoiningAnotherTeamNeedsAYesToLeavingTheOldOne()
        {
            Join("A", "B", "C");
            Join("D", "E");
            Ask("D", "B");
            Assert.False(Accept("B", "D").Ok);
            Assert.True(book.SameTeam("A", "B"));
            Assert.True(Accept("B", "D", leave: true).Ok);
            Assert.True(book.SameTeam("D", "B"));
            Assert.False(book.SameTeam("A", "B"));
        }

        [Fact]
        public void AFullTeamDoesNotCostAPlayerTheirOwnTeam()
        {
            config.MaxTeamSize = 2;
            Join("A", "B");
            Ask("C", "A");
            Join("C", "D");
            Assert.False(Accept("A", "C", leave: true).Ok);
            Assert.True(book.SameTeam("A", "B"));
        }

        [Fact]
        public void RequestsEndWhenTheirSenderLeavesTheTeam()
        {
            Join("A", "B", "C");
            Ask("B", "D");
            book.Leave("B", "B");
            Assert.False(Accept("D", "B").Ok);
        }

        [Fact]
        public void OnlyTheLeaderRemovesMembers()
        {
            Join("A", "B", "C");
            Assert.False(book.Kick("B", "C", "C").Ok);
            Assert.False(book.Kick("A", "A", "A").Ok);
            Assert.True(book.Kick("A", "C", "C").Ok);
            Assert.Null(book.TeamOf("C"));
        }

        [Fact]
        public void ADeclinedPlayerWaitsBeforeAskingAgain()
        {
            Ask("A", "B");
            Assert.True(book.Decline(BondKind.Team, "B", "A", "A", now).Ok);
            Assert.False(Ask("A", "B").Ok);
            // The refusal is about that kind of request, in that direction.
            Assert.True(Ask("A", "B", BondKind.Ally).Ok);
            Assert.True(Ask("B", "A").Ok);
            book.Withdraw(BondKind.Team, "B", "A", "A");
            now += TimeSpan.FromMinutes(config.DeclineCooldownMinutes).Ticks;
            Assert.True(Ask("A", "B").Ok);
        }

        [Fact]
        public void UnansweredRequestsExpire()
        {
            Ask("A", "B");
            now += TimeSpan.FromHours(config.RequestExpiryHours - 1).Ticks;
            Assert.False(book.Expire(now));
            now += TimeSpan.FromHours(2).Ticks;
            Assert.True(book.Expire(now));
            Assert.Empty(book.Data.Requests);
        }

        [Fact]
        public void AlliancesWorkBothWaysAndEndForBoth()
        {
            Ask("A", "B", BondKind.Ally);
            Assert.False(book.AreAllies("A", "B"));
            Accept("B", "A", BondKind.Ally);
            Assert.True(book.AreAllies("A", "B") && book.AreAllies("B", "A"));
            Assert.True(book.EndAlliance("B", "B", "A", "A").Ok);
            Assert.False(book.AreAllies("A", "B"));
        }

        [Fact]
        public void TwoPlayersWhoAskEachOtherBecomeAllies()
        {
            Ask("A", "B", BondKind.Ally);
            Assert.True(Ask("B", "A", BondKind.Ally).Ok);
            Assert.True(book.AreAllies("A", "B"));
            Assert.Single(book.Data.Allies);
            Assert.Empty(book.Data.Requests);
        }

        [Fact]
        public void RequestsAreRefusedForYourselfAndTwice()
        {
            Assert.False(Ask("A", "A").Ok);
            Assert.True(Ask("A", "B").Ok);
            Assert.False(Ask("A", "B").Ok);
        }

        [Fact]
        public void EverythingIsKeptAcrossAServerRestart()
        {
            Join("A", "B");
            Ask("A", "C");
            Ask("A", "D", BondKind.Ally);
            Accept("D", "A", BondKind.Ally);
            book = NewBook(JsonConvert.DeserializeObject<TeamSaveData>(JsonConvert.SerializeObject(book.Data)));
            Assert.True(book.SameTeam("A", "B"));
            Assert.True(book.AreAllies("D", "A"));
            Assert.True(Accept("C", "A").Ok);
            Assert.Equal(3, book.TeamOf("A").Members.Count);
        }

        [Fact]
        public void ANewNameShowsForEveryoneAfterLogin()
        {
            Join("A", "B");
            Ask("B", "C", BondKind.Ally);
            Accept("C", "B", BondKind.Ally);
            book.Login("B", "Bee");
            Assert.Equal("Bee", book.TeamOf("A").Find("B").Name);
            Assert.Equal("Bee", book.AlliesOf("C").Single().OtherName("C"));
        }
    }
}
