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


## Clarification Q&A


## Relevant History
- `0698d60`: `shot-01-main-camera-1.png` showed both the pond and connecting rivers rendering opaque pale white; pond is tracked in Task 42 and rivers in this task.


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
