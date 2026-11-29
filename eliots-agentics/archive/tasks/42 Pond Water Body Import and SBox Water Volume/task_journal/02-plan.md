# Recon Findings, 3-Tier Evaluation, and Implementation Plan

## 1. Verified On-Disk Findings

### Unity Source (`{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest`)
- **Pipeline & Packages (`Packages/manifest.json`)**: URP `17.7.0` (`com.unity.render-pipelines.universal`) and `com.unity.shadergraph` `17.7.0`. Zero Unity built-in water systems/packages (no HDRP `WaterSurface`, no Unity Water package, no buoyancy/water-volume MonoBehaviours in `Demo.unity`).
- **Central Pond & Lakes in `Demo.unity`**:
  All water surfaces live under `WaterPlanes_01` (`&1007454058`, localScale `0.5, 0.5, 0.5`). Out of 22 children, 6 use `Water_Lake.mat` (`ac3a16009d436a44085168c915204537`) and 16 use `Water_Stream.mat` (`c8393d8d162fae64db8dd2e06811d57c`, scoped to Task 43). Both materials reference `PNB_Core/Shaders/Water.shadergraph` (`436db39b4e2ae5e46a17e21865226b19`), `m_ValidKeywords: [_RECEIVE_SHADOWS_OFF, _SURFACE_TYPE_TRANSPARENT]`, `_Surface: 1`.
  The 6 `Water_Lake.mat` placements fall into two distinct geometric groups:
  1. **Flat horizontal finite pond/lake planes (3 objects, pitch = 0 deg, roll = 0 deg)**:
     - **Central Pond (`PI &241668011`)**: `PNB_Core/Prefabs/SM_Env_Water_Plane_01.prefab` -> `PNB_Core/Models/SM_Env_Water_Plane_01.fbx` (101x101 flat rectangular grid, bounds `X:[-2500,2500] cm`, `Y:0`, `Z:[-2500,2500] cm`, i.e. 50m x 50m, all 4 corners present). Placed at Unity world `(10.05, -0.12, 7.20) m`, world scale `(1.48, 1.52, 1.91)` (~73.9m x 95.6m), yaw-only rotation `(0, 0.265, 0, 0.964)`. S&box coords: `(283.5, -395.7, -4.7)` in, directly in front of `Camera (2)` at `(336.6, -818.0, 308.5)`.
     - **Left Pond (`PI &2090664151`)**: Same `PNB_Core` 50m x 50m flat grid, Unity world `(100.53, 1.00, -9.35) m`, world scale `(0.45, 1.00, 0.81)` (~22.5m x 40.5m), identity rotation.
     - **Quarry/Right Lake (`GO &1765236336`, `Lake (2)`)**: Unity built-in `Plane` primitive (`fileID: 10209`, 10m x 10m flat XZ quad), `m_Layer: 4` (`Water` in `TagManager.asset`), Unity world `(-98.45, 1.55, -100.15) m`, world scale `(5.50, 5.50, 5.50)` (55m x 55m), identity rotation.
  2. **Tilted/sloped downstream `Water_Lake` segments (3 objects)**:
     - `PI &395668757`, `PI &405219046`, `PI &316082266` use `PNB_Meadow_Forest/Prefabs/SM_Env_Water_Plane_01.prefab` (231-vert 5m x 10m ribbon mesh with local Y `0..10.1 cm`) and have non-zero pitch/roll (~2.2 to 3.1 deg) stepping down the lower canyon (`-1.65m`, `-3.88m`, `-6.56m`).
