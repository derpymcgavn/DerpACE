DerpACE public world content — V1t / 76 templates / 2026.12.07.1

This bundle contains22 weapons900001–900022 and54 mount essences900100–900153.
The first66 definitions and the mount registry are unchanged from the previous release.
The ten additions are the Blue Saber, Darksaber, Frostshard Greatsword and seven Aurum
Saber colors (Red, Green, Purple, Yellow, Orange, Cyan and White). See CATALOG.md.

REQUIREMENTS
Use the matched source-derived release core pinned by content-manifest.json and all four
exact V1t DAT files listed in dat-payload-map.json on both client and server. The retail
client EXE stays unmodified. This release core must support server-only property9070:
the Aurum sabers and Darksaber show their blade only while wielded in combat. The default
OFF setup, hilt and gameplay properties remain canonical. Older mount-only cores do not
provide this appearance feature. The enclosing server package supplies release-core tests.

The original native two-handed attack animations are retained. Rejected animation trial
V1n is excluded. The chained readback proofs preserve the safe/oriented bow, the first12
weapons' shadow-smoke graphs and all original item/grip/physics bindings. Frostshard keeps
its500-triangle oversized model,104-face translucent center and the V1s fivefold snowflake
scale revision. This does not certify every animation, armor or rider combination.

Use registry/mounts.json as the server's mount registry:1512 profiles,54 devices/stats,
28 rider bodies and AllowCommandMounting=false. Its exact hash is
0B51E13C733CD5A4A6D7F3642E7906883102E46EDB650C50080A72ACCAC94682 (684317 bytes).
Do not replace it with older mounts.json sidecars accompanying historical DATs. Chicken
900112 and Rabbit900136 require Riding0; palette siblings share provisional balance.

WORLD MIGRATION
world/Install-WorldContent.sql operates ONLY on the world database selected by the caller.
It has no USE statement, hardcoded world/shard name or character/account query. The selected
database must already have the reviewed ACE world schema:weenie and22 object_Id property
tables. Unsupported additional property tables fail closed.

Use a NEW dedicated mysql batch connection, explicit UTF8MB4 stdin/connection/output,
--skip-force, and FIRST-ERROR ABORT. Never use --force or a GUI/source command configured
to continue after errors. Close the connection on ANY error so the entire uncommitted
transaction rolls back. Do not run inside another unfinished transaction.

Existing exact target templates are skipped with all property row IDs, values and parent
last_Modified untouched. Fresh databases, exact prior66/prior69 installs, current76 installs
and arbitrary exact subsets are supported. Missing parents and their five typed property
groups are inserted independently. No persistent UPDATE, DELETE, REPLACE or INSERT IGNORE
is used. The migration does not rewrite existing item instances, charges or mount energy.

Before writes it compares names/types and all five property groups exactly, including
binary strings, numeric Bool casts and native DOUBLE values. Extra keys, unsupported
property rows, class-name collisions and orphan properties reject the whole migration.
Before COMMIT it validates all76 definitions again. Success ends with VerifiedFinalTemplates
76, inserted/skipped counts and COMMITTED. An error or incomplete batch is never success.

world/Readback-WorldContent.sql is a SELECT-only query for all76 public definitions. Compare
it with world/expected-world-templates.json. public-weapons-22.json uses frozen full typed
exports for the first12 and guarded verified definitions for the additional10; provenance
is in definition-provenance.json. The54 essence definitions retain their frozen16DDB1DD…
66E9D8 source. No private database export or character/account data is included.

VERIFICATION AND SCOPE
verification/migration-tests.json records14 executed cases in13 disposable schemas:
fresh76, exact rerun, prior66/prior69 upgrades, arbitrary partial8, each typed-group mismatch,
class-name collision, orphan property, unsupported spellbook row and a late persistent-write
failure with whole-transaction rollback. All13 schemas were dropped. Existing world/shard/
account/config data was untouched. Existing rows/IDs/timestamps were checked on upgrades.

The SQL tests use only public fixture definitions and source schema-only CREATE TABLE LIKE.
They do not load a server assembly. Historical local-core/native asset checks are labeled
separately from the enclosing release server's new source-derived runtime checks. Authored
and automated checks do not claim manual inspection of all22 weapons or all body/armor sets.

Only copy the public-files.json allowlist. No DAT files, client/server executables, private
configuration, credentials, backups, test mods or authoring/isolation histories are included.
The enclosing installer owns backup/connection handling and server/client deployment.
