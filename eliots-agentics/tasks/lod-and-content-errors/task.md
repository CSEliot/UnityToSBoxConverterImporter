## Task
Fix the LOD switch-threshold unit error and the importer-caused content-compile failures in unityimporterplus_branch_2.

### Description
Two related importer defects were found on 2026-11-30.

1. LOD thresholds were inflated by 39.37. `Editor/Core/UnityLod.cs` multiplied the Unity-derived metre distance by `WorldUnitsPerMetre` (39.3701). Engine LOD selection is a screen-size metric (`threshold * scale < 50 / pixelWidth`), not a world-distance field, so a 27.94 m bush threshold became 1100 and never switched inside the world. The Master has ALREADY fixed this in the working tree: the multiplier and `SafeUnitsPerMetre` are removed from both overloads, comments updated, and `Assets/imported` was reimported. Do not revert or redesign that fix.

2. The fresh editor open reports 8 generated `.vmat` compile failures. All are the engine's alpha-weighted mip generator rejecting non-power-of-two source textures:
   - `CTextureFrame::GenerateMips_AlphaWeighted(1995): Cannot filter non-power-of-two texture 200x200x1!`
   - `... 2560x2560x1!`
   Failing vmats: `imported/synty/pnb_core/materials/circle_transparent_mat_01.vmat`, `imported/synty/pnb_core/materials/fx_circle.vmat`, `imported/synty/polygongeneric/materials/fx/fire/gen_fireframes_grey_01.vmat`, `imported/synty/polygongeneric/materials/fx/generic_circle_01.vmat`, `imported/synty/polygongeneric/materials/fx/generic_circle_additive_01_alt.vmat`, `imported/synty/polygongeneric/materials/fx/generic_circle_multiply_01.vmat`, `imported/synty/polygonnaturebiomes/pnb_meadow_forest/fx/fx_materials/fx_circle_01.vmat`, `imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/polygonnaturebiomes_meadow_texture_01_saturated.vmat`.
   Source sizes: the FX circles are 200x200; `polygonnaturebiomes_meadow_texture_01_saturated.png` is 4096x4096 POT (the earlier 2560x2560 note was a misclassification; 2560x2560 belongs to `gen_fireframes_grey_01.png`).

### Required work (this turn)
Root cause was verified in the live editor: NPOT PNGs must be **resized to the next power of two in place at the staging seam**. The original `.vtex` FillToPowerOfTwo sidecar design (and repointing vmats at `.vtex`) is disproven: the content compiler reports `.vtex files not yet supported as an input texture type`, turning 7 NPOT failures into 48 `describe failed` materials. The working-tree implementation now:
- Detects NPOT staged PNGs with `PngDimensions` and resizes them to `NextPowerOfTwo` via a new `resizeNpot` callback.
- Editor path: `TextureChannels.ResizeNpotBatch` (engine `Bitmap.Resize` + `ToPng`), passed from `UnityPackageWindow`.
- Harness path: `channels.py --resize <json>` using Pillow LANCZOS, passed from `Program.cs`.
- Leaves every vmat/tmat texture reference on `.png`; no `.vtex` sidecars or repointing.
- Covers both source textures and generated `_iup_opacity.png` channels; already-POT and non-PNG files untouched.

Constraints:
- Preserve the working-tree LOD fix in `Editor/Core/UnityLod.cs`.
- Do not edit `Assets/imported/` in the worker; verification is a fresh scratch destination only.
- No git operations, no editor launch by the worker.
- Keep `Editor/Core/*.cs` BOM-less.

