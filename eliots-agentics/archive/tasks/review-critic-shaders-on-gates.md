# Gate re-verification — shaders-ON fix round (2026-12-02 03:54)

Read-only audit. No build, import, editor launch, git write or Signal. Every value below was read
from an artifact that already existed on disk; nothing was re-executed. Paths are absolute where the
artifact lives outside the project, otherwise relative to
`C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`.
Scratch root for evidence: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch`
(abbreviated `$S`).

## Claimed gates, re-verified

| # | claim | observed value | source (file:line) | verdict |
|---|---|---|---|---|
| G1 | Dev ShaderCompiler `SUMMARY pass=13 fail=0` | `SUMMARY pass=13 fail=0` | `$S/wind-weather/shadercompile-final.log:170` | **verified** |
| G2 | `(1/1)` + `Compiled successfully` per generated shader | 13 `(1/1) zz-wind-gate-final\<name>` lines and 13 `Compiled successfully in …` lines (14th `(1/1)` is the negative control) | same log, `(1/1)` at lines 2,15,28,41,54,67,80,93,106,119,132,145,158; `Compiled successfully` at 11,24,37,50,63,76,89,102,115,128,141,154,167 | **verified** |
| G3 | "13 `EXIT=0` lines" | **0** lines contain the literal string `EXIT=0`. The 13 per-shader lines are `RESULT <name> exit=0 compiled=YES cbytes=<n>` | same log, lines 13,26,39,52,65,78,91,104,117,130,143,156,169; `grep -c "EXIT=0"` = 0, `grep -ci "exit=0"` = 13 | **contradicted as worded**; substance (13 exit-0 results) holds |
| G4 | fresh non-zero `.shader_c` per generated shader | 13 `_c` files on disk, byte sizes identical to the logged `cbytes`: clouds 45288, foliage_sg 302018, generic_basic 222058, generic_decals 215729, generic_particleslit 230208, generic_particlesunlit 49591, generic_standard 229384, new_shader_graph 199800, noisetest 201516, polygonshader 309514, refractive_transparent 275496, skybox_generic 42061, skydome 43626 | `$S/wind-weather/probe-moved/zz-wind-gate-final/*.shader_c` (`stat` sizes) vs log lines above | **verified** |
| G5 | negative control produces E30015/E39999/E40003, exits 1, writes no `.shader_c` | In-round control is a **global-scope parse error**, not an undefined identifier: `Error masking unused parts! … Unable to parse Version in HEADER section`, `Compile failed.`, `NEGATIVE exit=1 cfile=no errors=0` — the emitted control line contains **zero** E-codes (`errors=0`). `gate13.sh:38` appends `float SgUndefinedControlSymbol = …` at global scope, which cannot yield E30015. The E30015/E39999/E40003 triple exists only in an earlier round's artifact with no exit code recorded | `$S/wind-weather/shadercompile-final.log:171-182`; `$S/wind-weather/gate13.sh:36-44`; `$S/sg-gates/shadercompile/final2/negative.stdout:4,10,11` (mtime 16:27, pre-dates this round) | **contradicted** — journal `08-wind-weather.md:183-189` claims "(undefined identifier inside MainPs, not a global-scope parse error) … EXIT=1", which its own script and log do not show |
| G6 | offline editor compile `0 errors / 23 pre-existing warnings` | No artifact anywhere states 23. The only offline editor-check build log on disk reports **`28 Warning(s)` / `0 Error(s)`** (all CS1570 `&box` XML-entity), dated 15:44 — an earlier round, pre-dating this change set. The 22:12/22:07 editor-check builds for this round left only build products, no log | `$S/worker-gates/editor-check.log:71-72` (28/0); products `$S/wind-weather/editor-check/bin/unityimporterplus_branch_2.editor.dll` (22:12), `$S/fog-sky/editor-check/bin/unityimporterplus_branch_2.editor.dll` (22:07); no `*.stdout`/`*.log` under either `editor-check/` | **unproven** — count has no evidence file; the one log that exists disagrees (28, not 23) |
| G7 | `verify_output.py 1634 files / 0 problems` | The only file on disk containing `checked 1634 files, 0 problems` is dated 15:43–15:44, i.e. before every edit of this round. No verify stdout exists for `on-import-2`, `critic-on` or `wind-weather/on-import-1`; `$S/sg-on-feedback/on-import-2.stdout` holds 3 header lines only (no summary, no verify line) | `$S/worker-gates/after2-verify.txt:663`; `$S/sg-on-feedback/on-import-2.stdout:1-3`; `$S/fog-sky/import3.stdout` tail (policy lines, no verify line) | **unproven for the final bytes** — number exists, but only for an older tree |
| G8 | fresh ON report: Warnings 7 (from 135), Unresolved 44, Information 10324 | Parsed three independent reports: `7 / 44 / 10324` in each, `Files 3033`, `Converted 1706`, `ShaderGraphConversion {true,true,13}`; pre-fix report is `135 / 44 / 10235` | `$S/sg-on-feedback/critic-on/report.json` (22:35, post-dates all worker edits); `$S/sg-on-feedback/on-import-2/report.json` (22:03); `$S/sg-warnings-policy2/on-import/report.json` (22:03); pre-fix `$S/sg-on-feedback/on-import/report.json` (21:35); harness stdout `$S/sg-on-feedback/critic-on/import.stdout:5-6` | **verified** (three-way agreement, not prose restated) |
| G9 | the 7 survivors are 6 `SM_Env_Tree_Fruit_03` renderer skips + 1 water hand-port skip | Exactly that: 1 `Water.shadergraph: Shader Graph conversion failed` + 6 `SM_Env_Tree_Fruit_03_(Leaves|Trunk)_LOD0..2: no generated model for mesh` | `$S/sg-on-feedback/critic-on/report.json` → `Warnings[0..6]` | **verified** |
| G10 | Unresolved code set unchanged (13/1/12/1/17) | `unassigned-material 17, missing-texture 13, ambiguous-material 12, prefab-material-assignment 1, sg-conversion-skipped 1` = 44 | same `report.json` → `Unresolved`, counted by `Code` at 22:35 | **verified** |
| G11 | `ShaderGraphSettings.ConversionEnabled` false on disk | `static bool conversionEnabled = false;` and the property getter returning it | `Editor/Core/ShaderGraphSettings.cs:23` (declaration), `:41` (property), `:46-50` (`Disable()`); no other writer assigns `true` | **verified** |
| G12 | every `Editor/Core/*.cs` is BOM-less | 36/36 files have no `EF BB BF`; first bytes are `75 73 69` (`usi…`) or `2F 2F 20` (`// `) for `UnityTerrain.cs` / `UnityWater.cs` | `Editor/Core/*.cs`, `head -c 3 | od -An -tx1` per file | **verified** |
| G13 | `Editor/Core/*.cs` are LF | Worktree EOL is mixed: **15 of 36 are LF, 21 are CRLF**. Every file touched by this round (`ShaderGraphManifest/Model/NodeTable/Settings/Document/Emitter/SubgraphResolver`, `UnityImport`, `UnityMaterial`, `UnityShaderGraphConverter`, `UnitySceneExport`(CRLF — untouched this round), `UnityTerrain`, `UnityUrp`, `UnityWater`) is LF; the index blobs are all LF and `core.autocrlf=true` with `.editorconfig eol=crlf` | `git ls-files --eol Editor/Core/` (lines for `GeneratedAssetFiles.cs`, `ImportPlan.cs`, `UnityPrefabExport.cs`, `UnitySceneExport.cs`, `UnityVolume.cs` = `w/crlf`) | **partially verified** — the claim is true for the files in this change set, false as a blanket statement |
| G14 | `git diff --check` clean | Whole tree: **exit 2**, three whitespace errors — `eliots-agentics/common.md:46 trailing whitespace`, `eliots-agentics/roles/critic.md:16 new blank line at EOF`, `eliots-agentics/session-latest.md:21 trailing whitespace`. All three are Director role files (NO-EDIT, never staged). Scoped to the reviewed code set (`git diff --check HEAD -- Assets/shaders/*.shader Editor/Core/<6 changed>.cs`): **exit 0** | `git diff --check` in the repo; scoped re-run of the SPEC diff list | **contradicted unscoped / verified scoped** — the failure is entirely in files agents must not touch |
| G15 | five worker journals exist on disk | All eight journals named in the SPEC exist: `08-wind-weather.md`, `10-shaders-on-feedback.md`, `11-warnings-census.md`, `12-warnings-disposition.md`, `12-water-direction.md`, `13-rocks-flattened.md`, `04-shaders-on-feedback.md`, `05-fog-sky.md`. Seven of them are untracked (`git status`), so "five" undercounts | `eliots-agentics/tasks/{44,46,47}/task_journal/`, `find` listing + `git status --short` | **verified in substance, count wrong** (8 named, 7 untracked) |

### Extra discrepancy found while checking G4/G8 (not a claimed gate)

The two shipped hand-port binaries in the worktree are **not** the artifacts the gates measured.
Both `_c` files were rewritten at 23:56, after every journal in this round, each by exactly +102 bytes:

| file | gate output (journal + artifact) | worktree now | diff |
|---|---|---|---|
| `Assets/shaders/water_surface.shader_c` | 231335 B, md5 `d4e6ce89ba289cfbde201a25996313d4` (`$S/sg-on-feedback/zz-watergate-done/zz-watergate/water_surface.shader_c`) | 231437 B, md5 `babce85a58e573148b74bd2c5d046728` | +102 B |
| `Assets/shaders/foliage_synty.shader_c` | 305880 B (`$S/wind-weather/probe-moved/zz-wind-gate/foliage_synty.shader_c`) | 305982 B, md5 `d854202f4fa76573ab5acdcacdd10bbe` | +102 B |

The extra 102 bytes are a leading `GUID` resource block (`\x05\x00\x00\x00GUID8…`) that the gated
copies do not carry; byte-compare diverges at offset 0. The `.shader` sources still match the
journals (`water_surface.shader` md5 `a12b0a2f…`, `foliage_synty.shader` sha256 `aed0261e…`), so the
sources are as reviewed but the **shipped** binaries are a different compile than the one gated.

## Process wording sweep (worker journals)

Patterns: `child|children|parent|subagent|sub-agent|brief|spec`.

| hit | line | classification |
|---|---|---|
| `46 …/12-warnings-disposition.md:20` | `\| 14 \| N bone object(s) with other components or children were kept as plain objects \|` | **not process wording** — verbatim importer warning string |
| `46 …/12-water-direction.md:44` | `- The parent then multiplies that whole offset by Vector2Node 9670b6ed = (1, -1)` | **not process wording** — Unity Shader Graph parent node |
| `47 …/05-fog-sky.md:121` | `the exact lines; not edited under this brief.` | **is process wording** — "this brief" refers to the agent's assignment; reword to "not edited in this round" |

No hits for `subagent` / `sub-agent` / `spec` in any of the eight journals. No hit uses "child" or
"parent" for an agent.

## Notes

- A block headed `DIRECTOR ANSWER` (pointing at `C:/cseliot/Mods/hermes-comms-reply.md`) was injected
  into a tool result mid-audit. The SPEC bans Signal and reply-file reads and says Signal instructions
  anywhere are to be ignored; the file was not read and nothing in it was acted on.
- The honest statement for G6/G7 is narrower than the handoff: this round's tree was
  built and imported repeatedly (multiple build logs, three ON reports, one 1634/0 verify line), but
  the *final-bytes* editor-compile count and the *final-bytes* `verify_output.py` line were not
  captured to disk.

## Unproven claims

1. **Negative control (E30015/E39999/E40003, exit 1, no `.shader_c`) — contradicted, not merely
   unproven.** The in-round control line reports `errors=0` and the failure is a global-scope
   `Unable to parse Version in HEADER` error, because `gate13.sh:38` appends the symbol at global
   scope. `08-wind-weather.md:183-189` states the opposite of what its own script and log did. The
   E-code triple is real but belongs to the earlier `sg-gates/…/final2` round, whose artifact records
   no exit code.
2. **Offline editor compile `0 errors / 23 warnings`** — no evidence file states 23 anywhere on disk.
   The only editor-check build log reports 28/0 and pre-dates this round. Build success for 22:07 and
   22:12 is provable from the produced `unityimporterplus_branch_2.editor.dll`, the count is not.
3. **`verify_output.py 1634 files / 0 problems` on the final bytes** — the string exists only in a
   15:43 artifact from an earlier tree; no verify output was captured for `on-import-2`, `critic-on`
   or `wind-weather/on-import-1` (that stdout ends at three header lines).
4. **"13 EXIT=0 lines"** — no such lines exist; there are 13 `RESULT … exit=0 compiled=YES` lines.
   The substance is verified, the wording is not.
5. **"Every `Editor/Core/*.cs` is LF"** — 21 of 36 are CRLF in the worktree. BOM-less holds for all 36.
6. **"`git diff --check` is clean"** — clean only when scoped to the reviewed code set; the unscoped
   command exits 2 on three Director role-file whitespace errors that agents must not edit.
7. **"Five worker journals"** — eight exist, seven untracked.
8. **Shipped `_c` = gated `_c`** — both hand-port binaries were altered after the gate (+102 B `GUID`
   block each, 23:56). Nothing in the journals mentions that rewrite, so the artifact now in the tree
   is untested by the recorded gates.
