## Task
Fix the dark green trees that are missing their trunks in the imported SyntyForest `demo.scene`.

### Description
In the fresh HEAD (`0698d60`) visual review, two main tree types are visibly spawning: the pale lime-green trees (Task 40) and dark green trees. The dark green trees are missing their trunks in the s&box render, whereas in Unity (`unity-camera-1`, `unity-camera-2`, `unity-camera-3`, `unity-camera-4`) every tree renders with a solid visible trunk supporting its canopy.

Required work:
1. Identify the dark-green tree prefabs/FBXs in `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest` and inspect their generated `.vmdl`, `.vmat`, `.prefab`, and `demo.scene` nodes on disk plus `sbox-dev.log` diagnostics (e.g., whether trunks are culled by `F_ALPHA_TEST` / opacity extraction on a trunk material slot, missing/unmapped material slot, zeroed scale, or LOD/mesh splitting).
2. Write a failing assertion reproducing the missing-trunk defect headlessly on the generated `.vmat` / `.vmdl` / `.prefab` outputs.
3. Implement the fix cleanly in `Editor/Core/` (0W/0E on Release `harness.csproj` and offline editor check, zero `building` / `city--1` regressions).
4. Re-run `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` and confirm trunks visibly render in fresh runtime play captures.

### Work Review


## Clarification Q&A


## Relevant History
- `95db7a7` (Task 39): Reverted `DefaultShader` back to `shaders/complex.shader` after `foliage.shader` ignored `TextureTranslucency` and clipped trunks; however, dark green trees in `demo.scene` still exhibit missing trunks on fresh HEAD import.


## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
