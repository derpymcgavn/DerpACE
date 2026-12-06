using System;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity;
using ACE.Server.Managers;
using ACE.Server.Network.GameEvent.Events;
using ACE.Server.Network.GameMessages.Messages;
using ACE.Server.Network.Structure;
using ACE.Server.Physics;
using ACE.Server.Physics.Common;
using PhysicsPosition = ACE.Server.Physics.Common.Position;

namespace ACE.Server.WorldObjects
{
    public enum MountDismountReason { Requested, Combat, Teleport, Death, Logout, UnsupportedAction, InvalidState }

    public partial class Player
    {
        // Deliberately ephemeral: autosave and disconnect never persist a mount setup or frozen outfit.
        private MountRuntime mountRuntime;
        private bool mountTransition;
        // UpdateObject recreates the owning client's player, including its private qualities.
        // LoginComplete acknowledges that recreation; restore private data only after that ACK.
        internal bool MountOwnerRefreshPending { get; private set; }
        private bool mountOwnerRefreshQueued;
        private ACE.Entity.Position mountDeferredTeleport;
        private bool mountDeferredTeleportFromPortal;
        public bool IsMounted => mountRuntime != null;
        public string MountedProfileKey => mountRuntime?.Profile.Key;
        internal uint MountAppearanceSetupId => mountRuntime?.AppearanceSetup ?? (GetProperty(PropertyDataId.Setup) ?? 0);
        internal int MountRiderPartCount => mountRuntime?.Profile.RiderPartCount ?? 0;
        internal uint? MountedSetupOverride => mountRuntime?.Profile.SetupId;
        internal uint? MountedMotionOverride => IsMountFlying ? mountRuntime?.Profile.FlightMotionTableId : mountRuntime?.Profile.MotionTableId;
        internal float? MountedScaleOverride => mountRuntime != null ? 1.0f : (float?)null;

        private sealed class MountRuntime
        {
            internal MountProfile Profile;
            internal uint AppearanceSetup;
            internal PartArray OriginalParts;
            internal Physics.Animation.MovementManager OriginalMovement;
            internal PhysicsState OriginalModelFlags;
            internal bool OriginalHasDefaultScript;
            internal float OriginalPhysicsScale;
            internal float OriginalPropertyScale;
            internal MountStatsDefinition Stats;
            internal MountDevice Device;
            internal double Stamina;
            internal double StaminaClock;
            internal bool Exhausted;
        }

        public bool TryMount(string key, out string message)
            => TryMount(key, null, out message);

