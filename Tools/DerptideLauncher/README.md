# Derptide Launcher 0.4.1

## One-click bundle

This release refreshes the Derp Test fallback to `2026.12.07.1`, including the current V1t weapon DATs. Existing 0.4.0 launchers already follow the same Test feed and receive the new game files when normal Play checks for updates. Derptide, Classic, add-ons and saved-account behavior remain unchanged.

Extract the whole release ZIP, including its `packs` and `addons` folders. Run `DerptideSetup.exe` and select **Install launcher**. Then pick a world and select **Install game files**. Derptide and Classic install from their unchanged 0.3.0 packs. Derp Test downloads its matched unmodified retail client and current mount/weapon DATs over HTTPS. Keep the extracted setup folder for the bundled worlds and optional add-ons. If you move it, run its `DerptideSetup.exe` again to reconnect those packs.

The bundled release uses the supplied Derptide and Classic DAT folders. Classic includes `acclient_Infiltration.exe` from the Infiltration 1.9 release under the launch name `acclient.exe`. The launcher checks the Classic executable's SHA-256 before launching. If you installed from the earlier setup, run the new setup and select **Derptide Classic → Install game files** to repair it. [ClassicACE Infiltration data files](https://mega.nz/folder/xi4jiKjJ#jpuTVa7CQYyNxyp-UHC_GA)

Only **Derp Test** checks the update feed when **Play** is clicked. Its files stay in its own directory, separate from Derptide and Classic. An earlier Test installation that used the Derptide starter pack is replaced by the versioned Test release after that download passes verification. The launcher retains the previous install and saved accounts. The Test client executable must match the unmodified retail SHA-256 pinned in `servers.json`.

**Game files → Import ZIP** still supports a local DAT update. Choose **Game files → Play installed version** to launch that import without checking the feed; normal **Play** checks the feed and may restore the published Test release. **Repair / reinstall** restores the selected world's configured release. If the feed is unavailable, a missing or unready Test installation can use the embedded, checksum-pinned release. An already-ready installation stays on its installed version, avoiding a downgrade to the embedded release. Invalid feed manifests are rejected. A bad download or cancellation preserves the current install.

Choose **Decal only** or **Decal + Virindi plugins** under **Optional add-ons** in setup. The launcher offers the selected add-ons after a world is ready. You can also install them from **Add-ons** in the launcher. Close Asheron’s Call and exit Decal Agent from the system tray before starting. Windows asks for administrator approval. Setup installs missing runtimes before Decal and checks them again before Virindi. If Windows requests a restart, reopen **Add-ons** afterward to continue. Windows 11 builds that require a standalone .NET Framework 3.5 installer display a link to Microsoft’s instructions.

The add-on option installs the plugins and their dependencies. In-game plugin use requires a Decal-enabled client launch.

For this release, reuse the exact 0.3.0 `derptide.zip` and `classic.zip` in a staging directory's `packs` subfolder. Build the Test client ZIP separately with `Pack-Client.ps1`, including the native client, runtime DLLs, and matched DATs. Publish that ZIP at the immutable release URL before enabling the feed. The one-click ZIP deliberately does not bundle a third client pack, keeping each GitHub release asset below 2 GiB.

```powershell
.\Build-OneClick.ps1 -StagingDirectory .\staging -Output .\Derptide-OneClick-0.4.1.zip -TestPackageSha256 <64-hex-Test-ZIP-SHA256> -VirindiArchive .\virindi-offline-installer-1.1.zip
```

Pass `-VirindiArchive .\virindi-offline-installer-1.1.zip` to include the optional add-ons. The build checks the supplied archive against the reviewed release checksum. The launcher repeats that check before extracting the installers and plugin files.

## Download-based build

Run `DerptideSetup.exe` on Windows 10 or 11 and select **Install launcher**. Setup adds a **Derptide Launcher** shortcut in the Start menu. Pick a world, install or import its game files, then enter your account and select **Play**. Select **Remember this account on this PC** to fill in that login the next time you choose the same world. Use the **Saved account** list to switch accounts and **Forget** to remove one from the PC.

| World | Address | Game files in this preview |
| --- | --- | --- |
| Derptide | `ac.derptide.net:9000` | Standard End of Retail from the community archive |
| Derptide Classic | `ac.derptide.net:9200` | Import the ZIP or an existing Classic client folder |
| Derp Test | `ac.derptide.net:9400` | Versioned Test release feed and checksum-pinned full-client ZIP |

The first standard installation looks for Asheron’s Call in its usual Windows locations. If it’s missing, the launcher downloads and opens Turbine’s installer, then continues when the installer closes. Follow the Turbine prompts and use its default folder. If a mirror is unavailable, use **Game files → Asheron’s Call download guide**, then import the corresponding ZIP or client folder. [Derptide wiki](https://derptidewiki.net/index.php/Welcome) · [ACEmulator setup guide](https://emulator.ac/how-to-play/) · [Lutris mirror reference](https://lutris.net/games/install/39730/view)

**Game files → Verify installed files** compares SHA-256 checksums with the last successful install. **Repair / reinstall** fetches the configured release again. Reimport the ZIP or client folder if that world uses local files. A DAT-only ZIP can update a world that already has its game files installed.

The launcher stores game folders in `%LOCALAPPDATA%\Derptide Launcher\worlds`. It prepares and checks a replacement before switching folders and keeps the previous install. Windows encrypts saved accounts for the current Windows user. The legacy Asheron’s Call client receives the username and password on its process command line when Play is pressed. [ThwargLauncher ACE launch reference](https://github.com/Thwargle/ThwargLauncher/blob/master/ThwargLauncher/ThwargLauncher/ThwargLauncher/GameLaunching/GameLauncher.cs)

## Configure the downloads for a public release

Edit `servers.json` for each world. Set `useEndOfRetail` to `true` if that world uses the standard public pack. For a custom release, configure its `package` in the file or put the same object at a direct HTTPS URL and set that world’s `feed` to the URL. A feed takes precedence over a bundled package and lets the launcher check for newer files when the player clicks **Play**. ZIP addresses should be direct HTTPS downloads. Use a new version and checksum for each published build.

```json
{
  "version": "2026.12.05.1",
  "url": "https://downloads.example.org/derptide-classic/2026.12.05.1.zip",
  "sha256": "REPLACE_WITH_THE_64_HEX_DIGIT_SHA256_OF_YOUR_ZIP",
  "overlayEndOfRetail": false
}
```

Set `overlayEndOfRetail` to `true` if the release is a DAT overlay that uses the End of Retail client. For a standalone ZIP, include `acclient.exe`, `client_cell_1.dat`, `client_portal.dat`, and `client_local_English.dat`, along with any original Asheron’s Call runtime files needed by that client. `client_highres.dat` is optional. A confirmed older build that lacks the English DAT can set `optionalEnglishDat` on its world. ZIPs may have a wrapper folder. The installer copies only known game files, and each file must appear at most once.

```powershell
Get-FileHash -Algorithm SHA256 .\your-release.zip
.\Build.ps1 -Output .\DerptideSetup.exe
```

Build on Windows with a .NET SDK and the .NET Framework 4.8 Developer Pack. `Build.ps1` embeds the server configuration in the standalone Setup EXE. The setup EXE is unsigned. The source archive contains the app and packaging scripts.
