using System;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Server.Managers;

namespace ACE.Server.WorldObjects
{
    /// <summary>An ordinary inventory item whose WCID is explicitly bound to a mount command family.</summary>
    public sealed class MountDevice : WorldObject
    {
        public MountDevice(Weenie weenie, ObjectGuid guid) : base(weenie, guid) { }
        public MountDevice(Biota biota) : base(biota) { }

        internal bool IsOwnedUse(Player player) => player != null &&
            ReferenceEquals(player.FindObject(Guid.Full, Player.SearchLocations.MyInventory), this) &&
            WeenieType == WeenieType.Generic && MountManager.TryGetDevice(WeenieClassId, out _);

        public override void OnActivate(WorldObject activator)
        {
            if (activator is not Player player || !IsOwnedUse(player) || !Active) return;
            if (!MountManager.TryGetDevice(WeenieClassId, out var binding)) return;
            // A configured device has a single use action. It never runs pet spawning,
            // arbitrary activation spells/generators or the generic pre-action cooldown.
            if (ActivationResponse != ActivationResponse.Use)
            {
                player.SendMessage("This mount item is not configured for a direct use action.", ChatMessageType.System);
                return;
            }
            bool dismounting = player.IsMounted && string.Equals(player.MountedCommandKey, binding.CommandKey, StringComparison.OrdinalIgnoreCase);
            if (!dismounting)
            {
                var requirements = base.CheckUseRequirements(player);
                if (!requirements.Success)
                {
                    if (requirements.Message != null) player.Session.Network.EnqueueSend(requirements.Message);
                    return;
                }
                if (Structure.HasValue && (Structure.Value <= 0 || MaxStructure.HasValue && (MaxStructure.Value < 0 || Structure.Value > MaxStructure.Value)))
                {
                    player.SendMessage("This mount item does not have a usable charge.", ChatMessageType.System);
                    return;
                }
                if (CooldownId.HasValue && (CooldownId.Value <= 0 || CooldownId.Value > 0x7FFF || !CooldownDuration.HasValue || !double.IsFinite(CooldownDuration.Value) || CooldownDuration.Value < 0 || CooldownDuration.Value > 86400))
                {
                    player.SendMessage("This mount item's cooldown is not configured safely.", ChatMessageType.System);
                    return;
                }
            }

            if (!player.TryMountFromDevice(binding.CommandKey, this, out var message))
            {
                if (message != null) player.SendMessage(message, ChatMessageType.System);
                return;
            }
            if (!dismounting)
            {
                // Null Structure is an unlimited device. Zero remains a persistent exhausted item,
                // so it can still dismiss its active family without spending another charge.
                if (Structure.HasValue) player.UpdateProperty(this, PropertyInt.Structure, Structure.Value - 1);
                player.EnchantmentManager.StartCooldown(this);
            }
            if (message != null) player.SendMessage(message, ChatMessageType.System);
        }
    }
}
