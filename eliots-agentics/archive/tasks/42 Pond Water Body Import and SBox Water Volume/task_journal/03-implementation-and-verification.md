# Task 42 Implementation & Verification

## Changes Implemented

1. **[UnityWater.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityWater.cs)** (new, `KiteLion Games, LLC` copyright header, LF, BOM-less UTF-8):
   - Exposes all developer-tweakable heuristic and water defaults: `EnableWaterVolumeHeuristic`, `WaterVolumeMaxTiltDegrees` (`1.0`), `WaterVolumeMaxLocalThicknessMetres` (`0.05`), `WaterVolumeMinFootprintMetres` (`4.0`), `WaterVolumeRequireWaterLayer` (`false`), `WaterVolumeUnityWaterLayer` (`4`), `WaterVolumeDefaultDepthInches` (`512.0`), `WaterVolumeMinDepthMetres` (`2.0`), `WaterVolumeReflections` (`"ScreenSpace"`), `WaterVolumeReflectionEnvironment` (`"Sky"`), `WaterVolumeEnableWaves` (`false`), `WaterVolumeEnableEffects` (`true`), `WaterVolumeEnableUnderwater` (`true`), `WaterVolumeShader` (`"shaders/water.shader"`), `WaterMeshFallbackShader` (`"shaders/complex.shader"`), `WaterMeshFallbackAlbedo` (`"materials/dev/primary_white_color.tga"`), plus surface/detail/fog/fallback scale knobs.
   - `IsWaterShaderGraphPath` / `IsWaterMaterial`: matches translucent `Water.shadergraph` materials (`Water_Lake.mat`, `Water_Stream.mat`, `Water_Mat_Basic.mat`).
   - `ToTranslucentWaterMeshVmat`: Tier 1 non-additive translucent fallback using `shaders/complex.shader` (`F_TRANSLUCENT 1`, sRGB `g_vColorTint`, `TextureTranslucency`, normal texture, tiling) so non-volume water surfaces do not hit opaque-white `GlassVmat`.
   - `ToWaterVolumeVmat`: emits companion `*.water.vmat` (`shaders/water.shader`) with linearized `SurfaceColor`, `UndersideColor`, `WaterFogColor`, `WaterFogDepthRange` from `_Deep_Height`, `DetailNormal` (`waternormals_01.png` when present), and `F_CAUSTICS 0`.
   - `PrimitiveBoundsMetres` and `TryBuildWaterVolume`: promotes clean single-mesh horizontal water planes (`tilt <= 1.0 deg`, `SizeY <= 0.05m`, world footprint `>= 4.0m`) to `Sandbox.WaterBody` with basis-corrected `Size`, world-scale-compensated `Depth` (`>= max(2.0m, _Very_Deep_Height)` in inches), local top-center offset, and non-zero `Scale.z` guard.

2. **[UnityModel.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityModel.cs)** (CRLF, BOM-less):
   - Added `Bounds3D`, `LocalBounds`, `MeshLocalBounds`, and `BoundsInMetres(metadata, meshName)` populated from binary FBX (`Geometry -> Vertices` + `Geometry -> Model` connections) and ASCII FBX (`Vertices:` blocks).

3. **[UnityMaterial.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityMaterial.cs)** (LF, BOM-less):
   - Added `IsWaterShaderGraph` and internal formatting/lookup helpers reused by `UnityWater`; routed `UnityWater.IsWaterMaterial(this)` in `ToVmat` before `GlassVmat`.

4. **[UnityImport.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityImport.cs)** (LF, BOM-less):
   - Emits companion `*.water.vmat` files during `planned.Vmat` for water materials and wires `ConvertedMaterialFor` and `WaterMaterialFor` on `UnityPrefabExport.Context`.

5. **[UnityPrefabExport.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityPrefabExport.cs)** & **[UnitySceneExport.cs](file:///C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnitySceneExport.cs)** (CRLF, BOM-less):
   - Shared `TryEmitWaterBodyNode` helper promotes qualifying scene nodes (`Lake (2)`) and single-mesh prefab instances without children/additions (`SM_Env_Water_Plane_01` pond planes) to `Sandbox.WaterBody`, tracks `ConvertedWaterInstances` to preserve `LostInstances == 0`, and exposes `UnitySceneExport.ToLinear`.

## Headless Verification Results

- **BOM / EOL verification**: `UnityWater.cs`, `UnityMaterial.cs`, `UnityImport.cs` verified LF without BOM; `UnityModel.cs`, `UnityPrefabExport.cs`, `UnitySceneExport.cs` verified CRLF without BOM.
- **Harness Release build** (`harness.csproj`, `--no-incremental`, `DOTNET_PROCESSOR_COUNT=1`): `Build succeeded. 0 Warning(s), 0 Error(s)`.
- **Editor check build** (`make_editor_check.py` + `editor-check.csproj` Release): `0 Error(s)` (`22 Warning(s)` from pre-existing engine/repo `CS1570`/`CS1573`, zero warnings introduced by `UnityWater.cs`).
- **Baseline zero-diff regressions vs `HEAD` (`0c5abc2`)**:
  - `building.unitypackage` (`--scenes -h`): `26 files compared, 0 diffs`, matching exit code `0`.
  - `building.unitypackage` (`-h` no-scenes): `24 files compared, 0 diffs`, matching exit code `0`.
  - `city--1.unitypackage` (`--scenes -h`): `1192 files compared, 0 diffs`, matching exit code `1` (`unresolved=3`).
- **Fresh `SyntyForest` scratch import (`--scenes -h --folders '*'`)**:
  - `verify_output.py`: `checked 1630 files, 0 problems`.
  - `SceneConversions`: `LostInstances: 0` across all 4 scenes (`Demo.unity`: `TotalInstances: 12207, LostInstances: 0`).
  - `Unresolved`: no `conversion-skipped` codes.
  - `water_lake.vmat`, `water_stream.vmat`, `water_mat_basic.vmat`: all emitted with `shaders/complex.shader` (`F_TRANSLUCENT 1`, non-additive, green/teal `g_vColorTint`, `waternormals_01.png` normal, `TextureTranslucency`). None left on `shaders/glass.shader`.
  - Companion `water_lake.water.vmat`, `water_stream.water.vmat`, `water_mat_basic.water.vmat`: emitted with `shaders/water.shader` (`F_CAUSTICS 0`, linearized `SurfaceColor`/`WaterFogColor`/`UndersideColor`, `DetailNormal` = `waternormals_01.png`, `WaterFogDepthRange "[0.000 92.126]"`).
  - `demo.scene`: `WaterPlanes_01` (`22` children) contains exactly `3` `Sandbox.WaterBody` components (Left Pond `22.5m x 40.6m`, Right Lake `Lake (2)` `55m x 55m`, Central Pond `73.9m x 95.6m`, all using `water_lake.water.vmat`, `Reflections = "ScreenSpace"`, effective world depth `5.85m`) and `19` fallback `PrefabStubs` (tilted/curved stream and canyon segments).

## Remaining (Owned by Master / Critic)

- Run the `/Dev/` editor playtest capture loop (`dev_loop.py --execute` on `SyntyForest` and visual inspection of `shot-02-camera-2.png` etc.), review critic pass, and commit.
