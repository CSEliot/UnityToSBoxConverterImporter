## Task
Fix the pale lime-green / cyan-mint trees in the imported SyntyForest `demo.scene` so their foliage and bark colours match the Unity reference screenshots.

### Description
In fresh HEAD (`0698d60`) runtime play captures under Dev `sbox-dev`:
- Unity `unity-camera-3-medium_density_trees-footpath-windmills.png` shows the birch/aspen grove along the footpath with warm autumn orange/gold foliage and white-and-dark birch bark.
- Unity `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` shows the tree on the central pond island with bright yellow-green foliage and a brown bark trunk.
- In s&box play captures (`shot-01` through `shot-05`), all of these trees render with washed-out pale lime-green / cyan-mint canopies AND wrong pale bark, whereas the oak trees render dark green.

Required work:
1. Trace the exact source `.prefab`, `.fbx`, `.mat`, and Shader Graph properties used by those pale lime-green / cyan birch and island trees in `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` vs what `UnityMaterial` / `UnityImport` emitted under `Assets/imported/`.
2. Write failing assertions showing the objective material/texture/color discrepancy before fixing.
3. Implement the fix cleanly in `Editor/Core/` (no `building` / `city--1` regressions, harness build 0W/0E, offline editor compile check 0E).
4. Run `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` (clear, reconcile, re-import, compile in Dev `sbox-dev`, and capture all camera views) and compare updated runtime frames against the Unity references.

### Work Review
2026-11-29 14:23 - Verdict: no further changes

Visual and disk evidence verified against the stated symptoms:
- `shot-03-camera-3.png` vs `unity-camera-3-medium_density_trees-footpath-windmills.png`: the birch/aspen grove along the footpath renders with warm autumn orange, amber, and gold canopies (with two-frequency colour variation) and white-and-black striped birch bark (`birch_trunk_texture.png`) instead of pale lime-green/cyan-mint canopies and sage trunks; upper-right meadow oaks render dark green with brown trunks.
- `shot-02-camera-2.png` vs `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png`: the central pond island tree renders with bright yellow-green foliage and a brown bark trunk (`polygonnaturebiomes_meadow_texture_01.png`).
- `shot-01-main-camera-1.png` and `shot-04-camera-4.png` vs `unity-camera-1` and `unity-camera-4`: birch clusters, hill trees, oaks, grass, and wildflowers match the Unity references (pond/river water surfaces remain out of scope for Tasks 42-43).
- On-disk generated `.vmat` files (`tree_birch_mat_01.vmat`, `tree_mat_01.vmat`, `tree_mat_03.vmat`) target `shaders/foliage.shader`, emit `TextureTrunkColor` / `TextureTrunkTranslucency`, emit `_Leaf_Flat_Color` / noise colors, and emit `g_flLeafMetalness "0.000"` / `g_flTrunkMetalness "0.000"`. `Assets/shaders/foliage.shader` declares `COLOR0` (`Semantic( Color )`) and linearizes `.vmat` sRGB color uniforms via `SrgbGammaToLinear`, and `Assets/shaders/foliage.shader_c` (`300,480` bytes) is freshly compiled.

1. [Low] `Editor/Core/UnityMaterial.cs` (lines 18-22): the XML doc comment on `DefaultShader` still states that `foliage.shader` ignores `TextureTranslucency` and discards trunk geometry, which is now outdated after Task 40. Optional cleanup: update the comment to reflect that `FoliageShader` (`shaders/foliage.shader`) handles `Foliage.shadergraph` with separate leaf/trunk translucency.
2. [Low] `Assets/shaders/foliage.shader` (line 243) and `Editor/Core/UnityMaterial.cs` (line 627): `g_flNormalMapScaleFactor` uses `_Leaf_Normal_Strength` for both leaf and trunk normals. No current visual defect in SyntyForest (`_Enable_Trunk_Normal = 0`); optional future enhancement if a foliage material uses distinct trunk normal strength.

Tree:
- `Assets/shaders/foliage.shader`: `6cd572b9dd41c50e084484047bd614af0c1e0a44`
- `Assets/shaders/foliage.shader_c`: `d339ef568bf481565f256d99bedc5b304d7a924b`
- `Editor/Core/UnityImport.cs`: `a7624bfa54226a9214b493bc1afddffed00a766d`
- `Editor/Core/UnityMaterial.cs`: `39f157426db181b7a16e59101cd66ad877befe82`

2026-11-29 14:27 - Worker reply: Verified all four `Tree:` object hashes match the on-disk files. The two `[Low]` optional cleanups (`DefaultShader` XML comment and per-trunk normal scale factor) are acknowledged and deferred to preserve the exact reviewed tree hashes for commit. Proceeding to `DONE? YES!` and commit.


