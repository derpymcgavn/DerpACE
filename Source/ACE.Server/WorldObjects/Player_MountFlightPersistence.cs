using System;

using ACE.Entity;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        /// <summary>
        /// Keeps an airborne mount's live position out of persistent character state.
        /// The flight controller supplies a collision-validated launch anchor before
        /// enabling flight. Return a copy so callers cannot mutate that anchor.
        /// </summary>
        internal Position ProjectMountFlightPersistentPosition(Position position)
        {
            if (!IsMountFlying)
                return position;

            var safePosition = MountFlightSafePosition;
            if (safePosition == null)
                throw new InvalidOperationException("An active mount flight has no safe persistent position.");

            return new Position(safePosition);
        }
    }
}
