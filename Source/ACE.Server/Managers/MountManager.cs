using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ACE.DatLoader;
using ACE.DatLoader.FileTypes;
using ACE.Entity.Enum;
using ACE.Server.WorldObjects;

namespace ACE.Server.Managers
{
    public sealed class MountConfiguration
    {
        public int Version { get; set; } = 1;
        public bool Enabled { get; set; }
        public List<MountProfile> Profiles { get; set; } = new List<MountProfile>();
        public bool AllowCommandMounting { get; set; } = true;
        public List<MountDeviceBinding> Devices { get; set; } = new List<MountDeviceBinding>();
        public List<MountStatsDefinition> Stats { get; set; } = new List<MountStatsDefinition>();
    }

    /// <summary>Explicit server-side WCID binding; the client still sees an ordinary Generic item.</summary>
    public sealed class MountDeviceBinding
    {
        public uint Wcid { get; set; }
        public string CommandKey { get; set; }
        internal MountDeviceBinding Copy() => (MountDeviceBinding)MemberwiseClone();
    }

    public sealed class MountProfile
    {
        public string Key { get; set; }
        public string CommandKey { get; set; }
        public string Name { get; set; }
        public uint SetupId { get; set; }
        public uint MotionTableId { get; set; }
        public uint FlightMotionTableId { get; set; }
        public uint RiderSetupId { get; set; }
        public int RiderPartCount { get; set; }
        public string RiderKey { get; set; }
        public string RiderName { get; set; }
        public float NativeRiderScale { get; set; } = 1.0f;
        public int PartCount { get; set; }
        internal MountProfile Copy() => (MountProfile)MemberwiseClone();
    }

    // A shard-local registry. IDs are validated against the server's loaded DATs before use.
    public static class MountManager
    {
        private static readonly object Sync = new object();
        private static Dictionary<string, MountProfile> profiles = new Dictionary<string, MountProfile>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<uint, MountDeviceBinding> devices = new Dictionary<uint, MountDeviceBinding>();
        private static Dictionary<string, MountStatsDefinition> stats = new Dictionary<string, MountStatsDefinition>(StringComparer.OrdinalIgnoreCase);
        private static bool allowCommandMounting = true;
        private static bool initialized;
        private static bool enabled;
        private static string unavailable = "Mounts are not configured on this shard.";
        public static string ConfigurationPath => System.Environment.GetEnvironmentVariable("GROMNIE_MOUNTS_CONFIG") ?? Path.Combine(AppContext.BaseDirectory, "mounts.json");
        public static bool AllowCommandMounting { get { EnsureInitialized(); lock (Sync) return allowCommandMounting; } }

        public static bool TryGetDevice(uint wcid, out MountDeviceBinding binding)
        {
            EnsureInitialized();
            lock (Sync)
            {
                binding = null;
                if (!enabled || !devices.TryGetValue(wcid, out var found)) return false;
                binding = found.Copy();
                return true;
            }
        }

        public static MountStatsDefinition GetStatsFor(string commandKey)
        {
            EnsureInitialized();
            lock (Sync)
                return commandKey != null && stats.TryGetValue(commandKey, out var found)
                    ? found.Copy() : new MountStatsDefinition { CommandKey = commandKey };
        }

        public static IReadOnlyList<MountProfile> Profiles
        {
            get { EnsureInitialized(); lock (Sync) return profiles.Values.Select(p => p.Copy()).ToArray(); }
        }

