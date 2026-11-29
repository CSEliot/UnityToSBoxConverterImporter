# Implementation Plan: SyntyForest Rivers Water Import (Task 43)

## Recon Summary
- **River/stream assets in `SyntyForest` (`Demo.unity`)**:
  - 19 instances of `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Prefabs/SM_Env_Water_Plane_01.prefab` under `WaterPlanes_01` (using `PNB_Meadow_Forest/Models/SM_Env_Water_Plane_01.fbx`, 231 verts, `Y` in `0..10.089` cm sloped ribbon, rotated in 3D pitch/roll/yaw, material `Water_Stream.mat`).
  - 2 instances of `Synty/PNB_Core/Prefabs/SM_Env_Water_Plane_01.prefab` under `WaterPlanes_01` (10,201-vert 50m x 50m flat grid, material `Water_Mat_Basic.mat`).
  - 1 plain GameObject `Lake (2)` under `WaterPlanes_01` (Unity built-in `Plane` `10209`, material `Water_Lake.mat`).
  - 21 instances of `FX_Water_Movement_01.prefab` (ParticleSystem, out of scope for surface shader conversion).
- **Shared Unity Shader Graph**: `Water_Stream.mat`, `Water_Lake.mat`, and `Water_Mat_Basic.mat` all reference `Synty/PNB_Core/Shaders/Water.shadergraph` (`guid: 436db39b4e2ae5e46a17e21865226b19`).
  - `Water_Lake.mat` and `Water_Mat_Basic.mat` have `_Enable_Top_Scrolling_Texture: 0`.
  - `Water_Stream.mat` has `_Enable_Top_Scrolling_Texture: 1`, `_Scrolling_Texture` (`Water_Texture_02 1.png`), `_Scrolling_Texture_Opacity: 0.098`, `_Scrolling_Texture_Direction: (0.03, 0.22)`, `_Scrolling_Texture_Tiling: (1.28, 2.95)`.
- **Why `Sandbox.WaterBody` / `shaders/water.shader` cannot be used for rivers**:
  - `WaterBody` builds a flat local-XY clipmap and axis-aligned `BoxCollider` (`WaterBody.cs`, `WaterBody.Volume.cs`, `WaterBody.MeshBounds.cs`), ignoring arbitrary sloped/curved/pitched FBX geometry.
  - `shaders/water.shader` and `shaders/water_simple.shader` both read `HasRefractionTexture` (default `0`, pushed per-frame only by `WaterBody`); without `WaterBody` they render completely opaque.

