using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Derptide
{
    internal sealed class GameFiles
    {
        private const string Receipt = "derptide-install.json";
        internal const string BundlePathFile = "bundle-path.txt";
        private const long DownloadLimit = 8L * 1024 * 1024 * 1024;
        private static readonly string[] Required = { "acclient.exe", "client_cell_1.dat", "client_portal.dat", "client_local_English.dat" };
        private static readonly string[] Dependencies = {
            "chatclient.dll", "corestrings.dll", "dbghelp.dll", "glsclient.dll", "Keystone.dll", "KeystoneIMEUI.dll", "MSVCP70.dll", "MSVCP71.dll",
            "msvcr70.dll", "msvci70.dll", "msvcr71.dll", "patchclient.dll", "selfpatch.dll", "theapdll.dll",
            "unicows.dll", "zlib1.dll", "turbine_logo_ac.avi"
        };
        private static readonly HashSet<string> Managed = new HashSet<string>(Required.Concat(Dependencies)
            .Concat(new[] { "client_highres.dat" }), StringComparer.OrdinalIgnoreCase);
        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        private readonly Catalog catalog;
        private readonly string root;

        internal GameFiles(string root, Catalog catalog)
        {
            this.root = root;
            this.catalog = catalog;
        }

        internal string Folder(World world) => Path.Combine(root, "worlds", world.Id);

        internal void Recover(World world)
        {
            string live = Folder(world);
            string previous = live + ".previous";
            if (!Directory.Exists(live) && Directory.Exists(previous)) Directory.Move(previous, live);
            DeleteStage(live + ".staging");
        }

        internal Installation ReadReceipt(World world)
        {
            try
            {
                string path = Path.Combine(Folder(world), Receipt);
                return File.Exists(path) ? Json.Read<Installation>(File.ReadAllText(path)) : null;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is InvalidOperationException)
            { return null; }
        }

        internal bool IsReady(World world, Installation install)
        {
            if (install?.Files == null || !RequiredFor(world).All(install.Files.ContainsKey)) return false;
            bool complete = install.Files.All(pair => Managed.Contains(pair.Key) && pair.Value != null && pair.Value.Length > 0 &&
                File.Exists(Path.Combine(Folder(world), pair.Key)) &&
                new FileInfo(Path.Combine(Folder(world), pair.Key)).Length == pair.Value.Length);
            if (!complete || string.IsNullOrEmpty(world.RequiredClientSha256)) return complete;
            if (!world.MatchesClient(install.Files["acclient.exe"].Sha256)) return false;
            try { return world.MatchesClient(Hash(Path.Combine(Folder(world), "acclient.exe"), CancellationToken.None)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        internal async Task<Package> ResolvePackageAsync(World world, CancellationToken token)
        {
            if (!string.IsNullOrWhiteSpace(world.Feed))
            {
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    limit.CancelAfter(TimeSpan.FromSeconds(10));
                    try
                    {
                        using (var response = await GetAsync(world.Feed, limit.Token))
                        using (var stream = await response.Content.ReadAsStreamAsync())
                        using (var bytes = new MemoryStream())
                        {
                            await TransferAsync(stream, bytes, 64 * 1024, null, limit.Token);
                            return ValidatePackage(Json.Read<Package>(Encoding.UTF8.GetString(bytes.ToArray()).TrimStart('\uFEFF')), true);
                        }
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        if (world.Package != null && !world.Package.IsBundled && !IsReady(world, ReadReceipt(world)))
                            return ValidatePackage(world.Package, true);
                        throw new IOException("The update service took too long to respond.");
                    }
                    catch (Exception ex) when ((ex is IOException && !(ex is InvalidDataException)) || ex is HttpRequestException)
                    {
                        if (world.Package != null && !world.Package.IsBundled && !IsReady(world, ReadReceipt(world)))
                            return ValidatePackage(world.Package, true);
                        throw;
                    }
                }
            }
            if (world.Package != null) return ValidatePackage(world.Package, true, allowBundle: true);
            return world.UseEndOfRetail ? ValidatePackage(catalog.EndOfRetail, false) : null;
        }

        internal async Task InstallAsync(World world, Package package, string localSource,
            IProgress<WorkProgress> progress, Func<Task<string>> pickRetailFolder, CancellationToken token)
        {
            string live = Folder(world);
            string stage = live + ".staging";
            string previous = live + ".previous";
            if (package == null && localSource == null) throw new IOException("Choose the ZIP or client folder provided for " + world.Name + ".");
            string download = Path.Combine(root, "downloads", world.Id + ".zip.part");
            string baseline = Path.Combine(root, "downloads", world.Id + "-retail.zip.part");
            EnsureClosed(live);
            DeleteStage(stage);
            Directory.CreateDirectory(stage);
            try
            {
                if (localSource != null && Directory.Exists(localSource))
                {
                    progress.Report(new WorkProgress("Copying files into " + world.Name + "…"));
                    await Task.Run(() => CopyKnownFiles(localSource, stage, Managed, token), token);
                }
                else if (package?.IsBundled == true)
                {
                    await ExtractBundledAsync(package, stage, progress, token);
                }
                else
                {
                    string zip = localSource;
                    bool localOverlay = localSource != null && IsReady(world, ReadReceipt(world));
                    if (localOverlay)
                    {
                        progress.Report(new WorkProgress("Preparing a copy of the current install…"));
                        await Task.Run(() => CopyKnownFiles(live, stage, Managed, token), token);
                    }
                    else
                    {
                        string retail = FindRetailFolder();
                        if (retail == null && package != null && (world.UseEndOfRetail || package.OverlayEndOfRetail))
                            retail = await InstallRetailAsync(progress, pickRetailFolder, token);
                        if (retail != null)
                            await Task.Run(() => CopyKnownFiles(retail, stage, Dependencies.Concat(new[] { "client_highres.dat" }), token), token);
                    }
                    if (package?.OverlayEndOfRetail == true)
                    {
                        await FetchAsync(ValidatePackage(catalog.EndOfRetail, false).Url, catalog.EndOfRetail.Sha256, baseline, "Downloading End of Retail files", progress, token);
                        await ExtractAsync(baseline, stage, progress, token);
                    }
                    if (package != null)
                    {
                        await FetchAsync(package.Url, package.Sha256, download, "Downloading " + world.Name + " files", progress, token);
                        zip = download;
                    }
                    await ExtractAsync(zip, stage, progress, token);
                }

                progress.Report(new WorkProgress("Verifying the client and DAT files…"));
                var install = await Task.Run(() => BuildReceipt(world, package, stage, token), token);
                Json.WriteAtomic(Path.Combine(stage, Receipt), Encoding.UTF8.GetBytes(Json.Write(install)));
                token.ThrowIfCancellationRequested();
                EnsureClosed(live);
                if (Directory.Exists(live))
                {
                    DeleteStage(previous);
                    Directory.Move(live, previous);
                }
                try { Directory.Move(stage, live); }
                catch
                {
                    if (!Directory.Exists(live) && Directory.Exists(previous)) Directory.Move(previous, live);
                    throw;
                }
            }
            finally
            {
                DeleteStage(stage);
                TryDelete(download);
                TryDelete(baseline);
            }
        }

        internal async Task VerifyAsync(World world, Installation install, IProgress<WorkProgress> progress, CancellationToken token)
        {
            if (!IsReady(world, install)) throw new IOException("Game files are missing or changed. Use Repair / reinstall or import the original ZIP again.");
            await Task.Run(() =>
            {
                foreach (var file in install.Files)
                {
                    progress.Report(new WorkProgress("Checking " + file.Key + "…"));
                    if (Hash(Path.Combine(Folder(world), file.Key), token) != file.Value.Sha256)
                        throw new IOException(file.Key + " changed. Use Repair / reinstall or import the original ZIP again.");
                }
            }, token);
        }

        internal static string FindSetupPacks(string setupExe, Catalog catalog)
        {
            var packages = catalog.Servers.Select(world => world.Package).Where(package => package?.IsBundled == true).ToArray();
            if (packages.Length == 0) return null;
            string folder = Path.Combine(Path.GetDirectoryName(setupExe), "packs");
            foreach (var package in packages)
            {
                ValidatePackage(package, true, allowBundle: true);
                if (!File.Exists(Path.Combine(folder, package.BundleFile)))
                    throw new IOException("Extract the entire Derptide setup ZIP first, then run DerptideSetup.exe next to the packs folder.");
            }
            return folder;
        }

        private async Task ExtractBundledAsync(Package package, string stage, IProgress<WorkProgress> progress, CancellationToken token)
        {
            ValidatePackage(package, true, allowBundle: true);
            string locationFile = Path.Combine(root, BundlePathFile);
            string folder = File.Exists(locationFile) ? File.ReadAllText(locationFile).Trim() : "";
            string zip = Path.Combine(folder, package.BundleFile);
            if (!Path.IsPathRooted(folder) || !File.Exists(zip))
                throw new IOException("The setup game pack has moved. Run DerptideSetup.exe from the extracted setup folder again to reconnect it.");
            using (File.Open(zip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                progress.Report(new WorkProgress("Checking the bundled game pack…"));
                string hash = await Task.Run(() => Hash(zip, token), token);
                if (!string.Equals(hash, package.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The bundled game pack failed its checksum. Extract a fresh copy of the setup ZIP and try again.");
                await ExtractAsync(zip, stage, progress, token);
            }
        }

        private static Package ValidatePackage(Package package, bool requireHash, bool allowBundle = false)
        {
            if (package == null || string.IsNullOrWhiteSpace(package.Version) || package.Version.Length > 60)
                throw new InvalidDataException("The download description is missing a valid version.");
            if (package.IsBundled)
            {
                if (!allowBundle || package.OverlayEndOfRetail || !string.IsNullOrWhiteSpace(package.Url) ||
                    !Regex.IsMatch(package.BundleFile, "\\A[a-zA-Z0-9_-]+\\.zip\\z"))
                    throw new InvalidDataException("The bundled game pack has an invalid file name or configuration.");
            }
            else HttpsUrl(package.Url);
            if ((requireHash || !string.IsNullOrEmpty(package.Sha256)) && !Regex.IsMatch(package.Sha256 ?? "", "\\A[0-9a-fA-F]{64}\\z"))
                throw new InvalidDataException("The download description is missing a valid SHA-256 checksum.");
            return package;
        }

        private static IEnumerable<string> RequiredFor(World world) => world.OptionalEnglishDat ? Required.Take(3) : Required;

        private static Installation BuildReceipt(World world, Package package, string stage, CancellationToken token)
        {
            var missing = RequiredFor(world).Where(name => !File.Exists(Path.Combine(stage, name))).ToArray();
            if (missing.Length > 0) throw new InvalidDataException("The supplied files are missing " + string.Join(", ", missing) + ". Choose the complete client ZIP or folder for " + world.Name + ".");
            RequireExecutable(Path.Combine(stage, "acclient.exe"));
            var receipt = new Installation { Version = package?.Version ?? "Imported", PackageKey = package?.Key,
                Files = new Dictionary<string, InstalledFile>(StringComparer.OrdinalIgnoreCase) };
            foreach (string path in Directory.EnumerateFiles(stage))
            {
                string name = Path.GetFileName(path);
                long length = new FileInfo(path).Length;
                if (length <= 0) throw new InvalidDataException(name + " is empty.");
                receipt.Files[name] = new InstalledFile { Length = length, Sha256 = Hash(path, token) };
            }
            if (!world.MatchesClient(receipt.Files["acclient.exe"].Sha256))
                throw new InvalidDataException(world.Name + " needs its matched client executable. Repair the world from its setup bundle or import a complete client folder.");
            return receipt;
        }

        private async Task<string> InstallRetailAsync(IProgress<WorkProgress> progress, Func<Task<string>> pickFolder, CancellationToken token)
        {
            string installer = Path.Combine(root, "downloads", "ac1install.exe");
            try
            {
                string[] urls = catalog.RetailInstallerUrls ?? Array.Empty<string>();
                Exception last = null;
                foreach (string url in urls)
                {
                    try
                    {
                        await FetchAsync(url, catalog.RetailInstallerSha256, installer, "Downloading the Turbine installer", progress, token);
                        RequireExecutable(installer);
                        last = null;
                        break;
                    }
                    catch (Exception ex) when (ex is IOException || ex is HttpRequestException || ex is InvalidDataException ||
                        (ex is OperationCanceledException && !token.IsCancellationRequested)) { last = ex; }
                }
                if (urls.Length == 0 || last != null)
                    throw new IOException("The Turbine installer download is unavailable. You can import an existing Asheron's Call folder or the complete client ZIP from Game files.", last);

                token.ThrowIfCancellationRequested();
                progress.Report(new WorkProgress("Finish the Asheron's Call setup window to continue."));
                using (var process = Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(installer) }))
                {
                    if (process == null) throw new IOException("Windows didn't open the Turbine installer.");
                    await Task.Run(() => process.WaitForExit());
                }
                token.ThrowIfCancellationRequested();
                string found = FindRetailFolder() ?? await pickFolder();
                if (string.IsNullOrEmpty(found) || !File.Exists(Path.Combine(found, "acclient.exe")))
                    throw new IOException("Asheron's Call was not found. Complete the Turbine installer or choose the folder containing acclient.exe.");
                return found;
            }
            finally { TryDelete(installer); }
        }

        private static string FindRetailFolder()
        {
            const string game = "Asheron's Call";
            string systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            string[] candidates = {
                Path.Combine(systemRoot, "Turbine", game),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Turbine", game),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Turbine", game)
            };
            return candidates.FirstOrDefault(path => File.Exists(Path.Combine(path, "acclient.exe")));
        }

        private static async Task ExtractAsync(string zip, string stage, IProgress<WorkProgress> progress, CancellationToken token)
        {
            progress.Report(new WorkProgress("Unpacking the client files…"));
            await Task.Run(async () =>
            {
                using (var archive = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read))
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    long total = 0;
                    foreach (var entry in archive.Entries.Where(item => Managed.Contains(item.Name)))
                    {
                        token.ThrowIfCancellationRequested();
                        if (!names.Add(entry.Name)) throw new InvalidDataException("The ZIP contains more than one copy of " + entry.Name + ".");
                        if (entry.Length <= 0 || entry.Length > DownloadLimit - total) throw new InvalidDataException("The unpacked ZIP has an invalid file size.");
                        total += entry.Length;
                        string canonicalName = Managed.First(name => string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase));
                        progress.Report(new WorkProgress("Unpacking " + canonicalName + "…"));
                        using (var input = entry.Open())
                        using (var output = new FileStream(Path.Combine(stage, canonicalName), FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                            if (await TransferAsync(input, output, entry.Length, null, token) != entry.Length)
                                throw new InvalidDataException(canonicalName + " is incomplete.");
                    }
                    if (names.Count == 0) throw new InvalidDataException("The ZIP doesn't contain any Asheron's Call client or DAT files.");
                }
            }, token);
        }

        private static void CopyKnownFiles(string from, string to, IEnumerable<string> names, CancellationToken token)
        {
            foreach (string name in names)
            {
                token.ThrowIfCancellationRequested();
                string path = Path.Combine(from, name);
                if (!File.Exists(path)) continue;
                using (var input = File.OpenRead(path))
                using (var output = new FileStream(Path.Combine(to, name), FileMode.Create, FileAccess.Write, FileShare.None))
                    TransferAsync(input, output, DownloadLimit, null, token).GetAwaiter().GetResult();
            }
        }

        private static async Task FetchAsync(string url, string sha256, string path, string label, IProgress<WorkProgress> progress, CancellationToken token)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                progress.Report(new WorkProgress(label + "…"));
                limit.CancelAfter(TimeSpan.FromSeconds(90));
                using (var response = await GetAsync(url, limit.Token))
                using (var input = await response.Content.ReadAsStreamAsync())
                using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, true))
                {
                    long? length = response.Content.Headers.ContentLength;
                    if (length > DownloadLimit) throw new IOException("The download is larger than expected.");
                    long count = await TransferAsync(input, output, DownloadLimit, done =>
                    {
                        limit.CancelAfter(TimeSpan.FromSeconds(90));
                        string size = (done / 1048576d).ToString("0", CultureInfo.InvariantCulture) + " MB";
                        int? percent = length > 0 ? (int?)(done * 100 / length.Value) : null;
                        progress.Report(new WorkProgress(label + " · " + size, percent));
                    }, limit.Token);
                    if (count == 0 || length.HasValue && count != length.Value) throw new IOException("The download stopped early. Try again.");
                }
            }
            if (!string.IsNullOrWhiteSpace(sha256))
            {
                progress.Report(new WorkProgress("Checking the download checksum…"));
                string actual = await Task.Run(() => Hash(path, token), token);
                if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded file failed its SHA-256 check. The current installation is still available if it was already installed.");
            }
        }

        private static Uri HttpsUrl(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0)
                throw new InvalidDataException("The download needs a direct HTTPS link.");
            return uri;
        }

        private static async Task<HttpResponseMessage> GetAsync(string url, CancellationToken token)
        {
            Uri uri = HttpsUrl(url);
            for (int hop = 0; hop < 8; hop++)
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    request.Headers.UserAgent.ParseAdd("DerptideLauncher/0.4");
                    var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                    if (response.IsSuccessStatusCode) return response;
                    using (response)
                    {
                        int code = (int)response.StatusCode;
                        if (code < 300 || code > 399 || response.Headers.Location == null)
                            throw new IOException("The download server returned HTTP " + code + ".");
                        uri = HttpsUrl(new Uri(uri, response.Headers.Location).AbsoluteUri);
                    }
                }
            }
            throw new IOException("The download link redirected too many times.");
        }

        private static async Task<long> TransferAsync(Stream input, Stream output, long limit, Action<long> report, CancellationToken token)
        {
            byte[] buffer = new byte[128 * 1024];
            long count = 0;
            var timer = Stopwatch.StartNew();
            while (true)
            {
                int read = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                if (read == 0) break;
                count += read;
                if (count > limit) throw new IOException("A file exceeded its expected size.");
                await output.WriteAsync(buffer, 0, read, token).ConfigureAwait(false);
                if (report != null && timer.ElapsedMilliseconds >= 200)
                {
                    report(count);
                    timer.Restart();
                }
            }
            report?.Invoke(count);
            return count;
        }

        internal static string Hash(string path, CancellationToken token)
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
            {
                byte[] buffer = new byte[128 * 1024];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    hash.TransformBlock(buffer, 0, read, buffer, 0);
                }
                hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                return BitConverter.ToString(hash.Hash).Replace("-", "");
            }
        }

        private static void RequireExecutable(string path)
        {
            using (var file = File.OpenRead(path))
            using (var binary = new BinaryReader(file))
            {
                if (file.Length >= 128 && binary.ReadUInt16() == 0x5A4D)
                {
                    file.Position = 0x3C;
                    uint offset = binary.ReadUInt32();
                    if (offset >= 0x40 && offset <= file.Length - 4)
                    {
                        file.Position = offset;
                        if (binary.ReadUInt32() == 0x4550) return;
                    }
                }
            }
            throw new InvalidDataException("The file " + Path.GetFileName(path) + " is not a Windows executable.");
        }

        private static void EnsureClosed(string folder)
        {
            foreach (var process in Process.GetProcessesByName("acclient"))
            using (process)
            {
                string executable;
                try { executable = process.MainModule.FileName; }
                catch (InvalidOperationException) { continue; }
                catch (System.ComponentModel.Win32Exception) { continue; }
                if (string.Equals(Path.GetDirectoryName(executable), folder, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Close this world's Asheron's Call window before changing its files.");
            }
        }

        private static void DeleteStage(string path)
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class WorkProgress
    {
        internal string Message { get; }
        internal int? Percent { get; }
        internal WorkProgress(string message, int? percent = null) { Message = message; Percent = percent; }
    }
}
