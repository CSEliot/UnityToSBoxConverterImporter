# Visual Feedback Diagnosis

## LOD3 birch and meadow

Root cause: `Editor/Core/UnityPrefabBindings.cs:230-262` rejects the whole LODGroup when the LOD0
entry has more than one renderer. Birch and meadow LOD0 have two renderers (branches + canopy), so
`Resolve()` returns null and the group is discarded. The furthest entry is a single card renderer
and resolves correctly, but its material GUID is thrown away.

Consequences:
- `lod-card-unresolved` for `SM_Env_Tree_Birch_01/02/03_LOD3` and `SM_Env_Tree_Meadow_01/02_LOD3`.
- No `lodCardSlots`, no `iup_lodcards` staging, no `lambert*_card_3` slot.
- LOD3's 6-triangle card keeps the LOD0 foliage atlas, so its 0.11-0.89 UV window samples unrelated
  atlas content.
- Branches family keeps Branches_LOD2 at card distance because its per-family LODGroupList only sees
  FBX levels, while Unity drops the branches at LOD3.

Thresholds, FBX LOD meshes, UVs and import scale are correct. The fix is family-aware card recovery
plus split-family culling, not hand-patching generated assets.

## Water double sun

The scene has one DirectionalLight and one SkyBox2D. Unity's authored skybox is a Shader Graph, so
`UnitySceneExport.cs:428-440` substitutes the engine `skybox_day_01.vmat`, whose EXR contains a baked
sun. That sky sun reflects in the water while the DirectionalLight adds its own specular glint.
The fallback sky is yawed by hardcoded `SkyRotationDegrees = 23.0` (`UnitySceneExport.cs:66`), so
the two suns are ~106 degrees apart. This is a sky/environment issue, not duplicated lights or a
water shader bug.

## Water plane color

`water_lake.water.vmat` SurfaceColor is Unity `_Shallow_Color` through an invented 0.5 scale:
[0.0956, 0.1271, 0.0306]. The Synty water graph's actual body palette is `_Water_Near_Color`
(0.094, 0.227, 0.302), `_Water_Far_Color` (0.212, 0.592, 0.651), `_Distant_Water_Color`
(0, 0.173, 0.340). The importer has zero hits for those names. `_Shallow_Color`/`_Deep_Color` are
shoreline depth colors, and the shoreline feature is unwired in this material. The same material
also emits a competing Tier-1 `water_lake.vmat` for `water_surface.shader`, and `water_mat_basic`
gets a tan SurfaceColor from its sand-colored `_Shallow_Color`.

## Terrain texture scale

`UnityMaterial.cs:365-381` never parses Unity TerrainLayer `m_TileSize`; `ToTmat` hardcodes
`"UVScale": 1.0` (`:791`). s&box terrain UV is `localPos/32` and the GPU material uses
`1/UVScale`, so one repeat is 32 inches (0.8128 m). Required:
`UVScale = tileSizeMetres * 39.37 / 32 = tileSizeMetres * 1.2303125`.
This is per-layer, not one global 2x: 2 m layers are 2.46x too small, the 4 m grass base 4.92x, and
the 20 m rock layer 24.6x. The Director's "twice as small" matches the 2 m layers.

## Fix assignments

- LOD3: `UnityPrefabBindings.cs` family-aware card recovery + `UnityImport.cs` split-family culling.
- Water color: `UnityWater.cs` near/far/distant palette and removal of invented scales.
- Double sun: `UnitySceneExport.cs` sky fallback/rotation; no duplicated lights.
- Terrain scale: `UnityMaterial.cs` parse `m_TileSize` and compute UVScale; run after the shader
  worker to avoid concurrent edits to `UnityMaterial.cs`.
- Rocks: albedo fix verified; full look waits on shader v1.0. No further albedo change.
- Kites and trunks: pass.

## 2026-11-30: double-sun fix landed (headless)

