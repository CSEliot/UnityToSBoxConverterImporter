# Task 44 — Implementation Plan (planning-only turn, 2026-11-30)

Gate state: `status.md` already reads STARTED? YES! / CLARIFIED? YES! / HISTORY? YES! (Director resurrected and began the task). This turn writes only this plan: no importer code, no generated `Assets/` file, no git operation, no editor launch or import.

## 1. Discovery validated against the current tree

- `Editor/Core/` has 36 engine-free `.cs` files, all `namespace ImportUnityPackage`. New converter files must stay BCL-only (`System.*`, `System.Text.Json`) — the headless harness compiles `Editor/Core/*.cs` with a plain SDK project.
- `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph`: 50,137 pretty-printed lines, 1,404 top-level `{` objects (counted), `m_Nodes` at line 257, `m_Edges` at 1376, `m_Blocks` at 6787. The discovery's "concatenated JSON objects" is accurate; objects are referenced by `m_ObjectId` (string) / `m_Id` (int slot ids). Parser must use `JsonTextReader` with `SupportMultipleContent = true`, not `JsonDocument.Parse` on the whole file.
- `.shadersubgraph` assets exist (13; e.g. `PNB_Core/Shaders/SubGraphs/OceanWaveMask.shadersubgraph`, `TopDownProjection.shadersubgraph`) and share the same concatenated-object schema. GUID comes from the `.meta` sidecar, exactly as `.shadergraph` resolution already does.
- `Documentation/Unity-To-SBox-Automated/harness/harness.csproj:16` compiles `$(IUP_ROOT)/Editor/Core/*.cs`; `IUP_ROOT` guard at `:12-14`. `harness/Program.cs:92-126` is the argument parser, `:160+` the runner — a `--shadergraph` mode fits there.
- Shader compiler is present at `C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe` (+ `.dll`/`.runtimeconfig.json`). No Steam install at the usual path; the gate must use this Dev build or an explicitly supplied engine root.
- Existing shader knobs and dispatch confirmed: `Editor/Core/UnityMaterial.cs:23-28` `DefaultShader`, `:35-40` `FoliageShader`, `:159-168` `IsShaderGraph`/`ShaderGraphPath`, `:399-404` `ToVmat` fan-out (Foliage → Water → Glass → complex), `:536` and `:663` shader lines, `:713-744` `ToTmat`. Generated `.vmat` references the `.shader` source path, not `_c` (`Assets/shaders/foliage.vmat:5-7`).
- Graph detection/census confirmed: `Editor/Core/UnityImport.cs:165-182` guid/path resolution, `:324-334` per-material `IsShaderGraph`, `:378-396` `.vmat` emission + census, `:149-153` `Issue` → `ImportIssue.Unresolved` (`UnityImport.cs:19-31`, error severity only for `conversion-skipped` at `:22`), `:975-993` grouped report flush. `Editor/Core/UnityUrp.cs:263-309` owns `ShaderGraphMaterial`, classification strings (`:269-276`) and the grouped census line. `ImportPlan.cs:75` needs no change: graph assets are already in `archive.Assets`.
- Conclusion: the architecture in `00-shader-conversion-discovery.md` is feasible as written; corrections are (a) resolve each `m_ObjectId` from a single shared object index rather than re-parsing per node, (b) subgraph GUIDs must be resolved from `.meta`, and (c) the ShaderCompiler gate is a manual, opt-in compile check under the game root, not part of every import.

## 2. Architecture (data flow)

`UnityShaderGraphConverter.Convert(text, subgraphs, settings)` → `ShaderGraphDocument.Parse` (index of concatenated objects by `m_ObjectId`) → `ShaderGraphModel.Build` (properties, nodes, typed slots, edges, active `BlockNode` targets) → `ShaderGraphSubgraphResolver.Inline` (GUID→`.shadersubgraph`, depth/cycle capped, inputs re-bound) → reachability from active blocks + deterministic Kahn topological sort → `ShaderGraphNodeTable` templates emit SSA HLSL temps (`t0`, `t1`, …) via `ShaderGraphEmitter` into VFX `VS`/`PS` sections → `ShaderGraphManifest` emits `g_*` uniform declarations and `.vmat` key/values. Result: `ConvertedGraph { ShaderText, VmatKeys, Diagnostics, NodesEmitted }`. All ordering uses ordinal string compare and invariant numeric formatting so two runs are byte-identical.

