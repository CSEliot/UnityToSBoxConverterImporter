## Task
Fix imported SyntyForest rock meshes rendering green instead of their Unity albedo colour.

### Description
Director-reported symptom, 2026-11-30: "The rocks are green, not the correct color."

Scope: the imported SyntyForest rocks (Synty/PolygonNatureBiomes/PNB_Meadow_Forest and Synty/PolygonGeneric models/materials that are rock assets) under `Assets/imported/`. Determine whether a rock `.vmat` gets a grass/foliage albedo, a wrong texture channel (normal/AO/opacity used as colour), a colour tint or vertex colour applied, a wrong shader route, or a broken texture conversion. Prove the root cause against the Unity source `.mat`/`.fbx`/texture data and the generated `.vmat`/`.png`; then fix the importer so a reimport reproduces the correct colour. Do not symptom-patch only the generated asset.

### Required work
Phase 1 (diagnosis, no code edits): identify the rock assets the Director sees, the exact material/texture chain, and the candidate mechanism. State a falsifying observation. Record evidence with absolute paths and the actual colours/rgba samples where possible.

Phase 2 (after Master authorises): fix the emitter at the smallest correct seam, rebuild the harness, probe the generated output, reimport into `Assets/imported`, and hand the visual sign-off to the Director.

### Work Review

2026-11-30 04:10 - Verdict: no further changes

Scope: only `git diff HEAD -- Editor/Core/UnityMaterial.cs` at HEAD fb922fa794c574e9d3821f4d4e44e0f5311cd1de. The unrelated working-tree LOD/NPOT/ShaderGraph edits were ignored.

1. [High] Reported symptom has not been re-observed. No rendered frame and no live re-import from fixed HEAD were supplied; the scratch harness output proves serialized values only. Delivery/task state: `task_journal/02-fix.md` and gitignored `Assets/imported/`. Required before `DONE? YES!`: re-import from fixed HEAD, read a rendered rock frame, and record the observed colour; the Director's visual sign-off stays open. This is a sign-off caveat, not a code-change request.
2. [Low] `mud_triplanar_meadow_01.vmat` was changed by the same rule (Top `mud_debris_texture_01.png` / `rock_rough_normals_01.png` -> Side `mud_texture_01.png` / `mud_normals_01.png`). Unity source confirms Top = `Mud_Debris_Texture_01` (guid `a4d531ce...`), Side/Bottom = `Mud_Texture_01` (guid `a4d303d8...`), both triplanar enables = 1. Because `complex.shader` still has one albedo/normal, this is the same correct single-face NEW MAPPING, not a regression; it is outside the reported green-rock symptom, so the delivery must state plainly that a second material moved visually and is Director-unverified.
3. [Low] Fallback reporting is honest but can overstate. If neither Side nor Bottom resolves, `ApplyTriplanarSingleFace` in `Editor/Core/UnityMaterial.cs` retains Top (no silent fallback) yet still emits the `NEW MAPPING ... albedo = Top retained ...` line. Acceptable for this corpus - all three reporting materials resolve Side - but avoid generalising the label if the rule is broadened.

Verified on disk (internal consistency, not a substitute for finding 1):

- `Editor/Core/UnityMaterial.cs`: the rule is gated on `IsShaderGraph`, first-wins property `_Triplanar_Texture_Top` / `_Triplanar_Normal_Texture_Top` and `_Enable_Triplanar_Texture` / `_Enable_Triplanar_Normals == 1` (both 1 in the rock and mud `.mat` sources). Rock Side/Bottom GUIDs resolve to `RockWall_Texture_01` / `RockWall_Normals_01`; generated scratch `rock_grass_triplanar_meadow_01.vmat` binds those two, retains white tint and `complex.shader`, and leaves material naming/remaps untouched.
- Report plumbing is real: `ApplyTriplanarSingleFace` is called inside `ToVmat` (after the foliage/water/glass early returns), `UnityImport.cs:496` copies `material.Information` into the import information list, and the actual scratch `report.json` contains exactly three `NEW MAPPING (Shader Graph triplanar)` lines (Mud, Rock_Grass, Rock_Triplanar). `Generic_Triplanar_Grass_01` is correctly untouched because its first-wins albedo is `_Base_Texture`.
- Harness gate covers this file: `harness.csproj` compiles `$(IUP_ROOT)/Editor/Core/*.cs`; both the scratch and project `harness.dll` contain the new `PreferTriplanarSideTextures` / `ApplyTriplanarSingleFace` symbols and postdate the source edit. Scratch run: `assets=1931 converted=1702 files=3052`, report unresolved/warnings/info = 50/141/10154 (pre-existing source gaps).
- Control byte identity re-derived independently: live `Assets/imported` vs scratch `out/imported` - 237/237 `.vmat` with exactly 2 intended diffs, 677/677 `.vmdl`, 712/712 `.prefab`, 4/4 `.scene` byte-identical. Named controls (generic rock, meadow mat, `sm_env_rock_01.vmdl`) match the journal hashes.

Tree: Editor/Core/UnityMaterial.cs e655c92f9be8da716c6a60c4ad389fb4988dff14
`git hash-object --path=Editor/Core/UnityMaterial.cs Editor/Core/UnityMaterial.cs`

2026-12-03 02:41 - Verdict: no further changes

Scope: task-scoped code is `Editor/Core/UnityMaterial.cs` only, at HEAD b342367 (bytes committed by 144a975). This round re-judges the post-review change e655c92 -> b0e11ec against the landed triplanar single-face rule and the Director's 2026-11-30 symptom.

