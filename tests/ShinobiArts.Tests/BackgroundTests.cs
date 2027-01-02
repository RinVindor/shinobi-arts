using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ShinobiArts.Tests
{
    public class BackgroundTests
    {
        const int PatienceMs = 10000;

        /// <summary>The game's queue of work for the main thread, which the test runs by hand.</summary>
        sealed class MainThread
        {
            readonly BlockingCollection<Action> tasks = new BlockingCollection<Action>();
            public int Errors;
            public readonly ICoreAPI Api;

            public MainThread()
            {
                var logger = Fake.Of<ILogger>((method, args) =>
                {
                    if (method.Name == "Error") Errors++;
                    return null;
                });
                var events = Fake.Of<IEventAPI>((method, args) =>
                {
                    if (method.Name == "EnqueueMainThreadTask") tasks.Add((Action)args[0]);
                    return null;
                });
                Api = Fake.Of<ICoreAPI>((method, args) => method.Name switch
                {
                    "get_Logger" => logger,
                    "get_Event" => events,
                    _ => null
                });
            }

            public void RunNext()
            {
                Assert.True(tasks.TryTake(out Action task, PatienceMs), "nothing came back from the background");
                task();
            }
        }

        [Fact]
        public void WorkRunsElsewhereAndTheResultComesBackHere()
        {
            var main = new MainThread();
            var job = new BackgroundJob<int>(main.Api, "test");
            int here = Environment.CurrentManagedThreadId, doneOn = 0, workedOn = 0;
            job.Start(_ => workedOn = Environment.CurrentManagedThreadId, _ => doneOn = Environment.CurrentManagedThreadId);
            Assert.True(job.Running);
            main.RunNext();
            Assert.NotEqual(here, workedOn);
            Assert.Equal(here, doneOn);
            Assert.False(job.Running);
        }

        [Fact]
        public void AReplacedOrCancelledResultIsDropped()
        {
            var main = new MainThread();
            var job = new BackgroundJob<string>(main.Api, "test");
            var results = new List<string>();
            using var replaced = new ManualResetEventSlim();
            bool sawCancel = false;
            using var finished = new ManualResetEventSlim();
            job.Start(cancelled =>
            {
                replaced.Wait(PatienceMs);
                sawCancel = cancelled.IsCancellationRequested;
                finished.Set();
                return "old";
            }, results.Add);
            job.Start(_ => "new", results.Add);
            replaced.Set();
            Assert.True(finished.Wait(PatienceMs));
            Assert.True(sawCancel);
            main.RunNext();
            Assert.Equal(new[] { "new" }, results);

            // Cancelled after the work is done, but before the main thread got to the result.
            using var worked = new ManualResetEventSlim();
            job.Start(_ =>
            {
                worked.Set();
                return "late";
            }, results.Add);
            Assert.True(worked.Wait(PatienceMs));
            job.Cancel();
            Assert.False(job.Running);
            job.Start(_ => "last", results.Add);
            while (job.Running) main.RunNext();
            Assert.Equal(new[] { "new", "last" }, results);
        }

        [Fact]
        public void AFailureIsLoggedOnceAndTheJobCanBeUsedAgain()
        {
            var main = new MainThread();
            var job = new BackgroundJob<int>(main.Api, "test");
            int result = 0;
            for (int i = 0; i < 2; i++)
            {
                job.Start(_ => throw new InvalidOperationException("broken"), value => result = value);
                main.RunNext();
                Assert.False(job.Running);
            }
            Assert.Equal(1, main.Errors);
            job.Start(_ => 7, value => result = value);
            main.RunNext();
            Assert.Equal(7, result);
        }

        [Fact]
        public void TremorsenseFindsTheOreInRangeOnly()
        {
            var air = new Block { BlockId = 0, Code = new AssetLocation("air") };
            var rock = new Block { BlockId = 1, Code = new AssetLocation("rock-granite"), BlockMaterial = EnumBlockMaterial.Stone };
            var copper = new Block { BlockId = 2, Code = new AssetLocation("ore-poor-nativecopper-granite"), BlockMaterial = EnumBlockMaterial.Ore };
            var ore = new HashSet<BlockPos> { new BlockPos(103, 50, 100, 0), new BlockPos(100, 46, 100, 0), new BlockPos(104, 54, 104, 0) };
            var blocks = Fake.Of<IBlockAccessor>((method, args) => method.Name == "GetBlock" ? ore.Contains((BlockPos)args[0]) ? copper : rock : null);

            int[] colors = OreScan.ColorsOf(new List<Block> { air, rock, copper }, 110);
            Assert.Equal(new[] { true, true, false }, colors.Select(color => color == OreScan.NotOre));

            BlockOutlines found = OreScan.Around(blocks, colors, new BlockPos(100, 50, 100, 0), 4, CancellationToken.None);
            Assert.Equal(new[] { new BlockPos(100, 46, 100, 0), new BlockPos(103, 50, 100, 0) }, found.Positions);
            found.Build();
            Assert.Equal(16, Assert.Single(found.Meshes).Value.VerticesCount);

            Assert.True(OreScan.Around(blocks, colors, new BlockPos(100, 50, 100, 0), 4, CancellationToken.None).SameAs(found));
            ore.Remove(new BlockPos(103, 50, 100, 0));
            Assert.False(OreScan.Around(blocks, colors, new BlockPos(100, 50, 100, 0), 4, CancellationToken.None).SameAs(found));
        }
    }
}
