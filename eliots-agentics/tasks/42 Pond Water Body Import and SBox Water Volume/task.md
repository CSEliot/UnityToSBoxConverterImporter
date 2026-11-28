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


## Clarification Q&A


## Relevant History
- `0698d60`: Visual comparison of `shot-02-camera-2.png` vs `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` showed the pond water plane/surface rendering solid opaque light grey/white.


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
