## Task
Convert the central pond water body in SyntyForest properly so it renders as translucent/reflective water instead of an opaque pale white/silver surface.

### Description
In fresh HEAD (`0698d60`) captures (`shot-01` and `shot-02`), the central pond water body renders as solid opaque pale white/grey, whereas Unity `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` renders translucent, reflective pond water showing the submerged stones and sunlight reflection.

Follow this strict 3-tier decision order when investigating `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and s&box engine water capabilities (`Sandbox.WaterVolume` / s&box shaders):
1. FIRSTLY: If the Unity pond is just a box/plane mesh + water shader (i.e., not a cross-project deterministic "body of water" asset/component), recreate the box/mesh + water shader behavior in s&box.
2. SECONDLY: If the Unity version uses a Unity engine water system / water volume component/asset, port it to an s&box Water Volume.
3. THIRDLY: If Unity has no built-in water system / water volume, evaluate deterministic heuristics to detect "this game project has a water volume here" and "is there enough data to recreate it as an s&box Water Volume": if yes, emit an s&box Water Volume; otherwise fall back to the FIRSTLY option (box/mesh + water shader).

Note: SyntyForest rivers are explicitly scoped separately in Task 43.

Required work:
1. Inspect the pond objects, meshes, shaders, and materials in `Demo.unity` and `SyntyForest`, plus s&box's `Water` shader / `WaterVolume` component schema in `{cseliot}/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/`.
2. Record which of the 3 tiers applies and document all deterministic heuristics/thresholds as developer-tweakable exposed properties.
3. Write failing tests, implement cleanly in `Editor/Core/` (0W/0E build, zero `building` / `city--1` regressions), run `dev_loop.bat full --execute`, and visually verify `Camera (1)` and `Camera (2)` pond renders.

### Work Review
2026-11-29 15:31 - Verdict: no further changes

No `[High]` or `[Medium]` issues found. Observations verified on disk and in captured frames:
- Visual symptom resolved: in `shot-02-camera-2.png` (captured after the final `Editor/Core/` edits), the central pond no longer renders as opaque pale white/silver; it renders via `Sandbox.WaterBody` (`water_lake.water.vmat`, `shaders/water.shader`) as translucent, reflective olive-green water with submerged rocks/stones visible around the island, reed/sky reflections, and a warm sunlit specular highlight matching `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png`. `shot-01-main-camera-1.png` confirms both the central pond and left pond render as translucent reflective water bodies while sloped river/canyon strips fall back to non-additive translucent `complex.shader` (`water_lake.vmat` / `water_stream.vmat`). `shot-03-camera-3.png` and `shot-04-camera-4.png` show no foliage or terrain regressions.
- Tier 3 heuristic & data check: `demo.scene` contains exactly 3 `Sandbox.WaterBody` components (left pond, `Lake (2)`, central pond, all `Reflections = "ScreenSpace"` and `water_lake.water.vmat`), while non-volume/tilted water segments remain non-additive translucent meshes (`F_TRANSLUCENT 1`, zero `shaders/glass.shader` on `Water.shadergraph` materials). `import-report.json` reports `Unresolved: 50`, `Warnings: 141`, `Information: 10105`, and `LostInstances: 0` across all 4 scenes.
- Scope & quality: all 6 `Editor/Core/` files match their repository EOL (`LF` on `UnityWater.cs`/`UnityImport.cs`/`UnityMaterial.cs`, `CRLF` on `UnityModel.cs`/`UnityPrefabExport.cs`/`UnitySceneExport.cs`) with no BOM, `UnityWater.cs` carries the `KiteLion Games, LLC` copyright header and exposes all thresholds/defaults/scales as static properties, and all `Editor/Core/` mtimes (`15:08`-`15:11`) precede the verified `import-report.json` (`15:20`) and PNG captures (`15:25`).

Tree:
- `Editor/Core/UnityWater.cs` `53d1180d1ed812833941c3565c1e1b760dac2de2`
- `Editor/Core/UnityImport.cs` `81f0cbe1797cd8ac98f75a59d45f5e2f5204e5a3`
- `Editor/Core/UnityMaterial.cs` `ea6822b6704319baeb20fc12cbbb9de7583db227`
- `Editor/Core/UnityModel.cs` `a0d04e30230168de5cd49ba312534eebfd99ef11`
- `Editor/Core/UnityPrefabExport.cs` `2cd732c266a749fa3f4d5c2f7086bc439c57cafb`
- `Editor/Core/UnitySceneExport.cs` `285bcc3184ca8418a064bee1936d77285c96d512`

## Clarification Q&A
1. **Tier selection (`WaterBody` vs custom Tier 1 shader for flat ponds)**:
   - Verified on disk: `SyntyForest` uses URP `17.7.0` with custom `Water.shadergraph` on flat plane meshes (no Unity built-in water system/volume, so **Tier 2 is N/A**).
   - Verified in `Dev/sbox-public`: `Sandbox.WaterVolume` is `[Obsolete]`/`[Hide]` and renders nothing; `Sandbox.WaterBody` (`3D Object/Water`) is s&box's actual rendering + physics water volume, and `shaders/water.shader` requires `WaterBody` (`HasRefractionTexture` defaults to `0`, otherwise opaque).
   - Under **Tier 3**, deterministic heuristics (water material + flat rectangular XZ mesh + `tilt <= 1.0 deg` + `footprint >= 4.0m`) cleanly select the 3 flat lake/pond planes (`SM_Env_Water_Plane_01` central pond `PI &241668011`, left pond `PI &2090664151`, and `Lake (2)`), emitting `Sandbox.WaterBody` + a generated `*.water.vmat` (`shaders/water.shader`), while the 3 tilted `Water_Lake` downstream canyon segments (~2-3 deg tilt on the 5m x 10m ribbon mesh) and `Water_Stream` segments fall back to **Tier 1** (non-additive translucent mesh material instead of additive-white `glass.shader`).
   - **Q1**: Should we proceed with **Tier 3 (`Sandbox.WaterBody` + `shaders/water.shader` for flat horizontal pond/lake planes, Tier 1 translucent mesh fallback for tilted/non-volume meshes)**, or do you want **Tier 1 only** (keep the plane mesh + write a custom translucent water `.shader`)?
2. **`WaterBody` `Reflections` and `Depth` defaults**:
   - **Q2**: `3D Object - Water.prefab` defaults to `Reflections: "ScreenSpace"` and `ReflectionEnvironment: "Sky"`. Should generated `WaterBody` nodes use `"ScreenSpace"` (matching the engine template, fast, falls back to sky) or `"Planar"` (sharper reflections of surrounding reeds/trees/island at the cost of a mirrored pass, when water quality allows)? (Either way we will expose it as a developer-tweakable property.)
   - **Q3**: Flat Unity pond planes have zero mesh thickness (`Depth` is unauthored). Should `Depth` come from `max(WaterVolumeMinDepthMetres, _Very_Deep_Height)` (e.g. `5.85m = 230 in` from `Water_Lake.mat`) or s&box's default `512 in` (`13m`, matching `3D Object - Water.prefab`)? (Visual water fog uses scene depth below the surface regardless; `Depth` only bounds buoyancy/swimming/underwater post-process.)
3. **Fallback shader for non-volume water meshes (`GlassVmat` fix)**:
   - **Q4**: On non-volume water meshes (such as the 3 tilted `Water_Lake` canyon segments in `Camera (1)`), is a `complex.shader` `F_TRANSLUCENT 1` tinted `.vmat` acceptable as the Task 42 Tier 1 fallback (replacing broken additive-white `glass.shader`), leaving full custom flowing-water `.shader` authoring to Task 43 (sharing helpers in `UnityWater.cs`), or should we author a shared custom `.shader` in Task 42 already?

Answered (Director 2026-11-29 13:44):
- **Q1**: **Tier 3 approved** (`Sandbox.WaterBody` + `*.water.vmat` using `"shaders/water.shader"` for horizontal flat pond/lake planes meeting deterministic heuristics — material/Layer 4 water evidence + flat rectangular mesh bounds + `tilt <= 1.0 deg` + `footprint >= 4.0m` — and Tier 1 non-additive `complex.shader` `F_TRANSLUCENT 1` fallback for tilted/non-volume meshes via shared `Editor/Core/UnityWater.cs`).
- **Q2**: Use `"ScreenSpace"` for `WaterVolumeReflections` (engine template default, fast, exposed as developer-tweakable property).
- **Q3**: Use `max(WaterVolumeMinDepthMetres, _Very_Deep_Height)` converted via `UnityPrefabExport.UnitsPerMetre` when `_Very_Deep_Height > 0`, falling back to `WaterVolumeDefaultDepthInches` (`512.0`); expose all thresholds as developer-tweakable properties.
- **Q4**: Keep `GlassVmat` untouched for genuine glass and emit a non-additive `complex.shader` `F_TRANSLUCENT 1` fallback in Task 42 via shared `Editor/Core/UnityWater.cs`, leaving custom flowing-water shader authoring (`Assets/shaders/water_surface.shader`) to Task 43.

## Relevant History
- `0698d60` / `d38db2f`: Visual comparison of `shot-02-camera-2.png` (`mean RGB ~ (225, 223, 236)`, `std 0.3`) vs `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` (`mean RGB ~ (103, 94, 59)`, `std_R 22.1` over submerged pebbles) and `playtest_loop_report.md` flagged the pond and river water surfaces rendering as solid opaque pale white/grey, leading the Director to open Tasks 42 (pond) and 43 (rivers).
- Prior URP/Shader Graph work (`95db7a7` / `UnityMaterial.cs:373`) routed any translucent material without a standard `ColorProperties` albedo map into `GlassVmat()` (`shaders/glass.shader` with `F_ADDITIVE_BLEND 1` and white `TextureColor [1,1,1,1]`); because `Water.shadergraph` materials (`Water_Lake.mat`, `Water_Mat_Basic.mat`, `Water_Stream.mat`) store colors in `_Shallow_Color`/`_Deep_Color`/`_Very_Deep_Color` rather than `_MainTex`, all water planes in `SyntyForest` currently add white over the scene.


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