Gates:
- Harness build: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental` => 0 warnings, 0 errors.
- Offline editor compile (`make_editor_check.py` + `dotnet build`) => 0 errors.
- Scratch import with `--scenes -h --folders '*'` from `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`; assert every staged PNG is power-of-two, zero `.vtex` refs in `.vmat`/`.tmat`, POT control `rock_texture_01.png` unchanged, `verify_output.py` => 0 problems.
- Live editor gate (Master): clean reimport + open + compile must show 0 NPOT failures and 0 `.vtex`-unsupported failures; the only allowed project-caused content failure is the 4096x4096 saturated vmat's engine MAX_PATH error.

### Work Review

> 2026-11-30 05:30 Master note: the review below reviews the superseded `.vtex` sidecar design. The live editor disproved it (48 `describe failed` materials, `.vtex files not yet supported as an input texture type`); the current implementation is the POT resize described in Required work. The re-review must review the current bytes, not the old sidecar design.

2026-11-30 04:18 - Verdict: no further changes

1. [Low] `Editor/Core/UnityLod.cs` — both overloads now emit raw ModelDoc screen-size threshold units: `SwitchDistance(int)` drops `* SafeUnitsPerMetre` (and its fallback `* UnityPrefabExport.UnitsPerMetre`), and `SwitchDistance(int, heights, size)` drops `* SafeUnitsPerMetre`. `WorldUnitsPerMetre` and `SafeUnitsPerMetre` are deleted with zero remaining references in `Editor/Core/`. Symptom observed on disk: the staged `sm_env_bush_01.vmdl.iup` under `Assets/imported/.iup-temp/` carries `switch_threshold = 27.944860649` and no `1100.189163768`; the native probe recorded in `task_journal/00-lod-reimport.md` ties the old 1100 to LOD1 only below px 0.045 and raw 27.94 to the intended ~28 m at 1080p. Fix: none required.

2. [Low] `Editor/Core/UnityImport.cs` (`PngDimensions`, `IsPowerOfTwo`) — the 8-byte PNG signature, IHDR length 13 and `IHDR` type are validated before big-endian width/height are read; the loop tolerates short reads, rejects zero/oversized dimensions, and `IsPowerOfTwo` is correct for the validated range. Non-PNG and unreadable inputs return null and are left byte-identical; the scratch tree's `tutorialinfo/icons/urp.png` is actually a 350x200 JPEG and is correctly skipped (and is referenced by no `.vmat`/`.vmdl`/`.scene`). Fix: none required.

3. [Low] `Editor/Core/UnityImport.cs` (`PaddedTextureVtex`, source staging branch, derived-channel loop) — the DMX text is a verbatim transcript of engine `Tests/Sandbox.Test.Engine/ContentBuild/Sources.cs::PaddedTexture` (`CDmeVtex`, `FillToPowerOfTwo`, `m_mipAlgorithm "Box"`, display rect preserved) with only `m_fileName` substituted. All 50 scratch sidecars were audited: every `m_fileName` resolves to its own PNG, every recipe field is present, 50/50 NPOT PNGs have a sidecar, 0/267 POT PNGs do, and no sidecar exists for the 4096x4096 saturated texture. `m_colorSpace srgb` / `m_outputFormat RGBA8888` is safe for this corpus: the 40 decals, 3 FX circles, greyscale fireframes and 2 lens-dirt sources are colour maps (`TextureColor`), and the 4 generated `_iup_opacity.png` siblings are bound as `TextureTranslucency` (alpha channel, gamma-independent); no NPOT normal map or data texture was found — the failing vmats' normal slots still point at `materials/default/default_normal.tga`. Fix: none required.

4. [Low] `Editor/Core/UnityImport.cs` (both sidecar writes) — source and derived sidecars both go through `Output()`, so both are registered in `files` and `ImportResult.Files` (scratch report: 3056 files, 50 `.vtex`, `Conflicts: []`); `Output()` rejects duplicate relative paths via its case-insensitive `outputs` set. Residual only: the derived sidecar uses `GeneratedAssetFiles.Add`'s preferred name, while `Complete()` can pick a numbered `_1.png` variant if a same-hash file already exists in a live destination; in that case the sidecar would be orphaned. Fix, only if that case occurs: key the derived sidecar on the final chosen name from `Complete()`. The fresh scratch and a clean reimport reuse preferred names, so no change is needed here.

5. [Low] `Documentation/Unity-To-SBox-Automated/verify_output.py` (evidence scope, not edited) — it parses only `.prefab`/`.scene`/`.vmdl`/`.vmat`, so `checked 1630 files, 0 problems` proves no document-reference regression, not `.vtex` DMX validity. Validity was instead checked here by the verbatim recipe comparison and the 50/50 `m_fileName` audit in finding 3; the harness build log shows 0 warnings/0 errors and the scratch counts reconcile (`+50` files, `+50` conversions, `+50` NPOT info lines plus 3 concurrent ShaderGraph lines). Fix: none required for this task; record the evidence boundary.

6. [Low] `Editor/Core/UnityImport.cs` (MAX_PATH disposition) — correctly left out of scope. `polygonnaturebiomes_meadow_texture_01_saturated.png` and its opacity sibling are 4096x4096 POT on disk, so no sidecar is added; its editor failure was a 264 > 260 path-length error while staging `.vtex_c`, which an importer sidecar cannot fix. Fix: none required.

7. [Low] Live verification remains pending: no editor launch or live `Assets` import was permitted for this review, so the 8 original content-compile failures are addressed structurally (sidecars for all 50 NPOT PNGs, including source+opacity pairs for all 7 NPOT vmats) but a fresh editor compile and any rendered-frame check of padded display rects are still unproven; a concurrent dev-loop was staging into `Assets/imported/.iup-temp/` at review time. Fix: the Director's reimport/editor open must confirm `1656 compiles, 0 failed, 0 blocked` and visually check the FX circles and decals. DONE must not be set until then; TGA/FBX branches are untouched by this diff.

Tree: a13bfe1a83faacbdadb184e4fa5204a4efede079 — `git hash-object --path="Editor/Core/UnityLod.cs" "Editor/Core/UnityLod.cs"`
Tree: 8c88b227615793f5f1eb5cb8842c104e84b817f5 — `git hash-object --path="Editor/Core/UnityImport.cs" "Editor/Core/UnityImport.cs"` (superseded; current bytes differ)

#### Re-review 2026-11-30 05:36 JST

2026-11-30 05:36 - Verdict: no further changes

Scope: current working-tree bytes only. The 04:18 review of the `.vtex` sidecar design is superseded and none of its conclusions are reused. Reviewed: the seven files hashed below. Task 44 S1 files (`ShaderGraph*.cs`, `UnityShaderGraphConverter.cs`, `fixtures/shadergraph/`) belong to `tasks/44 Unity ShaderGraph to SBox VFX Shader Conversion`; the shared harness `Program.cs` is reviewed here only for the `ResizeNpot` callback, not for `--shadergraph`. No task-44 status or file was touched. Fresh command output: `<scratch>/review-evidence.md` under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/review-npot-critic/`.

