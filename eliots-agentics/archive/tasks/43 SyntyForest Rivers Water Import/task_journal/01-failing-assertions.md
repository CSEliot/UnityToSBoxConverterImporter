# Failing Assertions (HEAD `d38db2f` / `0698d60`)

Measured against `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest` (`Demo.unity`) and `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/` plus `shot-01-main-camera-1.png` vs `unity-camera-1-full-world-overview-meadow.png`:

1. **FAILS (Root Material Classification -> Opaque White `glass.shader`)**:
   - **Assertion**: River/stream `.vmat` (`imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/water_stream.vmat`, plus `water_lake.vmat` and `water_mat_basic.vmat`) MUST NOT emit `shader "shaders/glass.shader"` with `F_GLASS_QUALITY 1`, `TextureColor "[1.000000 1.000000 1.000000 1.000000]"`, and `TextureTranslucency "[1.000000 1.000000 1.000000 0.000000]"`.
   - **Observed at HEAD**: All three `.vmat` files (`water_stream.vmat:5-28`, `water_lake.vmat:5-28`, `water_mat_basic.vmat:5-28`) emit those exact opaque-white values because `UnityMaterial.cs:373` routes any `Translucent` material with no `ColorProperties` texture into `GlassVmat`, which reads Unity's unused `_Color: {r: 1, g: 1, b: 1, a: 1}`.

2. **FAILS (Unity `Water.shadergraph` Color, Opacity, and Flow Data Dropped)**:
   - **Assertion**: River `.vmat` (`water_stream.vmat`) MUST preserve/map Unity `Water_Stream.mat` water palette (`_Shallow_Color` `{0.47451, 0.54118, 0.27451, 1}`, `_Deep_Color` `{0.14118, 0.33725, 0.16471, 1}`, `_Very_Deep_Color` `{0.14902, 0.20784, 0.12157, 1}`), opacity (`_Shallows_Opacity: 0.819`, `_Base_Opacity: 0.941`), depth thresholds (`_Deep_Height: 2.34`, `_Very_Deep_Height: 5.85`), smoothness (`_Smoothness: 0.776`), normal tiling/intensity (`_Normal_Tiling: 5`, `_Normal_Intensity: 0.152`), and top scrolling flow texture (`_Enable_Top_Scrolling_Texture: 1`, `_Scrolling_Texture` -> `imported/synty/pnb_core/textures/water_texture_02 1.png`, `_Scrolling_Texture_Opacity: 0.098`, `_Scrolling_Texture_Direction: {0.03, 0.22}`, `_Scrolling_Texture_Tiling: {1.28, 2.95}`).
   - **Observed at HEAD**: None of these fields appear in `water_stream.vmat` (`water_stream.vmat` only carries `TextureNormal "imported/synty/pnb_core/textures/waternormals_01.png"` and `TextureRoughness "[0.224000 ...]"`).

3. **FAILS (Dedicated Non-Volume Water Shader Absent)**:
   - **Assertion**: Project ships a compiled translucent flowing-water shader (`Assets/shaders/water_surface.shader` + `Assets/shaders/water_surface.shader_c`) supporting arbitrary sloped/curved 3D FBX river meshes without `WaterBody`, exposing all look parameters as Material Editor settings.
   - **Observed at HEAD**: `Assets/shaders/` contains only `foliage.shader`, `foliage.shader_c`, `foliage.vmat`; no water shader exists.

4. **FAILS (Visual Render Symptom in `shot-01-main-camera-1.png`)**:
   - **Assertion**: In `Demo.scene` overview (`Main Camera (1)` -> `shot-01-main-camera-1.png`), the winding rivers feeding and draining the central pond render as dark olive-green/amber translucent flowing water showing submerged riverbed stones/sand and subtle foam streaks matching `unity-camera-1-full-world-overview-meadow.png`, NOT opaque pale-white strips.
   - **Observed at HEAD**: `shot-01-main-camera-1.png` shows bright opaque pale-white/off-white strips along every river segment.
