# Shaders-ON round 3: run 7 captures, windmill scale proven, alpha fix proven, physics gate closed

2026-12-03 02:15 - Task Master (MASTER), closing the two follow-ups the 00:55 critic left open and
recording the run-7 evidence. No code changed in this step; the tree is the one run 7 imported and
compiled.

## Run 7 (dev-loop-on6c-2026-12-03) completed

```
full --execute --import-shaders --compile-timeout 1200
out-dir C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/dev-loop-on6c-2026-12-03
import  assets=1931 converted=1706 files=3033 changed=3033
        issues unresolved=44 warnings=7 info=10369
compile 546 s, 0 errors (2022 `*_c` files under Assets after the compile), then compile-restart (PID 53720 -> 55332)
capture editor ready after 199 s; 7/7 shots, exit 0
```

Captures (1920x1080): `shot-01-main-camera-1.png` ... `shot-07-camera-7.png` in the out-dir above.

## Follow-up 1 CLOSED: journal 11 blast radius corrected

`tasks/47 Visual Feedback 2026-11-30/task_journal/11-multi-mesh-rendermeshfile-fix-2026-12-02.md`
now carries the corrected scope: 26 multi-mesh-no-LOD-no-bodygroup models, 77 named blocks, 51 blocks
added (590 single-mesh + 26 old unnamed multi-mesh + 190 LOD/bodygroup blocks = the 806 pre-fix total;
590 + 77 + 190 = 857 post-fix). The earlier "only those three" reading is marked wrong.

## Follow-up 2 CLOSED: multi-block + physics shapes cover the whole model

Live Dev editor (PID 55332, demo scene, not playing), `run_csharp` against the compiled assets:

| model | meshes | physics part | shapes in part | model bounds | physics bounds span |
|---|---|---|---|---|---|
| sm_bld_windmill_01 | 2 | 1 | Meshes[1] | 306.75 x 373.10 x 510.03 | 306.75 x 373.10 x 510.03 |
| sm_bld_windmill_02 | 2 | 1 | Meshes[1] | 325.24 x 378.26 x 513.08 | 325.24 x 378.26 x 513.08 |
| sm_bld_warpgate_01 | 3 | 1 | Meshes[1] | 268.87 x 327.04 x 325.78 | 268.87 x 327.04 x 325.78 |
| sm_prop_gate_small_01 | 2 | 1 | Meshes[1] | 7.71 x 59.66 x 51.11 | 7.71 x 59.66 x 51.11 |
| sm_veh_steam_car_01 | 8 | 1 | Meshes[1] | 163.06 x 90.55 x 114.14 | 163.06 x 90.55 x 114.14 |
| sm_gen_prop_keypad_01 | 11 | 1 | Hulls[11], Parts[11] | 2.80 x 7.79 x 7.79 | 2.80 x 7.79 x 7.79 |

For the 5 `PhysicsMeshFromRender` models the embedded physics is one mesh shape whose bounds equal the
render bounds to the last decimal, i.e. the collider spans every render node, not one of them. For the
8 `PhysicsHullFromRender` models each split node becomes a hull (`HullPerMesh`): the keypad's 11 meshes
produce 11 hulls / 11 sub-parts, again one per node. Both branches compile 0 errors and load with
`Model.Load` valid. No model needed to stay on the single unnamed block.

## Render verdict from the 7 shots (vision-reviewed, with a pixel measurement)

- Camera 5: the near windmill is now the dominant object. Engine projected bbox of the nearest
  instance: rect 433 x 608 px (1575x850 game view); the same rect cropped from the 1920x1080 PNG is
  filled by the windmill silhouette top to bottom. on6b showed a 10-15 px cross on the horizon.
  Blades read as the bare lattice frame at this angle; camera 6 shows all four blades on three
  windmills, so the blade mesh renders.
- Camera 6: 3 windmills visible, all taller than the surrounding tree clumps, blade frames present.
- Camera 3: trees textured, windmills on the ridge, rocks pale (not black) - no regression flags.
- Camera 7: the stonehenge cluster now renders - 11 of the 12 stonearch/stonerunes/stonestack
  instances project inside the frame (sizes 38x74 up to 175x153 px). Trilithons, runes and stacks are
  present, flat pale blue-grey (matches the low-poly Unity look at this distance).
- Camera 1 overview: terrain, trees, rocks present; no checkerboard/magenta textures.
- Water (camera 2 and 7): still opaque milky white; no reflections/depth. Open item.
- Sky: pink cloud cards on a pale blue-grey gradient; flat grey horizon band. Open item.

## Camera 7 "missing grain field": NOT content loss

- The scene has 165 cropfield prefab instances (`SM_Env_CropField_Clump_01/02`); s&box has 165
  cropfield ModelRenderers. Spot positions on disk match exactly after the Unity->s&box axis map
  (`sbox = (unity.z, -unity.x, unity.y) * 39.37`): e.g. Unity (-27.271057, 2.2758522, -95.90123) ->
  s&box (-3775.63, 1073.66, 89.60).
- In the Unity source the nearest crop to Camera (7) is 24-29 m away at dot(fwd, dir) <= 0.48; NO
  cropfield instance lies inside that camera's frustum in Unity either (max dot 0.48 over all 165).
  The s&box probe reproduces the same maximum (0.48, excluding two probe spawns at dot 1.00).
- A cropfield clump spawned 400 units ahead of Camera (7) renders correctly: visible golden seed
  heads and stems, alpha-clipped foliage shader (`shaders/foliage_synty.shader`) working.
- Therefore the salmon field in the Unity reference frame cannot be these prefab instances as
  placed in Demo.unity today; either the reference was shot with the camera moved, or the "field" is
  terrain-texture paint. Needs a Director answer before treating it as an importer defect.

## Tree state

No commit. Working tree unchanged by this step: probes ran in play mode only, play stopped, scene has
no unsaved changes (`SceneHasUnsavedChanges: false`). Editor PID 55332 left running on demo.
