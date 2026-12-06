using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Derptide;

internal static class Launcher040Tests
{
    static readonly List<object> Checks = new List<object>();
    static readonly IProgress<WorkProgress> Quiet = new ProgressNow(_ => { });
    static string output;
    static FakeHttp wire;
    [STAThread] static int Main(string[] args)
    {
        output = args[3]; Directory.CreateDirectory(output);
        try
        {
            Application.EnableVisualStyles();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            var t = Run(args);
            while (!t.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
            t.GetAwaiter().GetResult(); Report(true, null);
            Console.WriteLine("PASS " + Checks.Count + " isolated launcher checks"); return 0;
        }
        catch (Exception ex) { Report(false, ex.ToString()); Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string[] args)
    {
        var c = Catalog.Load(); var main = c.Servers[0]; var classic = c.Servers[1]; var test = c.Servers[2];
        Check(c.Servers.Select(w => w.Endpoint).SequenceEqual(new[] { "ac.derptide.net:9000", "ac.derptide.net:9200", "ac.derptide.net:9400" }), "all endpoints preserved");
        Check(test.Feed == "https://raw.githubusercontent.com/derpymcgavn/DerpACE/master/Releases/derp-test.json" && string.IsNullOrEmpty(main.Feed) && string.IsNullOrEmpty(classic.Feed), "only Test has the selected feed");
        Check(test.RequiredClientSha256 == "BCA95BBEBED4B9ED1FF09D0DA83144E2FC4208F63AD7ADA5CB47C3CA207CCBA9", "Test pins unmodified retail BCA client");
        Check(classic.RequiredClientSha256 == "1C6ECDBB94FD6F81DA6B5466B33D8C6B9EAE4698FE34DF2627FF858637962AFE", "Classic client pin unchanged");
        byte[] native = File.ReadAllBytes(args[0]), infiltration = File.ReadAllBytes(args[1]);
        Check(Sha(native) == test.RequiredClientSha256 && Sha(infiltration) == classic.RequiredClientSha256, "real executable fixtures match both pins");
        string root = Path.Combine(output, "worlds-fixture"); Directory.CreateDirectory(root);
        var game = new GameFiles(root, c);
        byte[] full = Zip(native, "published-v1o");
        wire = new FakeHttp(test.Feed, full);
        typeof(GameFiles).GetField("Http", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, new HttpClient(wire));
        test.Package = wire.Package;
        var release = await game.ResolvePackageAsync(test, CancellationToken.None);
        Check(release.Key == wire.Package.Key && wire.FeedRequests == 1, "valid feed resolves versioned release");
        Check(!release.IsBundled && !release.OverlayEndOfRetail, "Test uses a standalone downloadable client");
        wire.Mode = "offline";
        Check((await game.ResolvePackageAsync(test, CancellationToken.None)).Key == test.Package.Key, "unavailable feed uses pinned embedded fallback");
        wire.Mode = "bad-hash";
        await Reject<InvalidDataException>(() => game.ResolvePackageAsync(test, CancellationToken.None), "invalid manifest hash fails closed");
        wire.Mode = "insecure";
        await Reject<InvalidDataException>(() => game.ResolvePackageAsync(test, CancellationToken.None), "insecure manifest URL fails closed");
        wire.Mode = "valid";
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            await Reject<OperationCanceledException>(() => game.ResolvePackageAsync(test, cancel.Token), "cancelled feed cannot trigger fallback");
        }
        string packs = Path.Combine(root, "packs"); Directory.CreateDirectory(packs);
        File.WriteAllBytes(Path.Combine(packs, "derptide.zip"), Zip(native, "old-main"));
        File.WriteAllBytes(Path.Combine(packs, "classic.zip"), Zip(infiltration, "old-classic"));
        main.UseEndOfRetail = false;
        main.Package = Bundled("derptide.zip", "Derptide starter pack", packs);
        classic.Package = Bundled("classic.zip", "Derptide Classic starter pack", packs);
        File.WriteAllText(Path.Combine(root, GameFiles.BundlePathFile), packs);
        Check(GameFiles.FindSetupPacks(Path.Combine(root, "DerptideSetup.exe"), c) == packs, "setup requires two local packs, no bundled test.zip");
        await game.InstallAsync(main, main.Package, null, Quiet, NoRetail, CancellationToken.None);
        await game.InstallAsync(classic, classic.Package, null, Quiet, NoRetail, CancellationToken.None);
        Check(game.IsReady(main, game.ReadReceipt(main)) && game.IsReady(classic, game.ReadReceipt(classic)), "both old bundled install paths remain usable");
        var mainFiles = Snapshot(game.Folder(main)); var classicFiles = Snapshot(game.Folder(classic));
        var oldTest = new World { Id = test.Id, Name = test.Name, Host = test.Host, Port = test.Port };
        await game.InstallAsync(oldTest, main.Package, null, Quiet, NoRetail, CancellationToken.None);
        Check(game.IsReady(test, game.ReadReceipt(test)), "old Test alias remains readable before migration");
        Check(game.ReadReceipt(test).PackageKey != release.Key, "old Test alias cannot falsely match versioned release");
        var oldFiles = Snapshot(game.Folder(test));
        var accounts = new AccountStore(root);
        accounts.Record(main, "fixture-user", "fixture-main-only", true);
        accounts.Record(classic, "fixture-user", "fixture-classic-only", true);
        accounts.Record(test, "fixture-user", "fixture-test-only", true);
        accounts.Record(test, "fixture-second", "fixture-second-only", true);
        byte[] saved = File.ReadAllBytes(Path.Combine(root, "accounts.bin"));
        using (var window = new LauncherWindow(root, c))
        {
            Select(window, test);
            await Setup(window, false, false, null, CancellationToken.None);
            Check(game.ReadReceipt(test).PackageKey == release.Key, "actual WinForms Setup migrates 0.3 Test alias");
            Check(File.ReadAllText(Path.Combine(game.Folder(test), "client_portal.dat")) == "published-v1o:client_portal.dat", "migration installs new Test data");
            Check(Same(oldFiles, Snapshot(game.Folder(test) + ".previous")), "migration retains complete prior Test install");
            Check(wire.ReleaseRequests == 1 && wire.AssetRequests == 1, "GitHub-style HTTPS release redirect downloads successfully");
            Check(wire.Agents.All(a => a == "DerptideLauncher/0.4"), "all requests use 0.4 user agent");
            Check(Same(mainFiles, Snapshot(game.Folder(main))) && Same(classicFiles, Snapshot(game.Folder(classic))), "migration preserves Main and Classic bytes");
            Check(saved.SequenceEqual(File.ReadAllBytes(Path.Combine(root, "accounts.bin"))), "migration preserves saved-account store");
            await game.VerifyAsync(test, game.ReadReceipt(test), Quiet, CancellationToken.None);
            Check(game.IsReady(test, game.ReadReceipt(test)), "native IsReady and full verification pass");
            int requests = wire.ReleaseRequests;
            await Setup(window, false, false, null, CancellationToken.None);
            Check(wire.ReleaseRequests == requests, "same release key does not redownload");
            wire.Mode = "offline";
            await Setup(window, false, true, null, CancellationToken.None);
            Check(wire.ReleaseRequests == requests, "ready fallback does not reinstall");
            wire.Mode = "valid";
            wire.Version = "2026.12.07.1";
            await Setup(window, false, false, null, CancellationToken.None);
            Check(game.ReadReceipt(test).Version == wire.Version, "future newer feed version installs normally");
            wire.Mode = "offline"; requests = wire.ReleaseRequests;
            await Setup(window, false, true, null, CancellationToken.None);
            Check(game.ReadReceipt(test).Version == wire.Version && wire.ReleaseRequests == requests, "feed outage cannot downgrade newer ready install to embedded fallback");
            wire.Mode = "valid"; wire.Version = "2026.12.06.1";
            await Setup(window, true, false, null, CancellationToken.None);
            var persisted = new AccountStore(root);
            Check(persisted.Get(test).Count == 2 && persisted.Default(test).User == "fixture-second", "multiple accounts and last selection survive");
            Check(persisted.Default(main).Password == "fixture-main-only" && persisted.Default(classic).Password == "fixture-classic-only", "saved accounts remain world-isolated");
            Check(!Encoding.UTF8.GetString(saved).Contains("fixture-test-only"), "synthetic saved credentials are encrypted");
            Select(window, classic); Check(Password(window) == "fixture-classic-only", "Classic form selection fills own credentials");
            Select(window, test); Check(Password(window) == "fixture-second-only", "Test form selection fills own credentials");
            var before = Snapshot(game.Folder(test));
            var wrongHash = new Package { Version = "bad-hash", Url = release.Url, Sha256 = new string('0', 64) };
            await Reject<InvalidDataException>(() => game.InstallAsync(test, wrongHash, null, Quiet, NoRetail, CancellationToken.None), "download hash mismatch rejects install");
            Check(Same(before, Snapshot(game.Folder(test))), "hash mismatch preserves current install and receipt");
            Check(Clean(game, test, root), "hash mismatch cleans staging and partial archive");
            using (var cancel = new CancellationTokenSource())
            {
                var progress = new ProgressNow(p => { if (p.Message == "Unpacking client_portal.dat…") cancel.Cancel(); });
                await Reject<OperationCanceledException>(() => game.InstallAsync(test, release, null, progress, NoRetail, cancel.Token), "extraction cancellation prevents promotion");
            }
            Check(Same(before, Snapshot(game.Folder(test))) && Clean(game, test, root), "cancel preserves install and cleans partial files");
            wire.Redirect = "http";
            await Reject<InvalidDataException>(() => game.InstallAsync(test, release, null, Quiet, NoRetail, CancellationToken.None), "HTTPS to HTTP redirect rejected");
            Check(Same(before, Snapshot(game.Folder(test))), "insecure redirect preserves current install");
            wire.Redirect = "loop";
            await Reject<IOException>(() => game.InstallAsync(test, release, null, Quiet, NoRetail, CancellationToken.None), "redirect loop is bounded");
            wire.Redirect = "valid";
            string overlay = Path.Combine(root, "local-overlay.zip");
            File.WriteAllBytes(overlay, One("client_portal.dat", Encoding.UTF8.GetBytes("local-test-overlay")));
            await Setup(window, true, false, overlay, CancellationToken.None);
            Check(game.ReadReceipt(test).PackageKey == null && File.ReadAllText(Path.Combine(game.Folder(test), "client_portal.dat")) == "local-test-overlay", "local DAT import overlays selected world and records Imported");
            Check(game.IsReady(test, game.ReadReceipt(test)), "DAT import retains matched executable");
            await game.VerifyAsync(test, game.ReadReceipt(test), Quiet, CancellationToken.None);
            var menu = (ToolStripMenuItem)typeof(LauncherWindow).GetField("playInstalled", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
            Check(menu.Available, "Play installed version available for local import");
            await Setup(window, false, false, null, CancellationToken.None);
            Check(game.ReadReceipt(test).PackageKey == release.Key, "normal Play update restores configured release after local import");
            string exe = Path.Combine(game.Folder(test), "acclient.exe");
            var changed = File.ReadAllBytes(exe); changed[changed.Length - 1] ^= 1; File.WriteAllBytes(exe, changed);
            Check(!game.IsReady(test, game.ReadReceipt(test)), "same-size executable modification fails readiness");
            await Setup(window, true, false, null, CancellationToken.None);
            Check(game.IsReady(test, game.ReadReceipt(test)), "repair restores exact native executable");
            var good = Snapshot(game.Folder(test));
            wire.Payload = Zip(infiltration, "wrong-client");
            var wrongClient = new Package { Version = "wrong-client", Url = release.Url, Sha256 = Sha(wire.Payload) };
            await Reject<InvalidDataException>(() => game.InstallAsync(test, wrongClient, null, Quiet, NoRetail, CancellationToken.None), "valid ZIP checksum cannot authorize wrong executable");
            Check(Same(good, Snapshot(game.Folder(test))), "wrong executable rejection preserves current install");
            wire.Payload = full;
            Directory.Move(game.Folder(test), game.Folder(test) + ".interrupted");
            game.Recover(test);
            Check(Directory.Exists(game.Folder(test)) && !Directory.Exists(game.Folder(test) + ".staging"), "interrupted promotion recovers previous install");
            Check(Same(mainFiles, Snapshot(game.Folder(main))) && Same(classicFiles, Snapshot(game.Folder(classic))), "all imports failures and repairs preserve other worlds");
        }
        foreach (string file in new[] { "Models.cs", "Program.cs", "Windows.cs", "AddonInstaller.cs", "Install-Addons.ps1", "Pack-Client.ps1" })
            Check(File.ReadAllBytes(Path.Combine(args[2], file)).SequenceEqual(File.ReadAllBytes(Path.Combine(args[4], file))), file + " unchanged from 0.3");
        Check(Program.GameArguments(test, "fake user", "fake \"quoted\" value\\").EndsWith("-h ac.derptide.net:9400 -rodat off"), "native auth argument routing preserved without starting client");
    }
    static bool Clean(GameFiles g, World w, string r) => !Directory.Exists(g.Folder(w) + ".staging") && !File.Exists(Path.Combine(r, "downloads", "test.zip.part"));
    static void Select(LauncherWindow w, World v) => typeof(LauncherWindow).GetMethod("SelectWorld", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, new object[] { v });
    static string Password(LauncherWindow w) => ((TextBox)typeof(LauncherWindow).GetField("password", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w)).Text;
    static Task Setup(LauncherWindow w, bool force, bool cached, string local, CancellationToken t) => (Task)typeof(LauncherWindow).GetMethod("Setup", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, new object[] { force, cached, local, t });
    static Task<string> NoRetail() => throw new Exception("Unexpected retail installer request");
    static Package Bundled(string n, string v, string p) => new Package { Version = v, BundleFile = n, Sha256 = GameFiles.Hash(Path.Combine(p, n), CancellationToken.None) };
    static Dictionary<string, string> Snapshot(string d) => Directory.GetFiles(d).ToDictionary(Path.GetFileName, p => GameFiles.Hash(p, CancellationToken.None));
    static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && p.Value == v);
    static string Sha(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", ""); }
    static byte[] Zip(byte[] exe, string v)
    {
        using (var m = new MemoryStream())
        {
            using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            {
                Add(z, "acclient.exe", exe);
                foreach (string n in new[] { "client_cell_1.dat", "client_portal.dat", "client_local_English.dat", "client_highres.dat" }) Add(z, n, Encoding.UTF8.GetBytes(v + ":" + n));
                Add(z, "../../unmanaged.secret", Encoding.UTF8.GetBytes("ignored fixture"));
            }
            return m.ToArray();
        }
    }
    static byte[] One(string n, byte[] b) { using (var m = new MemoryStream()) { using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) Add(z, n, b); return m.ToArray(); } }
    static void Add(ZipArchive z, string n, byte[] b) { using (var s = z.CreateEntry(n).Open()) s.Write(b, 0, b.Length); }
    static async Task Reject<T>(Func<Task> a, string m) where T : Exception { try { await a(); } catch (T) { Check(true, m); return; } throw new Exception("Expected " + typeof(T).Name + ": " + m); }
    static void Check(bool p, string m) { Checks.Add(new { Passed = p, Name = m }); if (!p) throw new Exception("FAIL " + m); }
    static void Report(bool p, string e) => File.WriteAllText(Path.Combine(output, "launcher-040-tests.json"), Json.Write(new { Version = 1, Passed = p, Checks, Error = e, NetworkRequests = wire?.Requests, Scope = "Actual GameFiles and WinForms Setup; injected in-memory HTTP; real executable bytes and synthetic DATs. No network, listeners, game launch, production installation or add-on execution." }));
    sealed class ProgressNow : IProgress<WorkProgress> { readonly Action<WorkProgress> a; internal ProgressNow(Action<WorkProgress> a) { this.a = a; } public void Report(WorkProgress p) => a(p); }
    sealed class FakeHttp : HttpMessageHandler
    {
        readonly string feed;
        internal byte[] Payload;
        internal string Mode = "valid", Redirect = "valid";
        internal string Version = "2026.12.06.1";
        internal int FeedRequests, ReleaseRequests, AssetRequests, Requests;
        internal readonly List<string> Agents = new List<string>();
        internal Package Package => new Package { Version = Version, Url = "https://github.com/derpymcgavn/DerpACE/releases/download/derpace-2026-12-06-mounts-arsenal-v1/Derp-Test-Client-2026.12.06.1.zip", Sha256 = Sha(Payload) };
        internal FakeHttp(string f, byte[] p) { feed = f; Payload = p; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken t)
        {
            t.ThrowIfCancellationRequested(); Requests++; Agents.Add(r.Headers.UserAgent.ToString());
            string url = r.RequestUri.AbsoluteUri;
            if (url == feed)
            {
                FeedRequests++;
                if (Mode == "offline") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                var p = Package; if (Mode == "bad-hash") p.Sha256 = "invalid"; if (Mode == "insecure") p.Url = "http://invalid.example/test.zip";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json.Write(p), Encoding.UTF8) });
            }
            if (url == Package.Url)
            {
                ReleaseRequests++; var response = new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location = new Uri(Redirect == "http" ? "http://invalid.example/test.zip" : Redirect == "loop" ? Package.Url : "https://release-assets.githubusercontent.com/fixture/Test.zip");
                return Task.FromResult(response);
            }
            if (url == "https://release-assets.githubusercontent.com/fixture/Test.zip") { AssetRequests++; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Payload) }); }
            throw new Exception("Unexpected fixture URL");
        }
    }
}
