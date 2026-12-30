using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The game starts a random idle animation (yawn, stretch, look around, head scratch, cough) while a player stands
    /// still with an empty right hand, then lets it play to the end whatever the player does next. This ends it as soon
    /// as the player moves, jumps, uses a mouse button, weaves hand seals or leaps.
    /// </summary>
    /// <remarks>
    /// Runs on both sides: the game picks idle animations on each, and one still active on the server would be sent
    /// back to the clients.
    /// </remarks>
    public class IdleAnimations : ModSystem
    {
        private const int TickMs = 50;

        private ShinobiConfig config;

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.Event.RegisterGameTickListener(_ =>
            {
                foreach (IPlayer player in api.World.AllOnlinePlayers)
                {
                    EntityPlayer entity = player.Entity;
                    if (entity != null && UsesControls(entity)) Stop(entity, entity.AnimManager.StopAnimation);
                }
            }, TickMs);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            api.Event.RegisterGameTickListener(_ => OnClientTick(api), TickMs);
        }

        /// <summary>The local player only; the server ends them for everyone else.</summary>
        private void OnClientTick(ICoreClientAPI api)
        {
            EntityPlayer self = api.World.Player?.Entity;
            if (self?.AnimManager == null) return;
            if (UsesControls(self) || CastingApi.IsWeaving(api) || BranchLeapSystem.IsLeaping(self))
            {
                Stop(self, self.AnimManager.StopAnimation);
            }
            else if (!config.FirstPersonIdleAnimations && self.SelfFpAnimManager != null)
            {
                Stop(self, self.SelfFpAnimManager.StopSelfAnimation);
            }
        }

        private static bool UsesControls(EntityPlayer entity)
        {
            EntityControls controls = entity.Controls;
            return controls.TriesToMove || controls.Jump || controls.LeftMouseDown || controls.RightMouseDown
                || controls.HandUse != EnumHandInteract.None;
        }

        /// <summary>Stops every animation in the player entity's own randomIdleAnimations list, which differs per game version.</summary>
        private static void Stop(Entity entity, Action<string> stop)
        {
            JsonObject codes = entity.Properties.Attributes?["randomIdleAnimations"];
            if (codes?.Exists != true) return;
            foreach (string code in codes.AsArray(Array.Empty<string>())) stop(code);
        }
    }
}
