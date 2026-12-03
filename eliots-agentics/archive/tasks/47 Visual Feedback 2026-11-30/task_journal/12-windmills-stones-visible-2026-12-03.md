# ON run 7 (on6c): windmills and standing stones now render

2026-12-03 01:55 - Parent read of `dev-loop-on6c-2026-12-03` (full ON run, exit 0, 7 captures
01:44-01:46, import 1931/1706/44 unresolved/7 warnings/10369 info, compile 2004 `_c` 0 errors,
editor restart 53720 -> 55332).

Condition of this run: `Editor/Core/ShaderGraphManifest.cs` now emits `Channel( RGBA, ... )` for
colour textures (task 44 journal 24/25), and the live
`Assets/imported/shadergraph/generic_basic_sg.shader:61` reads
`Channel( RGBA, Box( TextureAlbedoMap ), Srgb )`.

## Camera results (vision read of the PNGs in the out-dir)

- Camera 5 (`shot-05-camera-5.png`): ONE large windmill left of centre, grey/white tower with dark
  timber frame, conical roof, four splayed legs and lattice sails; the only trees are tiny green
  clumps on the right horizon, so the windmill is many times taller than them. Matches the
  Director's reference composition. Sky is a pastel blue-to-pink gradient with flat pink cloud
  bands.
- Camera 6 (`shot-06-camera-6.png`): THREE windmills along the ridge: a large foreground-right mill
  with lattice sails comparable to or taller than the nearby trees, plus two smaller distant mills
  centre-ridge and left. Ridge, pale path and pink-grey rocks as in the reference.
- Camera 3 (`shot-03-camera-3.png`): three windmills visible behind the birch grove (one large on
  the right hill, two on the ridge), white birch trunks with autumn canopies, cobble-to-dirt path.
- Camera 7 (`shot-07-camera-7.png`): the stonehenge-style standing stones NOW RENDER (uprights,
  lintels, one rune-marked stone) but they are a saturated periwinkle blue, not the grey stone of
  the reference. The river is still a blown-out flat white ribbon with no depth or reflections.
  The golden grain field is still ABSENT: the slope is green grass with yellow flower speckle.

## Verdict per symptom

- Missing windmills: FIXED, proven in cameras 3, 5 and 6.
- Missing stonehenge stones: RENDERING now, but colour is wrong (blue) - new item.
- Missing grain field: still absent - still open.
- River overexposure / flatness: unchanged - still open.
- Stone colour is the new next defect: the stone material resolves to a blue tint. Same material
  family that was invisible before; check the Unity source material's `_BaseColor`/tint handling
  and the generated vmat's `g_vBaseColor`.

## Evidence

PNGs live in `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/dev-loop-on6c-2026-12-03/`
(shot-03/05/06/07) with the run's `manifest.json` and `import-report.json`. Copy out of scratch if
they must survive the 24 h prune.

## Addendum 2026-12-03 02:15 - grain field is not content loss (numeric check)

The 165 `SM_Env_CropField_Clump_01/02` prefab instances are all present in the imported scene and
their world positions match the Unity source exactly after the importer's axis map
(`sbox = (unity.z, -unity.x, unity.y) * 39.37`; spot check Unity (-27.271057, 2.2758522, -95.90123)
-> s&box (-3775.63, 1073.66, 89.60)).

The absence in camera 7 is a framing fact, not a missing asset:

- In the Unity source (`SyntyForest/.../Demo.unity`) the nearest cropfield prefab to Camera (7) is
  24-29 m away and `dot(forward, dir) <= 0.48` for ALL 165 instances, so no crop is inside that
  camera's frustum in Unity either.
- The s&box play-mode probe over the imported scene reproduces the same maximum (0.48, excluding
  two probe spawns at dot 1.00). Positions are not shifted: same world points both sides.
- A cropfield clump spawned 400 units ahead of Camera (7) in play renders correctly (golden seed
  heads and stems, `shaders/foliage_synty.shader`, alpha clip working).

So the salmon "field of grain" in the Unity camera-7 reference cannot be these prefab instances as
placed in Demo.unity today. It is either a reference frame shot with the camera moved, or terrain
texture paint. Director answer needed before this becomes an importer defect.

Physics follow-up (critic finding 2) is closed with numbers in task 44 journal 26; journal 11 here
now carries the corrected 26-model / 77-mesh / 51-added-block blast radius.

## Open items recorded after the 02:35 critic round (no code change)

- FOG RING: not fixed and not claimed. `sm_env_fog_ring_01` has no COLOR stream and
  `generic_particlesunlit_sg.shader:116-123` still multiplies by `i.vMeshColor.w`; no camera in
  1-7 frames it and it is not in the Unity reference either. Blocked on what s&box supplies for a
  missing COLOR0 (journal 06). Do not treat as a regression of this round.
- WIND: not fixed and not claimed. `Assets/shaders/foliage_synty.shader:64-65` ships
  `g_bFoliageWindEnabled Default( 0 )` / `g_flFoliageWindAmount Default( 0.0 )`, and the generated
  `foliage_sg.shader` MainVs is a passthrough, so ON-path foliage is static. Enabling wind would
  move the accepted OFF baseline frames; Director decision needed before it is turned on.
