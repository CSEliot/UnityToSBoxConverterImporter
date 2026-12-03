# Slice 4: Scene Rebinding and Attached Runtime Scripts

Status: NOT STARTED

## Goal
Port the scene-attached SyntyForest scripts and stop reporting them as unconverted.

## Anchors
- `Editor/Core/UnitySceneExport.cs:590-608`, `:845-851`
- `Editor/Core/UnityScriptPort.cs`
- `CameraHotkeySwitch`, `Generic_SimpleTranslate`, `Generic_WaterBob`

## Work
- Skip resolved ports in the scene unconverted census; keep `MonoBehaviour (script)` only for unresolved/external scripts.
- Port `CameraHotkeySwitch` with an explicit s&box input mapping; preserve `m_Hotkey` 1-4 per instance.
- Port `Generic_SimpleTranslate` and `Generic_WaterBob`; map time/random without Unity APIs.
- `WeatherControl`: report-only until generated foliage/water shaders expose wind/gale/intensity uniforms; do not fake the bridge.
- `HeightMapAssigner`: report by name as not convertible (class `HeightmapAssigner`, terrain tooling).

## Gate
- Demo scene emits 4 camera-switch components with `m_Hotkey` 1-4 preserved.
- Zero `MonoBehaviour (script)` lines for project-owned scripts; 12 package blocks report once as `code-external`.
- Ported scene compiles and loads in Dev.
