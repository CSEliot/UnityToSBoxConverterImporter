# 16 — Import-warning cleanup: tiling + MeshCollider line types — 2026-12-02

Continuation of the wave that hit the call cap with no edits. Scope: the two line types
`Texture tiling/offset …` (editor material parse) and `MeshCollider without a converted mesh …`
(prefab export). Bone lines (14) are out of scope and untouched. No git add/commit/push, no editor,
no import against the live tree, no NTFY/Signal, `status.md`/`task.md`/header flags untouched,
`Editor/Core/ShaderGraphSettings.cs` not written (`conversionEnabled = false` at `:23`, and the
scratch report below carries `ShaderGraphConversion.ConversionEnabled = false`).

Scratch root for every log/report here:
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/warn-cleanup`
(`$S` below). The import wrote only to `$S/after/Assets`; `Assets/imported` and the live project
tree were not touched.

## 1. Tiling — the raw-line regex is gone, a per-slot comparison replaced it

| where | change |
|---|---|
| `Editor/Core/UnityMaterial.cs:211-216` | new `SameVec2( a, b, fallback )`: both components equal within `1e-6`, a missing pair reading as the shader default (1 scale / 0 offset), so "absent" and "default" compare equal |
| `Editor/Core/UnityMaterial.cs:254-274` | the raw `m_Scale`/`m_Offset` line regex (old `:251-253`, with its `&&`/`||` precedence) is **removed**. After the YAML loop the albedo slot is the first `ColorProperties` entry present in `Textures` (the same slot `ToVmat` reads at `:688-692`), and each **bound** slot's scale/offset is compared with it. One warning per material, naming the albedo slot, the count and up to 3 differing slots |
| `Editor/Core/UnityImport.cs:351-353` | rule `texture-tiling-offset`: matcher `Contains( "Texture tiling/offset differs from the albedo slot '" )`, disposition `Keep`. A bound slot that really differs cannot be represented (one `g_vTexCoordScale/Offset` pair per vmat), so the line stays a Warning instead of being demoted |

Why the old line was wrong: it fired on **every** non-default `m_Scale`/`m_Offset` line, including
slots whose `m_Texture` is `{fileID: 0}` (no texture reaches the vmat) and slots whose transform is
exactly the albedo transform (which the vmat emits). It also emitted the same text per line, so a
material with three non-default slots looked like three issues.

## 2. MeshCollider — reason text corrected, N lines collapsed to one, check kept

| where | change |
|---|---|
| `Editor/Core/UnityImport.cs:324-330` | `WarningDisposition.Collapse` added: one cause reported once per object → the per-object lines are dropped as Warnings and replaced by ONE Information line with count, up to 3 samples and the reason |
| `Editor/Core/UnityImport.cs:357-360` | rule `meshcollider-skipped`: matcher is now `Contains` (was `EndsWith`, so a reworded prefix silently fell out of the policy), disposition `Collapse`, and the **factually wrong** reason ("the generated model carries the Unity collision hull") is replaced: the collider's `m_Mesh` names a separate CollisionOnly FBX with no VMDL, whose hull is only recorded for wrapper prefabs (`UnityPrefabBindings.cs:310-329`), so the generated model carries **no** hull — collision for that object is genuinely lost |
| `Editor/Core/UnityImport.cs:395-398, 408-416, 429-431, 442-447` | `samples` dictionary, the `Collapse` branch (3 samples max, `WarningHead` strips the `": message"` tail), the new outcome wording, and the `Samples: …` suffix appended only for collapsed categories |
| `Editor/Core/UnityPrefabExport.cs:1582-1591` | the comment above the check no longer claims the model always carries the hull; it now separates the same-model case from the collision-only-FBX case. The check itself at `:1600` is untouched |

## 3. Counts — measured, both sides on the same 245 converted materials

Run: `$S/after-2026-12-02.log`, fresh scratch assets dir, shaders OFF:

```
dotnet Documentation/Unity-To-SBox-Automated/harness/bin/Release/net10.0/harness.dll --scenes --folders '*' \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest $S/after/Assets $S/after-report.json
EXIT=1   (expected: Unresolved is non-empty)
Files 3020   Warnings 30   Information 10273   Unresolved 43
ShaderGraphConversion { ConversionEnabled: false, ReplaceHandPorts: false, GeneratedShaders: 0 }
```

"Before" column = the old raw-line predicate replayed over the **same** 245 `MaterialConversions`
sources listed in `$S/after-report.json` (`$S/replay-old-predicate.py`, output in
`$S/replay-2026-12-02.log`), which reproduced the 3A census exactly (25):

```
material conversions 245
unreadable 0
OLD raw-line predicate would warn on 25
NEW warns on 24
old-only: ['Synty/PolygonGeneric/Materials/Generic_Water.mat']
new-only: []
```

| line type | before (same inputs, old code) | after (measured on this run) |
|---|---|---|
| `Texture tiling/offset …` | 25 materials → 25 identical `Texture tiling/offset needs manual adjustment.` lines, all demoted to Information by the old policy | **24** Warning lines, each naming the albedo slot and the real differing bound slots, e.g. `Mat_Dirt_01.mat: … differs from the albedo slot '_BaseMap' on 1 slot(s) (_BumpMap)` |
| `MeshCollider without a converted mesh …` | 12 Warning lines → 12 demoted Information copies, one per object | **0** Warning lines + **1** Information line: `Warnings policy: 12 meshcollider-skipped warning(s) collapsed into this one line … Samples: …SM_Env_Tree_Birch_01.prefab; …_02.prefab; …_03.prefab.` |

Measured category totals in the after run (the policy prints them): 43 collapsed into Unresolved,
6 ide-metadata ignored, 24 texture-tiling-offset kept, 28 terrain-layer-notice demoted,
14 bone-plain-objects demoted, 12 meshcollider-skipped collapsed, 6 renderer-skipped-no-model kept.

### Correction to the pinned hypothesis

The pinned finding expected 24 of the 25 tiling lines to be false positives and only
`Generic_Water.mat`'s second slot to matter. Measurement says the opposite for 24 of them: the only
material that disappears is `Generic_Water.mat` (its second bound slot carries the albedo
transform), and the 24 that remain are **real** per-slot differences. Spot-checked at source,
`Assets/Synty/.../Terrain/Mat_Dirt_01.mat`: `_BaseMap` `{x: 2, y: 2}`, `_BumpMap`
`{x: 1, y: 1}` (guid `3fa9fb6a…`), `_ParallaxMap` unbound `{fileID: 0}`. The vmat emits
`g_vTexCoordScale [2 2]` for every layer, so the normal map is sampled at 2× against Unity's 1× —
a real loss, now stated precisely instead of as a blanket line. Consequence: those 24 lines moved
from Information back to Warning (Warnings 6 → 30 on this run). That is the pinned instruction taken
literally ("keep a real warning when a bound slot genuinely cannot be represented"); if the Director
prefers one line, switching that rule to `WarningDisposition.Collapse` is a one-word change and
already supported.

## 4. Gates

```
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
  -> Build succeeded.  0 Warning(s)  0 Error(s)   (00:00:04.10)
