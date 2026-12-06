using System;
using System.Diagnostics;
using System.Numerics;
using ACE.Entity.Enum;
using ACE.Server.Physics;
using ACE.Server.Physics.Common;
using ACE.Server.Network.Sequence;
using ACE.Server.Managers;
using ACE.Server.Network.Structure;
using EntityPosition = ACE.Entity.Position;
using PhysicsPosition = ACE.Server.Physics.Common.Position;

namespace ACE.Server.WorldObjects
{
    public partial class Player
    {
        internal const float MountFlightMaximumTerrainHeight = 80.0f;
        internal const float MountFlightVerticalSpeed = 3.0f;
        private const double FlightLatencySeconds = 1.25;
        private const float FlightGroundProbeDistance = 0.20f;
        private EntityPosition mountFlightLastAcceptedPosition;
        private long mountFlightLastBoundsTime;
        private double mountFlightVerticalCredit;
        private double mountFlightHorizontalCredit;
        private long mountFlightLastCorrectionTime;

        /// <summary>
        /// Starts a bounded movement epoch at the trusted takeoff position. Credits
        /// absorb packet latency, but are spent across packets rather than granted
        /// afresh to every request (a packet flood cannot multiply the allowance).
        /// </summary>
        internal void ResetMountFlightMovementBounds()
        {
            mountFlightLastAcceptedPosition = IsMountFlying && MountFlightSafePosition != null
                ? new EntityPosition(MountFlightSafePosition) : null;
            mountFlightLastBoundsTime = Stopwatch.GetTimestamp();
            mountFlightVerticalCredit = FlightVerticalCapacity;
            mountFlightHorizontalCredit = FlightHorizontalCapacity;
            mountFlightLastCorrectionTime = 0;
        }

        private double FlightVerticalCapacity => MountFlightVerticalSpeed * FlightLatencySeconds + 0.25;
        private double FlightHorizontalSpeed
        {
            get
            {
                // The native Zefir travel cycle is 7 AC m/s before the normal Run
                // multiplier. Allow a small reconciliation margin, bounded at 50.
                var rate = GetRunRate();
                return float.IsFinite(rate) ? Math.Clamp(7.0 * Math.Max(0, rate) + 2.0, 7.0, 50.0) : 0;
            }
        }
        private double FlightHorizontalCapacity => FlightHorizontalSpeed * FlightLatencySeconds + 0.5;

