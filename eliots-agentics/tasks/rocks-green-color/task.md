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

## Clarification Q&A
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
