using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Derptide
{
    public sealed class Catalog
    {
        public string[] RetailInstallerUrls { get; set; }
        public string RetailInstallerSha256 { get; set; }
        public string AddonArchiveSha256 { get; set; }
        public Package EndOfRetail { get; set; }
        public World[] Servers { get; set; }

        internal static Catalog Load()
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Derptide.servers.json"))
            using (var reader = new StreamReader(input))
            {
                var catalog = Json.Read<Catalog>(reader.ReadToEnd());
                if (catalog == null || catalog.Servers == null || catalog.Servers.Length != 3 ||
                    !catalog.Servers.Select(world => world.Id).SequenceEqual(new[] { "derptide", "classic", "test" }))
                    throw new InvalidDataException("The setup package has an invalid server list.");
                foreach (var world in catalog.Servers)
                {
                    if (Uri.CheckHostName(world.Host) == UriHostNameType.Unknown || world.Port < 1 || world.Port > 65535)
                        throw new InvalidDataException("The server address is invalid for " + world.Name + ".");
                }
                return catalog;
            }
        }
    }

    public sealed class World
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public bool UseEndOfRetail { get; set; }
        public string Feed { get; set; }
        public Package Package { get; set; }
        public bool OptionalEnglishDat { get; set; }
        public string RequiredClientSha256 { get; set; }
        internal bool MatchesClient(string sha256) => string.IsNullOrEmpty(RequiredClientSha256) ||
            string.Equals(RequiredClientSha256, sha256, StringComparison.OrdinalIgnoreCase);
        internal string Endpoint => string.Format(CultureInfo.InvariantCulture,
            Uri.CheckHostName(Host) == UriHostNameType.IPv6 ? "[{0}]:{1}" : "{0}:{1}", Host, Port);
        internal string AccountKey => Id + "@" + Endpoint.ToLowerInvariant();
        internal bool HasPackageSource => UseEndOfRetail || Package != null || !string.IsNullOrWhiteSpace(Feed);
    }

    public sealed class Package
    {
        public string Version { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public string BundleFile { get; set; }
        public bool OverlayEndOfRetail { get; set; }
        internal bool IsBundled => !string.IsNullOrWhiteSpace(BundleFile);
        internal string Key => Version + "|" + (IsBundled ? BundleFile : Url) + "|" + (Sha256 ?? "").ToUpperInvariant() + "|" + OverlayEndOfRetail;
    }

    public sealed class Installation
    {
        public string Version { get; set; }
        public string PackageKey { get; set; }
        public Dictionary<string, InstalledFile> Files { get; set; }
    }

    public sealed class InstalledFile
    {
        public long Length { get; set; }
        public string Sha256 { get; set; }
    }

    internal static class Json
    {
        internal static T Read<T>(string value) => new JavaScriptSerializer().Deserialize<T>(value);
        internal static string Write(object value) => new JavaScriptSerializer().Serialize(value);

        internal static void WriteAtomic(string path, byte[] value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string next = path + ".new";
            try
            {
                using (var stream = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(value, 0, value.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(next, path, null);
                else File.Move(next, path);
            }
            finally
            {
                if (File.Exists(next)) File.Delete(next);
            }
        }
    }

    public sealed class Account
    {
        public string User { get; set; }
        public string Password { get; set; }
        public override string ToString() => User;
    }

    public sealed class PlayerSettings
    {
        public string LastWorld { get; set; }
        public Dictionary<string, List<Account>> Accounts { get; set; } = new Dictionary<string, List<Account>>();
        public Dictionary<string, string> LastAccount { get; set; } = new Dictionary<string, string>();
    }

    internal sealed class AccountStore
    {
        private readonly string path;
        private readonly PlayerSettings settings;
        internal string LastWorld => settings.LastWorld;

        internal AccountStore(string root)
        {
            path = Path.Combine(root, "accounts.bin");
            if (!File.Exists(path))
            {
                settings = new PlayerSettings();
                return;
            }
            byte[] clear = null;
            try
            {
                clear = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                settings = Json.Read<PlayerSettings>(Encoding.UTF8.GetString(clear));
                if (settings?.Accounts == null || settings.LastAccount == null) throw new InvalidDataException();
            }
            catch (Exception ex) when (ex is CryptographicException || ex is ArgumentException || ex is InvalidDataException || ex is InvalidOperationException)
            {
                throw new InvalidDataException("Windows couldn't open the saved accounts for this user. Keep accounts.bin as a backup before moving it out of the launcher folder and restarting.", ex);
            }
            finally { if (clear != null) Array.Clear(clear, 0, clear.Length); }
        }

        internal IReadOnlyList<Account> Get(World world)
        {
            if (!settings.Accounts.TryGetValue(world.AccountKey, out var rows)) return Array.Empty<Account>();
            return rows.ToArray();
        }

        internal Account Default(World world)
        {
            settings.LastAccount.TryGetValue(world.AccountKey, out var last);
            var rows = Get(world);
            return rows.FirstOrDefault(row => SameUser(row.User, last)) ?? rows.FirstOrDefault();
        }

        internal void Record(World world, string user, string password, bool remember)
        {
            var rows = Get(world).Where(row => !SameUser(row.User, user)).ToList();
            if (remember) rows.Add(new Account { User = user, Password = password });
            settings.Accounts[world.AccountKey] = rows;
            settings.LastWorld = world.Id;
            if (remember) settings.LastAccount[world.AccountKey] = user;
            else if (settings.LastAccount.TryGetValue(world.AccountKey, out var last) && SameUser(last, user))
                settings.LastAccount.Remove(world.AccountKey);
            Save();
        }

        internal void Forget(World world, string user)
        {
            settings.Accounts[world.AccountKey] = Get(world).Where(row => !SameUser(row.User, user)).ToList();
            if (settings.LastAccount.TryGetValue(world.AccountKey, out var last) && SameUser(last, user))
                settings.LastAccount.Remove(world.AccountKey);
            Save();
        }

        private static bool SameUser(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        private void Save()
        {
            var clear = Encoding.UTF8.GetBytes(Json.Write(settings));
            try { Json.WriteAtomic(path, ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(clear, 0, clear.Length); }
        }
    }
}
