using System;
using System.Linq;
using Xunit;

namespace ShinobiArts.Tests
{
    public class CampTests
    {
        static RogueCamp Camp(int id, int x, bool built = true, int dimension = 0) => new RogueCamp { Id = id, X = x, Built = built, Dimension = dimension };

        [Fact]
        public void CampsTooCloseToAnOlderOneAreCrowded()
        {
            var camps = new[] { Camp(1, 0), Camp(2, 450), Camp(3, 900), Camp(4, 1600) };
            Assert.Equal(new[] { 2, 3 }, RogueCamps.Crowded(camps, 1500).Select(c => c.Id));
        }

        [Fact]
        public void ABuiltCampIsKeptOverAnOlderPlannedOne()
        {
            var camps = new[] { Camp(1, 0, built: false), Camp(2, 450) };
            Assert.Equal(new[] { 1 }, RogueCamps.Crowded(camps, 1500).Select(c => c.Id));
        }

        [Fact]
        public void CampsInDifferentDimensionsDoNotCrowdEachOther()
        {
            Assert.Empty(RogueCamps.Crowded(new[] { Camp(1, 0), Camp(2, 10, dimension: 1) }, 1500));
        }
    }
}
