# Task 44 - ON path blocker: generated ShaderGraph shaders fail to create at runtime

2026-12-02 19:20 - Task Master. Parent finding, proven from the engine log; no code change yet.

## Symptom

Shaders ON, scene `demo`. Every surface bound to one of five generated shader files renders the
s&box red/black error checker. The sky is the most visible: all four 1920x1080 captures show the
sky as a two-colour (pure red / black) per-pixel dither, with G = B = 0 everywhere, instead of the
generated gradient. Pixel probe of `dev-loop-on2-2026-12-02/shot-04-camera-4.png`: the 30% top band
contains exactly two colours, `(112,0,0)` and `(170,0,0)`, 50/50.

## Proof it is a load failure, not a colour or gradient bug

`1-Engine-Builds/Dev/sbox-public/game/logs/sbox-dev.log`, from the run-2 import/compile session:

```
[engine/MaterialSystem] CMaterial2::LoadShadersAndSetupModes(1136):
  Error creating shader imported/shadergraph/skydome_sg.shader
  for material imported/synty/pnb_core/materials/skybox_mat_01.vmat!
```

Repeated 60 times for that material and 12 times for the meadow skybox material. Counting every
distinct pair in that log:

| shader | error lines |
|---|---|
| generic_basic_sg | 108 |
| skydome_sg | 72 |
| polygonshader_sg | 36 |
| generic_particlesunlit_sg | 36 |
| clouds_sg | 24 |

Five of the thirteen generated shaders fail; the other eight (foliage, generic_standard, decals,
particleslit, noisetest, refractive, new_shader_graph, skybox_generic) log no such error.

Independent confirmation that the material, not the frame, is broken: `asset_thumbnail` on
`imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/skybox_meadows_mat_01.vmat` returns a
pure red/black checkerboard, and so does `generic_triplanar_grass_01.vmat` (polygonshader_sg). The
same call on `generic_01_a.vmat` (generic_standard_sg) returns plain white, so the tool can render a
generated shader; the five failing ones are genuinely failing.

## What is ruled out

- Not staleness: every `.shader_c` mtime is later than its `.shader` (e.g. skydome 18:53:23 source,
  18:57:22 compiled), and all four files probed share the same `_c` header layout.
- Not the shader text header: the failing and working files have identical HEADER/FEATURES/MODES
  blocks (`F_ALPHA_TEST`, `F_TRANSLUCENT`, `Forward(); Depth();`).
- Not feature flags in the material: both a failing (`grass_texture_01.vmat`) and a working
  (`generic_01_a.vmat`) material set `F_ALPHA_TEST 1`.
- Not the world-position remap in this note's scope: the remap only changes gradient arithmetic; a
  material that cannot create its shader never runs the arithmetic. The red G = B = 0 output matches
  the engine error material, not any authored colour (the meadow skybox vmat is blue/white).

## Consequence for the ON read

The four run-2 captures are not evidence about shader-graph output: the sky, and every rock, terrain
or particle surface bound to the five failing shaders, are rendering the error material. The earlier
ON visual reads (session 194 and the Director's six-item feedback) were taken on trees this path, so
any "sky split" or "flat colour" observation on those surfaces needs re-reading once this is fixed.

## Next probes (not yet run)

1. Compare a failing `.shader_c` with a working one from the same compiler for their mode/combo
   table (the error is in `LoadShadersAndSetupModes`, so the combo set is the first suspect).
2. Try a minimal repro: copy `generic_basic_sg.shader` to a scratch shader with the PS body replaced
   by a constant return, compile, and see whether the material creates. Bisect the emitted body.
3. Check whether the Dev engine's ShaderCompiler version matches the Dev runtime (the loop compiles
   with the same install, so this should hold, but the Dev fork's material system is the one erroring).

## Run mechanics note

The run-2 `full` invocation aborted at its 480 s compile wait (`ABORT (timeout after 480s waiting for
editor readiness/compile)`) while the editor was still compiling 1302 `.shader_c`; `editor_status`
then read `IsCompiling false, LastCompileSucceeded true, Errors 0`. The four captures were produced
by running `dev_loop.py capture --execute` against the still-open editor. Future full runs should pass
`--compile-timeout 900`.
