DerpACE public world content — V1o assets / 66 templates

This bundle adds twelve weapons900001–900012 and fifty-four mount essences900100–900153.
It contains only public expected definitions, a world-only migration/readback, the public
1512-profile mount registry, and bounded verification. No account, character, shard,
credential, private configuration, backup, diagnostic mod, client EXE or full DAT is included.

REQUIREMENTS
Use the matched released server core9606E7848592BDFC4F0DFC3053EE13FCDDE5D519EE9795FFB3498A0DCD071C33
and all four exact V1o DAT files listed in dat-payload-map.json on client and server. The
client executable stays unmodified. Rejected V1n attack-animation data is excluded: original
native MT001 and C2C are retained, along with the safe/oriented bow and all twelve smoke FX.
Historical color/FX sidecars in old datasets are not the current authority; see the included
current-12-smoke evidence and actual Setup.DefaultScript bindings.

Install registry/mounts.json on the matching server as its mount registry. It contains the
original1512 profile entries plus54 device/stat bindings and AllowCommandMounting=false.
Do not replace it with the older665198-byte mounts.json copied alongside the V1o DATs:
that historical file has no new device/stat bindings. The correct registry is684317bytes,
SHA0B51E13C733CD5A4A6D7F3642E7906883102E46EDB650C50080A72ACCAC94682.
Chicken900112 and Rabbit900136 are entry-level mounts requiring Riding0. Balance remains
explicitly provisional; palette variants of each creature share the same gameplay values.

WORLD MIGRATION
world/Install-WorldContent.sql operates ONLY on the world database explicitly selected by
the caller. It has no USE statement, hardcoded world/shard name, or character/account query.
The selected database must already have the reviewed ACE world schema: weenie plus22
object_Id property tables. Unsupported additional property tables fail closed.

Run through the reviewed installer in a NEW dedicated single mysql batch connection using
UTF8MB4 for stdin/connection/output and FIRST-ERROR ABORT. Explicit --skip-force is preferred
to override an unexpected defaults-file force option; never use --force, an interactive
source command that continues after errors, or an SQL GUI configured to continue on errors.
The installer must close the connection on any error so its entire uncommitted transaction
rolls back. Do not run inside a connection with another unfinished transaction.

The migration first checks every existing target identity and ALL five property groups.
Class names and string values are compared as exact binary strings; Bool values are numeric,
and float values are exact native DOUBLE values. All seventeen noncore property tables must
have zero target rows. Wrong names/types/values, extra keys/tables, expected class names on
another WCID, and orphan properties fail BEFORE writes. Existing exact templates are skipped
without changing row IDs, values, or last_Modified. Any missing subset can be inserted
independently; old all-or-none seven-item installer constraints no longer apply.

Only missing parent rows and their explicit five-group property rows are inserted. There
is no persistent UPDATE, DELETE, REPLACE, or INSERT IGNORE. A second full validation runs
before COMMIT. A successful batch ends with VerifiedFinalTemplates66, inserted/skipped
counts and COMMITTED. A failure must not be treated as success. Existing item instances,
charges, mount energy, character stats and possessions are not read or rewritten.

world/Readback-WorldContent.sql is the read-only public66-record comparison query. Compare
its typed output against world/expected-world-templates.json. The fifty-four mount records
come from the frozen reviewed16DDB1DD…66E9D8 source; the twelve weapon records were freshly
exported read-only with full typed groups, not inferred from older summary-only readbacks.

VALIDATION
verification/migration-tests.json records12 actual cases on11 newly created disposable
ace_release_GUID schemas: fresh66, exact no-write rerun, arbitrary partial fill, each of five
typed-group mismatches, class-name collision, orphan property, unsupported spellbook row,
and an injected error after persistent writes that rolled back every inserted parent/child.
All created schemas were dropped. Only public expected fixtures and source schema LIKE
definitions were used; the existing world/shard/account/config were not changed.

This receipt verifies SQL behavior, not a new native-client or gameplay approval. Historical
gameplay/native asset evidence is labeled separately. The release server/runtime checks are
provided by the enclosing server package. Copy only the public-files.json allowlist; working
authoring helpers and failed intermediate test directories are not release payloads.
