DERP TEST: MOUNTS AND SHADOW ARSENAL — 2026.12.06.1

Release: https://github.com/derpymcgavn/DerpACE/releases/tag/derpace-2026-12-06-mounts-arsenal-v1

PLAYER INSTALLATION

Extract Derptide-OneClick-0.4.0.zip completely, run DerptideSetup.exe, and
choose Install launcher. Select Derp Test, then Install game files or
Repair / reinstall. Test downloads its matched retail client and V1o DATs.
Normal Play checks Releases/derp-test.json for later Test updates.

Main Derptide and Classic retain their existing bundled packs and clients.
Existing saved accounts use the same Windows-user encryption and storage.
The optional Decal/Virindi choices are unchanged. Keep the extracted setup
folder for the bundled Main/Classic installation and repair paths.

An unavailable feed cannot downgrade an already-ready Test installation.
Game files > Play installed version retains an intentional local DAT import;
normal Play uses the configured Test release. A bad checksum or incompatible
client is rejected before replacing the current installation.

SERVER OPERATORS

The Windows x64 server package requires the .NET 10 runtime. Its core was
published from commit 668d26fd207d556748405d91e08f9f75d2db4a6c. The later
release commit adds distribution files and the launcher without changing
those compiled core sources.

Install into a new folder. Preserve your existing server configuration,
databases, and chosen private mods. The release contains public configuration
examples and a DAT-bound mounts.json; it contains no live account database or
private server configuration.

Obtain the four DATs from Derp-Test-Client-2026.12.06.1.zip and point the
server's DatFilesDirectory at those same files. The server and players must
use the matching V1o set. Check their hashes against the release manifest.
Keep the ordinary retail executable in the Test client; no mount client patch
or free-flight client is required.

Back up your world database, then apply release-content/world/Install-WorldContent.sql
using a NEW dedicated mysql batch connection with the intended world database
selected, UTF8MB4, and stop-on-error behavior. Do not use --force or execute
fragments in unrelated connections. The entire migration uses temporary tables
and one transaction. Exact existing templates are skipped; missing templates
are inserted; conflicting definitions fail without overwriting them. The
migration does not query or change character/shard records.

For example, open a Windows Command Prompt in the release-content/world folder,
using your own database name and operator account:

  mysql --default-character-set=utf8mb4 --batch --skip-force --database=YOUR_WORLD --user=YOUR_USER --password < Install-WorldContent.sql

The password option prompts locally. Supply no password in scripts or release
files. Restore your server's normal listener settings and start it after the
matching data and content have been installed. This distribution does not
restart a running shard.

INCLUDED CONTENT

12 custom weapon templates: seven Crimson-Eyed hammer appearances, the
Shadowfang katar, Crimson Oathblade, Shadow Crescent longbow, Crimson Moon
crossbow, and Bloodmoon Fang atlatl. The approved solid models, orientation
fixes, safe bow parts and shadow-smoke effects are retained. Two-handed
attack animations use their default versions.

54 mount essences share the existing 1512 fitted profiles for 28 supported
rider bodies. Each essence starts with 50 uses and a shared five-second
summoning cooldown. Use the same essence again to dismiss freely; @mount
stats shows the current Run bonus and mount stamina. Initial balance remains
adjustable in mounts.json. Starter Chicken/Rabbit require Riding 0;
Gromnie requires 50, Ursuin 100, and Zefir 150.

The mount's speed contribution combines its base bonus and current Riding,
capped at 300 and kept from raising ordinary Run beyond 799. Existing Run
values above that limit remain unchanged. Energy belongs
to the item and persists through dismount and logout. Actual running spends
energy; stationary ground rest restores it; walking is neutral. Exhaustion
pauses the speed bonus until at least ten percent has recovered. Remounting
does not refill the item. Player raw attributes, vitals, Run and Riding are
preserved.

Combined rider/mount rig changes retain the brief retail owner refresh.
The Zefir uses the approved terrain-following hover behavior. Optional flight
code is not enabled by these default mappings. The native playtest confirmed
activation and persisted item state; live movement/dismissal feedback remains
scoped separately from the automated release tests. The atlatl can briefly
overlap the body during the stock throw release, as documented in its project.

BUILD AND VERIFICATION

The release core passed 141 mount-item/runtime checks and 245 full-catalog
checks against the actual published assembly. The launcher passed 57 functional
checks plus archive/source verification. Full client-pack entries are compared
to the approved sources. These checks do not claim every outfit, race and
combat pose was manually tested in the retail client.

Launcher source and build scripts are in Tools/DerptideLauncher. Build-OneClick
keeps the two existing bundled packs and pins the separately downloaded Test
release. See that project's README for its build parameters and add-on archive.