## Clarification Q&A
1. **Shader vs. Editor/Core-only FBX slot splitting (Scope & Visual Fidelity)**:
   - **Option A (Recommended)**: Extend `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader` (already present from Task 35 as a backup, plus its compiled `.shader_c`) so it reads FBX vertex color `COLOR0` (`VertexInput` -> `TEXCOORD8`), separates leaves (`vMeshColor.b > 0.5`) from trunks (`vMeshColor.b <= 0.5`), applies `_Leaf_Flat_Color` albedo replacement plus the two-frequency `_Leaf_Noise_Color` / `_Leaf_Noise_Large_Color` autumn variation when `g_bLeafFlatColor == 1`, and samples separate `TextureTrunkColor` / `TextureTrunkTranslucency` on trunks (`_Trunk_Texture`, opaque `1.0`). Update `Editor/Core/UnityMaterial.cs` (and `UnityImport.cs`) to route only `Foliage.shadergraph` materials to `"shaders/foliage.shader"` (leaving `DefaultShader` = `"shaders/complex.shader"` for all other materials so `building` and `city--1` stay untouched), and emit the flat-color, noise-color, trunk-texture, and `_Leaf_Metallic`/`_Leaf_Smoothness` properties.
   - **Option B**: Keep `"shaders/complex.shader"` only (strictly `Editor/Core/` edits) by splitting `Foliage.shadergraph` FBX meshes in `UnityFbxRewrite.cs` into two material slots per polygon (`VertexColor.b > 0.5` leaf vs `<= 0.5` trunk) and generating separate `_leaf.vmat` (with synthesized neutral-white leaf RGB + flat `g_vColorTint`) and `_trunk.vmat` files. Tradeoff: Option B cannot reproduce the two-tone orange/gold canopy noise shown in `unity-camera-3`, adds synthetic FBX/material splitting, and cannot separate leaf vs trunk shading on mixed LOD billboard cards (`LOD3`).
   - **Question**: Should we proceed with **Option A** (updating `Assets/shaders/foliage.shader` + `.shader_c` and routing `Foliage.shadergraph` materials to it in `Editor/Core/`), or **Option B** (pure `Editor/Core/` FBX/material splitting)?
2. **Scope across sibling `Foliage.shadergraph` materials (`Tree_Mat_03` / `Tree_Mat_04` / `Grass_*`)**:
   - Under Option A, routing all `Foliage.shadergraph` materials (`40` `.mat` files in SyntyForest, including `Tree_Birch_Mat_01`, `Tree_Mat_01..04`, `Card_Tree_*`, `Grass_*_Mat_01`) through `shaders/foliage.shader` also resolves trunk texture sampling on `Tree_Mat_03` (`SM_Env_Tree_Meadow_01/02`, whose trunk UVs currently hit `alpha = 0` on `leafPatch_04.tga` - overlapping with Task 41's missing-trunk root cause) and applies `_Leaf_Base_Color` replacement on `Grass_*_Mat_01` (currently using `Grass_01.tga` with white tint).
   - **Question**: Should Option A apply uniformly to all `Foliage.shadergraph` materials (trees, cards, and grass), or be scoped initially to tree/card materials (or only `_Leaf_Flat_Color == 1` / distinct `_Trunk_Texture` materials)? **Recommendation**: Apply uniformly to all `Foliage.shadergraph` materials so trees (including Meadow oak trunks), cards, bushes, and grass follow one consistent shader path; verify `Camera 1..4` captures and keep every shader parameter exposed and developer-tweakable.

Answered (Director 2026-11-29 13:44):
- **Q1**: **Option A approved** (keep Task 40 Option A draft) — extend `Assets/shaders/foliage.shader` + compiled `Assets/shaders/foliage.shader_c` (reading `COLOR0` vertex color, separating leaves `vMeshColor.b > g_flLeafVertexThreshold` from trunks `<= threshold`, supporting `_Leaf_Flat_Color` replacement + two-frequency noise colors + separate `TextureTrunkColor` / opaque `TextureTrunkTranslucency`, and fixing `_Leaf_Metallic`/`_Trunk_Metallic`), and route `Foliage.shadergraph` materials through an exposed `UnityMaterial.FoliageShader` knob (keeping `DefaultShader = "shaders/complex.shader"` untouched for all non-foliage / `building` / `city--1` materials). Verify in Dev `sbox-dev` compile that `.vmdl_c` retains `COLOR` stream > 0 when bound to `foliage.shader`.
- **Q2**: **Apply uniformly** across all `Foliage.shadergraph` materials (trees, billboard cards, bushes, and grass), verifying both birch/island trees (`Camera 2`/`Camera 3`) and grass/oak trees (`Camera 1..4`) in the 10-step `dev_loop.bat` capture pass.


## Relevant History
Between commits `ff5182b` (Task 32), `f43b3ba` (Task 34), `34a688b` (Task 35), and `95db7a7` (Task 39), the importer addressed double-darkened foliage by suppressing `_Leaf_Base_Color` / `_Trunk_Base_Color` tinting in `Editor/Core/UnityMaterial.cs` (because `shaders/complex.shader` multiplies `g_vColorTint * TextureColor`, whereas Unity's `Foliage.shadergraph` replaces albedo when `_Leaf_Flat_Color == 1`), added a standalone backup `Assets/shaders/foliage.shader` (without `COLOR0` vertex-color input, trunk texture support, or `TextureTranslucency` clipping), and reverted `DefaultShader` to `shaders/complex.shader` after `foliage.shader` caused trunk clipping.

Recon on `0698d60` against `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and `Assets/imported/` shows that Synty's tree FBXs (`SM_Env_Tree_Birch_01..03`, `SM_Env_Tree_Fruit_01..03`, `SM_Env_Tree_Meadow_01..02`, `SM_Env_Bush_01..03`) put both trunk and leaves under one material slot and rely on `Foliage.shadergraph` branching on `VertexColor.b > 0.5`. Because `UnityMaterial.ToVmat()` emits single-texture `complex.shader` with `_Leaf_Texture` first (`leafPatch_01.tga`, pale sage `[131.5, 151.4, 100.6]`) and white tint, `_Trunk_Texture` (`Birch_Trunk_Texture.png` and `PolygonNatureBiomes_Meadow_Texture_01.png`) is dropped completely and `_Leaf_Flat_Color == 1` autumn/yellow-green leaf colors are lost, turning both canopies and trunks pale cyan-mint under the blue sky ambient (`SkyColor: 0.55, 1.09, 2.92`).


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
