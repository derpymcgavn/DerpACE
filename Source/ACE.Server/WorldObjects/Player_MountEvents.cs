using System;
using System.Collections.Generic;
using ACE.Server.Network.GameEvent;

namespace ACE.Server.WorldObjects
{
    public partial class Player
    {
        private readonly object mountOwnerEventLock = new object();
        private readonly Queue<GameEventMessage> mountOwnerEventBuffer = new Queue<GameEventMessage>();
        private bool mountOwnerEventGate;
        private uint? mountOwnerNextWireSequence;

        /// <summary>Gate owner events before force-recreating the client's per-object receiver.</summary>
        internal void BeginMountOwnerEvents()
        {
            lock (mountOwnerEventLock)
            {
                mountOwnerEventGate = true;
                foreach (var message in Session.Network.TakeQueuedOwnerGameEvents(Guid))
                    mountOwnerEventBuffer.Enqueue(message);
            }
        }

        /// <summary>Start the new owner wire epoch, replay completions, then send current private state.</summary>
        internal void CompleteMountOwnerEvents(Action enqueueLatestSnapshot)
        {
            if (enqueueLatestSnapshot == null) throw new ArgumentNullException(nameof(enqueueLatestSnapshot));
            lock (mountOwnerEventLock)
            {
                mountOwnerNextWireSequence = 1;
                mountOwnerEventGate = false;
                while (mountOwnerEventBuffer.Count != 0)
                    Session.Network.EnqueueSend(mountOwnerEventBuffer.Dequeue());
                enqueueLatestSnapshot();
            }
        }

        /// <summary>Drop a departing owner's buffered events without affecting the session constructor counter.</summary>
        internal void AbandonMountOwnerEvents()
        {
            lock (mountOwnerEventLock)
            {
                mountOwnerEventGate = false;
                mountOwnerEventBuffer.Clear();
                mountOwnerNextWireSequence = null;
            }
        }

        /// <summary>Called before bundle locks; keep sequence assignment and enqueue in one owner lock.</summary>
        internal bool RouteMountOwnerGameEvent(GameEventMessage message, Action enqueue)
        {
            if (message.TargetGuid != Guid) return false;
            lock (mountOwnerEventLock)
            {
                if (mountOwnerEventGate)
                {
                    mountOwnerEventBuffer.Enqueue(message);
                    return true;
                }
                if (mountOwnerNextWireSequence.HasValue)
                {
                    uint sequence = mountOwnerNextWireSequence.Value;
                    mountOwnerNextWireSequence = unchecked(sequence + 1);
                    message.AssignSequence(sequence);
                }
                enqueue();
                return true;
            }
        }
    }
}
