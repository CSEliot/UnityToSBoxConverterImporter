# Task 41 Failing Assertions (HEAD `0698d60` / `d38db2f` on-disk `Assets/imported/`)

Verified read-only on current `Assets/imported/` outputs against `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest`:

1. **ASSERT `SM_Env_Tree_Meadow_01` and `SM_Env_Tree_Meadow_02` trunk polygons (`VertexColor.B <= 0.5`) have an opaque bark material in s&box instead of being 100% alpha-clipped by `leafpatch_04_iup_opacity.png`.**
   - **Unity source (`SyntyForest`):**
     - `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Tree_Meadow_01.fbx` (`LOD0/1/2`) and `SM_Env_Tree_Meadow_02.fbx` (`LOD0/1/2`) each store BOTH trunk (`VertexColor.B <= 0.5`: `1,437` / `1,126` / `722` polys on `Meadow_01`, `1,211` / `1,023` / `712` polys on `Meadow_02`; `mixed_polys = 0` on all) and leaves (`VertexColor.B > 0.5`) in one mesh with one FBX material slot (`lambert2058` / `lambert2059`).
     - `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Materials/Plants/Tree_Mat_03.mat` uses `Synty/PNB_Core/Shaders/Foliage.shadergraph` (`guid: 9b98a126c8d4d7a4baeb81b16e4f7b97`), whose `SurfaceDescription.BaseColor` and `SurfaceDescription.Alpha` both branch on `VertexColor.B > 0.5`:
       - `True` (leaves): samples `_Leaf_Texture` (`leafPatch_04.tga`, `guid: 505a7257842a88842ad06ec7a42415db`, alpha cutout).
       - `False` (trunk): samples `_Trunk_Texture` (`PolygonNatureBiomes_Meadow_Texture_01.png`, `guid: aee5584f2e9e3244c86e5b57a887ca0e`, `alpha = 255` everywhere, brown bark RGB `~(87, 70, 51)` / `~(85, 69, 50)`).
   - **Current s&box output (`Assets/imported/`):**
     - `models/sm_env_tree_meadow_01_lod0.vmdl:138-143` and `sm_env_tree_meadow_02_lod0.vmdl:138-143` have a single remap (`lambert2058.vmat` / `lambert2059.vmat` -> `materials/plants/tree_mat_03.vmat`).
     - `materials/plants/tree_mat_03.vmat:5-13,23,47` uses `shaders/complex.shader` with `F_ALPHA_TEST 1`, `g_flAlphaTestReference "0.250"`, `TextureColor ".../leafpatch_04.tga"`, `TextureTranslucency ".../leafpatch_04_iup_opacity.png"`; `_Trunk_Texture` (`polygonnaturebiomes_meadow_texture_01.png`) is dropped.
     - Sampling `leafpatch_04_iup_opacity.png` at the trunk polygon-vertex UVs (`(0.016, 0.302..0.309)` for `Meadow_01`, `(0.003..0.006, 0.250..0.253)` for `Meadow_02`) yields `alpha < 0.25` for **`5,266 / 5,266` (100.0%)** of `SM_Env_Tree_Meadow_01_LOD0` trunk polygon-vertices (`4,058/4,058` LOD1, `2,576/2,576` LOD2) and **`4,686 / 4,686` (100.0%)** of `SM_Env_Tree_Meadow_02_LOD0` trunk polygon-vertices (`3,798/3,798` LOD1, `2,578/2,578` LOD2). **FAILS.**

2. **ASSERT `SM_Env_Tree_Birch_01..03` trunk polygons (`VertexColor.B <= 0.5`) are not alpha-clipped by `leafpatch_01_iup_opacity.png` and map to `_Trunk_Texture` (`birch_trunk_texture.png`).**
   - **Unity source:** `Tree_Birch_Mat_01.mat` has `_Leaf_Texture = leafPatch_01.tga` (`d0633eed99b7c9f439931c671dea93ea`) and `_Trunk_Texture = Birch_Trunk_Texture.png` (`982f3d7be02e9e64cad6e6cb831eece7`).
   - **Current s&box output:** `models/sm_env_tree_birch_01..03_lod0.vmdl` map the single slot to `tree_birch_mat_01.vmat` (`leafpatch_01.tga` + `leafpatch_01_iup_opacity.png`, `F_ALPHA_TEST 1`). Sampling `leafpatch_01_iup_opacity.png` at trunk UVs clips **`1,564 / 2,362` (66.2%)** on `Birch_01_LOD0`, **`1,567 / 3,232` (48.5%)** on `Birch_02_LOD0`, and **`809 / 1,413` (57.3%)** on `Birch_03_LOD0` (and maps the rest to pale green leaf texture instead of birch bark). **FAILS.**

3. **ASSERT `demo.scene` `Materials` overrides on `sm_env_tree_fruit_01` (113 instances overridden to `tree_mat_03.vmat`, 57 to `tree_mat_04.vmat`) do not apply `leafpatch_04_iup_opacity.png` alpha clipping to the tree's trunk.**
   - **Unity source (`Demo.unity`):** `SM_Env_Tree_Fruit_01` instances override material slot 0 from `Tree_Mat_01.mat` to `Tree_Mat_03.mat` / `Tree_Mat_04.mat` (both use `_Leaf_Texture = leafPatch_04.tga` and `_Trunk_Texture = PolygonNatureBiomes_Meadow_Texture_01.png`).
   - **Current s&box output (`demo.scene`):** overrides `Materials` slot `'0'` to `tree_mat_03.vmat` / `tree_mat_04.vmat`, applying `leafpatch_04_iup_opacity.png` to the whole mesh (`SM_Env_Tree_Fruit_01_LOD0` trunk UVs `(0.488, 0.415..0.470)` fall inside the transparent center of `leafpatch_04_iup_opacity.png`). **FAILS.**

4. **ASSERT `Tree_Mat_01..04` and `Tree_Birch_Mat_01` emit an opaque companion trunk `.vmat` using `_Trunk_Texture` (intersecting Task 40's bark-colour symptom).**
   - **Current s&box output:** Only 1 `.vmat` is emitted per dual-texture `Foliage.shadergraph` material; `_Trunk_Texture` (`polygonnaturebiomes_meadow_texture_01.png` / `birch_trunk_texture.png`) is ignored by `UnityMaterial.ToVmat`. **FAILS.**

5. **ASSERT runtime play captures under Dev `sbox-dev` show solid trunks supporting the dark green trees in `shot-01`..`shot-05` matching `unity-camera-1..4`.**
   - **Current HEAD `0698d60` captures:** `shot-05` and `shot-04` show dark-green canopies (`SM_Env_Tree_Meadow_01/02`) with only floating upper `Branches_LOD0` sticks (`Y >= 197.1`) and missing main trunks (`Y = -207.7..1119.1` / `-100.0..584.2`). **FAILS.**
