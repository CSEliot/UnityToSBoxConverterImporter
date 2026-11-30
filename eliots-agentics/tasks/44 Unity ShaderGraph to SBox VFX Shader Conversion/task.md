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

#### S2 Review 2026-11-30 16:50
2026-11-30 16:50 - Verdict: changes required (S2a+S2b only; S1 not re-opened except golden compatibility)
Findings:

1. [Medium] `Editor/Core/ShaderGraphNodeTable.cs:21-23,32-38,48` — ten templates still call the positional `Input( node, int )` overload (Multiply, Add, Subtract, Divide, Power, Saturate, OneMinus, Lerp, Sine, BlockNode), so those inputs resolve by `m_Slots` LIST POSITION, not slot `m_Id`. Independent probe: scratch copy of `s2.shadergraph` with only Multiply `c…000f`'s `m_Slots` array reversed emitted `float t8 = 0.000000 * g_flTime;` instead of `t7 * g_flTime`, cascaded through every downstream block, and returned diagnostics `[]` — a silent value substitution. Real Foliage/Water lists happen to be in id order for these node types (0 out-of-order in both; only `Vector1Node`, which uses `Literal(node,1)`, is out of order), so this is latent, but the explicit "Input uses slot ids, not list positions" bar is not met. Fix: resolve these named inputs by `SlotId` (A=0,B=1,T=2,In=0) while keeping S1 bytes, or validate slot-list order in `ShaderGraphModelBuilder.Build` and emit `sg-unresolved-input` when it diverges. Evidence: `scratch/sg-s2-review/make_probes.py`, `.../probes/out-s2-reordered-slots/s2-reordered-slots.shader`, `.../slot_order.txt`.
2. [Low] `Editor/Core/ShaderGraphModel.cs:314-327` (`Swizzle`) — the `.b→.z/.rgb→.xyz/.g→.y` colour-letter mapping is generic and semantically equivalent (HLSL rgba/xyzw aliases), but the whole-vector case is matched case-sensitively as `RGBA`/`XYZW`. Probe renaming the fixture's output slot names to lowercase changed `t17` to `lerp( t5.x, t6, ... )`, produced a mixed float/float4 ternary and `m.Albedo = float3( t19, t19, t19 )`, with diagnostics still `[]`; value-changing and non-compiling under a different serialization spelling. Fix: compare case-insensitively and map multi-letter rgb strings generically, or report an unknown-output diagnostic. Evidence: `.../probes/out-s2-lowercase-swizzle/s2-lowercase-swizzle.shader`.

