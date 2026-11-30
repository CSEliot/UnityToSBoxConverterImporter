## Task
Design and build a deterministic Unity Shader Graph (`.shadergraph` / `.shadersubgraph`) to s&box Source 2 VFX (`.shader`) converter library and importer integration for `unityimporterplus`.

### Description
Hand-authored s&box shader ports such as `Assets/shaders/foliage.shader` (Task 40) and `Assets/shaders/water_surface.shader` (Task 43) implement behavioral subsets of Unity Shader Graphs rather than 1-to-1 translations. Because Unity `.shadergraph` assets are serialized typed node DAGs targeting PBR outputs (`Albedo`, `Normal`, `Roughness`, `Metalness`, `Opacity`, `Emission`, vertex displacement), build a deterministic C# `.shadergraph`/`.shadersubgraph` transpiler targeting s&box VFX `.shader` (plus an automatic uniform mapping table so `UnityMaterial` binds `.mat` properties to generated `.vmat` parameters). Keep raw hand-written ShaderLab/HLSL (`.shader`) out of scope for this task unless separately requested.

See `task_journal/00-shader-conversion-discovery.md` for all verified discovery notes, Unity graph metrics (`Foliage.shadergraph`, `Water.shadergraph`), ecosystem references, architecture plan, and edge cases (`CustomFunctionNode`, URP pipeline/script globals, Y-up metres to Z-up inches conversion, headless `ShaderCompiler` gate).

### Work Review

2026-11-30 04:19 - Verdict: changes required
Reviewed S1 only: five new `Editor/Core` converter files, `harness/Program.cs`, and five fixture/golden files. Unrelated UnityLod/UnityImport/UnityMaterial edits were excluded. Independent verification, not golden compliance: derived the fixture's expected HLSL from the serialized DAG and compared it to the emitted shader; parsed the real 50,138-line `Foliage.shadergraph` with the shipped harness; rebuilt both the working and HEAD-baseline harnesses in scratch for a positional-CLI differential; re-ran malformed-input probes.

1. [Medium] `ShaderGraphDocument.cs:59-86` (`TopLevelObjects`) silently accepts a truncated concatenation. Probe: `s1.shadergraph` cut 120 bytes into its final edge object → harness exits 0, writes a shader headed `objects: 31; nodes emitted: 7`, and emits `[]` diagnostics; the unterminated tail object is simply dropped. The plan's `sg-parse-error` path never fires. Fix: after the brace scan, reject `depth != 0` / trailing non-whitespace with `InvalidDataException("sg-parse-error: unterminated serialized object ...")` so a corrupted graph cannot look like a successful partial conversion.
2. [Medium] `ShaderGraphModel.cs:68-75` builds every edge without validating either `m_Node` id against `doc.ByObjectId`, and `ShaderGraphEmitContext.Input` (`:119-132`) treats an edge with a dead target as "no edge" and returns the slot default. Probe: retarget the BaseColor block's input edge to `ffffffffffffffffffffffffffffffff` → 0 diagnostics, `nodes emitted: 0`, `m.Albedo = float3( 0.000000, ... )`; the whole graph vanishes with no warning. This is the `m_Id`-resolution diagnostic gap the review was asked to attack. Fix: validate both edge endpoints in `Build` and emit `sg-unresolved-input` naming the edge and missing node id (keep the existing stub behaviour downstream).
3. [Low] `harness/Program.cs:227-231` serializes diagnostics with `JsonSerializer` defaults, so on Windows the JSON uses CRLF while the shader and all reviewed sources are LF; the golden was stored CRLF, so the byte-match evidence is platform-specific and will fail on an LF host. Fix if byte-identity is meant to be portable: normalize serialized diagnostics to `\n` (or compare with `diff --strip-trailing-cr` in cross-platform gates). Not a defect for the Windows-only S1 gate.

