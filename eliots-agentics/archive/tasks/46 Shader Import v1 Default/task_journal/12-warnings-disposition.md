# 12 — Importer report warnings disposition (shaders ON)

2026-12-01 22:06. Director policy (21:30): "Warnings: importer report warnings only; census, fix real
ones, ignore the rest with documented suppressions." This note records the exact census, the
disposition applied, the code that applies it, and the gates re-run from the final bytes.
Default stays OFF; nothing here changes conversion output.

## Census (135 warning strings, fresh shaders-ON import)

Source: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-on-feedback/on-import/report.json`
(21:35) and `Documentation/export-report-synty-forest-6.json` — both 135 Warnings / 44 Unresolved /
10235 Information. Classifier: `sg-on-feedback/census.py` + `sg-on-feedback/classify.py`
(`census-full.txt` holds all 135 strings with counts; all 135 are distinct).

| # | category (matcher) | class |
|---|---|---|
| 43 | restates an `Unresolved` entry word for word (13 missing-texture, 17 unassigned-material, 12 ambiguous-material, 1 prefab-material-assignment) | report duplication defect |
| 28 | `Terrain layer converted; review world tiling, …` | expected, success notice |
| 25 | `Texture tiling/offset needs manual adjustment.` | expected source gap |
| 14 | `N bone object(s) with other components or children were kept as plain objects` | expected limitation |
| 12 | `MeshCollider without a converted mesh on the same object was skipped.` | expected limitation |
| 6 | `Skipped …/.idea/…: no .meta sidecar.` | noise, not a Unity asset |
| 6 | `no generated model for mesh '…' of …/SM_Env_Tree_Fruit_03.fbx; renderer skipped.` | **real defect** (out of ownership) |
| 1 | `Water.shadergraph: Shader Graph conversion failed; … keeps the hand-written route` | deliberate, must stay visible |

Prior OFF run (`sg-gates/off-report.json`): 134 Warnings = the same 43/28/25/14/12/6/6 with no water
line. The ONLY OFF→ON warning delta is that one `sg-conversion-skipped` string, so no warning class
is introduced by shaders-ON.

Resolution of the 135 into the 4 buckets is exact: 43 + 28 + 25 + 14 + 12 + 6 + 6 + 1 = 135, and the
7 kept warnings are a strict subset of the 135 pre-fix strings (`every post warning was pre-existing:
True`).

## Disposition

Applied in `Editor/Core/UnityImport.cs` at the single report-assembly seam, after every conversion
has reported:

- `WarningDisposition` / `WarningRule` / `WarningsPolicy[]` — documented table, one entry per
  censused category: matcher, disposition (Demote / Ignore), and the reason that is printed.
- `ApplyWarningsPolicy( warnings, issues, information )` — collapses each warning that is
  byte-identical to `"{Asset}: {Message}"` of an `Unresolved` entry into that entry, applies the
  table, appends one grouped `Warnings policy:` Information line per category and one for the
  collapse, and returns what the report keeps. The report JSON and `ImportResult` are both written
  from its return value, so the editor path and the harness path cannot disagree.
- `KeepsWarningCopy( code )` — `sg-conversion-skipped` keeps its Warning line even though the issue
  is also in `Unresolved`. The water hand-port skip is not hidden, not reworded, not demoted; it is
  still `Synty/PNB_Core/Shaders/Water.shadergraph: Shader Graph conversion failed; …` at Warning
  severity with the pre-existing code.
- Unmatched warnings stay Warnings by construction. The 6 `no generated model for mesh` defects are
  deliberately unmatched, so they remain visible.

| category | disposition | count |
|---|---|---|
| restated Unresolved entry | collapsed into `Unresolved` (exact string match), counted | 43 |
| `.idea` no-meta | ignored, counted (IDE metadata has no `.meta` by design) | 6 |
| `Texture tiling/offset…` | demoted to Information, text unchanged | 25 |
| `Terrain layer converted…` | demoted to Information, text unchanged | 28 |
| `bone object(s) … kept as plain objects` | demoted to Information, text unchanged | 14 |
| `MeshCollider without a converted mesh…` | demoted to Information, text unchanged | 12 |
| `no generated model for mesh` (Demo.unity) | **kept as Warning** — real defect | 6 |
| water hand-port skip | **kept as Warning** — deliberate, visible | 1 |

There is no silent drop: every moved line is either still in the report (demoted, verbatim, under
the same asset path) or counted by a `Warnings policy:` line that names the category, the count and
the reason.

`Editor/Core/ImportPlan.cs` was NOT changed. The policy belongs at the one place the warning list
becomes a report; moving it into planning would split the rule from the counters and touch asset
selection for no behaviour change. The file remains owned-but-untouched, so the diff is one file.

## The 6 real defects (reported, not suppressed)

`SM_Env_Tree_Fruit_03_Leaves_LOD0..2` and `_Trunk_LOD0..2` renderers in
`Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Scene/Demo.unity` are skipped: `MeshName()` returns
null for those mesh ids (the FBX `.meta` carries `internalIDToNameTable: []`, and the generated model was
rewritten onto LOD-card meshes `SM_Env_Tree_Fruit_03_LOD0..2` from
`sm_env_tree_fruit_03_iup_iup_lodcards.fbx`), so `Context.ModelFor` has no entry and the renderer is
dropped. Seam: `UnityPrefabExport.MeshName` / the scene LOD-collapse in `UnitySceneExport`, both
outside this worker's file ownership. It is a content gap (one placed tree loses all six LOD
renderers), not a warning-policy question, and it is pre-existing at e2eb2e7 (it appears in the OFF
report too). Left as a Warning for the owner of those files.

## Gates (from the final bytes)

Commands, in `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`:

```
export TMPDIR=C:/Users/Eliot/AppData/Local/Temp TMP=$TMPDIR TEMP=$TMPDIR
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
  -> Build succeeded. 0 Warning(s), 0 Error(s)

