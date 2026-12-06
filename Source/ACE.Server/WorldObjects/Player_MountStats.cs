using System;
using System.Diagnostics;
using System.Globalization;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Managers;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        public string MountedCommandKey => mountRuntime?.Profile.CommandKey ?? mountRuntime?.Profile.Key;

        public bool TryMountFromDevice(string key, MountDevice device, out string message)
        {
            if (device == null || FindObject(device.Guid.Full, SearchLocations.MyInventory) != device ||
                !MountManager.TryGetDevice(device.WeenieClassId, out var binding) ||
                !string.Equals(binding.CommandKey, key, StringComparison.OrdinalIgnoreCase))
            {
                message = "Carry the matching mount summoning item in your inventory.";
                return false;
            }
            if (IsMounted)
            {
                if (!string.Equals(MountedCommandKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    message = "Dismiss your current mount before summoning another.";
                    return false;
                }
                if (MountOwnerRefreshPending || mountTransition || IsBusy || Teleporting || IsDead || IsLoggingOut)
                {
                    message = "Your character model is still refreshing. Try again in a moment.";
                    return false;
                }
                var dismissed = Dismount();
                message = dismissed ? "Dismounted." : IsMountFlying
                    ? "Descend onto solid ground before dismissing your mount." : "Your mount cannot be dismissed yet.";
                return dismissed;
            }
            return TryMount(key, device, out message);
        }

        private static double MountStatsClock => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        private bool CheckMountRidingRequirement(MountStatsDefinition stats, out string message)
        {
            message = null;
            if (stats.RequiredRiding == 0) return true;
            if (!HasRidingSkillTable)
            {
                message = "The server's matched DATs must include the Riding skill for this mount.";
                return false;
            }
            EnsureRidingSkill();
            var riding = GetCreatureSkill(Skill.Riding).Current;
            if (riding >= stats.RequiredRiding) return true;
            message = $"This mount requires Riding {stats.RequiredRiding}; your current Riding is {riding}.";
            return false;
        }

        private static double LoadMountStamina(MountStatsDefinition stats, MountDevice device)
        {
            if (stats.MaximumStamina <= 0) return 0;
            var value = device?.GetProperty(PropertyFloat.MountStamina);
            // Only a missing persistent property is new. A stored zero is an exhausted mount.
            return value.HasValue ? double.IsFinite(value.Value) ? Math.Clamp(value.Value, 0, stats.MaximumStamina) : 0 : stats.MaximumStamina;
        }

        private void SaveMountStamina(MountRuntime runtime)
        {
            if (runtime?.Device == null || runtime.Stats.MaximumStamina <= 0 || runtime.Device.IsDestroyed ||
                FindObject(runtime.Device.Guid.Full, SearchLocations.MyInventory) != runtime.Device) return;
            var value = Math.Clamp(runtime.Stamina, 0, runtime.Stats.MaximumStamina);
            if (runtime.Device.GetProperty(PropertyFloat.MountStamina) != value)
                runtime.Device.SetProperty(PropertyFloat.MountStamina, value);
        }

        private void AdvanceMountStamina(bool force = false)
        {
            var runtime = mountRuntime;
            if (runtime == null || runtime.Stats.MaximumStamina <= 0) return;
            if (runtime.Device != null && (runtime.Device.IsDestroyed || FindObject(runtime.Device.Guid.Full, SearchLocations.MyInventory) != runtime.Device)) return;
            var now = MountStatsClock;
            var elapsed = now - runtime.StaminaClock;
            if (elapsed <= 0 || !force && elapsed < 1) return;
            runtime.StaminaClock = now;
            // A held run key against a wall does not count as travel. Walking does not spend or restore energy.
            var velocity = PhysicsObj?.CachedVelocity ?? System.Numerics.Vector3.Zero;
            var moving = velocity.LengthSquared() > 0.0025f;
            var raw = CurrentMoveToState?.RawMotionState;
            // Native WalkForward + HoldKey.Run is interpreted as RunForward by the movement manager.
            var interpreted = PhysicsObj?.MovementManager?.MotionInterpreter?.InterpretedState;
            var command = (MotionCommand)(interpreted?.ForwardCommand ?? (uint)(raw?.ForwardCommand ?? MotionCommand.Ready));
            var running = moving && command == MotionCommand.RunForward;
            var resting = !moving && !IsMountFlying &&
                (command == MotionCommand.Ready || command == MotionCommand.Invalid || command == MotionCommand.Stop);
            runtime.Stamina = runtime.Stats.AdvanceStamina(runtime.Stamina, elapsed, running, resting);
            var wasExhausted = runtime.Exhausted;
            if (runtime.Stamina <= 0) runtime.Exhausted = true;
            else if (runtime.Stamina >= runtime.Stats.ResumeStaminaThreshold) runtime.Exhausted = false;
            SaveMountStamina(runtime);
            if (runtime.Exhausted != wasExhausted)
            {
                RefreshMountedRidingBonus();
                SendMessage(runtime.Exhausted
                    ? "Your mount is tired. Its speed bonus is paused; stop on the ground to recover stamina."
                    : "Your mount has recovered enough stamina for its speed bonus.", ChatMessageType.System);
            }
        }

        public string GetMountedStatsDescription()
        {
            if (mountRuntime == null) return "You are not mounted. Examine a mount summoning item for its stats.";
            var runtime = mountRuntime;
            var energy = runtime.Stats.MaximumStamina > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}", runtime.Stamina, runtime.Stats.MaximumStamina)
                : "unlimited";
            return $"{runtime.Profile.Name}: requires Riding {runtime.Stats.RequiredRiding}; current mounted Run bonus +{MountedRidingRunBonus}; mount stamina {energy}.";
        }
    }
}