1. [Low] Prior finding 1 [High] ("symptom not re-observed") is now resolved by evidence, and the residue is a sign-off Open, not a code change. Run 7 (`dev-loop-on6c-2026-12-03`, `--import-shaders`; import 01:29, 546 s compile, 7/7 captures) reimported the live tree from these bytes. I read `Documentation/Unity-To-SBox-Automated/captures/on6c-2026-12-03/shot-01-main-camera-1.png` through `shot-07-camera-7.png` with `vision_analyze`: natural rocks/boulders read stone-grey/tan/bluish-grey in every frame (shots 01, 02, 03, 04, 05, 06, 07); a zoomed crop of shot-03 (region 850,450-1500,1000) shows mottled stone on the exposed faces with no green albedo and no obvious stretch. No all-green rock appears anywhere. Open: the Director's own in-editor look (his 1A wording); no importer change requested.
2. [Low] The post-review change preserves the hand-port fix and extends it; no regression found. A fresh shaders-OFF harness run from current bytes (`dotnet exec ... harness.dll -h --folders '*' .../SyntyForest <scratch>/out <scratch>/report.json`) emits `rock_grass_triplanar_meadow_01.vmat` with `shaders/complex.shader`, white `g_vColorTint`, `TextureColor = .../rockwall_texture_01.png`, `TextureNormal = .../rockwall_normals_01.png`, and exactly the expected 3 `NEW MAPPING (Shader Graph triplanar)` lines (Mud, Rock_Grass, Rock_Triplanar). A fresh shaders-ON run is byte-identical to the live `rock_grass_triplanar_meadow_01.vmat`, `mud_triplanar_meadow_01.vmat` and `imported/shadergraph/polygonshader_sg.shader`, so the captured frames are the current code's output, not a stale tree. On the ON route `ConvertedGraphVmat` -> `ApplyTriplanarToGeneratedShader` keeps the same Side-face choice through `TextureBaseTexture` (rockwall/mud albedo) and clears both triplanar flags.
3. [Low] The new generated-shader gate is broader than `ApplyTriplanarSingleFace`: it fires on `_Enable_Triplanar_Texture == 1` alone, without the "first-wins albedo is Top" test, so `generic_triplanar_grass_01.vmat` also moves (triplanar off, base `generic_dirt.png`) in ON mode. Harmless for this corpus because its Side face is already its base albedo, but it is a third material family moved by this task's rule and is not disclosed beside the mud change. Advisory, not blocking: if the rule is broadened later, gate on the first-wins Top property in `ApplyTriplanarToGeneratedShader` as the hand-port rule does, or state this material in the delivery.
4. [Low] On the ON route the rock loses normal mapping entirely: `ApplyTriplanarToGeneratedShader` sets `g_bEnableTriplanarNormals 0` and the source has `_Enable_Normal_Texture 0`, so the generated-strip rock is flatter-lit than the shaders-OFF `complex.shader` output, which still binds `rockwall_normals_01.png`. This is a deliberate consequence of the converted triplanar normal being unusable (documented in the code comment), not a colour defect; it belongs in the Open line as a known appearance gap.
5. [Low] Attribution guard for task 47: the blue-grey trilithons/rune stone in shot-07 are `sm_prop_stonearch_*` / `sm_prop_stonerunes_*`, which remap to `polygonnaturebiomesmeadow_mat_01.vmat`; they do not use `rock_grass_triplanar_meadow_01.vmat`. The periwinkle-stone finding therefore is not evidence about this task's material chain and must not be cited against or for it.

Evidence hashes: live rock `.vmat` sha256 `96bad2f23062c1a6bbe58442aa7b7126ebe69c5d14478f4b101337dc7689cea9`, mud `.vmat` sha256 `3271cc45a9ecc18b403286b8a195acec84d697cfc3d2049bcdbb036df1d6c891`; both reproduced byte-identically from current HEAD into `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/rock-on-check/` (shaders-ON) and `/c/tmp/rock-off-check-2/` (shaders-OFF).

Tree: Editor/Core/UnityMaterial.cs b0e11ec7077c8260a0f468ca25eaa07bb18f373e
`git hash-object --path=Editor/Core/UnityMaterial.cs Editor/Core/UnityMaterial.cs`

## Clarification Q&A
- Answered (Director, 2026-12-02, CLI chat, verbatim "1A, 2B, 3A"): 1A = hold DONE? NO! until blocking fixes land and a fresh critic says no further changes, then close DONE? YES! with an Open: line for the follow-up in-editor look; 2B = fix all six shaders-ON seams now; 3A = full editor validation round after fixes, NTFY doorbell and 4A conditions before start. Full batch: archive/sessions/191-clarification-qa-2026-12-02-1042.md.
- 2026-11-30 03:44 Director (verbatim): "The rocks are green, not the correct color."
  Answered: fix the symptom; no specific rock asset named. Use the SyntyForest rock materials/models as the scope.

## Relevant History
- The project was reimported from `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest` at 2026-11-30 03:36-03:38 after the LOD threshold-unit fix.
- Current generated tree has 677 `.vmdl`, 712 `.prefab`, 237 `.vmat`.
- Unity source project is at `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest` (read-only for this task).
- Known material traps live in the `unityimporterplus` skill and its `references/urp-support.md`.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
- Open: the Director's own in-editor look at the imported rocks (his 2026-12-02 1A wording: close DONE YES with an Open line naming the follow-up in-editor look).
- Open: on the shaders-ON route the rocks draw without normal mapping (`g_bEnableTriplanarNormals 0`; the source `_Enable_Normal_Texture` is 0 and the converted triplanar normal is unusable), so they are flatter-lit than the shaders-OFF `complex.shader` output. Deliberate, recorded by the 2026-12-03 critic as finding 4.
- Open: `mud_triplanar_meadow_01.vmat` and `generic_triplanar_grass_01.vmat` (ON route) moved visually under the same triplanar rule; both are Director-unverified and outside the reported green-rock symptom.

