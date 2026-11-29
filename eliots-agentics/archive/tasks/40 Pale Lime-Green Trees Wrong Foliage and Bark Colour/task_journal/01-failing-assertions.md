# 01 - Failing Assertions (Baseline HEAD `0698d60` / `d38db2f`)

All checks below were run directly against `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and the live generated output under `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/` on 2026-11-28.

## A1. Bark Texture Dropped From Tree `.vmat` Files (FAILS)
- **Expected (Unity source)**:
  - `Tree_Birch_Mat_01.mat` (`guid: 9b98a126c8d4d7a4baeb81b16e4f7b97` = `Synty/PNB_Core/Shaders/Foliage.shadergraph`) specifies `_Trunk_Texture` -> `Birch_Trunk_Texture.png` (`guid: 982f3d7be02e9e64cad6e6cb831eece7`, mean RGB `[204.2, 196.9, 193.6]`, white/dark birch bark).
  - `Tree_Mat_01.mat`, `Tree_Mat_01_Small.mat`, `Tree_Mat_02.mat`, `Tree_Mat_03.mat`, `Tree_Mat_04.mat` specify `_Trunk_Texture` -> `PolygonNatureBiomes_Meadow_Texture_01.png` (`guid: aee5584f2e9e3244c86e5b57a887ca0e`, brown bark palette).
  - In `Foliage.shadergraph` (`BaseColor` Branch `0fa1c221` and `Alpha` Branch `ab3b77ac`, `ComparisonNode` `m_ComparisonType: 4`), vertices with `VertexColor.b <= 0.5` sample `_Trunk_Texture` for both BaseColor and Alpha.
  - FBX vertex-color counts (`LayerElementColor`): `SM_Env_Tree_Birch_01.fbx` LOD0 has `2,362 / 20,362` polygon-vertices with `B <= 0.5` (`UV U=[0.019, 0.951], V=[0.042, 0.958]`); `SM_Env_Tree_Fruit_03.fbx` LOD0 has `3,389 / 12,161` with `B <= 0.5` (`UV U=[0.488, 0.492], V=[0.415, 0.471]`); `SM_Env_Tree_Meadow_01.fbx` LOD0 has `5,266 / 44,806` with `B <= 0.5` (`UV U=[0.016, 0.016], V=[0.302, 0.311]`).
- **Observed (current output, FAILS)**:
  - `birch_trunk_texture.png` exists in `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/textures/plants/birch_trunk_texture.png`, yet `tree_birch_mat_01.vmat` emits `shader "shaders/complex.shader"` and `TextureColor ".../leafpatch_01.tga"` with **zero** reference to `birch_trunk_texture.png`.
  - `tree_mat_01.vmat`, `tree_mat_01_small.vmat`, `tree_mat_02.vmat`, `tree_mat_03.vmat`, and `tree_mat_04.vmat` emit `TextureColor ".../leafpatch_01.tga"` (or `leafpatch_04.tga`) with **zero** reference to `polygonnaturebiomes_meadow_texture_01.png`.

## A2. Flat-Color Foliage Replacement & Autumn/Yellow-Green Colors Dropped (FAILS)
- **Expected (Unity source)**:
  - `Tree_Birch_Mat_01.mat` sets `_Leaf_Flat_Color = 1`, `_Use_Color_Noise = 1`, `_Leaf_Base_Color = {r: 0.754717, g: 0.6559612, b: 0}`, `_Leaf_Noise_Color = {r: 0.8867924, g: 0.64909554, b: 0}`, `_Leaf_Noise_Large_Color = {r: 0.693, g: 0.3707775, b: 0.137907}` (warm autumn gold/orange; `unity-camera-3` birch canopy RGB sample `[229.6, 166.9, 149.1]`).
  - `Tree_Mat_01.mat` (pond island tree `SM_Env_Tree_Fruit_03` + bushes) sets `_Leaf_Flat_Color = 1`, `_Leaf_Base_Color = {r: 0.35894924, g: 0.57647055, b: 0.078431346}` (yellow-green; `unity-camera-2`).
  - `Card_Tree_Birch_01..03.mat` and `Card_Tree_Fruit_01..03.mat` set `_Leaf_Flat_Color = 1` with matching gold/green `_Leaf_Base_Color` values.
  - In `Foliage.shadergraph`, `_Leaf_Flat_Color == 1` bypasses `_Leaf_Texture` RGB completely and only samples `_Leaf_Texture.a` for alpha clipping.
- **Observed (current output, FAILS)**:
  - `tree_birch_mat_01.vmat`, `tree_mat_01.vmat`, `treebirch_01.vmat`, and `treefruit_03.vmat` all emit `g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"` over `leafpatch_01.tga` (mean RGB `[131.5, 151.4, 100.6]`, a pale sage mask) or card texture (`treebirch_01.tga` top opaque mean RGB `[111.4, 128.4, 85.6]`).
  - Under `demo.scene` `Directional Light` (`SkyColor: "0.54768,1.09217,2.92357,1"`), `shot-03-camera-3.png` birch canopy measures `[113.8, 169.7, 153.9]` (pale cyan-mint) and trunk `[68.9, 130.8, 64.8]`; `shot-02-camera-2.png` island canopy measures `[193.6, 202.9, 200.8]` and trunk `[92.4, 97.1, 52.8]`.