```

```
git diff --check HEAD -- Editor/Core/UnityImport.cs Editor/Core/UnityMaterial.cs Editor/Core/UnityPrefabExport.cs
  -> SCOPED_EXIT=0   (only the two `LF will be replaced by CRLF` index notices)
```

Encoding after editing: `UnityImport.cs` BOM-less, 0 CR, 1840 LF; `UnityMaterial.cs` BOM-less,
0 CR, 992 LF. `UnityPrefabExport.cs` is BOM-less but CRLF on disk (2158 CRLF / 2158 LF — uniform,
pre-existing checkout state, git normalises the blob to LF), so my inserted comment lines carry CRLF
like the rest of that file; no mixed endings were introduced.

## 5. Not done / unverified

- **No HEAD-before harness run this wave.** The "before" column is the old predicate replayed over the
  same 245 sources (it reproduces the 3A 25-line census exactly), not a second import. Report totals
  for the before tree (Warnings/Information) are therefore not measured; only the per-line-type counts
  above are.
- **The underlying MeshCollider hull loss is not fixed.** Physics for those 12 prefabs still has no
  hull; only the report text/severity changed. The real fix lives in the collision-FBX/model export
  (`UnityPrefabBindings.cs:310-329` only records the hull for wrapper prefabs).
- The editor GUI / Advanced-checkbox import path was not exercised; only the harness assembly was.
- The 24 normal-map tiling mismatches were proven from the material YAML and the single-transform
  emission, not from a rendered frame: no visual comparison of those 24 materials was made.
- `_HeightImage` / `_ParallaxMap` is emitted at `UnityMaterial.cs:987` and shares the same global
  transform, so naming that slot in the warning is sound, but no per-slot bake was attempted.
- Bone lines (14 demoted) untouched by scope; `ShaderGraphEmitter/Manifest/Model`, `UnitySceneExport`,
  `UnityShaderGraphConverter` show as modified from other lanes and were not touched here.
- `Documentation/export-report-synty-forest-4.json` still contains the old 25-line wording; it is a
  historical export and was not regenerated.
