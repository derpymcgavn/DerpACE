using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Derptide
{
    internal static class Program
    {
        private const string LauncherName = "Derptide Launcher.exe";
        internal static readonly string DefaultRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Derptide Launcher");

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                string exe = Application.ExecutablePath;
                string target = Path.Combine(DefaultRoot, LauncherName);
                var catalog = Catalog.Load();
                if (args.Length > 0 && args[0] == AddonInstaller.WorkerArgument)
                {
                    Environment.ExitCode = AddonInstaller.RunWorker(catalog, args);
                    return;
                }
                bool installed = string.Equals(exe, target, StringComparison.OrdinalIgnoreCase);
                if (!installed)
                {
                    AddonChoice addons;
                    using (var setup = new SetupWindow(AddonInstaller.Available(catalog)))
                    {
                        if (setup.ShowDialog() != DialogResult.OK) return;
                        addons = setup.Addons;
                        string packs = GameFiles.FindSetupPacks(exe, catalog);
                        Directory.CreateDirectory(DefaultRoot);
                        using (LockLauncher(false))
                        {
                            InstallLauncher(exe, target, Environment.GetFolderPath(Environment.SpecialFolder.Programs));
                            if (packs != null)
                                Json.WriteAtomic(Path.Combine(DefaultRoot, GameFiles.BundlePathFile), Encoding.UTF8.GetBytes(packs));
                        }
                    }
                    Process.Start(new ProcessStartInfo(target, "--after-setup " + addons) { WorkingDirectory = DefaultRoot, UseShellExecute = false })?.Dispose();
                    return;
                }

                bool afterSetup = args.Length > 0 && args[0] == "--after-setup";
                AddonChoice pending = AddonChoice.None;
                if (afterSetup && args.Length == 2 && AddonInstaller.Available(catalog)) Enum.TryParse(args[1], out pending);
                using (LockLauncher(afterSetup))
                    Application.Run(new LauncherWindow(DefaultRoot, catalog, pending));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Derptide Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static FileStream LockLauncher(bool wait)
        {
            int attempts = wait ? 20 : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                try { return new FileStream(Path.Combine(DefaultRoot, "launcher.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (attempt + 1 < attempts) { Thread.Sleep(150); }
                catch (IOException ex) { throw new IOException("Close the other Derptide Launcher window and try again.", ex); }
            }
            throw new IOException("Derptide Launcher is already open.");
        }

        internal static void InstallLauncher(string source, string target, string shortcuts)
        {
            Json.WriteAtomic(target, File.ReadAllBytes(source));
            Directory.CreateDirectory(shortcuts);
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            object link = null;
            try
            {
                link = ((dynamic)shell).CreateShortcut(Path.Combine(shortcuts, "Derptide Launcher.lnk"));
                dynamic shortcut = link;
                shortcut.TargetPath = target;
                shortcut.WorkingDirectory = Path.GetDirectoryName(target);
                shortcut.IconLocation = target + ",0";
                shortcut.Description = "Play Asheron's Call on Derptide";
                shortcut.Save();
            }
            finally
            {
                if (link != null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }

        internal static string GameArguments(World world, string user, string password) =>
            "-a " + Quote(user) + " -v " + Quote(password) + " -h " + Quote(world.Endpoint) + " -rodat off";

        internal static string Quote(string value)
        {
            if (value.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0) throw new ArgumentException("Account fields must be on one line.");
            if (value.Length > 0 && !Regex.IsMatch(value, "[\\s\"]")) return value;
            value = Regex.Replace(value, "(\\\\*)\"", match => match.Groups[1].Value + match.Groups[1].Value + "\\\"");
            value = Regex.Replace(value, "\\\\+$", match => match.Value + match.Value);
            return "\"" + value + "\"";
        }
    }
}