- **Root Cause of Opaque White Render**: `UnityMaterial.ToVmat` (`Editor/Core/UnityMaterial.cs:373`) checks `Translucent && ColorProperties.All(p => !Textures.ContainsKey(p))` and routes `Water.shadergraph` materials (which use `_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, `_Normal_Texture`, `_Noise_Texture` instead of `_MainTex`/`_BaseMap`) into `GlassVmat()`. `GlassVmat()` emits `shaders/glass.shader` with `F_ADDITIVE_BLEND 1` and pure white `TextureColor [1,1,1,1]` + `TextureTranslucency [1,1,1,0]`, blowing out the pond surface to opaque white (`~225, 223, 236`).

### s&box Engine Capabilities (`{cseliot}/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/`)
- **`Sandbox.WaterVolume`** (`Scene/Components/Game/WaterVolume.cs`): `[Obsolete("Use WaterBody...")] [Hide]`, physics buoyancy only on trigger collider, renders nothing.
- **`Sandbox.WaterBody`** (`Scene/Components/Water/WaterBody*.cs`, template `game/core/templates/gameobject/3D Object - Water.prefab`):
  - Renders a horizontal planar clipmap surface (`Size` in local inches, `Ocean = false`, `Depth` in local inches below surface, `Waves`, `Effects`, `Underwater`, `Reflections`, `ReflectionEnvironment`).
  - Requires `Material` using `"shaders/water.shader"` (`WaterBody.Materials.cs:20-22`; anything else falls back to `blue.water.vmat`).
  - **`shaders/water.shader` (`game/core/shaders/water.shader`) CANNOT run on a plain `ModelRenderer` without `WaterBody`**: line 275 sets `transmission = HasRefractionTexture ? 1 - saturate(Opacity) : 0`, where `HasRefractionTexture`, `RefractionTexture`, `WaterFog*`, `DetailTime`, `Origin`, `HalfSize`, and `EnvironmentTexture*` are CPU-pushed per frame by `WaterBody`. Without `WaterBody`, `shaders/water.shader` renders 100% opaque and static.
  - Note on `WaterBody` scaling: `WaterBody.cs:101-102` multiplies `Size.x * WorldScale.x` and `Size.y * WorldScale.y`, and `WaterBody.Volume.cs:22` multiplies `Depth * WorldScale.z` (and disables the surface if any `WorldScale` axis is `0`).

---

## 2. Strict 3-Tier Decision Evaluation

1. **Tier 1 (FIRSTLY)**: Unity's pond IS a plane mesh (`SM_Env_Water_Plane_01.fbx` / Unity `Plane` `10209`) + custom `Water.shadergraph` material (`Water_Lake.mat`). However, unlike a simple tinted alpha surface, `Water_Lake.mat` defines depth-graded water colors (`_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`), depth thresholds (`_Deep_Height`, `_Very_Deep_Height`, `_Water_Depth`), surface smoothness (`_Smoothness`), scrolling detail normals (`_Normal_Texture`, `_Normal_Intensity`, `_Normal_Tiling`), and refraction/shore properties.
2. **Tier 2 (SECONDLY)**: **Does NOT apply** (no Unity built-in water volume/system exists in URP 17.7 / `SyntyForest`).
3. **Tier 3 (THIRDLY)**: **Applies to finite horizontal pond/lake planes; Tier 1 fallback applies to tilted/non-volume water meshes.**
   - *Can deterministic heuristics detect "this game project has a water volume here"?* **Yes**, without any project-specific hardcoding:
     - Material/Shader signal: material is transparent (`Translucent`) and carries water-shader evidence (water-semantic properties like `_Shallow_Color`/`_Deep_Color`/`_Water_Depth` or shader/graph/material/object water indicators, excluding particle/UI shaders) OR object is on Unity's built-in Layer `4` (`Water`).
     - Geometry signal: mesh is either Unity built-in `Plane` (`10209`) / `Quad` (`10210`) / `Cube` (`10202`), OR an FBX mesh whose local vertex bounds are a flat rectangular XZ sheet (local thickness `<= WaterVolumeMaxLocalThicknessMetres`, 4-corner coverage within tolerance).
     - Placement signal: surface world normal aligns with world up within `WaterVolumeMaxTiltDegrees` (e.g. `1.0` deg; the 3 SyntyForest lake/pond planes are `0.00` deg, while tilted river/canyon segments are `2.2` to `55` deg), and horizontal footprint spans at least `WaterVolumeMinFootprintMetres` (e.g. `4.0` m).
   - *Is there enough data to recreate it as an s&box `Sandbox.WaterBody`?* **Yes** for horizontal position, yaw, `Size` (X/Y in inches), and `Material` (`*.water.vmat` mapped from `_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, `_Smoothness`, `_Normal_Texture`, `_Normal_Intensity`, `_Deep_Height`, `_Very_Deep_Height`). The only unauthored field is bottom `Depth` (flat planes have 0 thickness), which can be populated deterministically from `max(WaterVolumeMinDepthMetres, _Very_Deep_Height)` or `WaterVolumeDefaultDepthInches` (512 in = 13m, matching `3D Object - Water.prefab`). Because `WaterBody` computes visual refraction fog from the actual scene depth buffer beneath the water surface, `Depth` only bounds physics/swimming/underwater trigger volume.
   - *Fallback to Tier 1*: Any water material/mesh that fails the `WaterBody` geometry/tilt/footprint heuristic (such as the 3 tilted `Water_Lake` canyon segments and `Water_Stream` segments in Task 43) MUST NOT emit additive-white `GlassVmat()`; it falls back to a non-additive translucent water material/shader (shared helper with Task 43).