        /// <summary>
        /// A new, side-effect-free collision transition with the actual actor
        /// spheres. It deliberately does not seed the transition from cached
        /// contact flags/planes or trust the client's Contact/LastGroundPos.
        /// </summary>
        internal bool TryGetMountFlightGroundPosition(out EntityPosition ground)
        {
            ground = null;
            var physics = PhysicsObj;
            if (physics?.CurCell is not LandCell || physics.Position == null ||
                physics.CurCell.ID != physics.Position.ObjCellID ||
                !IsMountFlightOutdoorCell(physics.CurCell.ID) ||
                !FiniteFlightFrame(physics.Position.Frame.Origin, physics.Position.Frame.Orientation) ||
                physics.PartArray == null || physics.PartArray.GetNumSphere() == 0 ||
                !float.IsFinite(physics.Scale) || physics.Scale <= 0)
                return false;

            using var instanceScope = LScape.PushInstance(CurrentLandblock?.InstanceId ?? Location?.InstanceId ?? 0);

            var start = new PhysicsPosition(physics.Position);
            var end = new PhysicsPosition(start);
            end.Frame.Origin.Z -= FlightGroundProbeDistance;
            // A transition can call ObjectInfo.StopVelocity on its owner when a
            // wall/step blocks it. Use a nonregistered physics probe, sharing only
            // read-only geometry/identity data, so even that collision branch
            // cannot alter the real actor's velocity, flags or update time.
            var probeActor = CreateMountFlightCollisionProbe(physics, start);
            // adminMove=true also avoids initializing a cached contact plane;
            // native terrain/building/object collision geometry still runs.
            var probe = probeActor.transition(start, end, true);
            if (probe == null || !probe.CollisionInfo.ContactPlaneValid ||
                probe.CollisionInfo.ContactPlaneIsWater ||
                !FiniteFlightVector(probe.CollisionInfo.ContactPlane.Normal) ||
                probe.CollisionInfo.ContactPlane.Normal.Z < PhysicsGlobals.FloorZ ||
                !float.IsFinite(probe.CollisionInfo.ContactPlane.D) ||
                probe.SpherePath.CurCell is not LandCell ||
                !IsMountFlightOutdoorCell(probe.SpherePath.CurPos.ObjCellID) ||
                !FiniteFlightFrame(probe.SpherePath.CurPos.Frame.Origin, probe.SpherePath.CurPos.Frame.Orientation))
                return false;

            var delta = start.GetOffset(probe.SpherePath.CurPos);
            if (!FiniteFlightVector(delta) || Math.Abs(delta.X) > 0.05f || Math.Abs(delta.Y) > 0.05f ||
                delta.Z < -FlightGroundProbeDistance - 0.02f || delta.Z > 0.05f)
                return false;

            var result = probe.SpherePath.CurPos;
            ground = new EntityPosition(result.ObjCellID, result.Frame.Origin, result.Frame.Orientation)
            { InstanceId = CurrentLandblock?.InstanceId ?? Location?.InstanceId ?? 0 };
            return true;
        }

        private static PhysicsObj CreateMountFlightCollisionProbe(PhysicsObj physics, PhysicsPosition start) => new PhysicsObj
        {
            ID = physics.ID, ObjID = physics.ObjID, PartArray = physics.PartArray,
            WeenieObj = physics.WeenieObj, State = physics.State, Scale = physics.Scale,
            Position = new PhysicsPosition(start), CurCell = physics.CurCell,
            CurLandblock = physics.CurLandblock, ProjectileTarget = physics.ProjectileTarget
        };

        private bool TryResolveMountFlightPosition(EntityPosition requested, out EntityPosition resolved)
        {
            resolved = null;
            if (PhysicsObj?.CurCell == null || PhysicsObj.PartArray?.GetNumSphere() is not > 0) return false;
            using var instanceScope = LScape.PushInstance(requested.InstanceId);
            var start = new PhysicsPosition(PhysicsObj.Position);
            var probe = CreateMountFlightCollisionProbe(PhysicsObj, start).transition(start, new PhysicsPosition(requested), true);
            if (probe?.SpherePath.CurCell == null ||
                !IsMountFlightOutdoorCell(probe.SpherePath.CurPos.ObjCellID) ||
                !FiniteFlightFrame(probe.SpherePath.CurPos.Frame.Origin, probe.SpherePath.CurPos.Frame.Orientation))
                return false;
            var position = probe.SpherePath.CurPos;
            resolved = new EntityPosition(position.ObjCellID, position.Frame.Origin, position.Frame.Orientation)
            { InstanceId = requested.InstanceId };
            return true;
        }

        internal bool ValidateMountFlightInput(MoveToState movement)
        {
            if (!IsMountFlying) return true;
            var raw = movement?.RawMotionState;
            if (raw == null || !IsSupportedMountedMovement(movement) ||
                !FiniteFlightInputSpeed(raw.ForwardSpeed) || !FiniteFlightInputSpeed(raw.TurnSpeed) ||
                !FiniteFlightInputSpeed(raw.SidestepSpeed) ||
                movement.Position != null && !FiniteFlightFrame(movement.Position.Pos, movement.Position.Rotation))
            {
                CorrectMountFlightPosition();
                return false;
            }
            return true;
        }

        private static bool FiniteFlightInputSpeed(float speed) => float.IsFinite(speed) && Math.Abs(speed) <= 8;

