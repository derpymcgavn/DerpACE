using System.Linq;

using ACE.Server.Network.GameMessages.Messages;

namespace ACE.Server.WorldObjects
{
    partial class Creature
    {
        internal void BroadcastCombatAppearance(WorldObject item)
        {
            if (item.TryGetCombatAppearance(out _, out _))
                EnqueueBroadcast(new GameMessageObjDescEvent(item));
        }

        private void RefreshCombatAppearances()
        {
            foreach (var item in EquippedObjects.Values.ToArray())
                BroadcastCombatAppearance(item);
        }
    }
}