---

## 3. Proposed Architecture & Exposed Tweakable Properties (`Editor/Core/`)

### New Shared Module: `Editor/Core/UnityWater.cs` (DRY across Tasks 42 & 43)
1. **Material classification (`IsWaterMaterial`)**:
   - Detects water materials by transparent mode + water-shader evidence (`WaterWaterShaderProperties` such as `_Shallow_Color`, `_Deep_Color`, `_Very_Deep_Color`, `_Water_Depth`, `_Shallows_Opacity`, `_Shore_Foam_Noise_Texture`, or shader/graph name `"Water"`).
   - Prevents `UnityMaterial.ToVmat` from routing water materials into `GlassVmat()`.
2. **s&box `WaterBody` `.water.vmat` generator (`ToWaterVmat`)**:
   - Emits `"shaders/water.shader"` `.vmat` (matching `game/core/materials/water/dark.water.vmat` / `green.water.vmat` schema):
     - `SurfaceColor`: linear RGB derived from `_Shallow_Color` / `_Deep_Color` blend (scaled by exposed `WaterSurfaceColorScale`, since `shaders/water.shader` adds direct/indirect diffuse lighting on `SurfaceColor * Opacity`, whereas dark linear values `[0.01..0.06]` match Unity's submerged look in `dark.water.vmat`/`green.water.vmat`).
     - `Opacity`: derived from `_Shallows_Opacity` / `_Base_Opacity` clamped/mapped via `WaterOpacityScale` (default small e.g. `0.15..0.35` so seabed pebbles remain clearly visible in shallow water!).
     - `g_fRoughness`: `Math.Clamp((1 - _Smoothness) * WaterRoughnessScale, 0.0, 1.0)` (kept low e.g. `0.02..0.08` or scaled so sunlight reflects crisply on water like Unity).
     - `DetailNormal`: mapped from `_Normal_Texture` (fallback `"textures/water/waternormals01.png"`).
     - `DetailScale`, `DetailSpeed`, `DetailStrength`: mapped from `_Normal_Tiling`, `_Normal_Pan_Speed`, `_Normal_Intensity` with exposed scale factors.
     - `RefractionStrength`: mapped via `WaterRefractionStrength`.
     - `WaterFogColor`, `WaterFogDepthRange` (`[0, _Very_Deep_Height * UnitsPerMetre]`), `WaterFogDepthCurve`, `WaterFogDistance`, `WaterFogAttenuationDistance`: mapped from `_Very_Deep_Color` / `_Deep_Color` and `_Very_Deep_Height`.
     - `F_CAUSTICS` + `Caustics*`: mapped when `_Enable_Caustics == 1`.
     - `UndersideColor`, `UndersideOpacity`.
3. **Tier 1 Non-Volume Fallback `.vmat` (`ToTranslucentWaterMeshVmat`)**:
   - Used for meshes that carry a water material but fail the `WaterBody` heuristic (tilted canyon/stream segments), preventing `GlassVmat()` white additive blowout until/alongside Task 43's dedicated flowing-water shader.
4. **FBX Flat-Plane Bounds Inspection (`UnityModel.cs` + `UnityWater.cs`)**:
   - Extend `UnityModel` (lightweight binary/ASCII FBX vertex bounds check for single-mesh static models or cached `MeshLocalBounds` min/max in Unity metres after `ImportScale`) so `UnitySceneExport` knows the exact unscaled local XZ footprint and Y thickness of any FBX mesh (not just `PNB_Core`, works cross-project for any flat rectangular water mesh!).
5. **Scene Heuristic & `Sandbox.WaterBody` Emission (`UnitySceneExport.cs`)**:
   - For each converted scene placement (`Node` or `Instance` whose effective material slot 0 resolves to a water material):
     - Evaluate `UnityWater.TryMatchWaterVolume(...)`:
       1. Water material check (or Unity Layer `4` + translucent).
       2. Single flat/box mesh bounds (Unity `Plane 10209`, `Quad 10210`, `Cube 10202`, or FBX mesh with local `Y` span `<= WaterVolumeMaxLocalThicknessMetres` and rectangular/flat profile).
       3. World tilt check (`angle(worldUp, surfaceNormal) <= WaterVolumeMaxTiltDegrees`).
       4. World footprint check (`width >= WaterVolumeMinFootprintMetres` and `length >= WaterVolumeMinFootprintMetres`).
     - If matched -> emit `Sandbox.WaterBody` GameObject matching `3D Object - Water.prefab` schema (`Ocean: false`, `Size` in local inches so `Size * WorldScale` = world inches, `Depth` in local inches, `Material` pointing to companion `*.water.vmat`, `Reflections`, `ReflectionEnvironment`, `Waves`, `Effects`, `Underwater`) and record a clear `Information` line naming the heuristic match.
     - Note on scale/position: if FBX local bounds have non-zero center offset, offset `SurfaceOrigin` to bounds top center; guard `Scale.z` against `0` (`WaterBody` disables if `WorldScale.z == 0`).

### Exposed Developer-Tweakable Properties (`UnityWater` static properties)
- **Heuristic thresholds**:
  - `EnableWaterVolumeHeuristic` (bool, default `true`; setting `false` forces Tier 1 fallback for all water meshes)
  - `WaterVolumeMaxTiltDegrees` (double, default `1.0`)
  - `WaterVolumeMaxLocalThicknessMetres` (double, default `0.05`)
  - `WaterVolumeMinFootprintMetres` (double, default `4.0`)
  - `WaterVolumeRequireWaterLayer` (bool, default `false` — Unity layer 4 is optional signal, not mandatory cross-project)
- **WaterBody defaults & mappings**:
  - `WaterVolumeDefaultDepthInches` (double, default `512.0`, matching `3D Object - Water.prefab`)
  - `WaterVolumeMinDepthMetres` (double, default `2.0`)
  - `WaterVolumeReflections` (string, default `"ScreenSpace"`)
  - `WaterVolumeReflectionEnvironment` (string, default `"Sky"`)
  - `WaterVolumeEnableWaves` (bool, default `false`)
  - `WaterVolumeEnableEffects` (bool, default `true`)
  - `WaterVolumeEnableUnderwater` (bool, default `true`)
- **Water `.water.vmat` tuning knobs**:
  - `WaterSurfaceOpacityScale` (double, default `0.25`)
  - `WaterSurfaceColorScale` (double, default `0.15` — keeps linear `SurfaceColor` in s&box water range `[0.01..0.10]` rather than washed-out diffuse)
  - `WaterRoughnessScale` (double, default `0.25` — preserves crisp sunlight specular)
  - `WaterDetailScaleInches` (double, default `600.0`), `WaterDetailSpeedScale` (double, default `1.0`), `WaterDetailStrengthScale` (double, default `2.5`)
  - `WaterRefractionStrength` (double, default `2.0`)
  - `WaterFogColorScale` (double, default `0.35`), `WaterFogAttenuationInches` (double, default `400.0`), `WaterFogDepthCurve` (double, default `1.0`), `WaterFogDistanceEnabled` (bool, default `true`)

---

## 4. Verification Plan (after `PERMISSION` / `ANSWERS`)
1. Write failing unit/harness assertions (e.g. a dedicated test fixture or assertion harness check verifying: `Water_Lake` does not emit additive `glass.shader`; central pond emits `Sandbox.WaterBody` with `*.water.vmat` using `shaders/water.shader`; tilted `Water_Stream` does NOT emit `WaterBody`; `building` and `city--1` unchanged).
2. Implement `Editor/Core/UnityWater.cs`, `UnityModel.cs` bounds reader, `UnityMaterial.cs` water routing + companion `.water.vmat`, `UnityImport.cs` companion `.water.vmat` emission, and `UnitySceneExport.cs` `Sandbox.WaterBody` emission.
3. Build `harness.csproj` Release (`0W/0E`), run `building` (`24/24`) and `city--1` (`1166/1166`) regression diffs (`0` diffs), run `SyntyForest` harness + `verify_output.py` (`0` problems).
4. Run `dev_loop.bat full --execute` to cleanly re-import `Assets/imported`, compile in Dev `sbox-dev`, capture `Camera (1)` and `Camera (2)`, measure pond pixel RGB/variance and inspect screenshots visually side-by-side against Unity reference.
