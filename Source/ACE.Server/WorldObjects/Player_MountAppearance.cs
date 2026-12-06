using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ACE.DatLoader;
using ACE.DatLoader.Entity;
using ACE.DatLoader.FileTypes;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Models;
using ObjDesc = ACE.Entity.ObjDesc;

namespace ACE.Server.WorldObjects
{
    public partial class Player
    {
        /// <summary>Clothing tables use the real native body while physics uses the combined setup.</summary>
        internal uint MountClothingSetupId => IsMounted ? MountAppearanceSetupId : SetupTableId;

        public override ObjDesc CalculateObjDesc()
        {
            var appearance = base.CalculateObjDesc();
            if (!IsMounted)
                return appearance;

            var body = DatManager.PortalDat.ReadFromDat<SetupModel>(MountAppearanceSetupId);
            return ComposeMountedAppearance(appearance, body.Parts, MountRiderPartCount);
        }

        /// <summary>
        /// Use original body meshes for every rider slot, so face/clothing texture replacements
        /// retain their original surface-texture IDs. Suffix slots stay on the private mount setup.
        /// </summary>
        internal static ObjDesc ComposeMountedAppearance(ObjDesc appearance, IReadOnlyList<uint> bodyParts, int riderPartCount)
        {
            if (appearance == null || bodyParts == null || riderPartCount < 1 || riderPartCount > byte.MaxValue || bodyParts.Count != riderPartCount)
                throw new InvalidOperationException("Mounted appearance requires the complete verified native rider prefix.");

            var result = new ObjDesc { PaletteID = appearance.PaletteID };
            result.SubPalettes.AddRange(appearance.SubPalettes.Select(p => p.Clone()));
            result.TextureChanges.AddRange(appearance.TextureChanges.Where(p => p.PartIndex < riderPartCount).Select(p => p.Clone()));

            for (var i = 0; i < riderPartCount; i++)
            {
                if ((bodyParts[i] >> 24) != 1)
                    throw new InvalidOperationException("The original rider setup has an invalid body mesh.");
                result.AnimPartChanges.Add(new PropertiesAnimPart { Index = (byte)i, AnimationId = bodyParts[i] });
            }

            // Preserve the native layer order: later equipment/head/body-style entries win.
            result.AnimPartChanges.AddRange(appearance.AnimPartChanges.Where(p => p.Index < riderPartCount).Select(p => p.Clone()));
            if (result.AnimPartChanges.Count > byte.MaxValue || result.TextureChanges.Count > byte.MaxValue || result.SubPalettes.Count > byte.MaxValue)
                throw new InvalidOperationException("Mounted appearance exceeds the client model-description limits.");
            return result;
        }

        /// <summary>Checks actual source bodies before changing setup/physics state.</summary>
        public static bool CanUseMountAppearance(uint originalSetupId, uint sampledRiderSetupId, int riderPartCount, out string reason)
        {
            if (originalSetupId != sampledRiderSetupId || !TryGetMountRiderSource(originalSetupId, out var source) ||
                riderPartCount < 1 || riderPartCount > byte.MaxValue)
            {
                reason = "This mount needs a fitted variant for your exact native body.";
                return false;
            }
            try
            {
                var body = DatManager.PortalDat.ReadFromDat<SetupModel>(originalSetupId);
                var sample = DatManager.PortalDat.ReadFromDat<SetupModel>(sampledRiderSetupId);
                if (body.Parts.Count != riderPartCount || sample.Parts.Count != riderPartCount || !body.ParentIndex.SequenceEqual(sample.ParentIndex))
                {
                    reason = "The current body and sampled rider use different part layouts.";
                    return false;
                }
                if (source.MotionTables.Count == 0 || source.MotionTables.Any(id => id == 0))
                {
                    reason = "The rider body has no verified native animation policy.";
                    return false;
                }
                bool SameBindings(Dictionary<int, LocationType> a, Dictionary<int, LocationType> b) =>
                    a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var location) && p.Value.PartId == location.PartId &&
                        Vector3.DistanceSquared(p.Value.Frame.Origin, location.Frame.Origin) <= 0.000001f &&
                        Math.Abs(Quaternion.Dot(p.Value.Frame.Orientation, location.Frame.Orientation)) >= 0.9999f);
                if (!SameBindings(body.HoldingLocations, sample.HoldingLocations) || !SameBindings(body.ConnectionPoints, sample.ConnectionPoints))
                {
                    reason = "The current body's attachment slots do not align with the sampled rider.";
                    return false;
                }
                // Shared motion IDs alone are insufficient: compare every available common placement.
                var placements = body.PlacementFrames.Keys.Intersect(sample.PlacementFrames.Keys).ToArray();
                if (placements.Length == 0 || placements.Any(key => !Aligned(body.PlacementFrames[key], sample.PlacementFrames[key], riderPartCount)))
                {
                    reason = "The current body's joint placements need a separate sampled rider variant.";
                    return false;
                }
                reason = "Verified exact playable body, native animation policy, part layout and attachment alignment.";
                return true;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                reason = "The source body could not be validated: " + error.Message;
                return false;
            }
        }

        private static bool Aligned(PlacementType a, PlacementType b, int count)
        {
            if (a.AnimFrame.Frames.Count != count || b.AnimFrame.Frames.Count != count)
                return false;
            for (var i = 0; i < count; i++)
            {
                var x = a.AnimFrame.Frames[i];
                var y = b.AnimFrame.Frames[i];
                if (Vector3.DistanceSquared(x.Origin, y.Origin) > 0.000001f || Math.Abs(Quaternion.Dot(x.Orientation, y.Orientation)) < 0.9999f)
                    return false;
            }
            return true;
        }
    }
}
