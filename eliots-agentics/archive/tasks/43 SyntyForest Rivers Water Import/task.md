## Task
Convert the river/stream water surfaces in SyntyForest so they render cleanly as translucent/flowing water matching Unity rather than opaque white strips.

### Description
In fresh HEAD (`0698d60`) overview capture (`shot-01-main-camera-1.png`), the winding rivers/streams feeding and draining the central pond render as opaque white strips instead of dark translucent water matching `unity-camera-1-full-world-overview-meadow.png`.

SyntyForest rivers likely use custom river spline/ribbon meshes and Shader Graph materials rather than an axis-aligned box volume, so an s&box Water Volume will probably not fit sloped/curved river geometry. Keeping this separate from the central pond task (Task 42) lets the river conversion use a dedicated mesh + water/translucent shader mapping without forcing river geometry into a water volume.

Required work:
1. Inspect the river GameObjects, meshes, materials, and Shader Graph inputs in `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` (`Demo.unity`).
2. Design and document the deterministic shader/material (and any exposed developer-tweakable parameters) needed for non-volume water meshes in `Editor/Core/` while sharing common water material helpers with Task 42 (DRY).
3. Write failing tests, implement cleanly with 0W/0E build and zero `building` / `city--1` regressions, run `dev_loop.bat full --execute`, and visually verify `Camera (1)` and river angles.

### Work Review
2026-11-29 16:31 - Verdict: no further changes

Visual evidence and disk checks confirm the stated symptom is resolved:
- `shot-01-main-camera-1.png` (`task43-loop`): all winding river/stream segments feeding and draining the central pond (southeast canyon river, southwest fork, north inlet) render as translucent water showing the riverbed stones/sand and subtle sky reflections instead of opaque white strips; central and left pond `Sandbox.WaterBody` volumes (`shot-02-camera-2.png`) and birch/meadow scenes (`shot-03-camera-3.png`, `shot-04-camera-4.png`) show zero regressions.
- `shot-05-closeup-river-upstream.png` and `shot-06-closeup-river-canyon.png` (`task43-capture-2`): `Water_Stream` surfaces render translucent olive-green/sky-tinted water over visible riverbed cobbles with shoreline edge foam and scrolling `water_texture_02 1.png` cellular flow streaks (`F_SCROLLING_OVERLAY 1`), with no shadow casting onto the riverbed (`MODES { Forward(); }`).
- Headless/disk checks: `Assets/shaders/water_surface.shader` + compiled `Assets/shaders/water_surface.shader_c` match `Editor/Core/UnityWater.cs` (`ExtractProfile`, `ToWaterSurfaceVmat`, `ToWaterVolumeVmat`) and `Editor/Core/UnityMaterial.cs` (`ToVmat` routing) cleanly with exposed developer-tweakable knobs, LF line endings, and compiled `.vmat_c` outputs verified in `Assets/imported/`. `Editor/Core/UnityWater.cs` (`TryBuildWaterVolume:409`) still calls `PickColorOr` directly instead of reading `ExtractProfile`, which is benign and non-blocking.

Tree:
- `Assets/shaders/water_surface.shader`: `89d3fdb833ab7ddb286028465559e11ef5093137`
- `Assets/shaders/water_surface.shader_c`: `516ea7a40bae402e78c89b9ffd3a818cb73a5f76`
- `Editor/Core/UnityWater.cs`: `fac356e898a8e46a4af85bd327953e49425618c7`
- `Editor/Core/UnityMaterial.cs`: `d9b98d24392fb6f323d2d67b159a25dd580a8087`

Worker reply (2026-11-29 16:37): Acknowledged `no further changes` verdict. Benign `TryBuildWaterVolume:409` `PickColorOr` note is left unchanged to preserve the reviewed tree hashes verbatim; setting `DONE? YES!` and committing the explicit Task 43 paths.

## Clarification Q&A
Q1 (Shader route for `Water.shadergraph` non-volume water meshes): Recon on `SyntyForest` (`Demo.unity` + `.mat` + `.fbx`) shows all 19 river/stream segments (`PNB_Meadow_Forest/Prefabs/SM_Env_Water_Plane_01.prefab` -> `Water_Stream.mat`), the 2 `PNB_Core` water planes (`Water_Mat_Basic.mat`), and `Lake (2)` (`Water_Lake.mat`) all use the same Unity URP Shader Graph `Synty/PNB_Core/Shaders/Water.shadergraph` (`guid: 436db39b4e2ae5e46a17e21865226b19`), differing only in material properties (`Water_Stream.mat` enables `_Enable_Top_Scrolling_Texture = 1` with `Water_Texture_02 1.png` scrolling foam, whereas `Water_Lake.mat` and `Water_Mat_Basic.mat` leave it `0`). `PNB_Meadow_Forest/SM_Env_Water_Plane_01.fbx` is a 231-vertex sloped ribbon (`Y` in `0..10.089` cm) placed with 3D pitch/roll/yaw rotations, so `Sandbox.WaterBody` (flat local-XY clipmap) and `shaders/water.shader` / `water_simple.shader` (opaque without `WaterBody` pushing `HasRefractionTexture`) cannot render it directly.
- Option A (Recommended): Ship a dedicated project translucent flowing-water shader `Assets/shaders/water_surface.shader` + compiled `.shader_c` (using `g_tFrameBufferCopyTexture` background refraction/translucency + `Depth::GetWorldPosition` depth fade for `_Shallow_Color` / `_Deep_Color` / `_Very_Deep_Color` / `_Shallows_Opacity` / `_Base_Opacity`, animated scrolling `_Normal_Texture`, Fresnel specular/reflection from `_Smoothness`, and optional scrolling flow/foam from `_Enable_Top_Scrolling_Texture` + `_Scrolling_Texture*`). Route `Water.shadergraph` materials in `UnityMaterial.ToVmat` via a developer-tweakable `UnityMaterial.WaterShader` knob and a shared `UnityWater` property-extraction helper in `Editor/Core/` (reusable by Task 42, DRY).
- Option B: Route `Water.shadergraph` materials to stock `shaders/glass.shader` (`F_GLASS_QUALITY 0` Default Refractive Glass) tinted with `_Shallow_Color`/`_Deep_Color`. Tradeoff: avoids shipping a custom `.shader`/`.shader_c`, but cannot animate scrolling river flow/foam, scrolling normals, or depth-based shallow-to-deep color/opacity gradients.