- Node table: `IReadOnlyDictionary<string, Func<EmitContext, GraphNode, string>>` keyed by Unity node class from `m_Type`. Pure math nodes are data-driven rows (op string + input arity); special nodes (`PropertyNode`, `Vector1/2/3/4Node`, `SampleTexture2DNode`, `UnpackNormalNode`, `VertexColorNode`, `PositionNode`, `NormalNode`, `TimeNode`, `BranchNode`, comparisons, `TilingAndOffsetNode`, `LerpNode`, noise, `BlockNode`) get named handlers. Type promotion follows the widest input (`float`→`float2/3/4`). Unknown node → diagnostic + stub expression, never silent omission.
- Coordinate/uniform mapping: Unity Y-up metres → s&box Z-up inches via `MetresToInches` × and optional handedness flip; `Time` → `g_flTime`; vertex colour → `vMeshColor`; `_PropertyName` → sanitized `g_*` with UI type/group/colour space/default carried into the manifest.
- Block targets: `BaseColor`, `Normal`, `Metallic`, `Smoothness`→roughness (`1 - x`), `Occlusion`, `Emission`, `Alpha`, `AlphaClipThreshold` and vertex `Position`/`Normal`/`Tangent`. Unsupported target → diagnostic, not a fabricated value.

## 3. New files under `Editor/Core` (all new; no existing file edited this turn)

`ShaderGraphSettings.cs`, `ShaderGraphDocument.cs`, `ShaderGraphModel.cs`, `ShaderGraphSubgraphResolver.cs`, `ShaderGraphNodeTable.cs`, `ShaderGraphEmitter.cs`, `ShaderGraphManifest.cs`, `UnityShaderGraphConverter.cs`. Each is engine-free and compiles under the harness glob.

Later, small edits to existing files (integration, not new files): `UnityMaterial.cs`, `UnityImport.cs`, `UnityUrp.cs`, `harness/Program.cs`; plus new fixtures/goldens under `Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/`.

## 4. Integration points (exact file:line, applied in slice 4)

- `Editor/Core/UnityMaterial.cs:159-168` — add `ConvertedGraph`/`GraphShaderPath` state beside `IsShaderGraph`/`ShaderGraphPath`; `:399-404` — new first dispatch branch (gated by `ReplaceHandPorts`, default false, so Foliage/Water hand ports stay in force); create `ConvertedGraphVmat(...)` next to `FoliageVmat` (`:556`) using `ShaderGraphManifest` keys; keep `ConfigureShader` (`:276+`) unchanged.
- `Editor/Core/UnityImport.cs:165-182` — cache graph text and resolved subgraph GUIDs alongside `shaderGraphGuids`/`shaderGraphAssetPaths`; `:324-334` — attach converted graph to `UnityMaterial` when `ShaderGuid` matches; `:378-396` — queue one generated `.shader` document per graph GUID (deduped) and point the `.vmat` shader line at it; keep water companion at `:382-387`; `:149-153` — surface converter diagnostics through `Issue`; `:975-993` — one grouped conversion/unsupported line per graph.
- `Editor/Core/UnityUrp.cs:269-276` — extend classification strings to distinguish generated-graph from report-only; `:290-309` — reuse `ShaderGraphReport` for the census. No `ImportPlan.cs` change.
- `Documentation/Unity-To-SBox-Automated/harness/Program.cs:92-126` — add `--shadergraph <file> [--subgraphs <dir>] <outDir>` mode; `:160+` — print generated shader + JSON diagnostics and write outputs.

## 5. Error / unsupported reporting shape

- Converter diagnostic record: `(string Code, string NodeId, string NodeType, string Message)`. Codes: `sg-parse-error`, `sg-unsupported-node`, `sg-unsupported-block`, `sg-unresolved-input`, `sg-type-mismatch`, `sg-missing-subgraph`, `sg-subgraph-cycle`, `sg-graph-too-large`, `sg-conversion-skipped`.
- Importer mapping: `Issue( graphPath, code, "node <id> (<type>): <message>" )` → `ImportIssue` in `ImportResult.Unresolved`; warnings by default, `Error` only for `sg-conversion-skipped`. One grouped line per graph in the end-of-import report (never per-node spam). Unsupported nodes emit a stub plus warning under `WarnAndStub` (default); `Fail` aborts that graph only. No generated `.vmat` may silently fall back to `complex.shader` after a graph conversion was attempted.

## 6. Incremental slices and acceptance gates

