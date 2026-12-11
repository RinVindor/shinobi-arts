using System;
using System.Reflection;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Builds command callers for running chat commands on a player's behalf.
    /// </summary>
    /// <remarks>
    /// Q14: 1.23 marks the <see cref="Caller"/> constructor obsolete in favour of Caller.FromPlayer, which 1.22 does not have.
    /// FromPlayer is used where the game has it; otherwise the same caller is built by hand. Drop the fallback with 1.22 support.
    /// </remarks>
    public static class CallerCompat
    {
        static readonly MethodInfo FromPlayer = typeof(Caller).GetMethod("FromPlayer", BindingFlags.Public | BindingFlags.Static,
            null, new[] { typeof(IPlayer), typeof(int), typeof(string[]) }, null);

        /// <summary>A caller for <paramref name="player"/>, as if they typed the command in the given chat group.</summary>
        /// <param name="privileges">Privileges to run with instead of the player's own; null keeps the player's.</param>
        public static Caller ForPlayer(IPlayer player, int chatGroupId, string[] privileges = null)
        {
            if (FromPlayer != null) return (Caller)FromPlayer.Invoke(null, new object[] { player, chatGroupId, privileges });
            var caller = (Caller)Activator.CreateInstance(typeof(Caller));
            caller.Type = EnumCallerType.Player;
            caller.Player = player;
            caller.Pos = player.Entity?.Pos.XYZ;
            caller.FromChatGroupId = chatGroupId;
            caller.CallerPrivileges = privileges;
            return caller;
        }
    }
}