Q2 (Scope across `Water_Stream`, `Water_Lake`, and `Water_Mat_Basic`): Because all three materials share `Water.shadergraph`, routing `Water.shadergraph` in `UnityMaterial.ToVmat` affects all three `.vmat`s at the material layer without altering any scene/prefab `WaterBody` placement (owned by Task 42).
- Option A (Recommended): Convert all `Water.shadergraph` materials (`Water_Stream.mat`, `Water_Lake.mat`, `Water_Mat_Basic.mat`) via the shared `UnityWater` helper to `water_surface.shader` `.vmat`s so every non-volume water mesh renders translucent water immediately and Task 42 can selectively upgrade flat pond bodies to `WaterBody` while reusing `UnityWater`.
- Option B: Gate Task 43's `.vmat` route strictly on `_Enable_Top_Scrolling_Texture == 1` (`Water_Stream.mat` only), leaving `Water_Lake.mat` and `Water_Mat_Basic.mat` on opaque-white `GlassVmat` until Task 42 runs.

Q3 (Shadow casting on translucent river meshes): Unity's `SM_Env_Water_Plane_01.prefab` and all three `Water.shadergraph` materials disable shadow casting (`m_CastShadows: 0`), while `UnityPrefabExport` currently emits `"RenderType": "On"` on `ModelRenderer`. If `water_surface.shader` includes a `Depth()` mode, river meshes cast shadows onto the riverbed and write depth that breaks behind-surface `Depth::GetWorldPosition` sampling.
- Option A (Recommended): Omit `Depth()` from `MODES` in `Assets/shaders/water_surface.shader` (`MODES { Forward(); }`), keeping water surfaces out of shadow maps and depth prepass without changing `UnityPrefabExport` or touching `building` / `city--1` output.
- Option B: Keep `Depth()` in `water_surface.shader` and change `UnityPrefabExport` globally to map `m_CastShadows: 0` -> `RenderType: "Off"` (risks changing `building` / `city--1` prefab/scene baselines).

Answered (Director 2026-11-29 13:44):
- **Q1**: **Option A approved** — author and compile `Assets/shaders/water_surface.shader` + `.shader_c` (background refraction via `g_tFrameBufferCopyTexture`, depth fade via `Depth::GetWorldPosition`, shallow->deep->very-deep color/opacity, animated normals, Fresnel specular, optional scrolling flow overlay) routed via `UnityWater` / `UnityMaterial`, reusing Task 42's `Editor/Core/UnityWater.cs` (DRY).
- **Q2**: **Option A approved** — route all non-volume `Water.shadergraph` materials (`Water_Stream.mat`, tilted `Water_Lake.mat` canyon segments, `Water_Mat_Basic.mat`) to `water_surface.shader` while preserving Task 42's `Sandbox.WaterBody` + `*.water.vmat` emission on flat pond/lake planes.
- **Q3**: **Option A approved** — omit `Depth()` from `MODES` (`MODES { Forward(); }`) in `water_surface.shader` so rivers do not cast shadows or occlude depth-buffer water sampling, leaving `UnityPrefabExport` and `building`/`city--1` untouched.


## Relevant History
- `0698d60` / `d38db2f`: In `shot-01-main-camera-1.png`, both the central/left ponds and all connecting rivers render as opaque pale white strips instead of dark green/amber translucent water with visible riverbed stones and flow streaks as seen in `unity-camera-1-full-world-overview-meadow.png`.
- Recon on `SyntyForest` (`Demo.unity`, `.prefab`, `.mat`, `.fbx`, `Water.shadergraph`) and `Assets/imported/` shows `Demo.unity` places 19 river instances of `PNB_Meadow_Forest/Prefabs/SM_Env_Water_Plane_01.prefab` (231-vert sloped FBX ribbon `Y=0..10.089` cm with 3D pitch/roll/yaw, using `Water_Stream.mat`), 2 instances of `PNB_Core/Prefabs/SM_Env_Water_Plane_01.prefab` (10,201-vert flat grid, using `Water_Mat_Basic.mat`), and 1 plain `Lake (2)` built-in `Plane` (`Water_Lake.mat`), plus 21 `FX_Water_Movement_01.prefab` particle emitters. All three surface materials share `Water.shadergraph` (`guid: 436db39b4e2ae5e46a17e21865226b19`) with `_SURFACE_TYPE_TRANSPARENT` and no `ColorProperties` albedo key, so `UnityMaterial.ToVmat` (`Editor/Core/UnityMaterial.cs:373`) misroutes them to `GlassVmat` (`shaders/glass.shader`, `F_GLASS_QUALITY 1`, `TextureColor` & `TextureTranslucency` both `[1 1 1 *]` from unused `_Color`), producing solid opaque white. Meanwhile, Task 35 (`Assets/shaders/foliage.shader` + `.shader_c`) and Task 39 (`UnityMaterial.DefaultShader`) established the project's convention for shipping compiled `.shader_c` shaders alongside `.shader` sources and exposing shader selection as explicit importer knobs.


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
