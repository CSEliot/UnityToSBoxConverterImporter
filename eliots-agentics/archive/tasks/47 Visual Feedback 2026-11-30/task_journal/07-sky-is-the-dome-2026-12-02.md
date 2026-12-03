# Task 47 - the ON sky is the converted Synty dome, not the generated 2D skybox

2026-12-02 20:24 - Task Master, first honest ON frames after the stale-index fix (task 44 journal 21).

## Test

Disabled the `Sandbox.SkyBox2D` component in `Assets/imported/.../demo.scene` (backup kept at
`cache/scratch/demo.scene.bak`), recompiled the scene, captured four frames, and compared the sky
pixels with the same frames before the change.

| | SkyBox2D on | SkyBox2D off |
|---|---|---|
| shot-04 top row | `(0,111,181)`, 177 distinct in top 20% | `(0,114,182)`, 1259 distinct in top 25% |
| shape | flat deep blue above a hard arc | flat deep blue above a hard arc |

Disabling the 2D skybox changed essentially nothing, so the visible sky is the converted Synty
sky dome mesh (`sm_env_skydome_01`, instance scale 50/50/67.37, material
`skybox_meadows_mat_01.vmat` -> generated `skydome_sg.shader`). The 2D `SkyBox2D` and its baked
`demo_iup_sky_gradient.tga` are behind it and irrelevant in this scene.

## Why the top is flat

The dome's gradient is `t = saturate( ( g_flOffset + unityY ) / g_flDistance )`, so it saturates at
`unityY = 1141.7 m` for the meadow material (offset 32.3, distance 1174). The captured top band is
one flat colour, i.e. the dome reaches past that height and everything above the iso-line is the
top colour; the visible arc is that saturation boundary, not a seam between two materials.

The Unity reference for the same camera is a smooth peach-to-blue procedural sky with no arc and no
dome - the scene's RenderSettings use Unity's built-in skybox, and the dome is invisible in Unity
because the camera is outside it and its faces are inward-facing.

## Consequence

The dome is on screen in s&box where Unity culls it, and its saturated top produces the arc. Two
candidate fixes, not applied:

1. Cull the dome as Unity does (make the converted model/instance invisible from outside: winding or
   cull-mode parity for inward-facing meshes), which would expose the 2D skybox gradient instead.
2. Keep the dome and stop the saturation (raise `g_flDistance` / lower the dome's height) so it
   becomes a gradient, accepting that it then differs from Unity's procedural sky.

Choosing between them is a look decision; the evidence above is what a decision needs. The scene
file was restored to `SkyBox2D enabled` and recompiled after the test.