Evidence that passes:
- Oracle re-derivation from `s1.shadergraph`: `Property(_Tint)=0.5` × `Vector1(2)` → t2; + `Property(_Offset)=0.25` → t4; × `Vector1(3)` → t6; active `SurfaceDescription.BaseColor` block consumes t6. The golden's `t0..t6` lines and `m.Albedo = float3(t6,t6,t6)` match exactly; the fixture does exercise PropertyNode (2), Vector1Node (2), MultiplyNode (2), AddNode (1), BlockNode (1) and the BaseColor descriptor. Golden is not an unexamined copy of current output: every value was re-derived from the fixture's node/edge objects.
- Real-graph parser check: 50,138 lines, 1,404 top-level objects, 1,404 distinct `m_ObjectId`s, all 1,404 objects parsed; 359 node refs, 75 property refs and 948 slot refs resolve through `ByObjectId`. Harness conversion of the real file exits 0 in 0.37 s with 1,404 objects reported and no `sg-unresolved-input` (12 diagnostics: 11 unsupported blocks, 1 unsupported node). Full Foliage conversion is S5, not claimed proven.
- Unknown-node fixture: `sg-unsupported-node` for `c000...0001` / `CustomFunctionNode`, visible stub `float t0 = 0.000000;` feeding `m.Albedo`; never silent. Cycle probe produces `sg-unresolved-input`; duplicate id and missing GraphData exit 2 with `error:` messages.
- CLI: `--shadergraph` needs one positional outDir; missing outDir, `--folders` misuse and missing flag value exit 2 with the new usage text. A HEAD-baseline harness and the working harness produce byte-identical stdout/stderr for the same positional empty-project invocation (`stdout_diff=0`, `stderr_diff=0`), so the legacy positional contract is intact.
- Build 0 warnings / 0 errors from a fresh isolated scratch build; golden `cmp` exit 0 for shader + both diagnostics; two-run determinism `cmp` exit 0 for shader, diagnostics, stdout and stderr. All 11 reviewed sources/fixtures are BOM-less. No importer file or `Assets/` file was written by this slice (`git status` shows only other-task artifacts there).
- Out of scope and still unproven: ShaderCompiler compile (`.shader_c`), shader rendering fidelity, subgraph inlining, importer integration and S2-S5 node coverage. No compile or visual claim is made for S1.

Tree: a24f8077d015db3547077837f7d7e5cc65b3fd8c Editor/Core/ShaderGraphSettings.cs
Tree: 9a8099a6c71468719087b08362a03051ed4eb762 Editor/Core/ShaderGraphDocument.cs
Tree: c45935bc832e3784645fdc79af9e88473278d24f Editor/Core/ShaderGraphModel.cs
Tree: f55364fdbd8e06ff0ee626f9b5831e9bb6af704a Editor/Core/ShaderGraphNodeTable.cs
Tree: 67129e887b76a74b19c41fa6999baa547cd98cbd Editor/Core/UnityShaderGraphConverter.cs
Tree: 302b25b737fe71678057720a6b85f6ae26c2d1ff Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: ea76d29c737c60cc04c7a3f30ed0aac38d5ff69c Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.shadergraph
Tree: c1d9fa2356af14d448d9976d0b6fc632ec653e00 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.shadergraph
Tree: 3c5e3502bd88c871dd08ba3f790e44c33df833cd Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.diagnostics.json
Tree: 149026c3143c01020fc9f5b978c34b91c75a4b4f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.golden.diagnostics.json

#### S1 Re-check (worker reply, 2026-11-30)
All three findings fixed in S1 scope; full evidence in `task_journal/02-s1.md` ("S1 Re-check").
- Truncation now throws `sg-parse-error`: `truncated.shadergraph` → harness exit 2, stderr names 31 parsed objects, output dir empty (no partial shader).
- Both edge endpoints validated against `doc.ByObjectId`: `dead-edge.shadergraph` → `sg-unresolved-input` / `GraphEdge`, edge 6 and dead id `ffffffffffffffffffffffffffffffff` named; stub retained downstream.
- Diagnostics serialized with LF: goldens regenerated; `unsupported-node.golden.diagnostics.json` = 242 B, 0 CRLF / 7 LF.
- Re-gate: build 0 warnings/0 errors (`.../s1-out/build-recheck.log`); unknown-node stub unchanged; real `Foliage.shadergraph` parses 1,404 objects, exit 0; golden `cmp` exit 0 for all three files; two-run determinism `cmp` exit 0 on 8/8 outputs; 13 files BOM-less.
- New probe fixtures: `truncated.shadergraph`, `dead-edge.shadergraph`. No importer, `Assets/`, git or editor operations. S2 not started.

