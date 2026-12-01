# 06 — Importer/report gates (shader conversion stays OFF)

Worker turn 2026-12-01. Owned files only: `Editor/Core/ImportPlan.cs`, `Editor/Core/UnityImport.cs`,
`Editor/Core/UnitySceneExport.cs`, `Editor/ImportAssetPreparation.cs`, `Editor/UnityPackageWindow.cs`.
No git, no editor launch, no `Assets/imported` hand edits, no dev_loop. Shader import stayed default OFF.

## 1. TMAT is terrain-only

- `ImportOptions` no longer carries a `Tmat` flag; `ImportOptions.Auto( scenes )` is
  `new( true, true, true, true )` (Materials, Models, Vmat, Vmdl). The old `additionalTerrainMaterials`
  parameter was the only thing that turned TMAT on for every material.
- `ImportPlan.CreatePlan` now sets `PlannedAsset.Tmat` with `a.Kind == UnityAssetKind.Material && terrain`
  (`terrain` = path ends in `.terrainlayer`). There is no option term left, so neither a bare import nor
  the editor can request a `.tmat` for a non-terrain material.
- `UnityPackageWindow`: the Advanced checkbox "Also generate terrain materials (TMAT)" (and its field,
  tooltip, `StateChanged` hook and the `Enabled` chain entry) is gone. Its replacement is a read-only
  note: "Unity terrain layers always generate TMAT output (terrain-only; other materials keep VMAT)…".
  No control in the window can mean "TMAT for all materials".

SyntyForest has exactly 28 `.terrainlayer` assets, so 28 `.tmat` is the correct count (the live
`Documentation/export-report-synty-forest-5.json` shows 245 `MaterialConversions` with `Tmat: true` on
non-terrain `.mat` sources — the editor-only path this change removes).

## 2. ImportAssetPreparation: refuse-after-build, repair filter

- `Run(...)`: a per-asset `asset.Compile( true )` that returns **false** is a *declined* compile (the
  editor content build owns the content roots), not a failure. It used to fall through to the 30 s
  `WaitForReady` and then emit "compiled resource dependencies did not become ready within 30 seconds";
  that text produced 256 of the 268 `Completion.Errors` in the live export. A declined asset is now
  collected into `deferred`, retried **once** after the owning build publishes (bounded
  `DeferredBuildWait` 30 s for the batch, `DeferredAssetWait` 5 s per re-queued asset), and only then
  reported — with a distinct message naming `unity_import_repair_resources`. A second refusal is one
  explicit error per asset, never a dependency timeout.
- The one message builder moved into a local `ReportUnresolved( Asset )` so the three states
  (compiler failure / no compiled artifact / pending dependency) stay distinguishable.
- Repair tool filter (`unity_import_repair_resources`) changed from
  `AssetSystem.FindByPath(f) is { IsCompiled: true } asset && !asset.IsCompiledAndUpToDate`
  to `is { } asset && (!asset.IsCompiled || !asset.IsCompiledAndUpToDate)`, so the 12
  "no compiled resource became available after compilation" assets (8 vmats + 4 sky `.vtex`) are
  selectable by the repair command instead of being filtered out for not being compiled yet.

Both changes are editor-runtime behaviour (content-build race + a ConCmd filter) and are NOT reachable
from the headless harness; the offline editor compile below is the gate that applies. Proven headlessly:
the 4 hand-written sky `.vtex` descriptors that made up 4 of those 12 are now gone (see §4).

## 3. Report keeps the ShaderGraphConversion state

Unchanged and verified present in the fresh report: `UnityImport.cs` still writes
`ShaderGraphConversion = { ConversionEnabled, ReplaceHandPorts, GeneratedShaders }`. After run:
`{"ConversionEnabled": false, "ReplaceHandPorts": false, "GeneratedShaders": 0}`.

## 4. Sky gradient: one TGA, one .vmat, one reference

- `UnitySceneExport`: removed `SkyGradientTextureResource` (the hand-written `.vtex` JSON) and the
  `SceneResult.SkyTextureResource` field/assignment.
- `UnityImport`: the sky branch now writes only the generated TGA; it no longer queues
  `gradientPath + ".vtex"` (the double-extension `…_iup_sky_gradient.tga.vtex` identity).
- Result: 4 scenes → 4 `_iup_sky_gradient.tga` + 4 `_iup_sky_gradient.vmat`, 0 `*.tga.vtex`.
  The material's `SkyTexture "imported/scenes/samplescene_iup_sky_gradient.tga"` resolves to a file
  that exists with that exact name (`verify_output.py` 0 problems, 0 MISSING lines).

