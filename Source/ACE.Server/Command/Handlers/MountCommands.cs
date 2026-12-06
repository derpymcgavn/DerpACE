using System;
using System.Linq;
using ACE.Entity.Enum;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Network;
using ACE.Server.WorldObjects;

namespace ACE.Server.Command.Handlers
{
    public static class MountCommands
    {
        [CommandHandler("mount", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0, "Mount a configured creature. @mount list or @mount <name>.")]
        public static void HandleMount(Session session, params string[] parameters)
        {
            if (session?.Player == null) return;
            var player = session.Player;
            var chain = new ActionChain();
            chain.AddAction(player, () =>
            {
                if (parameters.Length == 0 || parameters[0].Equals("list", StringComparison.OrdinalIgnoreCase))
                {
                    var profiles = MountManager.Profiles;
                    player.SendMessage(profiles.Count == 0 ? "Mounts are not enabled on this shard." : "Mounts: " + string.Join(", ", profiles.Select(p => p.CommandKey ?? p.Key).Distinct(StringComparer.OrdinalIgnoreCase)) + ". Use @mount <name> and @dismount.", ChatMessageType.System);
                    return;
                }
                if (parameters.Length == 1 && parameters[0].Equals("stats", StringComparison.OrdinalIgnoreCase))
                {
                    player.SendMessage(player.GetMountedStatsDescription(), ChatMessageType.System);
                    return;
                }
                if (parameters.Length != 1) { player.SendMessage("Use @mount <name> or @mount list.", ChatMessageType.System); return; }
                if (!MountManager.AllowCommandMounting && session.AccessLevel < AccessLevel.Admin)
                {
                    player.SendMessage("Use a mount summoning item from your inventory. @mount stats shows your current mount's stats.", ChatMessageType.System);
                    return;
                }
                player.TryMount(parameters[0], out string message);
                player.SendMessage(message, ChatMessageType.System);
            });
            chain.EnqueueChain();
        }

        [CommandHandler("dismount", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0, "Return to your normal body and current outfit.")]
        public static void HandleDismount(Session session, params string[] parameters)
        {
            if (session?.Player == null) return;
            var player = session.Player;
            var chain = new ActionChain();
            chain.AddAction(player, () => player.SendMessage(player.Dismount() ? "Dismounted." : player.IsMountFlying ? "Descend onto solid ground before dismounting. Use @land return if you need to return to your takeoff point." : "You are not mounted.", ChatMessageType.System));
            chain.EnqueueChain();
        }

        [CommandHandler("takeoff", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0, "Enable a mount's flight controls. Requires the flight-enabled client.")]
        public static void HandleTakeoff(Session session, params string[] parameters)
        {
            if (session?.Player == null) return;
            var player = session.Player;
            var chain = new ActionChain();
            chain.AddAction(player, () => { player.TryStartMountFlight(out var message); player.SendMessage(message, ChatMessageType.System); });
            chain.EnqueueChain();
        }

        [CommandHandler("land", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0, "Restore ground riding after descending. @land return returns to your takeoff point.", "[return]")]
        public static void HandleLand(Session session, params string[] parameters)
        {
            if (session?.Player == null) return;
            var player = session.Player;
            var chain = new ActionChain();
            chain.AddAction(player, () =>
            {
                string message;
                if (parameters.Length == 0) player.TryLandMountFlight(out message);
                else if (parameters.Length == 1 && parameters[0].Equals("return", StringComparison.OrdinalIgnoreCase)) player.ReturnMountFlightToTakeoff(out message);
                else message = "Use @land on solid ground, or @land return for the takeoff point.";
                player.SendMessage(message, ChatMessageType.System);
            });
            chain.EnqueueChain();
        }
    }
}
