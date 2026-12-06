using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Derptide
{
    internal static class Theme
    {
        internal static readonly Color Background = Color.FromArgb(15, 24, 34);
        internal static readonly Color Panel = Color.FromArgb(22, 35, 49);
        internal static readonly Color Input = Color.FromArgb(29, 44, 60);
        internal static readonly Color Selected = Color.FromArgb(46, 63, 77);
        internal static readonly Color Text = Color.FromArgb(245, 241, 229);
        internal static readonly Color Muted = Color.FromArgb(183, 198, 209);
        internal static readonly Color Gold = Color.FromArgb(236, 184, 99);
        internal static readonly Color Green = Color.FromArgb(144, 213, 174);
        internal static readonly Color Error = Color.FromArgb(255, 174, 159);

        internal static void Window(Form form, string title, int width, int height)
        {
            form.Text = title;
            form.ClientSize = new Size(width, height);
            form.AutoScaleDimensions = new SizeF(96, 96);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.MaximizeBox = false;
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = new Font("Segoe UI", 10F);
            form.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }

        internal static Label Label(Control parent, string value, int x, int y, int width, int height,
            float size = 10, bool bold = false, Color? color = null)
        {
            var label = new Label { Text = value, Location = new Point(x, y), Size = new Size(width, height),
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color ?? Text,
                BackColor = Color.Transparent, UseMnemonic = false };
            parent.Controls.Add(label);
            return label;
        }

        internal static Button Button(Control parent, string value, int x, int y, int width, int height, bool primary = false)
        {
            var button = new Button { Text = value, Location = new Point(x, y), Size = new Size(width, height),
                BackColor = primary ? Gold : Input, ForeColor = primary ? Background : Text, FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold), UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = primary ? Gold : Selected;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 206, 125) : Selected;
            parent.Controls.Add(button);
            return button;
        }
    }

    internal sealed class SetupWindow : Form
    {
        private readonly ComboBox addons;
        internal AddonChoice Addons => addons == null ? AddonChoice.None : (AddonChoice)addons.SelectedIndex;

        internal SetupWindow(bool addonsAvailable = false)
        {
            int extra = addonsAvailable ? 78 : 0;
            Theme.Window(this, "Derptide Setup", 550, 338 + extra);
            Theme.Label(this, "ASHERON’S CALL", 36, 30, 300, 24, 10, true, Theme.Gold);
            Theme.Label(this, "Derptide Setup", 35, 58, 485, 63, 32, true);
            Theme.Label(this, "One launcher for Derptide, Derptide Classic, and Derp Test.", 36, 135, 480, 50, 12);
            Theme.Label(this, "Setup adds the launcher to your Start menu. Open it to choose a world and install its game files.",
                36, 190, 478, 57, 10, false, Theme.Muted);
            if (addonsAvailable)
            {
                Theme.Label(this, "Optional add-ons", 36, 254, 350, 23, 10, true);
                addons = new ComboBox { Location = new Point(36, 281), Width = 466, DropDownStyle = ComboBoxStyle.DropDownList,
                    AccessibleName = "Optional add-ons" };
                addons.Items.AddRange(new object[] { "Skip add-ons", "Decal only", "Decal + Virindi plugins" });
                addons.SelectedIndex = 0;
                Controls.Add(addons);
            }
            AcceptButton = Theme.Button(this, "Install launcher", 36, 268 + extra, 173, 40, true);
            ((Button)AcceptButton).DialogResult = DialogResult.OK;
            CancelButton = Theme.Button(this, "Cancel", 220, 268 + extra, 100, 40);
            ((Button)CancelButton).DialogResult = DialogResult.Cancel;
        }
    }

    internal sealed class LauncherWindow : Form
    {
        private readonly Catalog catalog;
        private readonly string root;
        private readonly GameFiles files;
        private readonly AccountStore accounts;
        private readonly Button[] worldButtons;
        private readonly Label title, summary, gameStatus, message;
        private readonly ComboBox saved;
        private readonly TextBox user, password;
        private readonly CheckBox remember;
        private readonly Button play, manage, addons, forget, cancel;
        private readonly ProgressBar progressBar;
        private readonly ContextMenuStrip fileMenu, addonMenu;
        private readonly ToolStripMenuItem repair, verify, openFolder, playInstalled;
        private World world;
        private CancellationTokenSource operation;
        private bool selectingAccount;
        private bool installingAddons;
        private AddonChoice pendingAddons;

        internal LauncherWindow(string root, Catalog catalog, AddonChoice pendingAddons = AddonChoice.None)
        {
            this.catalog = catalog;
            this.root = root;
            this.pendingAddons = pendingAddons;
            files = new GameFiles(root, catalog);
            accounts = new AccountStore(root);
            Theme.Window(this, "Derptide Launcher", 930, 587);

            Theme.Label(this, "DERPTIDE", 25, 20, 300, 40, 24, true);
            Theme.Label(this, "Asheron’s Call", 27, 66, 280, 23, 10, false, Theme.Muted);
            var rail = new Panel { BackColor = Theme.Panel, Location = new Point(24, 104), Size = new Size(218, 397), TabIndex = 0 };
            Controls.Add(rail);
            Theme.Label(rail, "Choose a world", 15, 16, 188, 27, 11, true);
            worldButtons = catalog.Servers.Select((server, index) =>
            {
                var button = Theme.Button(rail, server.Name, 14, 58 + index * 57, 190, 46);
                button.TextAlign = ContentAlignment.MiddleLeft;
                button.Padding = new Padding(10, 0, 0, 0);
                button.Click += (sender, args) => SelectWorld(server);
                return button;
            }).ToArray();

            var card = new Panel { BackColor = Theme.Panel, Location = new Point(254, 104), Size = new Size(652, 397), TabIndex = 1 };
            Controls.Add(card);
            title = Theme.Label(card, "", 23, 15, 440, 44, 25, true);
            summary = Theme.Label(card, "", 25, 65, 599, 25, 10, false, Theme.Muted);
            gameStatus = Theme.Label(card, "", 25, 98, 604, 35, 10, true);
            var divider = new Panel { Location = new Point(25, 138), Size = new Size(602, 1), BackColor = Theme.Selected };
            card.Controls.Add(divider);

            Theme.Label(card, "Saved account", 25, 156, 265, 21, 10, true);
            saved = new ComboBox { Location = new Point(25, 180), Size = new Size(467, 29), DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.Input, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, AccessibleName = "Saved account",
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 23 };
            card.Controls.Add(saved);
            saved.DrawItem += DrawAccount;
            saved.SelectedIndexChanged += (sender, args) => { if (!selectingAccount) FillAccount(saved.SelectedItem as Account); };
            forget = Theme.Button(card, "Forget", 506, 178, 119, 32);
            forget.Click += (sender, args) => ForgetAccount();

            Theme.Label(card, "Username", 25, 225, 270, 21, 10, true);
            Theme.Label(card, "Password", 333, 225, 265, 21, 10, true);
            user = AccountField(card, "Username", 25, false);
            password = AccountField(card, "Password", 333, true);
            remember = new CheckBox { Text = "Remember this account on this PC", AutoSize = true, Location = new Point(25, 290),
                BackColor = Theme.Panel, ForeColor = Theme.Text };
            card.Controls.Add(remember);

            play = Theme.Button(card, "Play", 25, 337, 185, 42, true);
            play.Click += async (sender, args) => await PrimaryAction();
            manage = Theme.Button(card, "Game files ▾", 221, 337, 131, 42);
            fileMenu = new ContextMenuStrip();
            fileMenu.Items.Add("Import ZIP…", null, async (sender, args) => await ImportZip());
            fileMenu.Items.Add("Import client folder…", null, async (sender, args) => await ImportFolder());
            fileMenu.Items.Add("Asheron’s Call download guide", null, (sender, args) => OpenLocation("https://emulator.ac/how-to-play/"));
            fileMenu.Items.Add(new ToolStripSeparator());
            repair = (ToolStripMenuItem)fileMenu.Items.Add("Repair / reinstall", null, async (sender, args) => await Execute(token => Setup(true, false, null, token)));
            verify = (ToolStripMenuItem)fileMenu.Items.Add("Verify installed files", null, async (sender, args) => await Verify());
            openFolder = (ToolStripMenuItem)fileMenu.Items.Add("Open this world’s folder", null, (sender, args) => OpenLocation(files.Folder(world)));
            playInstalled = (ToolStripMenuItem)fileMenu.Items.Add("Play installed version", null, async (sender, args) => await Play(false));
            manage.Click += (sender, args) => fileMenu.Show(manage, 0, manage.Height);
            if (AddonInstaller.Available(catalog))
            {
                addons = Theme.Button(card, "Add-ons ▾", 364, 337, 143, 42);
                addonMenu = new ContextMenuStrip();
                addonMenu.Items.Add("Install Decal only…", null, async (sender, args) =>
                    await Execute(token => RunAddons(root, AddonChoice.Decal)));
                addonMenu.Items.Add("Install Decal + Virindi…", null, async (sender, args) =>
                    await Execute(token => RunAddons(root, AddonChoice.Virindi)));
                addons.Click += (sender, args) => addonMenu.Show(addons, 0, addons.Height);
            }

            message = Theme.Label(this, "", 25, 514, 742, 48, 10, false, Theme.Muted);
            progressBar = new ProgressBar { Location = new Point(26, 566), Size = new Size(880, 5), Visible = false };
            Controls.Add(progressBar);
            cancel = Theme.Button(this, "Cancel", 793, 520, 112, 32);
            cancel.Visible = false;
            cancel.Click += (sender, args) => { operation?.Cancel(); cancel.Enabled = false; };
            AcceptButton = play;

            FormClosing += (sender, args) =>
            {
                if (operation == null) return;
                args.Cancel = true;
                if (installingAddons) return;
                operation.Cancel();
                cancel.Enabled = false;
                SetMessage("Cancelling… Finish the Turbine installer first if it’s open.");
            };

            foreach (var server in catalog.Servers) files.Recover(server);
            SelectWorld(catalog.Servers.FirstOrDefault(server => server.Id == accounts.LastWorld) ?? catalog.Servers[0]);
            if (pendingAddons != AddonChoice.None)
            {
                if (files.IsReady(world, files.ReadReceipt(world))) Shown += async (sender, args) =>
                    await Execute(token => RunAddons(root, this.pendingAddons));
                else SetMessage("Your selected add-ons will be offered after you install a world.", Theme.Gold);
            }
        }

        private static TextBox AccountField(Control parent, string name, int x, bool secret)
        {
            var control = new TextBox { Location = new Point(x, 249), Size = new Size(292, 28), BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Input, ForeColor = Theme.Text, AccessibleName = name, UseSystemPasswordChar = secret, MaxLength = 256 };
            parent.Controls.Add(control);
            return control;
        }

        private void DrawAccount(object sender, DrawItemEventArgs args)
        {
            bool highlighted = (args.State & DrawItemState.Selected) != 0;
            using (var background = new SolidBrush(highlighted ? Theme.Selected : Theme.Input))
                args.Graphics.FillRectangle(background, args.Bounds);
            if (args.Index >= 0)
                TextRenderer.DrawText(args.Graphics, saved.Items[args.Index].ToString(), args.Font, args.Bounds, Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            args.DrawFocusRectangle();
        }

        private void SelectWorld(World selected)
        {
            if (world == selected) return;
            world = selected;
            for (int index = 0; index < worldButtons.Length; index++)
            {
                bool active = catalog.Servers[index] == world;
                worldButtons[index].BackColor = active ? Theme.Selected : Theme.Input;
                worldButtons[index].FlatAppearance.BorderColor = active ? Theme.Gold : Theme.Selected;
                worldButtons[index].ForeColor = active ? Theme.Gold : Theme.Text;
            }
            title.Text = world.Name;
            summary.Text = world.Description + "   ·   " + world.Endpoint;
            ReloadAccounts(accounts.Default(world)?.User);
            RefreshGameStatus();
            SetMessage("");
        }

        private void ReloadAccounts(string selected)
        {
            selectingAccount = true;
            saved.Items.Clear();
            saved.Items.Add("Use another account");
            foreach (var account in accounts.Get(world).OrderBy(row => row.User, StringComparer.OrdinalIgnoreCase)) saved.Items.Add(account);
            var item = saved.Items.OfType<Account>().FirstOrDefault(row => string.Equals(row.User, selected, StringComparison.OrdinalIgnoreCase));
            if (item == null) saved.SelectedIndex = 0;
            else saved.SelectedItem = item;
            selectingAccount = false;
            FillAccount(item);
        }

        private void FillAccount(Account account)
        {
            user.Text = account?.User ?? "";
            password.Text = account?.Password ?? "";
            remember.Checked = account != null;
            forget.Enabled = account != null && operation == null;
        }

        private void ForgetAccount()
        {
            if (!(saved.SelectedItem is Account selected)) return;
            try
            {
                accounts.Forget(world, selected.User);
                ReloadAccounts(accounts.Default(world)?.User);
                SetMessage("Removed the saved account from " + world.Name + ".");
            }
            catch (Exception ex) { SetMessage(ex.Message, Theme.Error); }
        }

        private void RefreshGameStatus()
        {
            var install = files.ReadReceipt(world);
            bool ready = files.IsReady(world, install);
            gameStatus.ForeColor = ready ? Theme.Green : Theme.Gold;
            gameStatus.Text = ready ? "Ready  ·  " + install.Version : install != null ? "Game files need repair" :
                world.HasPackageSource ? "Game files need to be installed" : "Choose this world’s game ZIP or existing client folder";
            play.Text = ready ? "Play" : world.HasPackageSource ? "Install game files" : "Import game ZIP";
            repair.Enabled = world.HasPackageSource;
            verify.Enabled = install != null;
            openFolder.Enabled = Directory.Exists(files.Folder(world));
            playInstalled.Visible = ready && ChecksForOnlineUpdates();
        }

        private async Task PrimaryAction()
        {
            if (files.IsReady(world, files.ReadReceipt(world)))
            {
                if (pendingAddons != AddonChoice.None) await Execute(token => RunAddons(root, pendingAddons));
                else await Play(true);
            }
            else if (world.HasPackageSource) await Execute(token => Setup(true, false, null, token));
            else await ImportZip();
        }

        private async Task ImportZip()
        {
            using (var picker = new OpenFileDialog { Filter = "ZIP archives (*.zip)|*.zip", Title = "Choose the client or DAT ZIP for " + world.Name })
            {
                if (picker.ShowDialog(this) == DialogResult.OK)
                    await Execute(token => Setup(true, false, picker.FileName, token));
            }
        }

        private async Task ImportFolder()
        {
            string path = await PickClientFolder();
            if (path != null) await Execute(token => Setup(true, false, path, token));
        }

        private Task<string> PickClientFolder()
        {
            using (var picker = new OpenFileDialog { Filter = "Asheron’s Call client (acclient.exe)|acclient.exe",
                Title = "Choose acclient.exe from the Asheron’s Call folder" })
            {
                return Task.FromResult(picker.ShowDialog(this) == DialogResult.OK ? Path.GetDirectoryName(picker.FileName) : null);
            }
        }

        private async Task Setup(bool force, bool allowCached, string localSource, CancellationToken token)
        {
            var install = files.ReadReceipt(world);
            bool ready = files.IsReady(world, install);
            Package package = null;
            if (localSource == null)
            {
                SetMessage("Checking game files for " + world.Name + "…");
                try { package = await files.ResolvePackageAsync(world, token); }
                catch (Exception ex) when (allowCached && ready && (ex is IOException || ex is HttpRequestException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException))
                {
                    SetMessage("Update service unavailable. Opening the installed version.");
                    return;
                }
                if (!force && ready && (package == null || package.Key == install.PackageKey)) return;
            }
            await files.InstallAsync(world, package, localSource, TrackProgress(), PickClientFolder, token);
            SetMessage(world.Name + " game files are ready.", Theme.Green);
            if (force && pendingAddons != AddonChoice.None)
                await RunAddons(root, pendingAddons);
        }

        private async Task RunAddons(string root, AddonChoice choice)
        {
            if (!files.IsReady(world, files.ReadReceipt(world)))
            {
                SetMessage("Install the selected world’s game files first, then open Add-ons again.", Theme.Gold);
                return;
            }

            pendingAddons = AddonChoice.None;
            string name = choice == AddonChoice.Decal ? "Decal" : "Decal + Virindi";
            if (MessageBox.Show(this, "Install " + name + " and its missing prerequisites? Windows will ask for administrator approval. Close Asheron’s Call and exit Decal Agent from the system tray before continuing.",
                "Derptide Add-ons", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
            {
                SetMessage("Add-on setup cancelled. You can run it again from Add-ons.");
                return;
            }

            installingAddons = true;
            cancel.Visible = false;
            progressBar.Visible = true;
            progressBar.Style = ProgressBarStyle.Marquee;
            SetMessage("Installing " + name + "… Follow the Windows prompt and the installer’s progress window.");
            try
            {
                int result = await AddonInstaller.InstallAsync(root, files.Folder(world), choice);
                switch (result)
                {
                    case 0:
                        SetMessage(name + " installation finished.", Theme.Green);
                        break;
                    case 20:
                        SetMessage("Install Microsoft’s standalone .NET Framework 3.5 for your Windows version, then retry from Add-ons.", Theme.Gold);
                        if (MessageBox.Show(this, "This version of Windows needs the standalone .NET Framework 3.5 installer. Open Microsoft’s download instructions?",
                            "Derptide Add-ons", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                            OpenLocation(AddonInstaller.NetFxGuide);
                        break;
                    case 23:
                        SetMessage("Close Asheron’s Call and exit Decal Agent from the system tray, then retry from Add-ons.", Theme.Gold);
                        break;
                    case 3010:
                        SetMessage("Restart Windows, then open the launcher and run your selection from Add-ons again.", Theme.Gold);
                        break;
                    case 1223:
                        SetMessage("Add-on setup cancelled. You can run it again from Add-ons.");
                        break;
                    default:
                        SetMessage("Add-on setup stopped. You can retry from Add-ons.", Theme.Error);
                        break;
                }
            }
            finally { installingAddons = false; }
        }

        private async Task Play(bool update)
        {
            string login = user.Text.Trim();
            string secret = password.Text;
            if (login.Length == 0 || secret.Length == 0)
            {
                SetMessage("Enter your username and password for " + world.Name + ".", Theme.Gold);
                if (login.Length == 0) user.Focus(); else password.Focus();
                return;
            }
            bool save = remember.Checked;
            await Execute(async token =>
            {
                if (update && ChecksForOnlineUpdates()) await Setup(false, true, null, token);
                if (!files.IsReady(world, files.ReadReceipt(world))) throw new IOException("Install or repair the game files before playing.");
                token.ThrowIfCancellationRequested();
                string folder = files.Folder(world);
                var start = new ProcessStartInfo(Path.Combine(folder, "acclient.exe"), Program.GameArguments(world, login, secret))
                { WorkingDirectory = folder, UseShellExecute = false };
                using (var game = Process.Start(start))
                    if (game == null) throw new IOException("Windows couldn't start Asheron’s Call.");
                SetMessage("Opened Asheron’s Call for " + world.Name + ".", Theme.Green);
                try
                {
                    accounts.Record(world, login, secret, save);
                    ReloadAccounts(save ? login : null);
                }
                catch (Exception) { SetMessage("The game opened, but Windows couldn’t update your saved accounts.", Theme.Error); }
            });
        }

        private bool ChecksForOnlineUpdates() => !string.IsNullOrWhiteSpace(world.Feed) || world.Package?.IsBundled == false;

        private async Task Verify()
        {
            await Execute(async token =>
            {
                await files.VerifyAsync(world, files.ReadReceipt(world), TrackProgress(), token);
                SetMessage("All managed files passed verification.", Theme.Green);
            });
        }

        private void OpenLocation(string location)
        {
            try { Process.Start(new ProcessStartInfo(location) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { SetMessage(ex.Message, Theme.Error); }
        }

        private IProgress<WorkProgress> TrackProgress()
        {
            var active = operation;
            return new Progress<WorkProgress>(value =>
            {
                if (operation != active || active.IsCancellationRequested) return;
                SetMessage(value.Message);
                progressBar.Visible = true;
                progressBar.Style = value.Percent.HasValue ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
                if (value.Percent.HasValue) progressBar.Value = Math.Max(0, Math.Min(100, value.Percent.Value));
            });
        }

        private async Task Execute(Func<CancellationToken, Task> action)
        {
            if (operation != null) return;
            using (operation = new CancellationTokenSource())
            {
                EnableInputs(false);
                try { await action(operation.Token); }
                catch (OperationCanceledException)
                {
                    SetMessage(operation.IsCancellationRequested ? "Cancelled. Any previously installed game files are still available." : "The download timed out. Try again or import the game files.", Theme.Gold);
                }
                catch (HttpRequestException) { SetMessage("Couldn't reach the download server. Try again or import the game files.", Theme.Error); }
                catch (Exception ex) { SetMessage(ex.Message, Theme.Error); }
                finally
                {
                    operation = null;
                    EnableInputs(true);
                    RefreshGameStatus();
                }
            }
        }

        private void EnableInputs(bool enabled)
        {
            foreach (var button in worldButtons) button.Enabled = enabled;
            saved.Enabled = user.Enabled = password.Enabled = remember.Enabled = play.Enabled = manage.Enabled = enabled;
            if (addons != null) addons.Enabled = enabled;
            forget.Enabled = enabled && saved.SelectedItem is Account;
            cancel.Visible = !enabled;
            cancel.Enabled = !enabled;
            if (enabled) progressBar.Visible = false;
        }

        private void SetMessage(string value, Color? color = null)
        {
            message.Text = value;
            message.ForeColor = color ?? Theme.Muted;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fileMenu?.Dispose();
                addonMenu?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
