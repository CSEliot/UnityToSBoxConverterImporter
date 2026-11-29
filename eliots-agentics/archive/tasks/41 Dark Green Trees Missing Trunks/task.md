## Task
Fix the dark green trees that are missing their trunks in the imported SyntyForest `demo.scene`.

### Description
In the fresh HEAD (`0698d60`) visual review, two main tree types are visibly spawning: the pale lime-green trees (Task 40) and dark green trees. The dark green trees are missing their trunks in the s&box render, whereas in Unity (`unity-camera-1`, `unity-camera-2`, `unity-camera-3`, `unity-camera-4`) every tree renders with a solid visible trunk supporting its canopy.

Required work:
1. Identify the dark-green tree prefabs/FBXs in `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and inspect their generated `.vmdl`, `.vmat`, `.prefab`, and `demo.scene` nodes on disk plus `sbox-dev.log` diagnostics (e.g., whether trunks are culled by `F_ALPHA_TEST` / opacity extraction on a trunk material slot, missing/unmapped material slot, zeroed scale, or LOD/mesh splitting).
2. Write a failing assertion reproducing the missing-trunk defect headlessly on the generated `.vmat` / `.vmdl` / `.prefab` outputs.
3. Implement the fix cleanly in `Editor/Core/` (0W/0E on Release `harness.csproj` and offline editor check, zero `building` / `city--1` regressions).
4. Re-run `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` and confirm trunks visibly render in fresh runtime play captures.

### Work Review
2026-11-29 14:50 - Verdict: no further changes
No code or asset changes were made in Task 41; per the Clarification Q&A execution sequence, Task 41 verified that Task 40 commit `b453334` already resolved the shared `Foliage.shadergraph` trunk-clipping defect cleanly.
- Visual observation: `shot-05-closeup-meadow-trunk.png`, `shot-03-camera-3.png`, `shot-04-camera-4.png`, `shot-01-main-camera-1.png`, and `shot-02-camera-2.png` show solid, unclipped brown bark trunks and lower branches supporting the dark-green `SM_Env_Tree_Meadow_*` oak canopies, solid brown trunks on `SM_Env_Tree_Fruit_*`, and solid white-and-black bark trunks on birch trees.
- On-disk verification: `tree_mat_01.vmat`, `tree_mat_01_small.vmat`, `tree_mat_02.vmat`, `tree_mat_03.vmat`, `tree_mat_04.vmat`, `tree_birch_mat_01.vmat`, `branches_01.vmat`, and `branches_02.vmat` all route to `shaders/foliage.shader` with `TextureTrunkColor`, `TextureTrunkTranslucency` (opaque `(255, 255)` alpha extrema on `polygonnaturebiomes_meadow_texture_01_iup_opacity.png` and `birch_trunk_texture_iup_opacity.png`), and compiled `.vmat_c` files (`7111`–`8298` B); `sm_env_tree_meadow_01/02_lod0.vmdl_c`, `sm_env_tree_birch_01..03_lod0.vmdl_c`, `sm_env_tree_fruit_01..03.vmdl_c`, and `sm_env_bush_01..03.vmdl_c` retain `COLOR` vertex streams (`2`–`4` hits); `demo.scene` material overrides (`tree_mat_02.vmat` x99, `tree_mat_03.vmat` x113, `tree_mat_04.vmat` x57) resolve to those `foliage.shader` `.vmat`s.
- Tree: (0 working-tree code/asset files modified in Task 41; verified HEAD `b453334` deliverables)
  * `6cd572b9dd41c50e084484047bd614af0c1e0a44` `Assets/shaders/foliage.shader`
  * `39f157426db181b7a16e59101cd66ad877befe82` `Editor/Core/UnityMaterial.cs`
  * `a7624bfa54226a9214b493bc1afddffed00a766d` `Editor/Core/UnityImport.cs`


## Clarification Q&A
Q1 (Task 40 intersection): Recon verified that Task 41's root cause (`Foliage.shadergraph` branching on `VertexColor.B > 0.5` between `_Leaf_Texture` and `_Trunk_Texture`, while `UnityMaterial` emits a single `complex.shader` `.vmat` using `_Leaf_Texture` + `F_ALPHA_TEST 1`) directly intersects **the bark half of Task 40**:
- `SM_Env_Tree_Meadow_01` (3 in `demo.scene`) and `SM_Env_Tree_Meadow_02` (84 in `demo.scene`) use `Tree_Mat_03.mat` (`_Leaf_Texture = leafPatch_04.tga`), whose `leafpatch_04_iup_opacity.png` alpha-clips **100.0% (`5266/5266` and `4686/4686` polygon-vertices)** of the trunk geometry (`VertexColor.B <= 0.5`), leaving only the upper `Branches_LOD0` sticks visible (`Y >= 197.1`).
- `SM_Env_Tree_Fruit_01` instances in `demo.scene` with `Materials` overrides to `tree_mat_03.vmat` (113 hits) / `tree_mat_04.vmat` (57 hits) suffer the same `leafpatch_04_iup_opacity.png` trunk clipping; un-overridden `SM_Env_Tree_Fruit_01..03` (`Tree_Mat_01.mat`, `leafpatch_01.tga`) retain trunk geometry only by UV coincidence (`0%` clipped) but render pale green leaf texture on their bark instead of `_Trunk_Texture` (`PolygonNatureBiomes_Meadow_Texture_01.png`).
- `SM_Env_Tree_Birch_01..03` (`Tree_Birch_Mat_01.mat`) lose **48.5–66.2%** of their trunk polygon-vertices to `leafpatch_01_iup_opacity.png` clipping AND render pale green leaf texture instead of `Birch_Trunk_Texture.png`.
- Note: The **foliage-colour** half of Task 40 (`_Leaf_Flat_Color == 1` / `_Leaf_Base_Color` tinting on Birch and Fruit canopies) is completely separate (`Tree_Mat_03` has `_Leaf_Flat_Color: 0`).
Question: Should Task 41 apply the `VertexColor.B` trunk/leaf material split across **all 6 dual-texture `Foliage.shadergraph` materials** (`Tree_Mat_01`, `Tree_Mat_01_Small`, `Tree_Mat_02`, `Tree_Mat_03`, `Tree_Mat_04`, `Tree_Birch_Mat_01`, covering `SM_Env_Tree_Meadow_*`, `SM_Env_Tree_Birch_*`, `SM_Env_Tree_Fruit_*`, `SM_Env_Bush_01`, and `demo.scene` overrides) so trunks are opaque and use `_Trunk_Texture` everywhere, leaving only the canopy flat-colour issue for Task 40? (Recommended: Yes, one general rule for all dual-texture `Foliage.shadergraph` materials.)

Q2 (Fix architecture): Confirm that splitting FBX `LayerElementMaterial` (`AllSame` -> `ByPolygon`, `mixed_polys = 0` on all meshes) into leaf slot 0 + synthetic `_iup_trunk` slot 1 in `UnityFbxRewrite` + emitting an opaque companion trunk `.vmat` on `shaders/complex.shader` in `UnityMaterial`/`UnityImport` is preferred over writing a dual-texture custom `.shader` (keeping `complex.shader` per `95db7a7` / Task 39 and `task.md` item 3 "Implement the fix cleanly in `Editor/Core/`").

Q3 (Side observation — `Tree_Meadow_01/02` and `Tree_Birch_01..03` `LOD3` cards): `UnityPrefabBindings.ReadLodGroups()` skips `SM_Env_Tree_Meadow_01/02` and `Birch_01..03` because `LOD0` contains two renderers (`Branches_LOD0` + `LOD0`) with different materials, so `LOD3` (`switch_threshold` 8,821–15,558 units, far beyond close-up cameras) does not get `Card_Tree_*`. Confirm `LOD3` card assignment stays out of Task 41 scope (leave 6-quad `LOD3` unsplit / untouched).

Answered (Director 2026-11-29 13:44):
- **Execution Sequence**: Task 40 (`foliage.shader` `COLOR0` + `TextureTrunkColor` route) runs FIRST. Once Task 40 lands and is verified visually in Dev `sbox-dev`, Task 41 verifies trunks on the updated HEAD and rendered captures:
  * If Task 40's `foliage.shader` + `COLOR0` cleanly restores solid opaque trunks on all dark green trees (`SM_Env_Tree_Meadow_01/02`, `Fruit` overrides, etc.) with zero regressions, Task 41 verifies all failing trunk assertions against the updated HEAD and closes cleanly as verified-fixed (or adds any remaining edge-case guard).
  * If `ModelDoc` drops `COLOR0` or any dark green tree trunks still fail to render after Task 40, Task 41 falls back to FBX `ByPolygon` trunk/leaf splitting across **all 6 dual-texture `Foliage.shadergraph` materials** + `demo.scene` overrides (Q1: Yes, uniform rule; Q2: fallback on `complex.shader`; Q3: confirmed `LOD3` card assignment stays out of Task 41 scope).


## Relevant History
- `ff5182b` (Task 32), `34a688b` (Task 35), `3f62b0c` (Tasks 36–38), and `95db7a7` (Task 39) established `shaders/complex.shader` as `DefaultShader` (because `foliage.shader` ignored `TextureTranslucency`), per-LOD card slot cloning via `UnityFbxRewrite.RewriteLodMaterials`, and `LODGroup` distance scaling (`220affc`, `3a1d035`), with `0698d60` adding the automated `dev_loop.py` playtest capture runner.
- Recon on `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and `Assets/imported/` shows that `Synty/PNB_Core/Shaders/Foliage.shadergraph` branches both `BaseColor` and `Alpha` on `VertexColor.B > 0.5` (`True` = `_Leaf_Texture` alpha-clipped; `False` = `_Trunk_Texture` opaque bark). Because `UnityMaterial.ToVmat` emits one `complex.shader` material using `_Leaf_Texture` + `F_ALPHA_TEST 1` + `TextureTranslucency`, 100.0% of `SM_Env_Tree_Meadow_01/02` (`Tree_Mat_03`) trunk polygon-vertices (`mixed_polys = 0` in all FBXs) fall on `alpha < 0.25` in `leafpatch_04_iup_opacity.png` and are culled, while `SM_Env_Tree_Birch_01..03` lose 48.5–66.2% of trunk vertices and `SM_Env_Tree_Fruit_01..03` render leaf texture on their trunks (intersecting Task 40's bark colour defect).


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