        public static void Initialize(string configPath)
        {
            if (new FileInfo(configPath).Length > 1024 * 1024) throw new InvalidDataException("Mount configuration exceeds 1 MiB.");
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
            options.Converters.Add(new MountIdConverter());
            var config = JsonSerializer.Deserialize<MountConfiguration>(File.ReadAllText(configPath), options) ?? throw new InvalidDataException("Empty mount configuration.");
            if (config.Version != 1 || config.Profiles == null || config.Profiles.Count > 2048 || config.Devices == null || config.Devices.Count > 2048 || config.Stats == null || config.Stats.Count > 2048) throw new InvalidDataException("Unsupported mount configuration.");
            var next = new Dictionary<string, MountProfile>(StringComparer.OrdinalIgnoreCase);
            var nextDevices = new Dictionary<uint, MountDeviceBinding>();
            var nextStats = new Dictionary<string, MountStatsDefinition>(StringComparer.OrdinalIgnoreCase);
            var commandBindings = new HashSet<(uint RiderSetupId, string CommandKey)>();
            if (config.Enabled)
            {
                if (DatManager.PortalDat == null) throw new InvalidOperationException("Load the mount DATs before initializing mounts.");
                if (config.Profiles.Count == 0) throw new InvalidDataException("Enabled mounts need at least one profile.");
                foreach (var profile in config.Profiles)
                {
                    Validate(profile);
                    if (!next.TryAdd(profile.Key, profile)) throw new InvalidDataException("Duplicate mount profile key.");
                    if (!commandBindings.Add((profile.RiderSetupId, (profile.CommandKey ?? profile.Key).ToUpperInvariant())))
                        throw new InvalidDataException("Duplicate mount command and rider body binding.");
                }
            }
            var families = config.Profiles.Where(p => p != null).Select(p => p.CommandKey ?? p.Key).Where(k => !string.IsNullOrWhiteSpace(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in config.Stats)
            {
                if (definition == null) throw new InvalidDataException("Null mount stats definition.");
                definition.Validate();
                if (!families.Contains(definition.CommandKey) || !nextStats.TryAdd(definition.CommandKey, definition.Copy()))
                    throw new InvalidDataException("Mount stats require one unique known command family.");
            }
            foreach (var binding in config.Devices)
            {
                if (binding == null || binding.Wcid == 0 || string.IsNullOrWhiteSpace(binding.CommandKey) || binding.CommandKey.Length > 64 || binding.CommandKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') || !families.Contains(binding.CommandKey) || !nextDevices.TryAdd(binding.Wcid, binding.Copy()))
                    throw new InvalidDataException("Mount devices require unique nonzero WCIDs and known command families.");
            }
            lock (Sync)
            {
                profiles = next;
                devices = nextDevices;
                stats = nextStats;
                allowCommandMounting = config.AllowCommandMounting;
                enabled = config.Enabled;
                initialized = true;
                unavailable = enabled ? null : "Mounts are disabled on this shard.";
            }
        }

        public static bool TryGet(string key, out MountProfile profile, out string reason)
            => TryGet(key, 0, out profile, out reason);

        public static bool TryGet(string key, uint appearanceSetup, out MountProfile profile, out string reason)
        {
            EnsureInitialized();
            lock (Sync)
            {
                profile = null;
                reason = unavailable;
                if (!enabled) return false;
                if (appearanceSetup != 0)
                {
                    // A compatible-looking human fallback is unsafe for a different playable body.
                    profile = profiles.Values.FirstOrDefault(p => p.RiderSetupId == appearanceSetup &&
                        (string.Equals(p.CommandKey ?? p.Key, key, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)));
                    if (profile == null) { reason = "Unknown mount or no fitted variant for your exact body. Use @mount list."; return false; }
                }
                else if (!profiles.TryGetValue(key ?? "", out profile)) { reason = "Unknown mount. Use @mount list."; return false; }
                profile = profile.Copy();
                reason = null;
                return true;
            }
        }

        private static void EnsureInitialized()
        {
            lock (Sync)
            {
                if (initialized) return;
                initialized = true;
                try
                {
                    if (File.Exists(ConfigurationPath)) Initialize(ConfigurationPath);
                }
                catch (Exception error) when (error is IOException || error is JsonException || error is InvalidOperationException || error is ArgumentException || error is FormatException || error is OverflowException)
                {
                    enabled = false;
                    unavailable = "Mount configuration or DAT validation failed. Ask your shard operator.";
                    Console.Error.WriteLine("Mount initialization: " + error.Message);
                }
            }
        }

        private static void Validate(MountProfile p)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Key) || p.Key.Length > 100 || p.Key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) throw new InvalidDataException("Invalid mount profile key.");
            if (p.CommandKey != null && (p.CommandKey.Length == 0 || p.CommandKey.Length > 64 || p.CommandKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))) throw new InvalidDataException("Invalid mount command key.");
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 100) throw new InvalidDataException("Invalid mount profile name.");
            RequireType(p.SetupId, 2); RequireType(p.RiderSetupId, 2); RequireType(p.MotionTableId, 9);
            var setup = Read<SetupModel>(p.SetupId);
            var rider = Read<SetupModel>(p.RiderSetupId);
            bool legacyHuman = p.RiderSetupId == (uint)SetupConst.HumanMale || p.RiderSetupId == (uint)SetupConst.HumanFemale;
            if (legacyHuman && p.RiderPartCount == 0) p.RiderPartCount = rider.Parts.Count;
            if (p.RiderPartCount < 1 || p.RiderPartCount > byte.MaxValue || p.PartCount <= p.RiderPartCount || p.PartCount > 256) throw new InvalidDataException("Invalid mount profile topology.");
            if (!Player.TryGetMountRiderSource(p.RiderSetupId, out var nativeRider)) throw new InvalidDataException("Mount rider is not a legal non-Olthoi chargen/barber body.");
            if (!legacyHuman && (string.IsNullOrWhiteSpace(p.RiderKey) || string.IsNullOrWhiteSpace(p.RiderName)) ||
                p.RiderKey != null && (p.RiderKey.Length > 64 || p.RiderKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) ||
                p.RiderName != null && p.RiderName.Length > 100 || !float.IsFinite(p.NativeRiderScale) || Math.Abs(p.NativeRiderScale - nativeRider.NativeScale) > 0.0001f)
                throw new InvalidDataException("Mount rider identity or native chargen scale is missing or inconsistent.");
            var motion = Read<MotionTable>(p.MotionTableId);
            if (rider.Parts.Count != p.RiderPartCount || setup.Parts.Count != p.PartCount || setup.DefaultScale.Count != p.PartCount || setup.DefaultMotionTable != p.MotionTableId) throw new InvalidDataException("Mount setup/profile bindings do not match the loaded DATs.");
            ValidateRiderBindings(rider, setup, p.RiderPartCount);
            // Body-aware packs promise native visible size, not just proportional limbs.
            // Keep the historical uniform-scale contract for older human-only registries.
            if (!string.IsNullOrWhiteSpace(p.RiderKey))
                ValidateNativeRiderScale(rider, setup, p.RiderPartCount, nativeRider.NativeScale);
            if (!float.IsFinite(setup.Height) || !float.IsFinite(setup.Radius) || setup.Height <= 0 || setup.Radius <= 0 ||
                setup.Spheres.Count + setup.CylSpheres.Count == 0 ||
                setup.Spheres.Any(s => !float.IsFinite(s.Radius) || s.Radius <= 0) ||
                setup.CylSpheres.Any(s => !float.IsFinite(s.Radius) || s.Radius <= 0 || !float.IsFinite(s.Height) || s.Height < 0))
                throw new InvalidDataException("A riding mount needs finite, positive grounded collision shapes.");
            if (motion.DefaultStyle != (uint)MotionStance.NonCombat) throw new InvalidDataException("Mount motion table must use NonCombat.");
            foreach (uint command in new uint[] { 3, 5, 6, 7 })
                if (!motion.Cycles.TryGetValue(((uint)MotionStance.NonCombat << 16) | command, out var cycle) || cycle.Anims == null || cycle.Anims.Count == 0)
                    throw new InvalidDataException("Mount DATs need nonempty idle, forward, backward and run cycles.");
            foreach (uint command in new uint[] { 13, 14, 15, 16 })
                if (!motion.Modifiers.ContainsKey(command)) throw new InvalidDataException("Mount DATs need native turn and sidestep modifiers.");
            if (p.FlightMotionTableId != 0)
            {
                RequireType(p.FlightMotionTableId, 9);
                if (p.FlightMotionTableId == p.MotionTableId) throw new InvalidDataException("Flight needs a separate motion table; ground movement must remain intact.");
                ValidateFlightMotion(motion, Read<MotionTable>(p.FlightMotionTableId));
            }
            var referenced = motion.Cycles.Values.Concat(motion.Modifiers.Values).Concat(motion.Links.Values.SelectMany(v => v.Values));
            foreach (var segment in referenced.SelectMany(v => v.Anims))
            {
                var clip = Read<Animation>(segment.AnimId);
                if (clip.NumParts != p.PartCount || clip.NumFrames == 0) throw new InvalidDataException("Mount clip and setup have different part counts.");
            }
            // Palette substitutions have object-wide scope. A paletted suffix would inherit rider dyes.
            foreach (uint model in setup.Parts.Skip(p.RiderPartCount).Distinct())
            {
                var mesh = Read<GfxObj>(model);
                if (mesh.DIDDegrade != 0) throw new InvalidDataException("Mount LOD meshes are not palette-isolated. Build the riding-ready DAT pack.");
                foreach (uint surfaceId in mesh.Surfaces.Distinct())
                {
                    var surface = Read<Surface>(surfaceId);
                    if (!surface.Type.HasFlag(SurfaceType.Base1Image) && !surface.Type.HasFlag(SurfaceType.Base1ClipMap)) continue;
                    if (surface.OrigPaletteId != 0) throw new InvalidDataException("Mount colors are not isolated from rider palettes. Build the riding-ready DAT pack.");
                    foreach (uint imageId in Read<SurfaceTexture>(surface.OrigTextureId).Textures)
                    {
                        var image = Read<Texture>(imageId);
                        if (image.Format == SurfacePixelFormat.PFID_P8 || image.Format == SurfacePixelFormat.PFID_INDEX16) throw new InvalidDataException("Mount suffix has an indexed texture; rider dyes would recolor it.");
                    }
                }
            }
        }

        private static void ValidateFlightMotion(MotionTable ground, MotionTable flight)
        {
            bool Same(ACE.DatLoader.Entity.MotionData a, ACE.DatLoader.Entity.MotionData b) =>
                a.Bitfield == b.Bitfield && a.Flags == b.Flags && a.Velocity == b.Velocity && a.Omega == b.Omega &&
                a.Anims.Count == b.Anims.Count && a.Anims.Select((v,i) => v.AnimId == b.Anims[i].AnimId && v.LowFrame == b.Anims[i].LowFrame && v.HighFrame == b.Anims[i].HighFrame && v.Framerate == b.Anims[i].Framerate).All(v => v);
            if (flight.DefaultStyle != ground.DefaultStyle || flight.StyleDefaults.Count != ground.StyleDefaults.Count ||
                ground.StyleDefaults.Any(p => !flight.StyleDefaults.TryGetValue(p.Key, out var v) || v != p.Value) ||
                flight.Cycles.Count != ground.Cycles.Count || ground.Cycles.Any(p => !flight.Cycles.TryGetValue(p.Key, out var v) || !Same(p.Value,v)) ||
                flight.Links.Count != ground.Links.Count || ground.Links.Any(p => !flight.Links.TryGetValue(p.Key,out var links) || links.Count != p.Value.Count || p.Value.Any(l => !links.TryGetValue(l.Key,out var v) || !Same(l.Value,v))) ||
                flight.Modifiers.Count != ground.Modifiers.Count)
                throw new InvalidDataException("Flight must retain the exact ground styles, native cycles and links.");
            foreach (var entry in ground.Modifiers)
            {
                if (!flight.Modifiers.TryGetValue(entry.Key, out var actual)) throw new InvalidDataException("Missing flight modifier.");
                if (entry.Key == 15 || entry.Key == 16)
                {
                    var expected = new Vector3(0,0,entry.Key == 15 ? 1 : -1);
                    if (actual.Bitfield != entry.Value.Bitfield || actual.Flags != MotionDataFlags.HasVelocity || actual.Anims.Count != 0 || actual.Velocity != expected || actual.Omega != Vector3.Zero)
                        throw new InvalidDataException("Flight vertical modifiers must be independent unit Z velocities without links or angular motion.");
                }
                else if (!Same(entry.Value,actual)) throw new InvalidDataException("Flight changed a non-vertical movement modifier.");
            }
        }

        private static void ValidateRiderBindings(SetupModel rider, SetupModel combined, int prefix)
        {
            float? scale = null;
            for (int i = 0; i < prefix; i++)
            {
                var original = rider.DefaultScale.Count > i ? rider.DefaultScale[i] : Vector3.One;
                var ratio = combined.DefaultScale[i] / original;
                if (!float.IsFinite(ratio.X) || !float.IsFinite(ratio.Y) || !float.IsFinite(ratio.Z) || ratio.X <= 0 ||
                    Math.Abs(ratio.X - ratio.Y) > 0.002f || Math.Abs(ratio.X - ratio.Z) > 0.002f || scale.HasValue && Math.Abs(scale.Value - ratio.X) > 0.002f)
                    throw new InvalidDataException("Mounted rider scale must remain uniform relative to its native body.");
                scale = ratio.X;
            }
            bool Same(Dictionary<int, ACE.DatLoader.Entity.LocationType> native, Dictionary<int, ACE.DatLoader.Entity.LocationType> authored) =>
                native.Count == authored.Count && native.All(pair => authored.TryGetValue(pair.Key, out var entry) &&
                    entry.PartId == pair.Value.PartId && entry.PartId >= 0 && entry.PartId < prefix &&
                    Vector3.DistanceSquared(entry.Frame.Origin, pair.Value.Frame.Origin * scale.Value) <= 0.000001f &&
                    Math.Abs(Quaternion.Dot(entry.Frame.Orientation, pair.Value.Frame.Orientation)) >= 0.9999f);
            if (!Same(rider.HoldingLocations, combined.HoldingLocations) || !Same(rider.ConnectionPoints, combined.ConnectionPoints))
                throw new InvalidDataException("Mounted holding/attachment frames do not match the exact scaled native rider.");
        }

        private static void ValidateNativeRiderScale(SetupModel rider, SetupModel combined, int prefix, float nativeScale)
        {
            // Allow small accumulated float error from pose-basis decomposition only.
            bool Same(float actual, float expected) => float.IsFinite(actual) && float.IsFinite(expected) && expected > 0 &&
                Math.Abs(actual - expected) <= 0.0005f * Math.Max(1.0f, Math.Abs(expected));
            for (int i = 0; i < prefix; i++)
            {
                var original = rider.DefaultScale.Count > i ? rider.DefaultScale[i] : Vector3.One;
                var expected = original * nativeScale;
                var actual = combined.DefaultScale[i];
                if (!Same(actual.X, expected.X) || !Same(actual.Y, expected.Y) || !Same(actual.Z, expected.Z))
                    throw new InvalidDataException("Mounted rider mesh scale must equal its exact native chargen body size.");
            }
        }

        private static T Read<T>(uint id) where T : FileType, new()
        {
            var database = DatManager.PortalDat.AllFiles.ContainsKey(id) ? DatManager.PortalDat : DatManager.HighResDat;
            if (database == null || !database.AllFiles.ContainsKey(id)) throw new InvalidDataException($"Mount DAT asset {id:X8} is missing.");
            return database.ReadFromDat<T>(id) ?? throw new InvalidDataException($"Mount DAT asset {id:X8} could not be read.");
        }

        private static void RequireType(uint id, uint type) { if (id >> 24 != type) throw new InvalidDataException("Mount reference has the wrong DAT type."); }

        private sealed class MountIdConverter : JsonConverter<uint>
        {
            public override uint Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            {
                if (reader.TokenType == JsonTokenType.Number) return reader.GetUInt32();
                var value = reader.GetString() ?? "";
                return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? uint.Parse(value.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : uint.Parse(value, CultureInfo.InvariantCulture);
            }
            public override void Write(Utf8JsonWriter writer, uint value, JsonSerializerOptions options) => writer.WriteStringValue($"0x{value:X8}");
        }
    }
}