1. **S1 — parser/IR/façade + tiny node table (ONE worker turn).** New: `ShaderGraphSettings.cs`, `ShaderGraphDocument.cs`, `ShaderGraphModel.cs`, `ShaderGraphNodeTable.cs` (Property/Vector1/Multiply/Add/Block only), `UnityShaderGraphConverter.cs`; harness `--shadergraph` mode; one hand-written fixture (~30 objects) + golden shader + golden diagnostics. No subgraph, no emitter beyond one `BaseColor` expression, no importer edits. **Gate:** harness builds 0 errors; fixture object count = expected; CLI output byte-matches both goldens; an unknown-node fixture reports `sg-unsupported-node`; two runs identical.
2. **S2 — emitter + manifest.** Add `ShaderGraphEmitter.cs`, `ShaderGraphManifest.cs`; expand table to ~25 math/color/UV nodes. **Gate:** generated `.shader` has `HEADER/FEATURES/MODES/COMMON/VS/PS`, deterministic `g_*` declarations with `UiType/UiGroup/Default`, golden diff for each fixture; ShaderCompiler gate run once on the S2 fixture (success + `.shader_c`, plus one broken negative control).
3. **S3 — subgraphs.** Add `ShaderGraphSubgraphResolver.cs`; resolve GUIDs from `.meta`, inline, detect cycles/depth. **Gate:** `OceanWaveMask` fixture inlines with zero `SubGraphNode` in IR; cyclic fixture reports `sg-subgraph-cycle`; golden unchanged for graph-free inputs.
4. **S4 — importer integration.** Apply section 4 edits; emit generated `.shader` beside generated `.vmat` when `ConversionEnabled` and `ReplaceHandPorts` are set; default off. **Gate:** harness full import of a graph-bearing package writes shader + vmat, vmat shader line resolves to generated `.shader`, `verify_output.py <outRoot> <outRoot>/imported` = `0 problems`, existing baselines unchanged with knobs off.
5. **S5 — fidelity pass on Foliage/Water graphs.** Extend table to ~60-100 nodes; explicit stubs/warnings for `CustomFunctionNode`, pipeline/script globals, `SceneDepth`/`SceneColor`; coordinate conversion. **Gate:** ShaderCompiler compiles both generated shaders (exit 0, `.shader_c` produced, hash recorded in journal), report shows no silent fallback, and a rendered A/B frame is requested from the Director before declaring visual parity (compile proves only that it compiles).

## 7. Headless compile / test surface (no editor, no import this turn)

- Build: `dotnet build {cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental` → 0 errors. New `Editor/Core/*.cs` files are picked up by the existing glob; no csproj edit needed.
- Converter test: `harness --shadergraph <fixture.shadergraph> [--subgraphs <dir>] <outDir>` → shader file + diagnostics JSON, diffed against goldens; `--help` updated with the mode.
- ShaderCompiler gate: copy generated `.shader` to `C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-shadergate-tmp/`, run `ShaderCompiler.exe -f -s <absolute path to copy>` from the game root; success = exit 0, "Compiled successfully", `.shader_c` next to the copy; failure = exit 1 with `error[E...]` and source lines. Budget ~70-120 s per run; run a deliberately broken copy once as a negative control; remove the temp folder afterwards. Files outside the game root are silently skipped. A green compile does not prove emitted values — golden-diff the generated text as well.
- Full-import regression: harness on an existing fixture + `verify_output.py`, as in archived task plans. Editor launch/import is explicitly not part of this turn and stays manual for fidelity sign-off.

## 8. Developer-tweakable properties (all named, none inline — Stylistic Task Notes)

In `ShaderGraphSettings.cs` (static properties with defaults): `ConversionEnabled = false` (opt-in until S4), `ReplaceHandPorts = false`, `GeneratedShaderSuffix = "_sg.shader"`, `GeneratedShaderFolder = "Imported/shadergraph"`, `UniformPrefix = "g_"`, `MetresToInches = 39.3701`, `FlipHandedness = true`, `TimeUniform = "g_flTime"`, `VertexColorInput = "vMeshColor"`, `NumericFormat = "F6"`, `MaxGraphBytes = 16 * 1024 * 1024`, `MaxNodesPerGraph = 5000`, `MaxSubgraphDepth = 4`, `UnsupportedPolicy = WarnAndStub`, `GroupUnsupportedLines = true`, `EmitCompileGate = false`, `DefaultPrecision = "float"`. Also reuse `UnityMaterial.DefaultShader`/`FoliageShader` and `UnityWater.WaterSurfaceShader` as the fallback paths; do not duplicate them.

## 9. Explicitly out of scope

- Hand-written Unity ShaderLab/HLSL (`.shader`) translation; `.shdrgrph` generation; multi-pass/GrabPass.
- Pixel-perfect Unity URP lighting parity — graph→s&box is a new mapping, not a port.
- Inlining arbitrary `CustomFunctionNode` HLSL, URP pipeline/script globals (`_WindDirection`, `BakedGI`, etc.), `SceneDepth`/`SceneColor` refraction fidelity: stub + structured warning only.
- Runtime C# component conversion, generated-asset publishing, editor UI, and changes to the hand-written `Assets/shaders/foliage.shader` / `water_surface.shader`.
- This turn: any importer code edit, generated `Assets/` file, git operation, editor launch, or import.

## 10. Blocking question

None. Defensible scope decisions taken: keep existing hand ports as the default until S5 fidelity evidence exists (`ReplaceHandPorts = false`); emit generated shaders but only rebind `.vmat` when conversion succeeds; treat ShaderCompiler as an opt-in gate, not an import-time dependency; all unsupported features are reported, never silently approximated. If the Director wants generated shaders to replace the hand ports immediately, that reverses the S4/S5 default and needs an explicit instruction.
