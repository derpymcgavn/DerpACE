using System;
using System.Collections.Generic;
using ACE.DatLoader;
using ACE.Entity.Enum;

namespace ACE.Server.WorldObjects
{
    public partial class Player
    {
        internal sealed class MountRiderSource
        {
            internal uint SetupId;
            internal float NativeScale;
            internal readonly HashSet<uint> MotionTables = new HashSet<uint>();
            internal readonly HashSet<(uint Heritage, int Gender)> Identities = new HashSet<(uint, int)>();
        }

        private static readonly object MountRiderCatalogSync = new object();
        private static object mountRiderCatalogPortal;
        private static Dictionary<uint, MountRiderSource> mountRiderCatalog;

        /// <summary>Only current native chargen/body-style and server-accepted barber setups are playable riders.</summary>
        internal static bool TryGetMountRiderSource(uint setupId, out MountRiderSource source)
        {
            source = null;
            var portal = DatManager.PortalDat;
            if (portal == null) return false;
            lock (MountRiderCatalogSync)
            {
                if (!ReferenceEquals(mountRiderCatalogPortal, portal))
                {
                    var next = new Dictionary<uint, MountRiderSource>();
                    var excluded = new HashSet<uint>();
                    foreach (var heritage in portal.CharGen.HeritageGroups)
                    {
                        if (heritage.Key != (uint)ACE.Entity.Enum.HeritageGroup.Olthoi && heritage.Key != (uint)ACE.Entity.Enum.HeritageGroup.OlthoiAcid) continue;
                        foreach (var sex in heritage.Value.Genders.Values)
                        {
                            excluded.Add(sex.SetupID);
                            foreach (var style in sex.HairStyleList) if (style.AlternateSetup != 0) excluded.Add(style.AlternateSetup);
                        }
                    }

                    foreach (var heritage in portal.CharGen.HeritageGroups)
                    {
                        // These are the eleven current playable non-Olthoi heritages, not NPC/display rigs.
                        if (heritage.Key < (uint)ACE.Entity.Enum.HeritageGroup.Aluvian || heritage.Key > (uint)ACE.Entity.Enum.HeritageGroup.Undead) continue;
                        foreach (var gender in heritage.Value.Genders)
                        {
                            var sex = gender.Value;
                            void Add(uint id)
                            {
                                if (id == 0 || id >> 24 != 2 || excluded.Contains(id)) return;
                                float nativeScale = sex.Scale / 100.0f;
                                if (!float.IsFinite(nativeScale) || nativeScale <= 0) throw new InvalidOperationException("A playable rider has an invalid native chargen scale.");
                                if (!next.TryGetValue(id, out var entry)) next[id] = entry = new MountRiderSource { SetupId = id, NativeScale = nativeScale };
                                if (Math.Abs(entry.NativeScale - nativeScale) > 0.0001f) throw new InvalidOperationException("One rider setup has conflicting native chargen scales.");
                                entry.Identities.Add((heritage.Key, gender.Key));
                                entry.MotionTables.Add(sex.MotionTable);
                                if (heritage.Key == (uint)ACE.Entity.Enum.HeritageGroup.Empyrean)
                                {
                                    entry.MotionTables.Add(ACE.Server.Entity.EmpyreanMotionTables.GetGrounded((ACE.Entity.Enum.Gender)gender.Key));
                                    entry.MotionTables.Add(ACE.Server.Entity.EmpyreanMotionTables.GetFloating((ACE.Entity.Enum.Gender)gender.Key));
                                }
                            }
                            Add(sex.SetupID);
                            foreach (var style in sex.HairStyleList) Add(style.AlternateSetup);
                            if (ValidHeritageSetups.TryGetValue((ACE.Entity.Enum.HeritageGroup)heritage.Key, out var genders) &&
                                genders.TryGetValue((ACE.Entity.Enum.Gender)gender.Key, out var bodyStyles))
                                foreach (uint id in bodyStyles) Add(id);
                        }
                    }
                    mountRiderCatalog = next;
                    mountRiderCatalogPortal = portal;
                }
                return mountRiderCatalog.TryGetValue(setupId, out source);
            }
        }

        private bool IsLegalMountRider(uint setupId, out string reason)
        {
            if (IsOlthoiPlayer || HeritageGroup == ACE.Entity.Enum.HeritageGroup.Olthoi || HeritageGroup == ACE.Entity.Enum.HeritageGroup.OlthoiAcid)
            {
                reason = "Olthoi characters cannot use these mounts.";
                return false;
            }
            if (!TryGetMountRiderSource(setupId, out var body) || !Heritage.HasValue || !Gender.HasValue ||
                !body.Identities.Contains(((uint)Heritage.Value, Gender.Value)))
            {
                reason = "Return to a supported native body for your heritage before mounting.";
                return false;
            }
            reason = null;
            return true;
        }
    }
}
