# Task 47 - props and materials on the first honest ON frames: windmill scale, birch trunk, water

2026-12-02 21:10 - Task Master. All captures below are from
`dev-loop-props-2026-12-02`, `dev-loop-props2-2026-12-02` and `dev-loop-probe100-2026-12-02`.

## Windmills: present in the scene, ~100x too small

The scene has four windmill prefab instances under `Structures_01` (two `sm_bld_windmill_01`, two
`sm_bld_windmill_02`), each with a Position/Rotation/Name override whose target id matches the
prefab root exactly. Prefab root: scale 1, renderer enabled, model
`sm_bld_windmill_01.vmdl` (467 KB `_c`, one RenderMeshFile, FBX 778 KB, filter exception list
`SM_Bld_Windmill_01` + `_Blades_01`, both present as strings in the FBX).

They do not appear in any frame, including a 45-degree top-down capture centred exactly on
(-2456.29, 6212.19, 765.35) and on (1265.75, 2409.84, 231.10).

Decisive test: spawned the model directly with the editor's `spawn_model`, bypassing the prefab.

- scale 1: a thin white pole barely taller than a tuft, 100x smaller than the trees.
- scale 100 at the same spot: a normal windmill silhouette next to the trees (still untextured white).

So the model imports ~100x too small, and the prefab placement is not at fault. The tree pipeline
uses the same `import_scale = 0.01` and the same `ModelModifier_ScaleAndMirror 39.37`, and trees are
correct, so the cause is per-asset and not in the modifier. Ruled out so far:
`UnitScaleFactor` is 1.0 in both the windmill and the birch FBX, `FileScale`/`ScaleFactor` are 1.0 in
both, the Unity prefab and instance scales are 1.0 / 0.82, and the FBX .meta `globalScale` is 1 with
`useFileScale` 1. Next probe is the FBX's per-mesh geometry scale (the vertex array extent) for the
windmill versus a tree, since the file headers agree.

The spawned probes were saved into the live scene for the capture and then removed by restoring the
pre-capture scene file; the scene has been recompiled since.

## Birch trunks: the texture is right, the render washes it out

`tree_birch_mat_01.vmat` binds `TextureTrunkColor` to `birch_trunk_texture.png` (2048x2048, 5.9 % of
pixels darker than 120, i.e. real bark with dark bands) and its `.vtex_c` exists. A close capture of a
birch trunk shows a plain white-blue cylinder with no bands, so the bands are lost between texture
and screen: the material's `g_vTrunkTiling` is 2x2, and the s&box hand-port samples the trunk texture
with the trunk UVs. Candidate causes, not yet separated: the tiling repeating the bands out of
visibility, the mip chain averaging them away at that distance, or the trunk UVs in the converted
model not matching Unity's.

## Water: the largest visible gap

Unity camera 2 has an olive depth-coloured surface with a long golden reflection path, sky/tree
reflections and faceted ripples. s&box shows flat milky yellow-green with one round sun glint, no
reflection path, no environment reflection, a hard green shadow from the island tree. This is the
hand-port `water_surface.shader` feature set, not the wave-direction fix.

## Sky (for the record)

Disabling the `Sandbox.SkyBox2D` and recompiling changed the sky from (0,111,181) to (0,114,182):
the visible sky is the converted Synty dome, and its top is one flat colour. The earlier claim that
Unity culls the dome is NOT established: the Unity prefab has no MonoBehaviour and a scale of 1
(instance 50/50/67), so nothing in the prefab proves the dome is hidden there. What is established is
that the dome is the s&box sky and its gradient saturates. Record: journal 07 in this folder.
