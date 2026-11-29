# Failing Assertions (Pre-Fix Baseline: HEAD `0698d60` / `d38db2f`)

All checks below are verified against current generated output (`Assets/imported/`) and `shot-02-camera-2.png` vs `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png`:

1. **Material shader & blending defect (`water_lake.vmat`)**:
   - Observed: `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/water_lake.vmat` currently emits `shader "shaders/glass.shader"`, `F_ADDITIVE_BLEND 1`, `TextureColor "[1.000000 1.000000 1.000000 1.000000]"`, `TextureTranslucency "[1.000000 1.000000 1.000000 0.000000]"`.
   - Why it fails: `UnityMaterial.ToVmat` (`Editor/Core/UnityMaterial.cs:373`) treats any translucent material lacking a `ColorProperties` texture as window glass (`GlassVmat()`), adding `[1,1,1]` white additively over the pond floor.
   - Expected (Tier 3 `WaterBody`): a generated `*.water.vmat` using `"shaders/water.shader"` with pond-derived `SurfaceColor`, `WaterFogColor`, `Opacity`, `WaterFogDepthRange`, `g_fRoughness`, and `DetailNormal`. (Expected if Tier 1 fallback: non-additive translucent water shader/material tinted from `_Shallow_Color` / `_Deep_Color`, never `F_ADDITIVE_BLEND 1` white `glass.shader`.)

2. **Scene water representation (`demo.scene`)**:
   - Observed: Under `WaterPlanes_01`, the central pond (`PI &241668011`, `pos=['566.928,-791.337,-9.4488']`, `scl=['3.8248787,2.9555109,3.03156']` under `0.5` parent), left pond (`PI &2090664151`), and `Lake (2)` (`11.002059` scale on `plane.vmdl`) are plain `ModelRenderer`s with `water_lake.vmat` (`0` `Sandbox.WaterBody` components in `demo.scene`).
   - Why it fails: Even if `water_lake.vmat` used `"shaders/water.shader"`, `shaders/water.shader:275` defaults `HasRefractionTexture` to `0`, forcing `transmission = 0` (100% opaque, frozen `DetailTime = 0`) unless driven by `Sandbox.WaterBody`.
   - Expected (Tier 3 `WaterBody`): Qualifying flat horizontal pond/lake planes emit `Sandbox.WaterBody` components with exact world XY surface origin, yaw, local `Size` in inches, `Depth`, `Reflections`, `ReflectionEnvironment`, and `Material` referencing a valid `*.water.vmat` (`shaders/water.shader`).

3. **Camera (2) pond pixel appearance (`shot-02-camera-2.png` vs Unity reference)**:
   - Observed in `shot-02-camera-2.png` (1280x720):
     - Open water patch `left-mid` (`x in [0.05w..0.35w], y in [0.35h..0.60h]`): mean RGB `(228.8, 223.9, 236.2)`, std `(3.7, 3.8, 7.5)`.
     - Open water patch `bot-mid` (`x in [0.35w..0.60w], y in [0.70h..0.95h]`): mean RGB `(224.9, 222.9, 236.1)`, std `(0.3, 0.3, 0.3)`.
   - Observed in `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` (2560x1600):
     - `left-mid`: mean RGB `(174.5, 125.1, 84.6)`, std `(57.8, 45.7, 31.0)` (warm olive/amber water with sunlight reflection).
     - `bot-mid`: mean RGB `(102.7, 94.4, 58.7)`, std `(22.1, 7.3, 5.7)` (translucent water showing submerged riverbed pebble detail, R std `22.1`).
   - Failing assertion: On current HEAD, `bot-mid` pond pixels are near-white opaque (`mean > 220`, `std_R < 1.0`, zero pebble/bed transmission) and `left-mid` lacks warm olive/amber tint and sun-glint contrast (`Euclidian RGB distance > 180` on `bot-mid`).

4. **Baseline & Build Gates (must remain green)**:
   - Release `harness.csproj` build (`DOTNET_PROCESSOR_COUNT=1`): `0 Warning(s), 0 Error(s)`.
   - `building` (`24/24` files) and `city--1` (`1166/1166` files) headless regression runs: `0` unintended diffs.
   - `verify_output.py` on generated SyntyForest `Assets/imported`: `0` problems, `conversion-skipped=0`.
