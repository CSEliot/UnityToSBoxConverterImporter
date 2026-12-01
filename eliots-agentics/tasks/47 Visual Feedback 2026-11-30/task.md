## Status: STARTED? YES! CLARIFIED? YES! HISTORY? YES! REVIEWED? NO! DONE? NO! WORKER: MASTER OTHER: Director visual feedback 2026-11-30 triaged; diagnosis/fix subagents pending.

## Task
Resolve the Director's visual feedback from the 2026-11-30 headful test.

### Description
Director feedback (verbatim):
- "The birch trees furthest LOD (3?) isn't correct."
- "The LOD 3 for Meadow trees is incorrect."
- "In the water, there are TWO "suns" reflecting in it. ??"
- "THe prop kites work in the /Dev/ import :)"
- "The rock colors look better but I think they're being powered by either an actual texture or shader so until that is implemented my feedback is only half good."
- "The shader on the water plane gameobjects is the wrong color."
- "The trunks are rendering in, good job!"
- "The terrain textures are too small by half. Like, the rocks i see in the texture are twice as small as they should be."

Direct-result items must be diagnosed against the current importer output and fixed or recorded with evidence. New-work items (rock shader dependency) attach to the shader-import task.

### Required work
1. LOD3: identify why birch and meadow LOD3 render incorrectly. Check the generated `.vmdl` LOD meshes, material remaps, UV extents, and source Unity LODGroup/FBX data. Fix the emitter if it is an importer defect; do not hand-patch generated assets.
2. Water double sun: identify both reflections (scene directional light, sky/envmap, water shader) and fix the importer/scene cause if it is ours; otherwise record an engine/scene constraint.
3. Water plane color: compare the generated water `.vmat`/shader parameters with the authored Unity water material; fix the importer mapping.
4. Terrain texture scale: measure the tiling/UV scale on the generated terrain materials against Unity and correct the factor (the Director sees rocks at half size, i.e. tiling doubled).
5. Rocks: record that the albedo fix is verified but full look waits on shader import v1.0; no further albedo change without evidence.
6. Kites and trunks: record as passing visual evidence.

### Work Review

## 2026-12-01 Director feedback (reopened)

"Everything except terrain is fucked. ... Cant see trees. Rocks are black. Sky has weird hexagon sun shader thing."

Terrain UV scale is the only passing item. Trees, rocks, and sky regressed with shader v1 ON; default OFF and an Import shaders toggle are pending. Ten parallel subagents are investigating the same failures from independent angles.

## Clarification Q&A
- 2026-11-30 Director feedback recorded verbatim above. Direct-result items are treated as critic findings; new-work items become tasks.

## Relevant History
- LOD threshold fix committed in `e3cb68d`; live `sm_env_bush_01` threshold is `27.944860649`.
- Rocks side/bottom triplanar fix committed in `e3cb68d`.
- Terrain material generation and water shader are in `Editor/Core/UnityMaterial.cs`/`UnityWater.cs` and generated vmats.
- Shader import v1.0 is task 46; rock and water look may be gated on it.

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
