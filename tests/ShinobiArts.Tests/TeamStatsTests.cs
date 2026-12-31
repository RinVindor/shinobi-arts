using System;
using System.Linq;
using Xunit;

namespace ShinobiArts.Tests
{
    public class TeamStatsTests : IDisposable
    {
        public TeamStatsTests() => TeamStatsApi.Reset();

        public void Dispose() => TeamStatsApi.Reset();

        static TeamStat Stat(string code, int order = 100) => new TeamStat { Code = code, Name = code, Order = order, Read = player => (1, 2) };

        [Fact]
        public void StatsShowInTheirOrder()
        {
            TeamStatsApi.Register(Stat("b"));
            TeamStatsApi.Register(Stat("a"));
            TeamStatsApi.Register(Stat("z", 5));
            Assert.Equal(new[] { "z", "a", "b" }, TeamStatsApi.All.Select(s => s.Code));
            Assert.True(TeamStatsApi.Unregister("a"));
            Assert.False(TeamStatsApi.Unregister("a"));
        }

        [Fact]
        public void AStatNeedsACodeANameAndAReader()
        {
            Assert.Throws<ArgumentException>(() => TeamStatsApi.Register(new TeamStat { Code = "a", Name = "A" }));
            Assert.Throws<ArgumentException>(() => TeamStatsApi.Register(null));
        }

        [Fact]
        public void AFailingStatIsSwitchedOffUntilRegisteredAgain()
        {
            int calls = 0;
            var broken = new TeamStat { Code = "a", Name = "A", Read = player => { calls++; throw new InvalidOperationException(); } };
            TeamStatsApi.Register(broken);
            Assert.Null(TeamStatsApi.Read(broken, null, null));
            Assert.Null(TeamStatsApi.Read(broken, null, null));
            Assert.Equal(1, calls);
            Assert.True(TeamStatsApi.HasFailed("a"));
            TeamStatsApi.Register(Stat("a"));
            Assert.False(TeamStatsApi.HasFailed("a"));
        }

        [Theory]
        [InlineData(1f, 0f)]
        [InlineData(float.NaN, 10f)]
        [InlineData(1f, float.PositiveInfinity)]
        public void AReadingThatMakesNoSenseIsLeftOut(float current, float max)
        {
            var stat = new TeamStat { Code = "a", Name = "A", Read = player => (current, max) };
            Assert.Null(TeamStatsApi.Read(stat, null, null));
        }

        [Theory]
        [InlineData(1.2f, "Full")]
        [InlineData(0.95f, "Full")]
        [InlineData(0.94f, "High")]
        [InlineData(0.35f, "Half")]
        [InlineData(0.05f, "Low")]
        [InlineData(0.04f, "Empty")]
        [InlineData(-0.1f, "Empty")]
        public void AStatWithoutWordsUsesTheUsualOnes(float share, string word) => Assert.Equal(word, TeamStatsApi.WordFor(Stat("a"), share));

        [Fact]
        public void AStatsOwnWordsWorkInAnyOrder()
        {
            var stat = new TeamStat { Code = "a", Name = "A", Read = player => null, Words = new[] { (0f, "Tired"), (0.5f, "Fresh") } };
            Assert.Equal("Fresh", TeamStatsApi.WordFor(stat, 0.5f));
            Assert.Equal("Tired", TeamStatsApi.WordFor(stat, 0.49f));
        }

        [Fact]
        public void NumbersAreShort()
        {
            Assert.Equal("6.5 / 15", TeamHud.Numbers(new TeamHudStat { Current = 6.5f, Max = 15 }));
        }
    }
}
