using System;
using System.Numerics;
using ACE.Entity.Enum;
using ACE.Server.Managers;
using ACE.Server.Physics;
using ACE.Server.Physics.Common;
using Position = ACE.Entity.Position;
using PhysicsPosition = ACE.Server.Physics.Common.Position;

namespace ACE.Server.WorldObjects
{
    public partial class Player
    {
        private sealed class MountFlightState
        {
            internal Position SafePosition;
            internal bool OriginalGravity;
        }
        private MountFlightState mountFlight;
        internal bool IsMountFlying => mountFlight != null;
        internal Position MountFlightSafePosition => mountFlight == null ? null : new Position(mountFlight.SafePosition);

        public bool TryStartMountFlight(out string message)
        {
            message = null;
            if (!IsMounted) { message = "Mount a flying creature first."; return false; }
            if (IsMountFlying) { message = "Flight is already active."; return false; }
            if (mountTransition || MountOwnerRefreshPending) { message = "Wait for your mounted body to finish refreshing."; return false; }
            if (mountRuntime.Profile.FlightMotionTableId == 0) { message = "This mount has no flight controls."; return false; }
            if (PhysicsObj == null || Location == null || Teleporting || IsDead || IsBusy || CombatMode != CombatMode.NonCombat || Hidden == true || IgnoreCollisions == true)
            { message = "Stand safely outdoors in non-combat mode before taking off."; return false; }
            if (!PhysicsObj.State.HasFlag(PhysicsState.Gravity) || GravityStatus == false)
            { message = "Disable admin flight before using mounted flight."; return false; }
            if (!TryGetMountFlightGroundPosition(out var anchor))
            { message = "Take off from solid, dry outdoor ground."; return false; }
            mountTransition = true;
            try
            {
                ResetMountedMovement();
                mountFlight = new MountFlightState {SafePosition = new Position(anchor), OriginalGravity = true};
                if (!PhysicsObj.SetMotionTableID(mountRuntime.Profile.FlightMotionTableId)) throw new InvalidOperationException("The flight motion table could not initialize.");
                PhysicsObj.State &= ~PhysicsState.Gravity;
                PhysicsObj.calc_acceleration();
                ResetMountFlightMovementBounds();
                SetStance(MotionStance.NonCombat, false);
                BroadcastMountTransition();
                message = "Flight active. Move and turn normally; Sidestep Right climbs and Sidestep Left descends. Release to hover. Descend to the ground, then @land. Requires the flight-enabled client.";
                return true;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                EndMountFlightCore();
                message = "Unable to start flight: " + error.Message;
                return false;
            }
            finally { mountTransition = false; }
        }

        public bool TryLandMountFlight(out string message)
        {
            message = null;
            if (!IsMountFlying) { message = "Flight is not active."; return false; }
            if (mountTransition || MountOwnerRefreshPending) { message = "Wait for your mounted body to finish refreshing."; return false; }
            if (!TryGetMountFlightGroundPosition(out var ground))
            { message = "Use Sidestep Left to descend onto solid ground, then @land. @land return returns to your takeoff point if needed."; return false; }
            return FinishMountFlightAt(ground, out message);
        }

        public bool ReturnMountFlightToTakeoff(out string message)
        {
            message = null;
            if (!IsMountFlying) { message = "Flight is not active."; return false; }
            if (mountTransition || MountOwnerRefreshPending) { message = "Wait for your mounted body to finish refreshing."; return false; }
            var anchor = MountFlightSafePosition;
            bool result = FinishMountFlightAt(anchor, out message);
            if (result) message = "Returned to the validated takeoff point. Ground riding controls restored.";
            return result;
        }

        private bool FinishMountFlightAt(Position ground, out string message)
        {
            message = null;
            if (ground == null || PhysicsObj == null) { message = "The safe landing point is unavailable."; return false; }
            mountTransition = true;
            try
            {
                ResetMountedMovement();
                var previous = new PhysicsPosition(PhysicsObj.Position);
                using var instanceScope = LScape.PushInstance(ground.InstanceId);
                var placement = PhysicsObj.SetPosition(new SetPosition(new PhysicsPosition(ground), SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
                if (placement != SetPositionError.OK || PhysicsObj.CurCell == null)
                {
                    PhysicsObj.SetPosition(new SetPosition(previous, SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
                    message = "The landing point is no longer available. Flight remains active; choose clear ground.";
                    return false;
                }
                PhysicsObj.recalc_cross_cells();
                // Keep the live cache grounded before removing persistence projection.
                // A concurrent save must never observe an unprojected airborne cache.
                Location = new Position(PhysicsObj.Position.ObjCellID, PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation) {InstanceId = ground.InstanceId};
                EndMountFlightCore();
                Location = new Position(PhysicsObj.Position.ObjCellID, PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation) {InstanceId = ground.InstanceId};
                RequestedLocation = null;
                RequestedLocationBroadcast = false;
                if (CurrentLandblock != null && (CurrentLandblock.Id.Raw != Location.LandblockId.Raw || CurrentLandblock.InstanceId != ground.InstanceId))
                    LandblockManager.RelocateObjectForPhysics(this, false);
                SetStance(MotionStance.NonCombat, false);
                BroadcastMountTransition();
                message = "Landed. Ground riding controls restored; @dismount returns to your normal body.";
                return true;
            }
            finally { mountTransition = false; }
        }

        private void EndMountFlightCore()
        {
            var saved = mountFlight;
            if (saved == null) return;
            // Reset the wire override before any native body recreation; saved qualities stay untouched.
            mountFlight = null;
            if (PhysicsObj != null)
            {
                if (mountRuntime != null && !PhysicsObj.SetMotionTableID(mountRuntime.Profile.MotionTableId))
                    throw new InvalidOperationException("The ground motion table could not be restored.");
                PhysicsObj.State = saved.OriginalGravity ? PhysicsObj.State | PhysicsState.Gravity : PhysicsObj.State & ~PhysicsState.Gravity;
                PhysicsObj.set_velocity(Vector3.Zero, false);
                PhysicsObj.calc_acceleration();
            }
            ResetMountFlightMovementBounds();
        }

        private bool PrepareMountFlightDismount(MountDismountReason reason, ref PhysicsPosition position)
        {
            if (!IsMountFlying) return true;
            bool grounded = TryGetMountFlightGroundPosition(out var ground);
            if (!grounded && (reason == MountDismountReason.Requested || reason == MountDismountReason.Combat || reason == MountDismountReason.UnsupportedAction)) return false;
            var landing = grounded ? ground : MountFlightSafePosition;
            position = new PhysicsPosition(landing);
            Location = new Position(landing);
            EndMountFlightCore();
            return true;
        }

        internal void PrepareMountFlightForcedExit(bool broadcast = false)
        {
            if (IsMountFlying) Dismount(MountDismountReason.Logout, broadcast);
        }
    }
}