Passed gates (all independently re-run from the current working tree; evidence under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s2-review/`):
- `build.log`: harness `Build succeeded. 0 Warning(s) 0 Error(s)`; `editor-build.log`: offline editor compile exit 0, `0 Error(s)`, 22 warnings (all pre-existing CS1570/MSB).
- Two fresh `--shadergraph` runs each on s1/s2: exit 0; S1 sha256 = accepted `083138f8…`, `c5a1604b…`, `4f53cda1…`; S2 = `f51edb68…`, `b0834e19…`, `4f53cda1…`; all six `cmp` against goldens 0, and shader/diagnostics/manifest/stdout/stderr byte-identical between runs. Real Foliage: exit 0, `objects: 1404; nodes emitted: 156; properties: 75`, 7 `sg-unsupported-node` + 4 `sg-unsupported-block`, zero `sg-unresolved-input`.
- Oracle re-derivation from fixture nodes/edges (`derive.txt`, independent parser `derive.py`): `_S2_Offset` (0.25,0) + UV(0)×Vector2(1,1) → `t4`, `g_tS2Map.Sample(g_sAniso,t4)` → `t5`; ColorNode `m_Color` 0.2/0.4/0.6 → `t6`, Split.G(out#2) → `t30.y`; VertexColor→Split.B(out#3) `.z` `> 0.5` → `t34`, Remap(cos time,-1..1→0..1) → `t35`, Add(t9,0.5) → `t11`, scalar Branch → `m.Opacity`; NormalVector→NormalStrength(_S2_Strength)→lerp→NormalBlend → `m.Normal = t28`. Typed blocks `m.Albedo = t19.xyz`, `m.Emission = float3(t31,t31,t31)` (scalar broadcast), `m.Roughness = 1.0 - t16`, bool `g_bS2Leaf` with `Default( 1.000000 )`; no `float3(v,v,v)` on a vector. All 25 census rows are exercised by 47 fixture nodes/52 edges. Journal's "28 Unity types" undercounts: the table has 30 template keys.
- Probe `out-s2-sample-channels` wired sample R/G into Metallic/Occlusion: emitted `t5.x`/`t5.y`, proving channel outputs are distinct and not fixture-only. `out-unsupported-node` still reports `sg-unsupported-node` and emits a visible `float t0 = 0.000000;` stub feeding `m.Albedo`.
- Independent Dev gate: copied `s2.golden.shader` to `<game>\zz-sg-s2-review\s2.shader`, ran `ShaderCompiler.exe -f -s` with a Windows backslash path → exit 0, `(1/1) zz-sg-s2-review\s2.shader`, `Compiled successfully in 15 seconds`, `s2.shader_c` 190,033 B; broken control (`g_bS2Leaf`→`g_flMissingUniform`) → exit 1, E30015/E39999/E40003, no `_c`. Temp folder moved to `.../zz-sg-s2-review-moved`; `game/zz-sg-s2-review` absent. Logs: `compiler-*.stdout/.stderr`.
- Scope: `git status --short` shows no importer file or `Assets/` write from this slice, no git/editor action by the reviewer; S2 journals state NEW MAPPING / compile-only, no rendered parity claim. Reviewed sources are BOM-less (`Program.cs` retains its pre-existing CRLF).

Tree hashes re-derived at review time (`git hash-object --path=<path> <path>`, HEAD e3cb68d + working tree):
Tree: 30d18234c64cfab8e8eb01d668202bdf51c3b8ff Editor/Core/ShaderGraphModel.cs
Tree: 5c305d56719f73054e8bf1f805a53734bb930236 Editor/Core/ShaderGraphNodeTable.cs
Tree: 34e122ad553d65736099cbc6d9091a435f4c8720 Editor/Core/ShaderGraphEmitter.cs
Tree: da3ca40e32ff000eca2823d48298226745acaab0 Editor/Core/ShaderGraphManifest.cs
Tree: 3e874906f12b39bd7fe03ec1438aadeb6d0e56e5 Editor/Core/UnityShaderGraphConverter.cs
Tree: f60c828e7c07f9b206e3b26e278c7a137ad05d5d Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 443909001b14d6958e93549e4658f9104eae41fd Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.diagnostics.json
Tree: eb5a902ae6bbdbef6cfe372c3ad6950487af08b6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.manifest.json
Tree: 67d121b4b15fa9f73907ab0431450a0b8d166e42 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.shadergraph
Tree: fad145ab9db4b9b348b22d2e7ce122e1ffb2d3f7 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.diagnostics.json
Tree: be7905ff58ae62fb0266223154f7faed59e696d1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json

#### S2 Re-check 2026-11-30 16:56
2026-11-30 16:56 - Verdict: no further changes (S2 review findings only; settled S1/S2 evidence not reopened)
1. [Medium] RESOLVED — `ShaderGraphNodeTable.cs:21-23,32-38,48` now calls `Input( node, new SlotId( … ) )` with A=0, B=1, T=2, In=0 and Block input=0. Fresh `--no-incremental` harness build 0 warnings/0 errors. Re-running the reversed-slot probe with the rebuilt harness emitted `float t9 = t7 * g_flTime;` (no zero substitution), `diagnostics: []`, and the shader is byte-identical to the S2 golden except the source-name header line. Evidence: `scratch/sg-s2-review/recheck-build.log`, `.../recheck-reordered/s2-reordered-slots.shader`, `.../recheck-reordered/s2-reordered-slots.diagnostics.json`.
2. [Low] RESOLVED — `ShaderGraphModel.cs:314-332` now compares whole-vector names case-insensitively and maps any RGBA/XYZW spelling componentwise to xyzw. The lowercase-output probe now emits `float4 t17 = lerp( t5, t6, saturate( t16 ) );`, `float4 t19 = ( t0 ? t17 : t18 );`, `m.Albedo = t19.xyz;`, `m.AmbientOcclusion = t30.y;`, `diagnostics: []`; shader byte-identical to golden except the header. Compile-shape independently re-checked: copied that probe shader under `<game>\zz-sg-s2-recheck\lower.shader`, ran `ShaderCompiler.exe -f -s` with a Windows backslash path → exit 0, `(1/1)`, `Compiled successfully in 17 seconds`, `lower.shader_c` produced; folder moved to `.../zz-sg-s2-recheck-moved`, game folder absent. Evidence: `.../recheck-lower/s2-lowercase-swizzle.shader`, `.../recheck-compiler.stdout/.stderr`.
No regressions in settled gates: two fresh conversions of s1 and s2 still exit 0; all six outputs `cmp` 0 against their unchanged goldens, with sha256 `083138f8… / c5a1604b… / 4f53cda1…` (S1) and `f51edb68… / b0834e19… / 4f53cda1…` (S2). `REVIEWED? YES!` applies only to these current bytes; `DONE? NO!` remains because S3-S5 and the Director visual sign-off are outstanding. No code, git or editor changes were made during the re-check.

Tree: 472bb03b59df7a52f501ad62efcbe86246adac33 Editor/Core/ShaderGraphModel.cs
Tree: c7d817bfbf4f37a7114e9158079ab49880ad59af Editor/Core/ShaderGraphNodeTable.cs
Tree: 34e122ad553d65736099cbc6d9091a435f4c8720 Editor/Core/ShaderGraphEmitter.cs
Tree: da3ca40e32ff000eca2823d48298226745acaab0 Editor/Core/ShaderGraphManifest.cs
Tree: 3e874906f12b39bd7fe03ec1438aadeb6d0e56e5 Editor/Core/UnityShaderGraphConverter.cs
Tree: f60c828e7c07f9b206e3b26e278c7a137ad05d5d Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 443909001b14d6958e93549e4658f9104eae41fd Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.diagnostics.json
Tree: eb5a902ae6bbdbef6cfe372c3ad6950487af08b6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.manifest.json
Tree: 67d121b4b15fa9f73907ab0431450a0b8d166e42 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.shadergraph
Tree: fad145ab9db4b9b348b22d2e7ce122e1ffb2d3f7 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.diagnostics.json
Tree: be7905ff58ae62fb0266223154f7faed59e696d1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json

#### S2 Formatting Re-check 2026-11-30 17:05
2026-11-30 17:05 - Verdict: no further changes (formatting delta only; prior S2 verdict stands for current bytes)
`ShaderGraphEmitter.cs:128-129` now emits `\n` for empty COMMON-helper lines instead of `"\t" + line`. Independently rebuilt the harness (`--no-incremental`: 0 warnings/0 errors) and re-ran both fixtures: S1 and S2 shader/diagnostics/manifest all `cmp` 0 against their goldens. New `s2.golden.shader` is 4,011 B with sha256 `b66d1d8753fe74b0920aa8bb05ba321875286cdc31df24b8ccd912b9147b6189`. Against the pre-format copy in scratch, exactly 2 line pairs differ (lines 27 and 39: tab-only → truly blank); 141 lines on both sides and `[line.rstrip() for line in old] == [line.rstrip() for line in new]` is True, so no token, value or structural change. `git diff --check -- <reviewed files>` exits 0 (only LF/CRLF conversion warnings), i.e. the trailing-whitespace failure is gone. `REVIEWED? YES!` retained, `DONE? NO!` retained; S3-S5 and Director visual sign-off still outstanding. No code, git or editor changes made during this re-check.

Tree: 472bb03b59df7a52f501ad62efcbe86246adac33 Editor/Core/ShaderGraphModel.cs
Tree: c7d817bfbf4f37a7114e9158079ab49880ad59af Editor/Core/ShaderGraphNodeTable.cs
Tree: 135da5d18328a215a5ca6ffcd51695def7618b0e Editor/Core/ShaderGraphEmitter.cs
Tree: da3ca40e32ff000eca2823d48298226745acaab0 Editor/Core/ShaderGraphManifest.cs
Tree: 3e874906f12b39bd7fe03ec1438aadeb6d0e56e5 Editor/Core/UnityShaderGraphConverter.cs
Tree: f60c828e7c07f9b206e3b26e278c7a137ad05d5d Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 443909001b14d6958e93549e4658f9104eae41fd Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.diagnostics.json
Tree: eb5a902ae6bbdbef6cfe372c3ad6950487af08b6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.manifest.json
Tree: 67d121b4b15fa9f73907ab0431450a0b8d166e42 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.shadergraph
Tree: 5222dcc127552d7f73a239aa64a772b926956ad8 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: 0637a088a01e8ddab3bf3fa98dbe804cbde1a0dc Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.diagnostics.json
Tree: be7905ff58ae62fb0266223154f7faed59e696d1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json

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
