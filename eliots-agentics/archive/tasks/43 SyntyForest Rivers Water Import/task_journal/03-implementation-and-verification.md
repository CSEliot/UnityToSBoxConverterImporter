# Task 43 Implementation & Headless Verification

## Changes Implemented

1. **[water_surface.shader](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/water_surface.shader)** and compiled **[water_surface.shader_c](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/water_surface.shader_c)** (new, BOM-less LF):
   - Dedicated translucent flowing-water surface shader for non-volume sloped/curved river ribbons and generic water meshes.
   - `MODES { Forward(); ToolsShadingComplexity( "tools_shading_complexity.shader" ); }`: omits `Depth()` per Director Q3 Option A so river meshes cast no shadows onto the riverbed and preserve background scene depth.
   - Uses `BoolAttribute( bWantsFBCopyTexture, true )` + `g_tFrameBufferCopyTexture` (composited directly with `BlendEnable = false` so overlapping river ribbon joints do not double-darken) and `Depth::GetNormalized` / `Depth::GetWorldPosition` to compute riverbed depth for shallow -> deep -> very-deep color/opacity absorption (`g_vShallowColor`, `g_vDeepColor`, `g_vVeryDeepColor`, `g_flShallowsOpacity`, `g_flBaseOpacity`, `g_flWaterOpacityScale`, `g_flDeepHeight`, `g_flVeryDeepHeight`, `g_flDepthVerticalWeight`) plus shoreline contact foam (`g_flShoreEdgeThickness`, `g_flShoreEdgeOpacity`, `g_vShoreFoamColor`).
   - Dual-panning animated tangent-space normals (`TextureNormal`, `g_flNormalTiling`, `g_flNormalPanSpeed`, `g_flNormalMapScaleFactor`, `g_bWorldSpaceNormals`, `g_flWorldMetersPerUnit`) driving Fresnel reflection/specular (`ShadingModelStandard` lighting) and normal-perturbed background refraction (`g_flRefractionStrength`).
   - Optional `F_SCROLLING_OVERLAY` static combo (`S_SCROLLING_OVERLAY`) for river flow/foam streaks in mesh UV space (`TextureScrolling`, `g_flScrollingOpacity`, `g_vScrollingDirection`, `g_vScrollingTiling`, `g_vScrollingTint`).
   - `g_bColorUniformsAreSrgb` (default `1`) converts `.vmat` `UiType( Color )` sRGB values via `SrgbGammaToLinear(...)` matching `Assets/shaders/foliage.shader`.

2. **[UnityWater.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityWater.cs)** (LF, BOM-less):
   - Refactored shared `Water.shadergraph` property extraction into `ExtractProfile( UnityMaterial, Func<string, string> )` returning `WaterProfile`, reused by both `ToWaterSurfaceVmat` (Task 43) and `ToWaterVolumeVmat` (Task 42) without duplicating property lookup logic (DRY).
   - Replaced the `complex.shader` fallback (`ToTranslucentWaterMeshVmat` / `WaterMeshFallbackShader`) with `ToWaterSurfaceVmat` targeting developer-tweakable `WaterSurfaceShader` (`"shaders/water_surface.shader"`) and exposed developer-tweakable NEW MAPPING knobs: `WaterMeshOpacityScale` (`0.75`), `WaterMeshDepthVerticalWeight` (`0.65`), `WaterMeshNormalTilingScale` (`0.04`), `WaterMeshNormalPanSpeedScale` (`0.04`), `WaterMeshNormalIntensityScale` (`1.0`), `WaterMeshWorldSpaceNormals` (`true`), `WaterMeshRefractionStrength` (`0.25`), `WaterMeshFresnelStrength` (`0.65`), `WaterMeshShoreEdgeOpacityScale` (`0.60`), `WaterMeshScrollingOpacityScale` (`1.0`), `WaterMeshScrollingSpeedScale` (`1.0`), and `WaterMeshColorUniformsAreSrgb` (`true`).
   - Preserved `ToWaterVolumeVmat` (`shaders/water.shader`) and `TryBuildWaterVolume` unchanged for Task 42's `Sandbox.WaterBody` ponds.

3. **[UnityMaterial.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityMaterial.cs)** (LF, BOM-less):
   - Updated `ToVmat` line 402 to route `UnityWater.IsWaterMaterial( this )` to `UnityWater.ToWaterSurfaceVmat( this, resolve )`.