## Architecture & Design (DRY with Task 42)
1. **Shared Water Material Helper (`Editor/Core/UnityWater.cs`)**:
   - Detection helper `IsWaterShaderGraph( UnityMaterial material, string shaderGraphPath )`: detects `Water.shadergraph` (`guid: 436db39b4e2ae5e46a17e21865226b19` or `.shadergraph` filename/water property signature gated on `IsShaderGraph` / `Urp` evidence so `building` and `city--1` are untouched).
   - Shared `WaterMaterialProfile` record & `ExtractProfile( UnityMaterial material, Func<string, string> resolve )` helper that extracts:
     - Colors: `_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, `_Scrolling_Texture_Tint`, `_Shore_Foam_Color_Tint`.
     - Scalars: `_Shallows_Opacity`, `_Base_Opacity`, `_Deep_Height`, `_Very_Deep_Height`, `_Smoothness`, `_Normal_Tiling`, `_Normal_Intensity`, `_Normal_Pan_Speed`, `_Normal_Noise_Intensity`, `_Normal_Noise_Tiling`, `_Enable_Normals`, `_Enable_Fresnel`, `_Fresnel_Power`, `_Enable_Top_Scrolling_Texture`, `_Scrolling_Texture_Opacity`, `_Scrolling_Texture_Direction`, `_Scrolling_Texture_Tiling`, `_Enable_Distortion`, `_Distortion_Strength`, `_Shore_Edge_Opacity`, `_Shore_Edge_Thickness`.
     - Textures: `_Normal_Texture`, `_Scrolling_Texture`, `_Noise_Texture`.
   - Exposed static developer-tweakable knobs on `UnityWater` (with XML docstrings marking recovered Unity properties vs NEW MAPPINGS):
     - `WaterSurfaceShader` (`"shaders/water_surface.shader"`),
     - `DepthScaleMetresToUnits` (`39.3700787`, converts Unity metres `_Deep_Height`/`_Very_Deep_Height` to s&box inches for `Depth::GetWorldPosition`),
     - `NormalTilingScale` (tweakable world/UV tiling multiplier),
     - `NormalPanSpeedScale` (tweakable pan speed multiplier),
     - `ScrollingSpeedScale` (tweakable flow scroll multiplier),
     - `RefractionStrengthDefault` (NEW MAPPING subtle screen-space distortion),
     - `MinimumShallowOpacity` / `OpacityScale` (tweakable translucency calibration).
   - Task 42 can directly call `UnityWater.IsWaterShaderGraph(...)` and `UnityWater.ExtractProfile(...)` when mapping pond bodies to `WaterBody` / `shaders/water.shader` without duplicating any YAML/property parsing.

2. **Dedicated Non-Volume Water Surface Shader (`Assets/shaders/water_surface.shader` + `.shader_c`)**:
   - Follows `game/core/shaders/glass.shader` + `water.shader` + `3-Documentation/3-Research/shader-authoring-in-sbox.md` verified conventions:
     - `MODES { Forward(); }` (omits `Depth()` so water never casts shadows onto the riverbed and never writes to scene depth, preserving accurate `Depth::GetWorldPosition` behind the surface).
     - `FEATURES { #include "common/features.hlsl" }` with `Feature( F_RENDER_BACKFACES, 0..1, "Rendering" );` and `Feature( F_SCROLLING_OVERLAY, 0..1, "Flow" );`.
     - PS render states before `#include "common/pixel.hlsl"`: `#define DEPTH_STATE_ALREADY_SET 1`, `#define BLEND_MODE_ALREADY_SET 1`, `#define S_TRANSLUCENT 1`, `RenderState( DepthEnable, true )`, `RenderState( DepthFunc, GREATER_EQUAL )`, `RenderState( DepthWriteEnable, false )`, `RenderState( BlendEnable, true )`, `RenderState( SrcBlend, SRC_ALPHA )`, `RenderState( DstBlend, INV_SRC_ALPHA )`, plus `BoolAttribute( bWantsFBCopyTexture, true )` and `Texture2D g_tFrameBufferCopyTexture < Attribute("FrameBufferCopyTexture"); SrgbRead( false ); >;`.
     - `RenderState( CullMode, F_RENDER_BACKFACES ? NONE : DEFAULT );` placed AFTER `#include "common/pixel.hlsl"`.
     - Depth-based water absorption & color gradient: `float3 scenePos = Depth::GetWorldPosition( i.vPositionSs.xy );` -> vertical/ray depth `waterDepth` compared against `g_flDeepHeight` and `g_flVeryDeepHeight` -> blends `g_vShallowColor` -> `g_vDeepColor` -> `g_vVeryDeepColor`, and computes alpha from `lerp( g_flShallowsOpacity, g_flBaseOpacity, depthT )` (matching `Water.shadergraph`'s shallow->deep->very-deep & `Depth Fade` opacity model!).
     - Refracted background sample from `g_tFrameBufferCopyTexture` perturbed by animated dual-layer tangent-space normal (`g_tWaterNormal` with `g_flNormalTiling`, `g_flNormalPanSpeed`, `g_flNormalIntensity`), composited smoothly behind the tinted water + Fresnel reflection via `ShadingModelStandard::Shade` (or standard specular/IBL lighting via `EnvMap::From` + `ShadingModelStandard` so sun specular highlights and sky reflections work cleanly without opaque double-fogging).
     - Optional scrolling flow/foam overlay (`S_SCROLLING_OVERLAY` / `g_bScrollingEnabled`) sampling `g_tScrollingTexture` (`Water_Texture_02 1.png`) using `i.vTextureCoords.xy * g_vScrollingTiling + g_vScrollingDirection * g_flTime` weighted by `g_flScrollingOpacity * g_vScrollingTint`.
     - Every parameter exposed with `UiGroup(...)`, `Default(...)` / `Default3(...)`, `Range(...)`.
   - Offline compile gate via `ShaderCompiler.exe -f -s <temp copy under Dev/sbox-public/game/>` (plus negative control with syntax error to prove error detection), shipping `Assets/shaders/water_surface.shader` and `Assets/shaders/water_surface.shader_c` (BOM-less LF).

3. **Material Emission in `Editor/Core/UnityMaterial.cs` + `UnityImport.cs`**:
   - Pass `IsWaterShaderGraph` (or resolve `ShaderGuid` / graph asset path in `UnityImport.PrepareFiles`, just like `IsShaderGraph` at `UnityImport.cs:324-325`) onto `UnityMaterial`.
   - In `UnityMaterial.ToVmat`: before `if ( Translucent && ColorProperties.All(...) ) return GlassVmat(...)`, check `if ( IsWaterSurface ) return WaterSurfaceVmat( resolve );`.
   - `WaterSurfaceVmat` emits clean sorted `.vmat` text targeting `UnityWater.WaterSurfaceShader` (`"shaders/water_surface.shader"`), wiring `_Normal_Texture`, `_Scrolling_Texture` (when `_Enable_Top_Scrolling_Texture == 1`), and all scalar/color parameters from `UnityWater.ExtractProfile`.
   - Real glass materials (`GlassVmat`), `complex.shader` materials, `building`, and `city--1` are completely untouched.

## Verification Plan (after `PERMISSION` / `ANSWERS`)
1. Record failing assertions run on current `HEAD` (`d38db2f`) before editing.
2. Author `Assets/shaders/water_surface.shader`, run positive + negative-control `ShaderCompiler.exe` gates, ship `.shader_c`.
3. Implement `Editor/Core/UnityWater.cs` + wire into `UnityMaterial.cs` / `UnityImport.cs` (BOM-less LF, 0W/0E on `harness.csproj` + `make_editor_check.py`).
4. Verify zero regressions on `building` and `city--1` (`diff -r` against clean HEAD baseline) and `verify_output.py` 0 problems on `SyntyForest`.
5. Run `dev_loop.bat full --execute` to regenerate `Assets/imported/`, recompile in `sbox-dev`, capture `Camera (1)` (`shot-01-main-camera-1.png`) and river/pond views, and visually inspect against `unity-camera-1-full-world-overview-meadow.png`.
