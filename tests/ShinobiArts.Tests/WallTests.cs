using System;
using Vintagestory.API.MathTools;
using Xunit;

namespace ShinobiArts.Tests
{
    /// <summary>Attacks and walls. The ground is y = 9, so feet stand at y = 10; attacks travel toward +x along z = 0.</summary>
    public class WallTests
    {
        static readonly Vec3d Feet = new Vec3d(0.5, 10, 0.5);
        static readonly Vec3d East = new Vec3d(1, 0, 0);

        static FakeWorld Field()
        {
            var world = new FakeWorld();
            world.Fill(-5, 5, -10, 40, 9, 10);
            return world;
        }

        static JutsuLanes Lanes(FakeWorld world, double half = 2.5, int dimension = 0) => new JutsuLanes(world.World, dimension, Feet, East, half);

        [Fact]
        public void AnOpenFieldLetsTheFrontThrough()
        {
            var lanes = Lanes(Field());
            Assert.True(lanes.Advance(20));
            for (double side = -2.5; side <= 2.5; side += 0.5) Assert.True(lanes.ReachedAt(side, 20));
        }

        [Fact]
        public void AWallStopsTheFront()
        {
            var world = Field();
            world.Fill(10, 10, -10, 10, 12, 10);
            var lanes = Lanes(world);
            Assert.False(lanes.Advance(20));
            Assert.True(lanes.ReachedAt(0, 9));
            Assert.False(lanes.ReachedAt(0, 11));
        }

        [Fact]
        public void AThinDiagonalFrontDoesNotSlipThroughAWall()
        {
            var world = Field();
            world.Fill(6, 10, -10, 6, 12, 10);
            var diagonal = new Vec3d(1, 0, 0.4).Normalize();
            var lanes = new JutsuLanes(world.World, 0, Feet, diagonal, 1);
            Assert.False(lanes.Advance(15));
        }

        [Fact]
        public void ADoorwayLetsPartOfTheFrontThrough()
        {
            var world = Field();
            world.Fill(10, 10, -10, 10, 12, -1);
            world.Fill(10, 10, 1, 10, 12, 10);
            var lanes = Lanes(world);
            Assert.True(lanes.Advance(20));
            Assert.True(lanes.ReachedAt(0, 15));
            Assert.False(lanes.ReachedAt(2.5, 15));
            Assert.False(lanes.ReachedAt(-2.5, 15));
        }

        [Fact]
        public void TheFrontClimbsSingleBlockStepsAndRunsDownhill()
        {
            var world = Field();
            world.Fill(4, 10, -10, 40, 10, 10);
            world.Fill(7, 11, -10, 40, 11, 10);
            world.Fill(10, 12, -10, 12, 12, 10);
            Assert.True(Lanes(world).Advance(20));
        }

        [Fact]
        public void ATwoBlockStepIsAWall()
        {
            var world = Field();
            world.Fill(6, 10, -10, 40, 11, 10);
            Assert.False(Lanes(world).Advance(10));
        }

        [Fact]
        public void WallsInAnotherDimensionDoNotCount()
        {
            var world = Field();
            world.Fill(-5, 5, -10, 40, 9, 10, dimension: 1);
            world.Fill(10, 10, -10, 10, 12, 10, dimension: 0);
            Assert.True(Lanes(world, dimension: 1).Advance(20));
            Assert.False(Lanes(world, dimension: 0).Advance(20));
        }

        [Fact]
        public void LineOfEffectIsBlockedByAWall()
        {
            var world = Field();
            var from = new Vec3d(0.5, 11, 0.5);
            var to = new Vec3d(8.5, 11, 0.5);
            Assert.False(JutsuAim.Blocked(world.World, from, to));
            world.Fill(4, 10, 0, 4, 12, 0);
            Assert.True(JutsuAim.Blocked(world.World, from, to));
            Assert.False(JutsuAim.Blocked(world.World, from, to, dimension: 1));
        }
    }
}