## Headless Verification Results

- **BOM / EOL verification**:
  - `Assets/shaders/water_surface.shader`: `10707` bytes, `bom=False`, `crlf=0`, `lf=227`.
  - `Editor/Core/UnityWater.cs`: `27169` bytes, `bom=False`, `crlf=0`, `lf=503`.
  - `Editor/Core/UnityMaterial.cs`: `43271` bytes, `bom=False`, `crlf=0`, `lf=745`.
- **Dev `ShaderCompiler.exe` offline compile gate**:
  - Positive compile (`ShaderCompiler.exe -f -s .../water_surface.shader`): `VFX_PROGRAM_VS - 16 combos`, `VFX_PROGRAM_PS - 4 combos`, `Compiled successfully in 30 seconds.`, exit code `0`. Copied `water_surface.shader_c` to `Assets/shaders/water_surface.shader_c`.
  - Negative control (`water_surface_broken.shader` with `return vUndefinedIdentifier;`): `error[E30015]: undefined identifier 'vUndefinedIdentifier'` at line `226:10`, `Compile failed.`, exit code `1`. Temp gate directory moved to scratch (`sbox-public` clean).
- **Harness Release build** (`harness.csproj`, `DOTNET_PROCESSOR_COUNT=1`, `--no-incremental`, `-p:UseSharedCompilation=false`): `Build succeeded. 0 Warning(s), 0 Error(s)`.
- **Editor check build** (`make_editor_check.py` + `editor-check.csproj` Release): `0 Error(s)`, `22 Warning(s)` (all pre-existing engine/repo `CS1570`/`CS1573`/`MSB*`; zero warnings in `UnityWater.cs`).
- **Baseline zero-diff regressions vs `HEAD` (`6785c91`) mirror**:
  - `building.unitypackage` (`--scenes -h`): `head_rc=0`, `work_rc=0`, `files=(26,26)`, `only_head=0`, `only_work=0`, `byte_diffs=0`.
  - `building.unitypackage` (`-h` no-scenes): `head_rc=0`, `work_rc=0`, `files=(24,24)`, `only_head=0`, `only_work=0`, `byte_diffs=0`.
  - `city--1.unitypackage` (`--scenes -h`): `head_rc=1`, `work_rc=1`, `files=(1192,1192)`, `only_head=0`, `only_work=0`, `byte_diffs=0`.
- **Fresh `SyntyForest` scratch import (`--scenes -h --folders *`)**:
  - `assets=1931 converted=1656 files=3006`, `issues: unresolved=50 warnings=141 info=10105` (zero `conversion-skipped` errors).
  - `verify_output.py`: `checked 1630 files, 0 problems` (exit `0`).
  - `Demo.unity` `SceneConversions`: `Total=12207, Lost=0`; `demo.scene` preserves Task 42's exact `3` `Sandbox.WaterBody` components.
  - **Assertion 1 & 2 (PASS)**: `water_stream.vmat`, `water_lake.vmat`, and `water_mat_basic.vmat` all emit `shader "shaders/water_surface.shader"`, carry Unity's `_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, `_Shallows_Opacity`, `_Base_Opacity`, `_Deep_Height` (`92.126` in), `_Very_Deep_Height` (`230.315` in), `_Smoothness` (`g_flRoughness "0.224"`), `_Normal_Texture` (`waternormals_01.png`), and `water_stream.vmat` enables `F_SCROLLING_OVERLAY 1` with `TextureScrolling "imported/synty/pnb_core/textures/water_texture_02 1.png"`, `g_flScrollingOpacity "0.098"`, `g_vScrollingDirection "[0.030 0.220]"`, `g_vScrollingTiling "[1.280 2.950]"`. Companion `water_lake.water.vmat` stays intact on `shaders/water.shader`.
  - **Assertion 3 (PASS)**: `Assets/shaders/water_surface.shader` + `Assets/shaders/water_surface.shader_c` exist and pass `ShaderCompiler.exe` positive + negative gates.
  - **Assertion 4 (OPEN - Master Playtest)**: Live regeneration of `Assets/imported/` and visual verification via `dev_loop.bat full --execute` (`Camera (1)` + river angles) is owned by the Master / Review Critic next.