`UnitySceneExport.cs` no longer substitutes the engine `skybox_day_01.vmat`; its baked sun was the
second sun. The fallback now generates a sunless 32x16 equirect gradient TGA from the scene's
authored sky/trilight ambient colours, writes a `.vtex` sidecar and a `.vmat` using the existing
`shaders/sky.shader`, and points `SkyBox2D` at it. `SkyRotationDegrees` defaults to 0; the MergeV2
23 degree yaw is gone. Headless SyntyForest import: 1 DirectionalLight, 1 SkyBox2D with identity
rotation, 1 AmbientLight, zero `skybox_day_01` references; TGA/vmat/vtex paths resolve. Live VTEX
compile and first render remain the only unverified steps. Gradient is a straight vertical ramp,
not Unity atmosphere, and authored HDRP sky rotation is still unread.

## 2026-11-30: water-color premise correction

The near/far/distant palette is dead serialized data: `Water.shadergraph` declares only
`_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, and all three route to BaseColor. The Director's
own pond render is olive, matching `_Shallow_Color` at full strength. The wrong color is the invented
0.5 color and 0.25 opacity scales plus alpha forced to 0, not a missing blue palette. The fix keeps
the source-faithful depth ramp at full scale, preserves alpha, and exposes the near/far/distant ramp
only as an opt-in `WaterBodyPaletteSource`. Duplicate Tier-1 water material is a separate
`UnityMaterial.cs:470` / `UnityImport.cs:428-437` follow-up; do not remove it blindly because streams
still need the Tier-1 material.

## 2026-11-30: terrain UV scale fixed

`ParseTerrainLayer` now reads `m_TileSize` and warns when X != Y. `ToTmat` computes
`UVScale = tileSizeMetres * UnityPrefabExport.UnitsPerMetre / TerrainTileUnitsInches`, with
`TerrainTileUnitsInches` exposed as a developer-tweakable knob defaulting to the engine's 32-inch
terrain splat tile. A 2 m layer now gets 2.4606 instead of 1.0; the 4 m grass base gets 4.921; the
20 m rock layer gets 24.606. Live v3/v1 output confirms the per-layer values and
`verify_output` 1634 files / 0 problems.

## 2026-11-30: LOD card fix landed

`UnityPrefabBindings.ReadLodGroups` now resolves each renderer in an entry independently, accepts
the uniquely resolved furthest entry even when LOD0 has canopy + branches renderers, and compares
the card material against the LOD0 renderer of the same `LodBase` family. Live generated vmdls now
carry the card remaps:

- `sm_env_tree_birch_01_lod0.vmdl`: `lambert2051_card_3.vmat` -> `materials/lod_cards/treebirch_01.vmat`
- `sm_env_tree_meadow_01_lod0.vmdl`: `lambert2058_card_3.vmat` -> `materials/lod_cards/treemeadow_01.vmat`
- 19 models in total now carry `*_card_*` remaps; `verify_output` 0 problems.

Remaining LOD limit: split branches families still end at their last real FBX level (Branches_LOD2)
because Unity drops the branches renderer at the card level. The card material is correct now; the
branch cull needs an empty-LOD or equivalent ModelDoc representation and is not yet implemented.

## 2026-11-30: live Dev gate

Live `Assets/imported` rebuilt from current source. `editor_status` compile green, 14 generated
shader `.shader_c` present, content summary `1 compiles, 1 failed, 3 blocked`; only failure is the
known MAX_PATH saturated vmat. Demo scene play screenshot shows no obvious duplicate sun and grey
rock/terrain, but the frame is washed out; Director visual sign-off is the remaining gate.

## 2026-11-30: critic review fixes

- Water materials now take the source-faithful `UnityWater.ToWaterSurfaceVmat` route before the
  generated Shader Graph route. The visible water plane (`water_lake.vmat`) now uses
  `shaders/water_surface.shader` with the authored `g_vShallowColor`/`g_vDeepColor` values; the
  WaterBody volume keeps `water_lake.water.vmat`. 183 vmats still bind generated shaders; the three
  water materials intentionally use the water route.
- `UnityPrefabBindings` now records a `lod-card-unresolved` issue when the furthest LOD entry names
  renderers but none resolve, instead of silently skipping.
- Sky ambient mode 0 now uses the authored equator/ground gradient when those colours differ; the
  SampleScene sky is a real gradient rather than a constant band.
- Indentation in `UnityMaterial.cs`/`UnitySceneExport.cs` was normalized.
- Branch-family culling at the card level remains the one known LOD limit.