1. [Low] `Editor/Core/UnityLod.cs` — neither overload applies the 39.37 multiplier: `SwitchDistance(int)` emits `FirstSwitchDistance + level * SwitchDistanceStep` (0/50 default) and `SwitchDistance(int, heights, size)` emits `size / (2 * coverage * tan(fov/2)) * ScreenCoverageMultiplier`; `WorldUnitsPerMetre` / `SafeUnitsPerMetre` have no references in `Editor/Core/`. On disk, `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_bush_01.vmdl:67` carries `switch_threshold = 27.944860649` and no 1100 value, matching the native probe in `task_journal/00-lod-reimport.md`. Fix: none.

2. [Low] `Editor/Core/UnityImport.cs` (`PngDimensions`, `IsPowerOfTwo`, `NextPowerOfTwo`, NPOT block at :1014-1043) — the PNG signature, IHDR length/type and big-endian dimensions are validated before use; enumeration runs after channel extraction and covers both copied staged PNGs (`files`, path `<stage>/<relative>.iup`) and derived channels (`channelRequests`), in ONE batch with TARGET POT dimensions. A null `resizeNpot` adds `npot-texture-unresized` to `warnings` (:1032-1033), which is serialized into `report.Warnings` (:1101) and `ImportResult.Warnings` (:1107); an exception in the callback propagates and aborts the import, so no silent NPOT path exists. Both production callers pass the callback. Fix: none.

