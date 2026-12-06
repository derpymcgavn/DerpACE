using System;
using System.Collections.Generic;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Network.Enum;
using ACE.Server.Network.Structure;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        /// <summary>Only native commands authored in the mount DAT table may remain mounted.</summary>
        public static bool IsSupportedMountedMovement(MoveToState movement)
        {
            var raw = movement?.RawMotionState;
            if (raw == null || movement.StandingLongJump || raw.CommandListLength != 0 || raw.Commands?.Count > 0)
                return false;
            if (raw.Flags.HasFlag(RawMotionFlags.CurrentStyle) && raw.CurrentStyle != MotionStance.NonCombat)
                return false;
            if (raw.Flags.HasFlag(RawMotionFlags.ForwardCommand) && raw.ForwardCommand != MotionCommand.Invalid && raw.ForwardCommand != MotionCommand.Ready && raw.ForwardCommand != MotionCommand.WalkForward && raw.ForwardCommand != MotionCommand.WalkBackwards && raw.ForwardCommand != MotionCommand.RunForward && raw.ForwardCommand != MotionCommand.Stop)
                return false;
            if (raw.Flags.HasFlag(RawMotionFlags.TurnCommand) && raw.TurnCommand != MotionCommand.Invalid && raw.TurnCommand != MotionCommand.TurnLeft && raw.TurnCommand != MotionCommand.TurnRight && raw.TurnCommand != MotionCommand.StopTurning)
                return false;
            if (raw.Flags.HasFlag(RawMotionFlags.SideStepCommand) && raw.SidestepCommand != MotionCommand.Invalid && raw.SidestepCommand != MotionCommand.SideStepLeft && raw.SidestepCommand != MotionCommand.SideStepRight)
                return false;
            return (!raw.Flags.HasFlag(RawMotionFlags.ForwardSpeed) || float.IsFinite(raw.ForwardSpeed)) &&
                   (!raw.Flags.HasFlag(RawMotionFlags.TurnSpeed) || float.IsFinite(raw.TurnSpeed)) &&
                   (!raw.Flags.HasFlag(RawMotionFlags.SideStepSpeed) || float.IsFinite(raw.SidestepSpeed));
        }

        public bool PrepareMountedMovement(MoveToState movement)
        {
            if (IsMountFlying && !ValidateMountFlightInput(movement)) return false;
            return !IsMounted || IsSupportedMountedMovement(movement) || Dismount(MountDismountReason.UnsupportedAction);
        }

        /// <summary>Clear queued movement when switching between incompatible motion tables.</summary>
        internal void ResetMountedMovement()
        {
            StopExistingMoveToChains();
            StopExistingMoveToChains2();
            PhysicsObj?.StopCompletely(false);
            IsMoving = false;
            RequestedLocation = null;
            RequestedLocationBroadcast = false;
            CurrentMoveToState = new MoveToState
            {
                WorldObject = this,
                Position = Location == null ? null : new Position(Location),
                RawMotionState = new RawMotionState
                {
                    Flags = RawMotionFlags.CurrentStyle | RawMotionFlags.ForwardCommand,
                    CurrentStyle = MotionStance.NonCombat,
                    ForwardCommand = MotionCommand.Ready,
                    ForwardSpeed = 1,
                    Commands = new List<MotionItem>()
                }
            };
            CurrentMoveToState.RawMotionState.MoveToState = CurrentMoveToState;
            LastMoveToState = CurrentMoveToState;
            CurrentMotionState = new Motion(MotionStance.NonCombat, MotionCommand.Ready);
            CurrentMovementData = new MovementData(this, CurrentMoveToState);
        }

        private void ValidateMountedLifecycle()
        {
            if (mountRuntime?.Device != null && (mountRuntime.Device.IsDestroyed ||
                FindObject(mountRuntime.Device.Guid.Full, SearchLocations.MyInventory) != mountRuntime.Device))
            {
                Dismount(MountDismountReason.InvalidState);
                return;
            }
            AdvanceMountStamina();
            RefreshMountedRidingBonus();
            if (!IsMounted) return;
            if (IsLoggingOut) Dismount(MountDismountReason.Logout, false);
            else if (IsDead || IsInDeathProcess) Dismount(MountDismountReason.Death);
            else if (Teleporting) Dismount(MountDismountReason.Teleport);
            else if (CombatMode != CombatMode.NonCombat) Dismount(MountDismountReason.Combat);
        }
    }
}
