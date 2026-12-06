using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Derptide
{
    internal enum AddonChoice { None, Decal, Virindi }

    internal static class AddonInstaller
    {
        internal const string WorkerArgument = "--install-addons";
        internal const string ArchiveName = "virindi-offline-installer-1.1.zip";
        internal const string NetFxGuide = "https://learn.microsoft.com/dotnet/framework/install/dotnet-35-windows-11";

        internal static bool Available(Catalog catalog) => !string.IsNullOrWhiteSpace(catalog.AddonArchiveSha256);

        internal static async Task<int> InstallAsync(string launcherRoot, string gameFolder, AddonChoice choice)
        {
            string location = Path.Combine(launcherRoot, GameFiles.BundlePathFile);
            string packs = File.Exists(location) ? File.ReadAllText(location).Trim() : "";
            string bundle = Path.IsPathRooted(packs) ? Path.GetDirectoryName(packs) : null;
            string archive = bundle == null ? null : Path.Combine(bundle, "addons", ArchiveName);
            if (!File.Exists(archive))
                throw new FileNotFoundException("Extract the entire setup ZIP and run DerptideSetup.exe again to reconnect the add-on package.");

            var info = new ProcessStartInfo(Application.ExecutablePath,
                WorkerArgument + " " + choice + " " + Program.Quote(archive) + " " + Program.Quote(gameFolder))
            {
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            try
            {
                using (var child = Process.Start(info))
                {
                    if (child == null) throw new IOException("Windows couldn’t start add-on setup.");
                    return await Task.Run(() => { child.WaitForExit(); return child.ExitCode; });
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1223; }
        }

        internal static int RunWorker(Catalog catalog, string[] args)
        {
            string stage = null;
            try
            {
                if (args.Length != 4 || !Enum.TryParse(args[1], out AddonChoice choice) ||
                    (choice != AddonChoice.Decal && choice != AddonChoice.Virindi) || !Available(catalog))
                    throw new InvalidOperationException("Open add-on setup from the Derptide launcher.");

                using (var identity = WindowsIdentity.GetCurrent())
                    if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                        throw new InvalidOperationException("Approve the Windows administrator prompt to install the selected add-ons.");

                string gameFolder = Path.GetFullPath(args[3]);
                if (!File.Exists(Path.Combine(gameFolder, "acclient.exe")))
                    throw new FileNotFoundException("Install a Derptide world before running add-on setup.");

                using (var archive = File.Open(args[2], FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    VerifyArchive(archive, catalog.AddonArchiveSha256);
                    stage = CreateStage();
                    ExtractPayload(archive, stage, choice);
                }

                string script = Path.Combine(stage, "Install-Addons.ps1");
                string log = Path.Combine(stage, "setup.log");
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Derptide.Install-Addons.ps1"))
                using (var output = File.Open(script, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    resource.CopyTo(output);

                string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                string arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + Program.Quote(script) +
                    " -Yes -GameFolder " + Program.Quote(gameFolder) + " -LogPath " + Program.Quote(log);
                if (choice == AddonChoice.Decal) arguments += " -DecalOnly";
                using (var process = Process.Start(new ProcessStartInfo(powershell, arguments)
                {
                    WorkingDirectory = stage,
                    UseShellExecute = false
                }))
                {
                    if (process == null) throw new IOException("Windows couldn’t start the add-on installer.");
                    process.WaitForExit();
                    int code = process.ExitCode;
                    if (code == 0 || code == 20 || code == 23 || code == 3010) return code;
                    string details = File.Exists(log)
                        ? string.Join(Environment.NewLine, File.ReadLines(log).Reverse().SkipWhile(line =>
                            line.Length == 0 || line.StartsWith("****") || line.StartsWith("Windows PowerShell transcript end") ||
                            line.StartsWith("End time:")).Take(12).Reverse())
                        : "";
                    throw new IOException("Add-on setup stopped (exit code " + code + ").\r\n\r\n" + details);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Derptide Add-on Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            finally
            {
                if (stage != null)
                {
                    try { Directory.Delete(stage, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static string CreateStage()
        {
            string stage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Derptide-Addons-" + Guid.NewGuid().ToString("N"));
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(true, false);
            foreach (var type in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            {
                security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(type, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            }
            Directory.CreateDirectory(stage, security);
            return stage;
        }

        internal static void VerifyArchive(Stream archive, string checksum)
        {
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(archive)).Replace("-", "");
                if (!string.Equals(hash, checksum, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The add-on package failed its checksum. Extract a fresh copy of the setup ZIP.");
            }
            archive.Position = 0;
        }

        internal static void ExtractPayload(Stream input, string stage, AddonChoice choice)
        {
            var prereqs = choice == AddonChoice.Decal
                ? new[] { "vc_redist.x86-2015-2022.exe", "Decal2983.msi" }
                : new[] { "vc_redist.x86-2015-2022.exe", "Decal2983.msi", "vcredist_x86-2005sp1.exe", "directx_Jun2010_redist.exe" };
            using (var archive = new ZipArchive(input, ZipArchiveMode.Read, true))
            {
                foreach (string file in prereqs) Extract(archive, stage, "prereqs/" + file);
                if (choice != AddonChoice.Virindi) return;
                const string prefix = "virindi-offline-installer-1.1/updates/";
                foreach (var entry in archive.Entries.Where(entry => entry.FullName.StartsWith(prefix, StringComparison.Ordinal) &&
                    entry.FullName == prefix + entry.Name && entry.Name.Length > 0))
                    Extract(archive, stage, "updates/" + entry.Name);
                Extract(archive, stage, "iconfix/VirindiIconFix.dll");
            }
        }

        private static void Extract(ZipArchive archive, string stage, string name)
        {
            var entry = archive.GetEntry("virindi-offline-installer-1.1/" + name);
            if (entry == null) throw new InvalidDataException("The add-on package is missing " + name + ".");
            string target = Path.GetFullPath(Path.Combine(stage, name));
            if (!target.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                entry.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("The add-on package contains an invalid path.");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var source = entry.Open())
            using (var output = File.Open(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
        }
    }
}