        private bool TryMount(string key, MountDevice device, out string message)
        {
            message = null;
            if (mountTransition) { message = "A mount transition is already in progress."; return false; }
            if (MountOwnerRefreshPending) { message = "Your character model is still refreshing. Try mounting again in a moment."; return false; }
            if (IsMounted) { message = "Dismount before choosing another mount."; return false; }
            if (BarberActive) { message = "Finish changing your appearance before mounting."; return false; }
            uint originalSetup = GetProperty(PropertyDataId.Setup) ?? 0;
            if (!IsLegalMountRider(originalSetup, out message)) return false;
            if (!MountManager.TryGet(key, originalSetup, out var profile, out message)) return false;
            var stats = MountManager.GetStatsFor(profile.CommandKey ?? profile.Key);
            if (!CheckMountRidingRequirement(stats, out message)) return false;
            if (PhysicsObj == null || PhysicsObj.CurCell == null || Location == null || Teleporting || IsDead || IsBusy || Hidden == true || IgnoreCollisions == true)
            { message = "Stand safely in the world before mounting."; return false; }
            if (CombatMode != CombatMode.NonCombat) { message = "Leave combat mode before mounting."; return false; }
            if ((Location.Cell & 0xFFFF) >= 0x100) { message = "Mount outdoors; dismount before entering a dungeon."; return false; }
            if (GetProperty(PropertyBool.IsMorphicForm) == true) { message = "Return to your normal body before mounting."; return false; }
            if (!CanUseMountAppearance(originalSetup, profile.RiderSetupId, profile.RiderPartCount, out message)) return false;
            try
            {
                var body = ACE.DatLoader.DatManager.PortalDat.ReadFromDat<ACE.DatLoader.FileTypes.SetupModel>(originalSetup);
                ComposeMountedAppearance(CalculateObjDesc(), body.Parts, profile.RiderPartCount);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { message = "Your current appearance cannot be represented safely while mounted: " + error.Message; return false; }
            if (PhysicsObj.PartArray == null || PhysicsObj.GetSetupID() != originalSetup || PhysicsObj.PartArray.NumParts != profile.RiderPartCount)
            { message = "Your body is still changing. Try mounting again once it settles."; return false; }
            float originalScale = (float?)GetProperty(PropertyFloat.DefaultScale) ?? 1.0f;
            if (!float.IsFinite(originalScale) || originalScale <= 0 || !float.IsFinite(PhysicsObj.Scale) || PhysicsObj.Scale <= 0)
            { message = "Your body scale is not valid for mounting."; return false; }

            mountTransition = true;
            var position = new PhysicsPosition(PhysicsObj.Position);
            ResetMountedMovement();
            var saved = new MountRuntime
            {
                Profile = profile, AppearanceSetup = originalSetup, OriginalParts = PhysicsObj.PartArray,
                OriginalMovement = PhysicsObj.MovementManager,
                OriginalModelFlags = PhysicsObj.State & ModelFlags,
                OriginalHasDefaultScript = PhysicsObj.HasDefaultScript,
                OriginalPhysicsScale = PhysicsObj.Scale, OriginalPropertyScale = originalScale,
                Stats = stats, Device = device, Stamina = LoadMountStamina(stats, device), StaminaClock = MountStatsClock
            };
            saved.Exhausted = stats.MaximumStamina > 0 && saved.Stamina < stats.ResumeStaminaThreshold;
            try
            {
                PhysicsObj.remove_shadows_from_cells();
                mountRuntime = saved;
                RefreshMountedRidingBonus(false);
                // Build a replacement PartArray without destroying the original: failure can restore exact references.
                PhysicsObj.PartArray = null;
                PhysicsObj.State &= ~ModelFlags;
                if (!PhysicsObj.InitNullObject(profile.SetupId) || !PhysicsObj.SetMotionTableID(profile.MotionTableId)) throw new InvalidOperationException("Unable to initialize the mount physics rig.");
                PhysicsObj.SetScaleStatic(1.0f);
                PhysicsObj.HasDefaultScript = PhysicsObj.PartArray.Setup._dat.DefaultScript != 0;
                PhysicsObj.PartArray.SetCellID(position.ObjCellID);
                PhysicsObj.PartArray.SetFrame(position.Frame);
                var fit = PhysicsObj.SetPosition(new SetPosition(new PhysicsPosition(position), SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
                if (fit != SetPositionError.OK || PhysicsObj.CurCell == null) throw new InvalidOperationException("There is not enough room for this mount here.");
                PhysicsObj.recalc_cross_cells();
                Location = new ACE.Entity.Position(PhysicsObj.Position.ObjCellID, PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation);
                SetStance(MotionStance.NonCombat, false);
                BroadcastMountTransition();
                SaveMountStamina(saved);
                message = $"Mounted {profile.Name}. Use the same summoning item or @dismount to return to your normal body. " + GetMountedStatsDescription();
                return true;
            }
            catch (Exception error)
            {
                RestoreMountPhysics(saved, position);
                message = "Unable to mount: " + error.Message;
                Console.Error.WriteLine($"Mount transition failed for {Guid}: {error}");
                return false;
            }
            finally { mountTransition = false; }
        }

        private const PhysicsState ModelFlags = PhysicsState.HasDefaultAnim | PhysicsState.HasDefaultScript;

        public bool Dismount(MountDismountReason reason = MountDismountReason.Requested, bool broadcast = true)
        {
            if (mountRuntime == null || mountTransition) return false;
            var wasFlying = IsMountFlying;
            var flightInstance = MountFlightSafePosition?.InstanceId ?? Location?.InstanceId ?? 0;
            var returnPosition = PhysicsObj == null ? null : new PhysicsPosition(PhysicsObj.Position);
            if (!PrepareMountFlightDismount(reason, ref returnPosition)) return false;
            mountTransition = true;
            var saved = mountRuntime;
            try
            {
                AdvanceMountStamina(true);
                SaveMountStamina(saved);
                ResetMountedMovement();
                RestoreMountPhysics(saved, returnPosition);
                if (wasFlying && PhysicsObj != null && returnPosition != null)
                {
                    using var instanceScope = LScape.PushInstance(flightInstance);
                    var fit = PhysicsObj.SetPosition(new SetPosition(new PhysicsPosition(returnPosition), SetPositionFlags.Placement | SetPositionFlags.DontCreateCells));
                    if (fit != SetPositionError.OK || PhysicsObj.CurCell == null)
                        throw new InvalidOperationException("Unable to restore the validated ground position after flight.");
                    PhysicsObj.recalc_cross_cells();
                    Location = new ACE.Entity.Position(PhysicsObj.Position.ObjCellID, PhysicsObj.Position.Frame.Origin, PhysicsObj.Position.Frame.Orientation) {InstanceId = flightInstance};
                    if (CurrentLandblock != null && (CurrentLandblock.Id.Raw != Location.LandblockId.Raw || CurrentLandblock.InstanceId != flightInstance))
                        LandblockManager.RelocateObjectForPhysics(this, false);
                }
                SetStance(MotionStance.NonCombat, false);
                if (broadcast && PhysicsObj != null) BroadcastMountTransition();
                return true;
            }
            finally { mountRuntime = null; mountTransition = false; }
        }

        private void RestoreMountPhysics(MountRuntime saved, PhysicsPosition position)
        {
            mountRuntime = null;
            RefreshMountedRidingBonus(false);
            if (PhysicsObj == null) return;
            PhysicsObj.remove_shadows_from_cells();
            PhysicsObj.PartArray = saved.OriginalParts;
            PhysicsObj.MovementManager = saved.OriginalMovement;
            PhysicsObj.State = (PhysicsObj.State & ~ModelFlags) | saved.OriginalModelFlags;
            PhysicsObj.HasDefaultScript = saved.OriginalHasDefaultScript;
            float currentScale = (float?)GetProperty(PropertyFloat.DefaultScale) ?? 1.0f;
            PhysicsObj.SetScaleStatic(currentScale / saved.OriginalPropertyScale * saved.OriginalPhysicsScale);
            if (position != null)
            {
                PhysicsObj.PartArray.SetCellID(position.ObjCellID);
                PhysicsObj.PartArray.SetFrame(position.Frame);
                PhysicsObj.Position = position;
                Location = new ACE.Entity.Position(position.ObjCellID, position.Frame.Origin, position.Frame.Orientation);
            }
            PhysicsObj.recalc_cross_cells();
        }

        private void BroadcastMountTransition()
        {
            // A recreated owner must retain client control, rather than enter server-controlled motion.
            CurrentMotionState = new Motion(MotionStance.NonCombat, MotionCommand.Ready) { IsAutonomous = true };
            CurrentMovementData = new MovementData(this, CurrentMotionState);

            EnqueueBroadcast(false, new GameMessageUpdateObject(this), new GameMessageObjDescEvent(this),
                new GameMessageUpdateMotion(this, CurrentMotionState));
            if (EnqueueBroadcastMotion_Physics && FastTick) ApplyPhysicsMotion(CurrentMotionState);

            if (MountOwnerRefreshPending)
                mountOwnerRefreshQueued = true;
            else
                BeginMountOwnerRefresh();
        }

        private void BeginMountOwnerRefresh()
        {
            BeginMountOwnerEvents();
            MountOwnerRefreshPending = true;
            CurrentMotionState.IsAutonomous = true;
            Session.Network.EnqueueSend(new GameMessageUpdateObject(this), new GameMessageObjDescEvent(this),
                new GameMessageUpdateMotion(this, CurrentMotionState));
            // Deleting the client's old player can mark its contained objects for deletion.
            // The client cannot send LoginComplete until every owned item exists again.
            SendInventoryAndWieldedItems();
            TraceMountOwnerRefresh("owner and owned-item objects queued");
        }

        /// <summary>Consumes only the native acknowledgement of an outstanding owner recreation.</summary>
        private bool CompleteMountOwnerRefresh()
        {
            if (!MountOwnerRefreshPending) return false;
            TraceMountOwnerRefresh("owner acknowledgement received");
            MountOwnerRefreshPending = false;
            if (IsLoggingOut || Session?.Player != this)
            {
                mountOwnerRefreshQueued = false;
                mountDeferredTeleport = null;
                AbandonMountOwnerEvents();
                return true;
            }
            if (mountOwnerRefreshQueued)
            {
                // LoginComplete has no generation field. Never overlap two owner recreations.
                mountOwnerRefreshQueued = false;
                BeginMountOwnerRefresh();
                return true;
            }

            // SmartboxQueue and UIQueue have independent ordering. The client ACK proves that
            // UpdateObject has finished before this UI snapshot can repopulate its empty PlayerDesc.
            CompleteMountOwnerEvents(() =>
            {
                Session.Network.EnqueueSend(new GameEventPlayerDescription(Session));
                SendInventoryAndWieldedItems();
                SendPropertyUpdatesAndOverrides();
                EnqueueBroadcastPhysicsState();
            });
            TraceMountOwnerRefresh("private character snapshot queued");

            var deferred = mountDeferredTeleport;
            var fromPortal = mountDeferredTeleportFromPortal;
            mountDeferredTeleport = null;
            if (deferred != null) Teleport(deferred, fromPortal);
            return true;
        }

        private void TraceMountOwnerRefresh(string stage)
        {
            if (System.Environment.GetEnvironmentVariable("GROMNIE_MOUNTS_TRACE") != "1") return;
            Console.WriteLine($"[MountRefresh] {Guid} {stage}; mounted={IsMounted}; pending={MountOwnerRefreshPending}; queued={mountOwnerRefreshQueued}; teleporting={Teleporting}; inventory={Inventory.Count}; equipped={EquippedObjects.Count}; nextEvent={mountOwnerNextWireSequence}; bufferedEvents={mountOwnerEventBuffer.Count}");
        }

        private bool DeferTeleportForMountRefresh(ACE.Entity.Position destination, bool fromPortal)
        {
            if (!MountOwnerRefreshPending) return false;
            // A real teleport uses the same untagged ACK. Dispatch it only after this refresh.
            mountDeferredTeleport = new ACE.Entity.Position(destination);
            mountDeferredTeleportFromPortal = fromPortal;
            return true;
        }
    }
}
