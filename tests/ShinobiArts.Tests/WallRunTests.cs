using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ShinobiArts.Tests
{
    /// <summary>
    /// Wall running inside the game's own player physics. The ground is y = 9, so feet stand at y = 10; the wall is at
    /// x = 10, z = 15 to 26, and the player comes from the west, looking and moving east.
    /// </summary>
    public class WallRunTests
    {
        const float Dt = 1 / 60f;
        /// <summary>Sprinting on flat ground, in blocks per step.</summary>
        const double Speed = 0.113;
        static readonly Vec3d East = new Vec3d(1, 0, 0);
        static readonly Vec3d West = new Vec3d(-1, 0, 0);
        static readonly Vec3d North = new Vec3d(0, 0, -1);

        /// <summary>A player that lands without the health and sounds of a running game.</summary>
        class BarePlayer : EntityPlayer
        {
            public override void OnFallToGround(double motionY) { }
        }

        /// <summary>The game's physics modules and collision, driven one step at a time without a running game.</summary>
        class Body : EntityBehaviorControlledPhysics
        {
            public readonly EntityPlayer Player;
            public readonly WallRunner Runner = new WallRunner();
            readonly IBlockAccessor blocks;
            public Vec3d Keys = Vec3d.Zero;
            public Vec3d Look = East;
            public bool Jutsu = true;

            Body(EntityPlayer player, IWorldAccessor world) : base(player)
            {
                Player = player;
                collisionTester ??= new CachingCollisionTester();
                blocks = world.BlockAccessor;
                // The player's own modules, without wind and liquids.
                physicsModules.AddRange(new PModule[] { new PModuleOnGround(), new PModulePlayerInAir(), new PModuleGravity(), new PModuleMotionDrag() });
                foreach (PModule module in physicsModules) module.Initialize(null, player);
            }

            public static Body At(FakeWorld world, double x, double y, double z = 20.5)
            {
                var player = new BarePlayer { World = world.World, State = EnumEntityState.Active };
                // The game fills this in when it loads a player; only it may set it.
                typeof(Entity).GetProperty(nameof(Entity.Properties)).SetValue(player, new EntityProperties { Habitat = EnumHabitat.Land, ClimbTouchDistance = 0.5f });
                player.CollisionBox = new Cuboidf(-0.3f, 0, -0.3f, 0.3f, 1.85f, 0.3f);
                player.OriginCollisionBox = player.CollisionBox.Clone();
                player.SelectionBox = player.CollisionBox.Clone();
                player.Pos.SetPos(x, y, z);
                return new Body(player, world.World);
            }

            public EntityPos Pos => Player.Pos;
            public Vec3d Motion => Player.Pos.Motion;

            public void Step(int count = 1)
            {
                for (int i = 0; i < count; i++) Step();
            }

            void Step()
            {
                EntityControls controls = Player.Controls;
                controls.Forward = Keys.Length() > 0;
                controls.WalkVector.Set(Keys.X * 0.025, 0, Keys.Z * 0.025);
                if (Runner.OnWall) Player.OnGround = false;
                SetState(Pos, Dt);
                MotionAndCollision(Pos, controls, Dt);
                var wish = new WallRunner.Wish
                {
                    MayGrab = Jutsu && controls.Forward,
                    MayStay = Jutsu,
                    X = Keys.X,
                    Z = Keys.Z,
                    LookX = Look.X,
                    LookY = Look.Y,
                    LookZ = Look.Z,
                    Speed = Speed,
                    Sprint = controls.Sprint,
                    KickOut = 0.2,
                    KickUp = 0.164
                };
                Runner.Steer(blocks, Pos, Player.CollisionBox, Player.OnGround, Dt, wish);
                collisionTester.NewTick(Pos);
                ApplyTests(Pos, controls, Dt, false);
                if (Runner.AfterStep(Player.OnGround)) Player.OnGround = true;
            }
        }

        static FakeWorld Field(int wallTop)
        {
            var world = new FakeWorld();
            world.Fill(0, 5, 0, 40, 9, 40);
            if (wallTop > 9) world.Fill(10, 10, 15, 20, wallTop, 25);
            return world;
        }

        static Body OnWall(int steps = 60)
        {
            Body body = Body.At(Field(40), 9, 10);
            body.Keys = East;
            body.Step(steps);
            Assert.True(body.Runner.OnWall);
            return body;
        }

        [Fact]
        public void TheWallIsAsFastAsTheGround()
        {
            Body body = Body.At(Field(9), 2, 10);
            body.Keys = East;
            body.Step(60);
            double x = body.Pos.X;
            body.Step();
            Assert.Equal(WallRunner.GroundSpeed(0.025 * body.Player.GetWalkSpeedMultiplier()), body.Pos.X - x, 3);
        }

        [Fact]
        public void RunsStraightUpWithoutStopping()
        {
            Body body = Body.At(Field(40), 9.5, 10);
            body.Motion.X = Speed;
            body.Keys = East;
            int stepsOnWall = 0;
            double lowest = 1;
            for (int i = 0; i < 90; i++)
            {
                body.Step();
                if (!body.Runner.OnWall) continue;
                if (stepsOnWall++ > 0) lowest = Math.Min(lowest, body.Motion.Y);
            }
            Assert.True(lowest > 0.04, $"slowest step on the wall {lowest}");
            Assert.Equal(Speed, body.Motion.Y, 2);
            Assert.True(body.Pos.Y > 18, $"only reached {body.Pos.Y}");
        }

        [Fact]
        public void WithNoKeysThePlayerStandsStill()
        {
            Body body = OnWall();
            body.Keys = Vec3d.Zero;
            body.Step(20);
            double height = body.Pos.Y;
            body.Step(120);
            Assert.True(body.Runner.OnWall);
            Assert.Equal(height, body.Pos.Y, 2);
        }

        [Fact]
        public void RunsAlongTheWallAndHoldsAtItsEdge()
        {
            Body body = OnWall();
            double height = body.Pos.Y;
            body.Keys = North;
            body.Step(30);
            Assert.InRange(body.Pos.Z, 16.5, 18);
            Assert.InRange(body.Pos.Y - height, 0, 0.4);
            body.Step(120);
            Assert.True(body.Runner.OnWall);
            Assert.InRange(body.Pos.Z, 14.7, 15);
        }

        [Fact]
        public void RunsDownToTheGroundAndOn()
        {
            Body body = OnWall(90);
            double height = body.Pos.Y;
            Assert.True(height > 14);
            body.Keys = West;
            body.Step(30);
            Assert.True(body.Motion.Y < -0.1);
            body.Step(120);
            Assert.False(body.Runner.OnWall);
            Assert.Equal(10, body.Pos.Y, 1);
            Assert.True(body.Pos.X < 9, $"still at the wall, x {body.Pos.X}");
        }

        [Theory]
        [InlineData(12)]
        [InlineData(13)]
        [InlineData(16)]
        public void RunsOverTheTop(int wallTop)
        {
            Body body = Body.At(Field(wallTop), 7, 10);
            body.Keys = East;
            double highest = 0;
            for (int i = 0; i < 240; i++)
            {
                body.Step();
                highest = Math.Max(highest, body.Pos.Y);
            }
            Assert.Equal(wallTop + 1, body.Pos.Y, 1);
            Assert.True(body.Pos.X > 11, $"stuck at x {body.Pos.X}");
            Assert.True(highest < wallTop + 1.3, $"flew up to {highest}");
        }

        [Fact]
        public void AKickLeavesTheWallAtOnce()
        {
            Body body = OnWall(90);
            body.Keys = Vec3d.Zero;
            body.Step(5);
            double x = body.Pos.X, y = body.Pos.Y;
            body.Runner.AskKick();
            body.Step(6);
            Assert.False(body.Runner.OnWall);
            Assert.True(x - body.Pos.X > 1, $"moved {x - body.Pos.X} in 0.1 s");
            Assert.True(body.Pos.Y - y > 0.5, $"rose {body.Pos.Y - y} in 0.1 s");
            int steps = 0;
            while (body.Pos.Y > y && steps++ < 200) body.Step();
            Assert.InRange(x - body.Pos.X, 5, 10);
        }

        [Fact]
        public void AKickRightAfterTakingHoldIsNotBraked()
        {
            Body body = Body.At(Field(40), 9, 10);
            body.Keys = East;
            while (!body.Runner.OnWall) body.Step();
            body.Step();
            double x = body.Pos.X;
            body.Runner.AskKick();
            body.Step(6);
            Assert.True(x - body.Pos.X > 1, $"moved {x - body.Pos.X} in 0.1 s");
        }

        [Fact]
        public void AKickGoesTheWayThePlayerLooks()
        {
            Body body = OnWall(90);
            body.Look = new Vec3d(-0.6, 0, -0.8);
            double x = body.Pos.X, z = body.Pos.Z;
            body.Runner.AskKick();
            body.Step(6);
            Assert.Equal(0.8 / 0.6, (body.Pos.Z - z) / (body.Pos.X - x), 1);
        }

        [Fact]
        public void WalkingPastAWallDoesNothing()
        {
            Body body = Body.At(Field(40), 9.69, 10, 24);
            body.Keys = North;
            Body open = Body.At(Field(9), 9.69, 10, 24);
            open.Keys = North;
            for (int i = 0; i < 100; i++)
            {
                body.Step();
                open.Step();
                Assert.False(body.Runner.OnWall);
            }
            Assert.Equal(open.Pos.Z, body.Pos.Z, 2);
        }

        [Fact]
        public void AWalkDoesNotRunUpASingleBlockButASprintDoes()
        {
            Body walking = Body.At(Field(10), 8, 10);
            walking.Keys = East;
            walking.Step(120);
            Assert.Equal(10, walking.Pos.Y, 1);

            Body sprinting = Body.At(Field(10), 8, 10);
            sprinting.Player.Controls.Sprint = true;
            sprinting.Keys = East;
            sprinting.Step(120);
            Assert.Equal(11, sprinting.Pos.Y, 1);
            Assert.True(sprinting.Pos.X > 11);
        }

        [Fact]
        public void SwitchingTheJutsuOffDropsThePlayer()
        {
            Body body = OnWall(90);
            body.Jutsu = false;
            body.Keys = Vec3d.Zero;
            body.Step(200);
            Assert.False(body.Runner.OnWall);
            Assert.Equal(10, body.Pos.Y, 1);
        }

        [Fact]
        public void AWallAboveAWindowIsStillAWall()
        {
            var world = new FakeWorld();
            world.Fill(0, 5, 0, 40, 9, 40);
            world.Fill(10, 10, 15, 20, 13, 25);
            world.Fill(10, 15, 15, 20, 40, 25);
            Body body = Body.At(world, 9, 10);
            body.Keys = East;
            body.Step(150);
            Assert.True(body.Runner.OnWall);
            Assert.True(body.Pos.Y > 17, $"stuck at {body.Pos.Y}");
        }
    }
}
