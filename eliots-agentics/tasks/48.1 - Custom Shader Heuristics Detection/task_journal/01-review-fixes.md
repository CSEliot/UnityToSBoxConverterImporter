# 48.1 review fixes - what changed, what the score now measures, and the re-run gate

2026-12-03 07:40 - Task Worker, answering the critic's `changes required` entry (2026-12-03 07:28).
Findings 1, 2, 3 and 5-10 fixed; finding 4 deferred to 48.2/48.3 with the reasoning recorded here and
in the task reply. Nothing staged, nothing committed.

## 1. Water rule now speaks the emitter's language

`ShaderReplacementRule.RequiredPropertyGroups` added: **AND across groups, OR inside one**. Evaluated in
`ShaderReplacementRegistry.Evaluate` after the AND `RequiredProperties` (both gates apply). The water rule
became:

```
{ _Shallow_Color | _Water_Shallow_Color }
{ _Deep_Color    | _Water_Deep_Color    }
{ _Very_Deep_Color | _Water_Very_Deep_Color }
```

which is exactly what `UnityWater.ResolveBodyRamp` (`UnityWater.cs:536-544`) accepts, so a project
declaring the `_Water_`-prefixed palette is now detected instead of keeping the generated route.

## 2. One authority for water, including the volume

`UnityWater.TryWaterBody` (`UnityWater.cs:387`) now calls `UnityShaderHeuristic.IsWaterSurface`.
Deleted as dead after that change: `UnityWater.IsWaterMaterial`, `UnityWater.IsWaterShaderGraphPath`,
`UnityMaterial.IsWaterShaderGraph`. `grep -rn "IsWaterMaterial\|IsWaterShaderGraph" Editor/ Code/` ->
no hits.

## 3. What confidence measures now

Scale: `BaseConfidence` 0.50 once every gate passes, `+ CorroboratorWeight (0.40) * hits/corroborators`,
`+ GraphStemBonus (0.10)` for a corroborating graph file name, capped at `MaximumConfidence` 1.0. All four
are named properties on the registry (finding 6); the per-rule base is 0.50 so corroboration has to move
the number, and glass declares 1.0 because its rule IS a trait predicate.

Consequence the floor can now bite: a gate-passing rule with **no** corroborators and no graph-name hit
scores 0.50, below the 0.70 `MinConfidence`, and does not fire. Two materials of the same rule land on
different numbers, and the report names both ends:

```
shader-heuristic: foliage-wind (Breeze / foliage wind) x40 -> shaders/foliage_synty.shader;
  confidence 0.83-1.00 (weakest 'Synty/.../LOD_Cards/Card_Tree_Meadow_02.mat' 3 required gate(s)
  present, 7/12 corroborating, graph 'Foliage'; strongest 'Synty/.../Plants/WildFlowers_03.mat'
  3 required gate(s) present, 12/12 corroborating, graph 'Foliage'); samples: ...
```

Water and glass report 1.00 (8/8 corroborators + stem; trait predicate).

## 4. Deferred: node-type fingerprint and alpha-test

Finding 4 asks for a graph fingerprint (node-type counts, alpha-test) in the signature. 48.1's scope is
the routing seam behind a no-behaviour-change gate; the fingerprint is evidence a RULE consumes, and
`UnityImport.cs:746-760` (`ConvertGraph`) is where the graph text is already parsed. It is deferred to
48.2 (foliage wind needs the vertex/wind nodes) and 48.3 (water needs the depth/foam nodes), recorded in
the task reply and in the signature's class comment so it is a re-scope, not a discovery.

## 5. Dead code removed (findings 5, 8, 9)

- `RequireShaderGraph` deleted (no rule set it, so no rule was graph-gated). Decision recorded: no
  graph-only gate - the library recognises a USE CASE, so a plain shader material carrying the foliage
  vocabulary matches (finding 10); zero such materials in this corpus.
- Signature trimmed to members a caller reads: `GraphStem`, `IsTranslucent`, `HasBoundColorTexture`,
  `Properties`, `Has`, `CountPresent`. Deleted: `ShaderName`, `ShaderGuid`, `GraphPath`, `IsShaderGraph`,
  `IsBackfaces`.
- `DetectionEnabled` and `TraceMatches` deleted (no caller). `MinConfidence` kept because `Match` reads
  it, documented as a policy floor with no CLI flag yet.
- `UnityShaderHeuristic.Describe` deleted (unused after the trace removal).
- `IsFoliageShaderGraph` renamed `IsFoliageUseCase`; single call site `UnityMaterial.cs:406` updated.
- `UnityMaterial.IsTerrainLayer` added (internal) so the unmatched report line splits `.mat` vs terrain
  layers from data, and the 217-vs-245 drift is fixed in `Summarise`'s doc.

## 6. Re-run gate after the fixes (both imports, same flags)

```
harness.exe --scenes -h --folders '*' --import-shaders <SyntyForest> <out>/Assets <out>/report.json
head -> scratch/t48/head          (HEAD code, unchanged baseline)
new  -> scratch/t48/new           (fixed 48.1 code; the pre-fix run preserved as scratch/t48/new-prefix)
```

| check | result |
|---|---|
| build | `0 Warning(s) 0 Error(s)` |
| `diff -r head/Assets new/Assets` | **exit 0, 0 bytes** (`tree3.diff`), 3033 files each side |
| Assets / Converted / Files | 1931 / 1706 / 3033 (set-identical) |
| Unresolved | 44 / 44, identical per-code breakdown |
| Warnings | 7 / 7, multiset delta empty |
| Information | 10369 -> 10373, delta = exactly the 4 `shader-heuristic:` lines |
| Completion.Errors | 0 / 0 |
| `ShaderHeuristics` | `{foliage-wind 40, water-surface 3, glass 6, unmatched 196}` |
| `.water.vmat` assets | 3 (volume gate unchanged by the authority swap) |
| `verify_output.py` | `checked 1634 files, 0 problems` |

Classification probe re-run (recorded-map re-implementation of `UnityMaterial.Parse`): water 3/3 with 0
false positives across the corpus, foliage 40/40 with 0 false positives - so the alias groups widened the
RULE without moving the routing SET.

Environment: no `sbox-dev.exe` was running; no editor launched; both imports ran headless into scratch
(`head/`, `new/`, `new-prefix/`), the Director's `Assets/imported` was not touched.