## A3. Compiled Model Vertex-Color Stream Stripped & Backup Shader Lacks Required Plumbing (FAILS)
- **Observed (current output, FAILS)**:
  - `sm_env_tree_birch_01_lod0.vmdl_c`, `sm_env_tree_fruit_03.vmdl_c`, and `sm_env_tree_meadow_01_lod0.vmdl_c` contain `COLOR: 0` vertex-color stream entries (ModelDoc strips `COLOR` when the bound `.vmat` uses `shaders/complex.shader`, which does not declare `Semantic( Color )`).
  - `Assets/shaders/foliage.shader` does not declare `float4 vColor : COLOR0 < Semantic( Color ); >;` in `VertexInput` (`i.vVertexColor` receives `extraShaderData.vTint` from `VS_CommonProcessing`, not FBX vertex colors), has no `TextureTrunkColor` / `TextureTrunkTranslucency` inputs, and multiplies `g_vLeafBaseColor` instead of replacing `m.Albedo` cleanly when `g_bFoliageFlatColor == 1` with two-color noise interpolation.

## A4. Stale `_Metallic` Leaking Into Foliage `.vmat`s (FAILS)
- **Expected**: `Foliage.shadergraph` reads `_Leaf_Metallic` (`0` on `Tree_Birch_Mat_01`, `Tree_Mat_01..04`, `Card_Tree_*`, `Grass_*`) and `_Trunk_Metallic` (`0`), ignoring stale `_Metallic` (`0.132`).
- **Observed (FAILS)**: `tree_birch_mat_01.vmat`, `tree_mat_01..04.vmat`, `treebirch_01.vmat`, `treefruit_03.vmat` all emit `g_flMetalness "0.132"`.

## Side Observation (Out of Tree-Color Scope, Confirmed in Log)
- `polygonnaturebiomes_meadow_texture_01_saturated.vmat` fails compilation in `sbox-dev.log` (`line 141-142`) due to Windows `MAX_PATH`: `Path is too long, 264 > MAX_PATH (260): c:\cseliot\1-development\1-sbox\2-projects\unityimporterplus_branch_2\.sbox\build\staging\e\local.unityimporterplus_branch_2\imported\synty\polygonnaturebiomes\pnb_meadow_forest\textures\polygonnaturebiomes_meadow_texture_01_saturated_png_9e91181e.generated.vtex_c`. It is used by `Kite_Mat_01.mat`, not by trees.
