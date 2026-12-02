# Task 44 - Render Face parity: Unity's m_RenderFace is now honoured by the generated shader

2026-12-02 21:20 - Task Master. Fixes the dome/shader-culling question; also corrects journal 07's
unsupported claim that Unity culls the sky dome.

## What Unity actually does

The Synty SkyDome shader graph sets its render state on the graph target, not on the material:
`SkyDome.shadergraph` object 34, `"m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget"`,
`"m_RenderFace": 2`. Unity's enum is 0 Front, 1 Back, 2 Both, so the dome is DOUBLE-SIDED in Unity.
`Generic_Standard.shadergraph` carries the same `m_RenderFace: 2`; `Foliage.shadergraph` is 0 (Front)
and relies on the material's `Cull Off` for two-sided leaves, which the importer already handles.

The prefab `SM_Env_Skydome_01.prefab` has no MonoBehaviour and a scale of 1 (the scene instance is
50/50/67), so the scene does not hide the dome either. The difference between Unity and s&box was in
the render state the converter emitted, not in the scene.

## What the converter did

`ShaderGraphEmitter` always emitted
`RenderState( CullMode, F_RENDER_BACKFACES ? NONE : DEFAULT )`, and no sky vmat carries
`F_RENDER_BACKFACES`, so the converted dome was single-sided where Unity draws both faces. The same
applied to every Generic_Standard material (also Both in the graph, no flag in the vmat).

## Fix

1. `ShaderGraphDocument.RenderFace` reads `m_RenderFace` from any serialized object (the target is a
   top-level object here, but the scan is recursive so a nested `m_Targets` layout works too).
2. `GraphModel` gained `RenderFace` (default 0); `ShaderGraphModelBuilder.Build` passes it, and
   `ShaderGraphSubgraphInliner` now carries it through - without that the inliner rebuilt the model
   and reset the value to 0, which is why the first attempt still emitted the old line.
3. `ShaderGraphEmitter` emits `RenderState( CullMode, NONE );` when `model.RenderFace == 2`; Front
   keeps the material-level feature so a material that sets `Cull Off` still wins.

## Gates

- Build: 0 Warning(s) 0 Error(s).
- Real graph: converting `PolygonGeneric/Shaders/SkyDome.shadergraph` now writes
  `RenderState( CullMode, NONE );` (line 64), where it wrote `F_RENDER_BACKFACES ? NONE : DEFAULT`
  before the fix.
- Fixtures: s1, s2, s3-cycle, s3-subgraph unchanged (`cmp` SAME); dead-edge / truncated /
  unsupported-node have no golden shader to compare and are unchanged in kind.
- Live tree not yet regenerated when this note was written: a full ON run
  (`dev-loop-on3-2026-12-02`, `--import-shaders --compile-timeout 900`) was started immediately
  after, which re-converts every graph with the new emitter, compiles, restarts the editor (journal
  21's staleness fix) and captures. The sky comparison against the Unity reference is the next read.

## Result of that run (21:16-21:17)

- Live shaders carry the mapping: `skydome_sg.shader:64` and `generic_standard_sg.shader:56` now read
  `RenderState( CullMode, NONE );`, while `foliage_sg.shader:59` keeps the material-gated
  `F_RENDER_BACKFACES ? NONE : DEFAULT` - Both graphs double-sided, Front graphs unchanged.
- Zero `Error creating shader` lines in the session log; report 1931 assets / 1706 converted /
  44 unresolved / 7 warnings / 10288 information, unchanged from the previous ON run.
- The sky did NOT change visibly with both sides drawn: camera 4's top band is `(0,110,180)` now
  against `(0,111,181)` before, with the same structure. So the visible dome was already the side
  being drawn, and the "hard arc" in the ai read is not a culling artefact. Rows across the sky
  change gradually (`y=8` `(0,110,180)` to `y=200` `(26,124,175)` at centre), which is a gentle
  gradient, not an edge; the read's arc is most likely the horizon haze band plus the eye grouping
  the flat top into a shape.
- What remains a real sky difference: the top of frame is far more saturated blue than the Unity
  reference's pastel sunset. That is a gradient-shape question (the dome's top colour dominates
  because the weight changes slowly near the zenith), not culling.