## 5. Type-10 RLE TGA normalization at the staging seam

`UnityImport.NormalizeRleTga` (new, in `UnityImport.cs`; `UnityTgaRewrite.cs` is outside this task's
ownership) expands image-type 10 packets into an **uncompressed type-2 32-bit BGRA** TGA: RLE runs and
literal packets decoded, 32-bpp channels copied verbatim (alpha included), 24-bpp given alpha 255,
16-bpp 5:5:5:1 expanded with the same inverted-bit-15 rule as `UnityTgaRewrite`. Header keeps ID field,
origin, width/height, vertical-origin bit; footer signature rewritten with zeroed offsets. It is called
from `PrepareFiles` only when `UnityTgaRewrite.Normalize` returns null, so the 16-bpp path is unchanged,
and it keeps the SAME output path — no `.vmat`, `.vtex` or reference changes.

Evidence (`lod_cards/treemeadow_02.tga`):

| | source | staged (`after2/…/lod_cards/treemeadow_02.tga`) |
|---|---|---|
| image type | 10 (RLE) | **2 (uncompressed)** |
| bits/pixel | 32 | **32** |
| size | 2048x2048 | 2048x2048 |
| bytes | 4,558,572 | 16,777,260 |
| Pillow mode | RGBA | RGBA |
| RGBA pixel data | — | **byte-identical** (`ImageChops.difference(...).getbbox() is None`) |
| alpha extrema | (0, 255) | (0, 255) |

56 staged TGAs were type-10 and normalized (all Synty LOD-card atlases + `Grass_01*` +
`Generic_Ivy_Normals`), each reported as
`INFO <asset>: run-length encoded (type 10) TGA was expanded to an uncompressed 32-bit TGA so s&box's texture compiler accepts it.`
This is what `shaders/foliage.vmat` (`TextureColor "imported/…/lod_cards/treemeadow_02.tga"`) needed.

## Commands and gate results

Harness build (before every import; run twice, once after the pixelSize fix):

```
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
# Build succeeded. 0 Warning(s) 0 Error(s)
```

Headless import (fresh scratch root, `--scenes --folders '*'`, shaders default OFF):

```
dotnet Documentation/Unity-To-SBox-Automated/harness/bin/Release/net10.0/harness.dll --scenes --folders '*' \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
  <scratch>/after2/Assets <scratch>/after2-report.json
# exit 1 (expected: report has unresolved issues)
```

| metric | before (HEAD d2b30c0) | after |
|---|---|---|
| `Files` | 3024 | 3020 (−4 sky `.vtex`) |
| `.tmat` on disk | 28 | 28 |
| `MaterialConversions` with `Tmat` | 28 | 28 (0 non-terrain) |
| `*.tga.vtex` | 4 | **0** |
| generated `.shader` | 0 | **0** |
| `ShaderGraphConversion` | false/false/0 | false/false/0 |
| `Unresolved` | 43 | 43 |
| per-code | unassigned-material 17, missing-texture 13, ambiguous-material 12, prefab-material-assignment 1 | identical |
| `Warnings` | 134 | 134 |
| `Information` | 10168 | 10224 (+56 = the run-length lines, fully attributed) |

```
python Documentation/Unity-To-SBox-Automated/verify_output.py <scratch>/after2/Assets <scratch>/after2/Assets/imported
# checked 1634 files, 0 problems   (exit 0)
```

Offline editor compile (engine-dependent `Editor/*.cs`, proves the two editor-file changes build):

```
python Documentation/Unity-To-SBox-Automated/make_editor_check.py <project> \
  C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game <scratch>/editor-check
dotnet build <scratch>/editor-check/editor-check.csproj -c Release
# Build succeeded. 22 Warning(s) 0 Error(s); no warning names ImportAssetPreparation or UnityPackageWindow
```

All five edited files are BOM-less (`757369` first bytes = `usi`).

## Notes

- The tree also carries another worker's in-flight `ShaderGraph*.cs` / `UnityMaterial.cs` edits (not
  mine, not touched). One harness build failed mid-way on their half-written `ShaderGraphEmitter.cs`
  (`IsZeroFloat3`); the build above was taken on their consistent state and is 0/0.
- Remaining, and not headlessly reachable: the content-build refusal path itself can only be exercised
  by a live editor import, and `unity_import_repair_resources` by its ConCmd. Both are code-complete and
  compile; the Director's re-import is the proof.
- Shader conversion stayed OFF in every run (`ConversionEnabled false`, `ReplaceHandPorts false`,
  0 generated shaders).