3. [Low] `Editor/TextureChannels.cs:22-31`, `Editor/UnityPackageWindow.cs:283`, `Editor/Core/ImportMerge.cs:51-55`, `Documentation/Unity-To-SBox-Automated/harness/Program.cs:202-226`, `Documentation/Unity-To-SBox-Automated/harness/channels.py:9-17` — the callback is threaded end to end. Editor path decodes, calls engine `Bitmap.Resize(w,h,true)` (verified signature `Resize(int newWidth, int newHeight, bool smooth = true)` at `Dev/sbox-public/engine/Sandbox.Engine/Resources/Textures/Bitmap/Bitmap.Transforms.cs:41`) and writes `ToPng()` to the same staged path; harness path calls `channels.py --resize` with Pillow `Image.LANCZOS` and saves PNG in place. POT files and non-PNG files are never sent. All six edited `.cs` files start `75 73 69` (no BOM). Fix: none.

4. [Low] `Editor/Core/UnityImport.cs` (route removal) — `PaddedTextureVtex`, `paddedTextures`, `FillToPowerOfTwo` and material `.vtex` repointing have 0 hits in `Editor/`. The only remaining `.vtex` write is :356-365, gated by `NeedsTextureResource` (`.exr/.psd/.tif/.tiff`) — the pre-existing HDR sidecar branch, not NPOT code; `GeneratedAssetFiles.cs:31` and `ImportAssetPreparation.cs:162` serve that same branch. `.vtex` refs in live and scratch `.vmat`/`.tmat` are 0. Fix: none.

5. [Low] Gates and evidence (fresh, current bytes) — harness build `0 Warning(s) / 0 Error(s)`; offline editor compile `20 Warning(s) / 0 Error(s)` (pre-existing CS1570/MSB warnings); scratch harness run from `SyntyForest` `assets=1931 converted=1706 files=3006 changed=3006`, report `unresolved=50 warnings=141 info=10158`, `verify_output.py checked 1630 files, 0 problems`; 50 resize information lines in the report JSON, 0 `npot-texture-unresized`; all 318 staged/scratch PNGs POT except non-staged `tutorialinfo/icons/urp.png` (350x200 JPEG, correctly skipped); 265 `.vmat`/`.tmat`, 0 `.vtex` refs, 408 `.png` refs; POT control `rock_texture_01.png` unchanged at 2048x2048 with sha256 prefix `23a21df6743e37f7` in both source and staged copies. Fix: none. Evidence boundary: `verify_output.py` checks JSON/brace/reference validity, not pixel dimensions or rendered appearance; it cannot replace the Director's visual sign-off.

6. [Low] Live-log attack (`C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/logs/sbox-dev.log`, 05:27 +0300) — `1657 compiles, 1 failed, 3 blocked, 0 unsupported`. The single failure is `polygonnaturebiomes_meadow_texture_01_saturated.vmat`: `Path is too long, 264 > MAX_PATH (260)` while staging its 4096x4096 `.vtex_c`; that is the engine/Windows limitation the Director explicitly excepted. All 3 blocked models (`sm_prop_kite_01/02/03.vmdl`) and the matching runtime `ERROR_FILEOPEN` lines are downstream of that one material, not independent project failures. `non-power-of-two` = 0, `.vtex not yet supported` = 0, `describe failed` = 0; remaining log errors are engine-side (Vfx parse of `water_surface.shader_c`, missing core sounds/scenes, reflection type loads). All seven reviewed sources have mtimes <= 05:12 +0300, so the live evidence binds the reviewed bytes. No hidden project-caused failure. Fix: none.

7. [Low] Scope/closure — Task 44 S1 is owned by another task and is excluded from this verdict; the superseded 04:18 sidecar review is not used. The screenshot/capture evidence in `task.md` is Director-owned perceptual evidence; this review does not claim visual correctness. Verdict `no further changes` means no further code changes are required from this task's worker; `DONE? NO!` stays because the Director's visual sign-off and commit/clean-status gates remain. Fix: none.