        internal bool ValidateMountFlightPosition(EntityPosition proposed)
        {
            if (!IsMountFlying) return true;
            if (mountFlightLastAcceptedPosition == null || MountFlightSafePosition == null ||
                proposed == null || PhysicsObj?.CurCell == null || CurrentLandblock == null ||
                CurrentLandblock.InstanceId != MountFlightSafePosition.InstanceId ||
                !IsMountFlightOutdoorCell(proposed.Cell) ||
                !FiniteFlightFrame(proposed.Pos, proposed.Rotation) ||
                !TryGetMountFlightTerrainHeight(proposed, out var terrainZ))
                return false;

            // Flight keeps the actor upright. Camera pitch is independent; a
            // submitted tilted actor must not turn 7+ m/s forward into fast climb.
            var up = Vector3.Transform(Vector3.UnitZ, Quaternion.Normalize(proposed.Rotation));
            if (up.Z < 0.999f || proposed.PositionZ < terrainZ - 0.25f ||
                proposed.PositionZ > terrainZ + MountFlightMaximumTerrainHeight)
                return false;

            var delta = mountFlightLastAcceptedPosition.GetOffset(proposed);
            if (!FiniteFlightVector(delta)) return false;
            var horizontal = Math.Sqrt((double)delta.X * delta.X + (double)delta.Y * delta.Y);
            var vertical = Math.Abs((double)delta.Z);
            var now = Stopwatch.GetTimestamp();
            var elapsed = Math.Max(0, (now - mountFlightLastBoundsTime) / (double)Stopwatch.Frequency);
            var horizontalSpeed = FlightHorizontalSpeed;
            if (horizontalSpeed <= 0) return false;
            var horizontalCredit = Math.Min(FlightHorizontalCapacity, mountFlightHorizontalCredit + elapsed * horizontalSpeed);
            var verticalCredit = Math.Min(FlightVerticalCapacity, mountFlightVerticalCredit + elapsed * MountFlightVerticalSpeed);
            if (horizontal > horizontalCredit + 0.001 || vertical > verticalCredit + 0.001)
                return false;
            return true;
        }

        // Commit only after native collision/position processing succeeds. Failed
        // geometry transitions cannot move the reference or replenish the bucket.
        private void AcceptMountFlightPosition(EntityPosition accepted)
        {
            if (!IsMountFlying || mountFlightLastAcceptedPosition == null) return;
            var now = Stopwatch.GetTimestamp();
            var elapsed = Math.Max(0, (now - mountFlightLastBoundsTime) / (double)Stopwatch.Frequency);
            var delta = mountFlightLastAcceptedPosition.GetOffset(accepted);
            var horizontal = Math.Sqrt((double)delta.X * delta.X + (double)delta.Y * delta.Y);
            mountFlightHorizontalCredit = Math.Max(0, Math.Min(FlightHorizontalCapacity,
                mountFlightHorizontalCredit + elapsed * FlightHorizontalSpeed) - horizontal);
            mountFlightVerticalCredit = Math.Max(0, Math.Min(FlightVerticalCapacity,
                mountFlightVerticalCredit + elapsed * MountFlightVerticalSpeed) - Math.Abs((double)delta.Z));
            mountFlightLastAcceptedPosition = new EntityPosition(accepted);
            mountFlightLastBoundsTime = now;
        }

        /// <summary>
        /// Server prediction also runs between autonomous position packets. Bound
        /// that physical result against the same trusted request epoch; do not
        /// spend the allowance twice for prediction and its confirming packet.
        /// </summary>
        private void EnforceMountFlightPhysicsBounds()
        {
            if (!IsMountFlying || PhysicsObj == null) return;
            if (PhysicsObj.CurCell == null)
            {
                CorrectMountFlightPosition();
                return;
            }
            var actual = new EntityPosition(PhysicsObj.Position.ObjCellID,
                PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation)
            { InstanceId = MountFlightSafePosition.InstanceId };
            if (!ValidateMountFlightPosition(actual)) CorrectMountFlightPosition();
        }

