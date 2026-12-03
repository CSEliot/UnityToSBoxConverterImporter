# Task 44 - fixture goldens regenerated after the world-position remap (parent)

2026-12-02 17:47 - Task Master note. HEAD e2eb2e7, no git add/commit. Parent action, not a worker's.
Reason: worker note `17-sky-worldposition-remap-2026-12-02.md` proved the remap but could not touch
`Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/`, and round 1's note `02-wind-baseline-leafkey-header-2026-12-02.md`
had already recorded the `s3-subgraph` golden as stale from the `ShaderGraphPipelineGlobals` skip
("reported, not done"). A critic re-running the fixture gate would see red and could not separate the
two causes from a regression.

## What the parent ran

Built the current tree, then converted every fixture into a fresh scratch dir:

```
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
  -> Build succeeded. 0 Warning(s) 0 Error(s)

for each Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/*.shadergraph:
  harness.dll --shadergraph <graph> --subgraphs <fixtures>/subgraphs <scratch>/<name>
```

Scratch dir: `cache/scratch/sg-fixtures-parent-2`. Exits: dead-edge 0, s1 0, s2 0, s3-cycle 0,
s3-subgraph 0, truncated 2 (expected parse error), unsupported-node 0.

## cmp against the tracked goldens, before regeneration

| fixture | shader | diagnostics | manifest |
|---|---|---|---|
| s1 | SAME | SAME | SAME |
| s2 | DIFF | SAME | SAME |
| s3-cycle | SAME | SAME | (none tracked) |
| s3-subgraph | DIFF | DIFF | DIFF |
| unsupported-node | (no golden) | SAME | (none tracked) |

## Deltas, attributed

1. `s2.golden.shader` - the world-position remap only: the `SgUnityWorldPosition` COMMON helper (6
   lines) plus `float3 t24 = m.WorldPosition;` -> `SgUnityWorldPosition( m.WorldPosition )`. Nothing else.
2. `s3-subgraph.golden.shader` - two causes in one file:
   - remap: helper block plus `float3 t0 = SgUnityWorldPosition( m.WorldPosition );`
   - pre-existing round-1 skip: header `properties: 8` -> `6`, `g_vWindDirection` and `g_flGaleStrength`
     declarations removed and UI groups renumbered, `float t8 = g_flGaleStrength;` -> `0.000000`.
3. `s3-subgraph.golden.diagnostics.json` - one grouped `sg-pipeline-global` line replaces the
   per-node `Pipeline/script global '_GaleStrength' ...` line. Diagnostics count and the three
   unsupported-node entries otherwise unchanged.
4. `s3-subgraph.golden.manifest.json` - the two script-global parameters removed; UI groups renumbered.

No other golden moved. Regenerated files are LF-only (s2 157 LF, s3-subgraph 102 LF, diag 25 LF,
manifest 73 LF, 0 CR each) and `cmp` re-verified against the scratch outputs after copying.

## Consequence to surface, not fixed here

After the round-1 skip, `_GaleStrength` is no longer a material parameter: a graph that used it now
compiles its serialized default (0 in the fixture, 1.0 in the real Foliage graph). No engine uniform
of that name exists in `game/core/shaders`, so unlike `_WindDirection` there is no per-view value to
alias; the knob is simply gone from generated materials. That is a round-1 design point already in
front of the critic, not a product of the sky remap, and it is recorded here so the fixture diff is
not misread as a new loss.

## Still unproven

The remapped shader has not been through ShaderCompiler (no `.shader_c`) and no frame has been
rendered from it; `Assets/imported/shadergraph/*` is not regenerated because the Director-owned
editor (pid 49688) still holds the project. The next ON import will regenerate the live shaders with
this emitter.
