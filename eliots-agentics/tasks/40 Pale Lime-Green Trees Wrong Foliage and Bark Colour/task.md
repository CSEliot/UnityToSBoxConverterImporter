## Task
Fix the pale lime-green / cyan-mint trees in the imported SyntyForest `demo.scene` so their foliage and bark colours match the Unity reference screenshots.

### Description
In fresh HEAD (`0698d60`) runtime play captures under Dev `sbox-dev`:
- Unity `unity-camera-3-medium_density_trees-footpath-windmills.png` shows the birch/aspen grove along the footpath with warm autumn orange/gold foliage and white-and-dark birch bark.
- Unity `unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png` shows the tree on the central pond island with bright yellow-green foliage and a brown bark trunk.
- In s&box play captures (`shot-01` through `shot-05`), all of these trees render with washed-out pale lime-green / cyan-mint canopies AND wrong pale bark, whereas the oak trees render dark green.

Required work:
1. Trace the exact source `.prefab`, `.fbx`, `.mat`, and Shader Graph properties used by those pale lime-green / cyan birch and island trees in `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` vs what `UnityMaterial` / `UnityImport` emitted under `Assets/imported/`.
2. Write failing assertions showing the objective material/texture/color discrepancy before fixing.
3. Implement the fix cleanly in `Editor/Core/` (no `building` / `city--1` regressions, harness build 0W/0E, offline editor compile check 0E).
4. Run `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` (clear, reconcile, re-import, compile in Dev `sbox-dev`, and capture all camera views) and compare updated runtime frames against the Unity references.

### Work Review


## Clarification Q&A


## Relevant History
- `ff5182b` (Task 32): Suppressed flat-colour foliage tint darkening grass/foliage.
- `f43b3ba` (Task 34): Documented Tree Meadow 02 colour defect against `ff5182b`.
- `34a688b` (Task 35) and `95db7a7`: Kept `shaders/complex.shader` default; `foliage.shader` caused missing-trunk alpha clipping.
- Fresh `0698d60` capture showed two distinct tree looks remaining: pale lime/cyan birch + island trees (this task) and dark green trees missing trunks (Task 41).


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