#### S1 Re-check verdict
2026-11-30 04:39 - Verdict: no further changes (S1 findings only; settled evidence not reopened, S2 not started)
Fresh scratch rebuild of the current sources: `Build succeeded. 0 Warning(s) 0 Error(s)`. All three prior findings are resolved on independently re-run probes:
1. Finding 1 resolved: `truncated.shadergraph` → harness exit 2, stderr `error: sg-parse-error: unterminated serialized object or trailing non-whitespace after 31 objects.`, and the fresh output directory contains 0 files, so nothing is written before the error.
2. Finding 2 resolved: `dead-edge.shadergraph` → exit 0 with a visible `sg-unresolved-input` / `GraphEdge` diagnostic naming edge 6 and `ffffffffffffffffffffffffffffffff`; the shader falls back to `m.Albedo = float3( 0.000000, 0.000000, 0.000000 )` instead of silently emitting a clean-looking output.
3. Finding 3 resolved: serialized diagnostics are LF (`unsupported-node.golden.diagnostics.json` is 242 bytes, 0 CRLF / 7 LF); `cmp` exit 0 for `s1.shader`, `s1.diagnostics.json` and `unsupported-node.golden.diagnostics.json` against a fresh run.
Additional re-gates: two fresh runs match 8/8 outputs (shader, diagnostics, stdout, stderr for both fixtures); 13 reviewed/probe files are BOM-less; real `Foliage.shadergraph` still parses 1,404 objects with exit 0 and no `sg-unresolved-input` (full conversion remains S5). Importer/Assets show only the same unrelated other-task artifacts, no new S1 writes. Prior Tree hashes are stale for `ShaderGraphDocument.cs`, `ShaderGraphModel.cs` and `Program.cs`, and two new probe fixtures were added; fresh hashes below. ShaderCompiler, rendering fidelity, subgraphs, importer integration and S2-S5 remain out of scope and unproven.

Tree: a24f8077d015db3547077837f7d7e5cc65b3fd8c Editor/Core/ShaderGraphSettings.cs
Tree: 8a4daff79366bbfbd7f63c02ed6eacdf642abffe Editor/Core/ShaderGraphDocument.cs
Tree: c63cf5c3675266d9372bf7a3742b41c0016ef5da Editor/Core/ShaderGraphModel.cs
Tree: f55364fdbd8e06ff0ee626f9b5831e9bb6af704a Editor/Core/ShaderGraphNodeTable.cs
Tree: 67129e887b76a74b19c41fa6999baa547cd98cbd Editor/Core/UnityShaderGraphConverter.cs
Tree: ba0bd101567f307563975e345cc4da1a78601989 Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: a3223e544b052f68e3269f51634e0794d9945cf0 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/dead-edge.shadergraph
Tree: d396c7572cacb1b8b8d6f75a45bcf0d3c968f285 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/truncated.shadergraph
Tree: ea76d29c737c60cc04c7a3f30ed0aac38d5ff69c Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.shadergraph
Tree: c1d9fa2356af14d448d9976d0b6fc632ec653e00 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.shadergraph
Tree: 3c5e3502bd88c871dd08ba3f790e44c33df833cd Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.diagnostics.json
Tree: 149026c3143c01020fc9f5b978c34b91c75a4b4f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.golden.diagnostics.json

## Clarification Q&A
- 2026-11-30 03:44 Director (verbatim): "The last task (I think task 44?) was moved to archive when it should've been started instead. BEgin it, w you acting as Task Master (master.md)."
  Answered: Task 44 is resurrected into the live task set and begun under the Task Master. The archived copy stays untouched as history.


## Relevant History
- SyntyForest uses Unity URP Shader Graphs (`Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` and `Water.shadergraph`) whose material behavior (vertex-color dual-surface blending, flat-color noise variation, scrolling depth-faded water, etc.) cannot be expressed by stock `shaders/complex.shader` alone.
- Task 40 (`Assets/shaders/foliage.shader`, 245 lines) and Task 43 (`Assets/shaders/water_surface.shader`) ported subsets of those two specific graphs manually.
- Investigation on 2026-11-29 established that s&box cannot load Unity `.shadergraph` or ShaderLab `.shader` files directly despite both sides using HLSL expressions inside their shaders, and no packaged Unity-to-s&box / Source 2 VFX shader converter library exists on GitHub. However, `.shadergraph` -> VFX `.shader` transpilation is deterministically feasible (~1,500-2,500 LOC in C# covering parsed concatenated JSON, `.shadersubgraph` inlining, topological sort, ~60-100 node templates, and emitted `.vmat` uniform metadata).

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
