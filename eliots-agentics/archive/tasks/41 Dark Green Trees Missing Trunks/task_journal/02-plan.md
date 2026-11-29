# Task 41 Concrete Fix Plan

## Root Cause Summary
All Synty tree materials (`Tree_Mat_01`, `Tree_Mat_01_Small`, `Tree_Mat_02`, `Tree_Mat_03`, `Tree_Mat_04`, `Tree_Birch_Mat_01`) use `Synty/PNB_Core/Shaders/Foliage.shadergraph`, which reads `VertexColor.B > 0.5` to choose `_Leaf_Texture` (alpha-clipped) vs `_Trunk_Texture` (opaque bark, `alpha = 255`). Because `UnityMaterial` emits one `shaders/complex.shader` `.vmat` using `_Leaf_Texture` + `F_ALPHA_TEST 1`, `complex.shader` discards 100% of `SM_Env_Tree_Meadow_01/02` trunk triangles (`leafpatch_04_iup_opacity.png` is black at trunk UVs) and 48.5–66.2% of `SM_Env_Tree_Birch_01..03` trunk triangles (`leafpatch_01_iup_opacity.png`).

All tree FBX meshes in `SyntyForest` have **`mixed_polys = 0`**: every polygon's vertices are uniformly either trunk (`VertexColor.B <= 0.5`) or leaf (`VertexColor.B > 0.5`).

## Proposed Changes (all in `Editor/Core/`, keeping `shaders/complex.shader`)

1. **`Editor/Core/UnityMaterial.cs` — Dual-texture (`_Leaf_Texture` + distinct `_Trunk_Texture`) companion trunk `.vmat`:**
   - Detect when an `IsShaderGraph` material has BOTH `_Leaf_Texture` and `_Trunk_Texture` pointing to DIFFERENT texture GUIDs (gated on `HasLeafAndTrunkTextures` / `IsShaderGraph` with `TrunkLeafVertexColorThreshold` developer-tweakable property, default `0.5`).
   - Add `HasDistinctTrunkTexture` + `ToTrunkVmat(Func<string, string> resolve)` producing an opaque `shaders/complex.shader` `.vmat` (NO `F_ALPHA_TEST`, NO `TextureTranslucency`, `F_RENDER_BACKFACES` only if `_Cull == 0`):
     - `TextureColor` from `_Trunk_Texture`
     - `TextureNormal` from `_Trunk_Normal` when `_Enable_Trunk_Normal != 0`, else default normal
     - `g_flMetalness` from `_Trunk_Metallic`, `g_flRoughnessScaleFactor` from `1 - _Trunk_Smoothness`
     - `g_vTexCoordScale` / `g_vTexCoordOffset` from `_Trunk_Tiling` / `_Trunk_Offset` (note `Tree_Birch_Mat_01` sets `_Trunk_Tiling: 2x2`)
     - Keep `g_vColorTint` white when `_Trunk_Flat_Color_Switch == 0` (matching the existing M1 flat-colour rule).

2. **`Editor/Core/UnityFbxRewrite.cs` — Split FBX `LayerElementMaterial` by `VertexColor.B`:**
   - Add a clean helper (reusing the existing `Node`, `ReadNode`, `Serialize`, `Objects`/`Connections` helpers) `SplitTrunkMaterials(byte[] data, IReadOnlyDictionary<string, string> meshTrunkSlots, double threshold, out List<string> changes)` (or operating on path/bytes so it composes cleanly after `UnityFbxCompatibility.Normalize` / `UnityFbxRewrite.Sanitize` / `RewriteLodMaterials`).
   - For each target mesh node (`LOD0`, `LOD1`, `LOD2`; excluding `Branches_*` which have 0 leaf polys and excluding 6-quad billboard card LODs such as `LOD3` / `Fruit LOD2` whose Unity material is a single-texture `Card_Tree_*` material):
     - Read `Geometry`'s `PolygonVertexIndex`, `LayerElementColor` (`Colors` / `ColorIndex`, `ByPolygonVertex` or `ByControlPoint`), and `LayerElementMaterial`.
     - Classify each polygon using `VertexColor.B <= threshold` (trunk) vs `> threshold` (leaf). Only split when BOTH trunk and leaf polygons exist (or if 100% trunk on a dual-texture mesh, remap directly).
     - Clone the mesh's single `Material` node to `<origSlot>_iup_trunk` (SYNTHETIC identifier, explicitly logged as `SYNTHETIC slot`), append its `OO` link `(child = trunkMatId, parent = meshId)` so slot 0 remains leaf and slot 1 is trunk, and rewrite `LayerElementMaterial` (`MappingInformationType = "ByPolygon"`, `ReferenceInformationType = "IndexToDirect"`, `Materials = int32[polyCount]`) with `0` for leaf polygons and `1` for trunk polygons.
   - Leave any FBX without dual-texture `VertexColor.B` splits byte-for-byte untouched (zero `building` / `city--1` diff).

3. **`Editor/Core/UnityImport.cs` & `Editor/Core/UnitySceneExport.cs` — Wire companion `.vmat`s, `.vmdl` remaps, and scene `Materials` overrides:**
   - In `UnityImport`: when `material.HasDistinctTrunkTexture`, emit `<materialPath>_iup_trunk.vmat` beside `<materialPath>.vmat` and record the leaf-guid -> trunk-vmat mapping.
   - Determine which FBX mesh nodes actually use a dual-texture material (from `info.MeshSlotMaterials` / `info.PrefabSlotMaterials`, excluding LOD card slots in `lodCardSlots`). Invoke `SplitTrunkMaterials` on the staged FBX copy (composing cleanly with `Sanitize`, `Normalize`, and `RewriteLodMaterials`) and add `<origSlot>_iup_trunk.vmat -> <trunkVmat>` to the `.vmdl`'s `DefaultMaterialGroup` remaps (after `declaredSlots` pruning, same pattern as `lodCardSlots`).
   - In `UnitySceneExport` (and `UnityPrefabExport` if overrides exist there): when a `Materials` slot `0` override targets a Unity material that has a companion trunk `.vmat`, also emit slot `1` pointing to that override material's trunk `.vmat` (so `demo.scene`'s 113 `tree_mat_03` and 57 `tree_mat_04` overrides on `sm_env_tree_fruit_01` get the right trunk slot too).

## Verification Plan (once authorized)
1. Headless failing assertions converted to a repeatable verification check against current output -> confirm fail before edit, pass after edit.
2. `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=...` -> 0W/0E.
3. Offline editor compile check via `make_editor_check.py` -> 0E.
4. Regression check on `Testing/building` and `Testing/city--1` against HEAD baseline -> 0 regressions / byte-identical output.
5. `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` -> fresh re-import, compile in Dev `sbox-dev`, playtest captures (`shot-01`..`shot-05`), visually verify solid trunks on all dark green trees.