harness.exe --import-shaders --scenes --folders '*' \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
  <scratch>/sg-warnings-policy2/on-import/Assets \
  <scratch>/sg-warnings-policy2/on-import/report.json
  -> exit 1 (unresolved source data, expected)

python Documentation/Unity-To-SBox-Automated/verify_output.py \
  <scratch>/sg-warnings-policy2/on-import/Assets \
  <scratch>/sg-warnings-policy2/on-import/Assets/imported
  -> checked 1634 files, 0 problems
```

Before → after (same options, `--import-shaders --scenes --folders '*'`):

| metric | pre-fix ON | post-policy ON |
|---|---|---|
| Warnings | 135 | **7** |
| Unresolved | 44 | 44 (set-identical: 0 new, 0 lost) |
| Unresolved codes | 13/1/12/1/17 | 13/1/12/1/17 (no new category) |
| Information | 10235 | 10324 |
| Files | 3033 | 3033 (list-identical) |
| Converted | 1706 | 1706 |
| ShaderGraphConversion | true/true/13 | true/true/13 |
| generated `_sg.shader` on disk | 13 | 13 |
| `verify_output.py` | 1634 / 0 | 1634 / 0 |

Information 10235 → 10324 = +79 demoted lines + 6 `Warnings policy:` counters + 4 lines that are NOT
this change (see below). Policy alone accounts for 85, i.e. an expected 10320.

`Warnings policy` lines as emitted:

```
Warnings policy: 43 warning(s) restated an Unresolved entry word for word and were collapsed into
  it; Unresolved is the actionable copy. 1 issue(s) keep their own Warning line because that code
  reports skipped content.
Warnings policy: 6 ide-metadata warning(s) ignored, not a defect (…)
Warnings policy: 25 texture-tiling-offset warning(s) reclassified as Information, text unchanged (…)
Warnings policy: 28 terrain-layer-notice warning(s) reclassified as Information, text unchanged (…)
Warnings policy: 14 bone-plain-objects warning(s) reclassified as Information, text unchanged (…)
Warnings policy: 12 meshcollider-skipped warning(s) reclassified as Information, text unchanged (…)
```

The 7 surviving warnings are byte-identical to their pre-fix strings (subset check: True).

## Concurrency caveat (why "byte-identical tree" is not claimed)

Other workers are editing this same checkout: `git status --short` at 22:05 shows
`Editor/Core/ShaderGraphManifest.cs`, `ShaderGraphModel.cs`, `UnityMaterial.cs`, `UnitySceneExport.cs`,
`UnityShaderGraphConverter.cs` and hand shaders (`Assets/shaders/foliage_synty.shader`,
`water_surface.shader`) modified, none by this worker. Their triplanar/sky work changed 8 generated
files between the two runs (4 `*_iup_sky_gradient.tga`, 4 `*_triplanar*.vmat` / `rockwall_texture_01.vmat`)
and added 4 `NEW MAPPING (Shader Graph triplanar …)` Information lines. Attribution is explicit:
the post-policy Information multiset minus the pre-fix one is 89 lines with **zero pre-only lines**,
and 4 of the 89 are those triplanar lines. This worker's change touches no emission path — proven by
an identical `Files` list (3033), identical `Converted` (1706), identical Unresolved set, and 13
generated shaders on both sides. Byte-identity of the whole tree cannot be claimed while sibling
edits are in the working copy, so it is not claimed.

`Completion.Errors` is an editor-export key, absent from the harness report; nothing in this change
can add one — no file, resource or reference is added or removed (Files/Converted/shader counts
identical) and `verify_output.py` reports 0 problems on the fresh tree. The on-disk
`Documentation/export-report-synty-forest-6.json` (Errors 0) predates this change and is unchanged.

## Not claimed

- That the 6 `SM_Env_Tree_Fruit_03` renderer skips are fixed — they are diagnosed, not fixed
  (seam outside ownership).
- That any interpenetration/render symptom is affected: this change alters report text only.