Tree: a13bfe1a83faacbdadb184e4fa5204a4efede079 — `git hash-object --path="Editor/Core/UnityLod.cs" "Editor/Core/UnityLod.cs"`
Tree: d35ec89ad0b4b4a975af99fd9fa4c469ef6b88f8 — `git hash-object --path="Editor/Core/UnityImport.cs" "Editor/Core/UnityImport.cs"`
Tree: 1b6b1203c4f8e16ea79da11563aefecd0e40ce8d — `git hash-object --path="Editor/Core/ImportMerge.cs" "Editor/Core/ImportMerge.cs"`
Tree: d7c8af27f15d58de08bd2d40178fdbb12fdf342b — `git hash-object --path="Editor/TextureChannels.cs" "Editor/TextureChannels.cs"`
Tree: 258d922257b35120cf1496b9a06a72753d86f16d — `git hash-object --path="Editor/UnityPackageWindow.cs" "Editor/UnityPackageWindow.cs"`
Tree: c0f0d86e6a19e78d914cd45293a5a6f9e9ba6daf — `git hash-object --path="Documentation/Unity-To-SBox-Automated/harness/Program.cs" "Documentation/Unity-To-SBox-Automated/harness/Program.cs"`
Tree: c6211deac09d823d6997db1d3c9ef7f160fff0fd — `git hash-object --path="Documentation/Unity-To-SBox-Automated/harness/channels.py" "Documentation/Unity-To-SBox-Automated/harness/channels.py"`

### Live gate 2026-11-30 05:27 (current resize implementation)
- Clean reimport from the current working tree into a fresh `Assets/imported`; `assets=1931 converted=1706 files=3006 changed=3006`; `verify_output.py checked 1630 files, 0 problems`; `issues unresolved=50 warnings=141`.
- Editor content compile: `1657 compiles, 1 failed, 3 blocked, 0 adopted, 1660 described, 0 removed, 0 unsupported`.
- The only failed material is `polygonnaturebiomes_meadow_texture_01_saturated.vmat`: `Path is too long, 264 > MAX_PATH (260)` writing its 4096x4096 staged `.vtex_c`; an engine/Windows staging-path limitation, explicitly out of project scope.
- `non-power-of-two` lines: 0. `.vtex files not yet supported` lines: 0. `.vtex` refs in generated `.vmat`/`.tmat`: 0.
- Resize info lines: 50 (e.g. `fx_circle.png: 200x200 resized to 256x256`; `gen_fireframes_grey_01_iup_opacity.png: 2560x2560 resized to 4096x4096`).
- The single remaining NPOT PNG on disk is `tutorialinfo/icons/urp.png` (350x200), a JPEG masquerading as PNG, referenced by no material; it is correctly skipped as not a staged texture.
- Play capture: `devloop-final2/shot-01..04`; rocks grey/tan, distant LODs simplified.

## Clarification Q&A
- 2026-11-30 04:00 Director (verbatim): "yes, then do a reimport and test for errors coming out of the editor itself and resolve those too (unless of course they come from the editor itself and not from the project)."
  Answered: fix importer-caused content compile failures; engine/core errors are out of scope.

## Relevant History
- LOD fix: `Editor/Core/UnityLod.cs` multiplier removed; `Assets/imported` reimported 2026-11-30 03:36-03:38; bush threshold now `27.944860649` (was `1100.189163768`).
- Fresh import: `assets=1931 converted=1656 files=3006`, `issues: unresolved=50 warnings=141 info=10105`, `verify_output.py checked 1630 files, 0 problems`.
- Editor run 03:38-03:43: only project-caused compile failures are the 8 NPOT vmat failures above; remaining log errors are engine/core (Vfx binary parse of `water_surface.shader_c`, missing `sounds/player_use_fail.sound`, missing `scenes/reward-unbox.scene`, reflection type-load failures) and are out of scope.
- Engine padded-texture source recipe is test-locked in `engine/Tests/Sandbox.Test.Engine/ContentBuild/Sources.cs`.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
