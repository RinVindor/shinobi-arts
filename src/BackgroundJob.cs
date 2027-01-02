using System;
using System.Threading;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Runs work on one of the game's background threads and hands the result back on the main thread. Use one per kind of
    /// work, from the main thread only. The work may read blocks through the normal block accessor, which locks each chunk
    /// it reads. Writing blocks, and anything with entities, inventories or the screen, belongs in the part that receives
    /// the result.
    /// </summary>
    public sealed class BackgroundJob<T>
    {
        readonly IEventAPI events;
        readonly ILogger logger;
        readonly string name;
        CancellationTokenSource running;
        bool failureLogged;

        /// <param name="name">Names the work in the game's thread list and in the log.</param>
        public BackgroundJob(ICoreAPI api, string name)
        {
            events = api.Event;
            logger = api.Logger;
            this.name = name;
        }

        /// <summary>Work was started and its result has not been handed over yet.</summary>
        public bool Running => running != null;

        /// <summary>
        /// Starts work in place of any that still runs. <paramref name="done"/> gets the result, unless the work was
        /// cancelled, replaced or failed.
        /// </summary>
        /// <param name="work">Long work should stop when its token is cancelled.</param>
        public void Start(System.Func<CancellationToken, T> work, Action<T> done)
        {
            Cancel();
            var started = new CancellationTokenSource();
            CancellationToken token = started.Token;
            running = started;
            TyronThreadPool.QueueTask(() => Work(work, done, started, token), name);
        }

        /// <summary>Stops the work and drops its result. Does nothing when none runs.</summary>
        public void Cancel()
        {
            running?.Cancel();
            running?.Dispose();
            running = null;
        }

        void Work(System.Func<CancellationToken, T> work, Action<T> done, CancellationTokenSource started, CancellationToken token)
        {
            // An exception that leaves this method would end the game in 1.22.
            T result = default;
            Exception failure = null;
            try
            {
                result = work(token);
            }
            catch (Exception e)
            {
                failure = e;
            }
            if (token.IsCancellationRequested) return;
            events.EnqueueMainThreadTask(() => Finish(result, failure, done, started), name);
        }

        void Finish(T result, Exception failure, Action<T> done, CancellationTokenSource started)
        {
            if (running != started) return;
            running.Dispose();
            running = null;
            if (failure == null)
            {
                done(result);
                return;
            }
            if (failureLogged) return;
            failureLogged = true;
            logger.Error("[shinobiarts] Background work {0} failed: {1}", name, failure);
        }
    }
}