        private void CorrectMountFlightPosition()
        {
            if (!IsMountFlying || PhysicsObj == null) return;
            var trusted = mountFlightLastAcceptedPosition ?? MountFlightSafePosition;
            if (trusted == null) return;
            using var instanceScope = LScape.PushInstance(trusted.InstanceId);
            // Stop the interpreted and raw flight commands as well as residual
            // physical velocity. The owner must release/repress after a bound
            // correction; no-gravity hover remains active.
            PhysicsObj.StopCompletely(true);
            var placement = PhysicsObj.SetPosition(new SetPosition(new PhysicsPosition(trusted),
                SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
            if (placement != SetPositionError.OK || PhysicsObj.CurCell == null)
            {
                trusted = MountFlightSafePosition;
                placement = PhysicsObj.SetPosition(new SetPosition(new PhysicsPosition(trusted),
                    SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
            }
            if (placement == SetPositionError.OK && PhysicsObj.CurCell != null)
            {
                PhysicsObj.recalc_cross_cells();
                PhysicsObj.State &= ~PhysicsState.Gravity;
                PhysicsObj.calc_acceleration();
                Location = new EntityPosition(PhysicsObj.Position.ObjCellID,
                    PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation)
                { InstanceId = trusted.InstanceId };
                if (CurrentLandblock != null && (CurrentLandblock.Id.Landblock != Location.Landblock ||
                    CurrentLandblock.InstanceId != Location.InstanceId))
                    LandblockManager.RelocateObjectForPhysics(this, false);
            }
            RequestedLocation = null;
            PublishMountFlightPositionCorrection();
        }

        private void PublishMountFlightPositionCorrection()
        {
            var now = Stopwatch.GetTimestamp();
            if (mountFlightLastCorrectionTime == 0 ||
                (now - mountFlightLastCorrectionTime) / (double)Stopwatch.Frequency >= .25)
            {
                mountFlightLastCorrectionTime = now;
                Sequences.GetNextSequence(SequenceType.ObjectForcePosition);
                SendUpdatePosition();
            }
        }

        private static bool IsMountFlightOutdoorCell(uint cell) => (cell & 0xffff) is >= 1 and <= 64;
        private static bool FiniteFlightVector(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
        private static bool FiniteFlightFrame(Vector3 origin, Quaternion rotation)
        {
            var length = rotation.LengthSquared();
            return FiniteFlightVector(origin) && float.IsFinite(rotation.X) && float.IsFinite(rotation.Y) &&
                float.IsFinite(rotation.Z) && float.IsFinite(rotation.W) && float.IsFinite(length) &&
                length >= 0.99f && length <= 1.01f;
        }

        private static bool TryGetMountFlightTerrainHeight(EntityPosition position, out float height)
        {
            height = 0;
            using var instanceScope = LScape.PushInstance(position.InstanceId);
            if (!IsMountFlightOutdoorCell(position.Cell) || position.PositionX < 0 || position.PositionY < 0 ||
                position.PositionX >= 192 || position.PositionY >= 192 || LScape.get_landcell(position.Cell) is not LandCell cell)
                return false;
            Polygon polygon = null;
            if (!cell.find_terrain_poly(position.Pos, ref polygon) || polygon?.Plane == null ||
                !FiniteFlightVector(polygon.Plane.Normal) || !float.IsFinite(polygon.Plane.D) ||
                Math.Abs(polygon.Plane.Normal.Z) < PhysicsGlobals.EPSILON)
                return false;
            height = -(polygon.Plane.Normal.X * position.PositionX + polygon.Plane.Normal.Y * position.PositionY + polygon.Plane.D) / polygon.Plane.Normal.Z;
            return float.IsFinite(height);
        }
    }
}
