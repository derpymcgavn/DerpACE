using ACE.DatLoader;
using ACE.DatLoader.FileTypes;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;

namespace ACE.Server.WorldObjects
{
    partial class WorldObject
    {
        /// <summary>
        /// Resolves a cosmetic alternate GfxObj for a marked, single-part melee item.
        /// The saved Setup and anim-part changes are never mutated. Invalid ON IDs
        /// explicitly resolve to the canonical OFF mesh rather than a stale blade.
        /// </summary>
        internal bool TryGetCombatAppearance(out uint offMesh, out uint onMesh)
        {
            offMesh = onMesh = 0;
            var appearance = GetProperty(PropertyDataId.CombatAppearance);
            if (!appearance.HasValue || !(this is MeleeWeapon))
                return false;

            var portal = DatManager.PortalDat;
            if (portal == null || (SetupTableId >> 24) != 0x02 || !portal.AllFiles.ContainsKey(SetupTableId))
                return false;

            var setup = portal.ReadFromDat<SetupModel>(SetupTableId);
            if (setup.Parts.Count != 1 || (setup.Parts[0] >> 24) != 0x01 || !portal.AllFiles.ContainsKey(setup.Parts[0]))
                return false;

            offMesh = onMesh = setup.Parts[0];
            if ((appearance.Value >> 24) == 0x01 && portal.AllFiles.ContainsKey(appearance.Value))
                onMesh = appearance.Value;
            return true;
        }

        internal bool IsCombatAppearanceActive
        {
            get
            {
                var owner = Wielder as Creature;
                var location = CurrentWieldedLocation ?? EquipMask.None;
                return owner != null &&
                    (owner.CombatMode == CombatMode.Melee || owner.CombatMode == CombatMode.Missile || owner.CombatMode == CombatMode.Magic) &&
                    (location & (EquipMask.MeleeWeapon | EquipMask.Shield | EquipMask.TwoHanded)) != 0 &&
                    owner.EquippedObjects.TryGetValue(Guid, out var equipped) && ReferenceEquals(equipped, this);
            }
        }

        /// <summary>
        /// Shared by initial creation and F625 model updates, so observers do not
        /// depend on having witnessed the combat transition. This only edits the
        /// freshly calculated description, never Biota or the cached native Setup.
        /// </summary>
        private void ApplyCombatAppearance(ObjDesc description)
        {
            if (!TryGetCombatAppearance(out var offMesh, out var onMesh))
                return;

            description.AnimPartChanges.RemoveAll(part => part.Index == 0);
            description.AnimPartChanges.Add(new PropertiesAnimPart
            {
                Index = 0,
                AnimationId = IsCombatAppearanceActive ? onMesh : offMesh
            });
        }
    }
}
