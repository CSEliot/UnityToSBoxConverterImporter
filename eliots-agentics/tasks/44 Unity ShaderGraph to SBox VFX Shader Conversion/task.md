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

#### S3 Review 2026-11-30 17:59
2026-11-30 17:59 - Verdict: changes required (S3 only; S1/S2 goldens re-verified byte-identical and not reopened)

1. [High] `Editor/Core/ShaderGraphSubgraphResolver.cs:229` — unconnected subgraph inputs lose their site-scoped property id. The unconnected-slot branch calls `ReplaceProperty( properties, mappedProperty, innerProperty with { Default = scalar, Components = values } )`; the `with` expression keeps `innerProperty.Id`, so the cloned uniform is stored under the raw subgraph id while the cloned `PropertyNode` keeps its remapped `siteId_innerId` id from `:204`. Independent scratch IR probe (`.../sg-s3-review/irprobe.out`) shows Water's Top Down Projection `_Offset` property stored as bare `79348b3da83b41b586971db340aee9f3` seven times while seven property nodes reference `<site>_79348b…`, and Panner `_UV` (`a67a3deacf2743cebd544c9f3270cd58`) likewise. This produces two of the three real-Water `sg-unresolved-input` diagnostics: node `ae8ec59fea82408eafc9cc98e2fa0df1_a4eed9e49efc41c78d646bbd0d2be58d` (Top Down Projection `_Offset`, unconnected input, its PropertyNode feeds `TilingAndOffsetNode`) → `Property ae8ec59f…_79348b3d… is missing from the graph file`, and node `7b339a85623c46198a27c0e804654e21_7cf1cb174d1c44439d6ad463fc8afc94` (Panner `_UV`, unconnected, feeds `AddNode`) → `Property 7b339a85…_a67a3dea… is missing from the graph file`. Both PropertyExpressions emit zero stubs, so the cloned uniform and the authored subgraph default are lost; seven duplicate raw property ids also collide in `ShaderGraphManifest` (`byPropertyId.TryAdd` first-wins, `ShaderGraphManifest.cs:36`). This is a real S3 defect, not an expected unsupported path (unlike the third diagnostic: parent `SampleTexture2DNode c5bda943…` genuinely has no texture edge on input slot 1 and its UV comes from unsupported `FlipbookNode`). Exact fix shape, no code edited here: include the remapped id in the copy, i.e. `innerProperty with { Id = mappedProperty, Default = scalar, Components = values }`, so the stored property id matches the PropertyNode's remapped `PropertyId`. Evidence: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s3-review/irprobe.out`, `.../irprobe/Program.cs`, `.../water_unresolved.out`, `.../binding_probe.out`, `.../runs/water/Water.diagnostics.json`, `.../check_runs.out`.
2. [Medium] `subgraphs/OceanWaveMask.shadersubgraph` node `b58f188d1aa5463cb5e25ee51d72ea5a` (`Vector3Node`) has three real incoming edges (from `SplitNode 1c1e2294…` slot 1, `RedirectNodeData 5ace3110…` slot 1, `AddNode 663811bb…` slot 2) and directly feeds SubGraphOutput slot 1, but `Editor/Core/ShaderGraphNodeTable.cs:28` maps `Vector3Node` to `VectorLiteral`, which reads only slot literals and never traverses connected inputs. The emitted golden therefore has `float3 t0 = float3( 0.000000, 0.000000, 0.000000 );` with no diagnostic — a silent value substitution on a real subgraph edge. The inlined IR itself is complete (scratch probe: 65 nodes total, 55 site-derived = 54 compute + `SubGraphOutputNode`, 64 edges, 0 `SubGraphNode`), so the 5-node emission is an emission/template gap, not missing inlining; the journal's "only literal constants" explanation is false for this fixture. Fix: either strengthen the fixture to use only literal constants on `Vector3Node`/`Vector2Node`, or make the literal templates report a visible diagnostic when an input slot has an edge (or traverse it). Evidence: `.../sg-s3-review/fixture_probe.out`, `.../runs/s3-a/s3-subgraph.shader`, `.../irprobe.out`, `.../check_runs.out`.

Passed gates independently re-run from the current working tree (all logs under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s3-review/`): harness `Build succeeded. 0 Warning(s) 0 Error(s)` (`build.log`); offline editor compile `22 Warning(s) 0 Error(s)` (`editor-build.log`); s1/s2 with and without `--subgraphs`, 12/12 golden `cmp=True`, stdout/stderr identical between modes, S1 shader sha256 `083138f83d1e4a9ca82f95852167a141c6602e7117761cad460958df67bf616f` and S2 shader `b66d1d8753fe74b0920aa8bb05ba321875286cdc31df24b8ccd912b9147b6189` (`check_runs.out`); s3-subgraph and s3-cycle two runs each byte-identical on shader/diagnostics/manifest/stdout/stderr, `inlined subgraphs: 1` and `2`, one `sg-unsupported-node`/SampleGradient and one `sg-subgraph-cycle`, zero surviving `SubGraphNode`; real Water exit 0, `inlined subgraphs: 16`, zero `SubGraphNode` in shader/diagnostics, 31 diagnostics (24 unsupported-node, 4 unsupported-block, 3 unresolved-input); cycle pair uses 32-char GUIDs `aaaa0000…0001` -> `bbbb0000…0002` -> repeated `aaaa0000…0001` (real A->B->A), no crash; Dev ShaderCompiler positive exit 0 with Windows backslash path and `_c` produced, fresh-folder negative exit 1 with E30015/E39999/E40003 and no `_c`, both temp folders moved to `.../zz-sg-s3-review-moved` and `.../zz-sg-s3-review-neg-moved` with game folders absent (`compiler-review-*.stdout/.stderr`). No importer, `Assets/`, git or editor changes were made by the reviewer. Not exercised before the tool cap: missing/duplicate-GUID runtime probes (implemented paths inspected in source only) and an independent BOM/LF scan; `REVIEWED? NO!` is set because findings require changes, `DONE? NO!` remains.

Tree: ba5c19ebb3758b6d86c9e36ae0b19706cef4c642 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 402193ed54c752d8d4268ae6cf7bf3c982f63643 Editor/Core/UnityShaderGraphConverter.cs
Tree: 80a48d51195b57fa46d958e3753d43c10649be36 Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 7fd9b0316d61bf895c771ea72e0b237bce02185b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.shadergraph
Tree: 85a63da3b26932f0780b918c241583dc91b1674b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.shadergraph
Tree: 73923a5732f781f737993f872987984a73800047 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: afec16ce4062ab4916e39f9612b517ae9e5c393e Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 033b0586a211b1bc888e2ed5816f1adfa2903800 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json
Tree: 6901ed32d75cea8dfd3400baa13a031f519d4d81 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.shader
Tree: dacf5458064e21b3f4aa3b3417852b2fac4e62aa Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.diagnostics.json
Tree: b464db55d75b5516a6f0d91126f366781309eef9 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph
Tree: 3931ee0e9f7a398a7c9375ad98af93bb8d537c85 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph.meta
Tree: 4b975553f2a5ab07fd1d90ce541de8e4e4aafba6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph
Tree: 46772d0c458a480b5f1640b0ac85501f5304af2a Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph.meta
Tree: a6d6a94dd7798aa9699762a76b72b7f427eb6a67 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph
Tree: 0cff5e3c22ed3f8d2191a13e4334b5820c053788 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph.meta

#### S3 Re-check 2026-11-30 18:14
2026-11-30 18:14 - Verdict: no further changes (both S3 review findings resolved; settled S1/S2 evidence not reopened, S4-S5 outstanding)

1. [High] RESOLVED — `ShaderGraphSubgraphResolver.cs:229` now clones the unconnected subgraph property with `Id = mappedProperty`, so the stored property id matches the PropertyNode's remapped `PropertyId`. Fresh scratch IR probe and harness run: real Water (16 inlined) reports exactly **1** `sg-unresolved-input`, node `c5bda943a6134644bb954c2c5ced7db4` / `SampleTexture2DNode` / "Texture input has no upstream PropertyNode" — the genuine parent graph case with no texture edge on slot 1 and an unsupported `FlipbookNode` on UV slot 2, i.e. the expected unsupported path identified in the original review. Neither `ae8ec59f…_a4eed9e4…` (Top Down Projection `_Offset`) nor `7b339a85…_7cf1cb17…` (Panner `_UV`) reproduces; no duplicate raw property ids remain. Evidence: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s3-review/recheck_runs.out`, `.../recheck-runs/water/Water.diagnostics.json`, source line 229.
2. [Medium] RESOLVED — `ShaderGraphNodeTable.cs:20-21,28-29` now uses `HasInputEdge`/`VectorInput` (`ShaderGraphModel.cs:385-396`), so connected components traverse edges while unconnected components stay literals. Fresh s3-subgraph run: `objects: 40; nodes emitted: 21; properties: 8`, `inlined subgraphs: 1`, zero `SubGraphNode` in shader/diagnostics/stdout, four visible `sg-unsupported-node` stubs (CombineNode, ClampNode, pipeline-global `_GaleStrength`, SampleGradient) and zero `sg-unresolved-input`. The emitted HLSL shows `float t4 = t1 * t3;` (no scalar `.xyz`) and `float3 t18 = float3( t7, t17, t6.z );`; the scalar-swizzle guard at `ShaderGraphModel.cs:319-321` (`WidthOf( temp ) <= 1` returns the scalar) removes the earlier E30027 shape. Dev ShaderCompiler positive exit 0 with backslash path and `_c` produced (173,876 B), no E30027; fresh-folder negative exit 1 with E30015 and no `_c`; temp folders moved to `.../zz-sg-s3-recheck-moved` and `.../zz-sg-s3-recheck-neg-moved`, game folders absent (`recheck-compiler-*.stdout/.stderr`).

Additional re-gates: fresh `--no-incremental` harness build `0 Warning(s) 0 Error(s)` (`recheck-build.log`); offline editor compile `22 Warning(s) 0 Error(s)` (`recheck-editor-build.log`); s1/s2 with and without `--subgraphs` still 12/12 golden `cmp=True` and stdout/stderr identical between modes, S1 shader sha256 `083138f83d1e4a9ca82f95852167a141c6602e7117761cad460958df67bf616f`, S2 shader `b66d1d8753fe74b0920aa8bb05ba321875286cdc31df24b8ccd912b9147b6189`; regenerated s3-subgraph golden shader `2cca1db6d761154404e088092c0b602409fb34bcfd775e56a57667d8a9915c3e` and diagnostics `68ab3fa8c1ce3120535f495fd106d874fca7ac443d53bdc3dbca124fc0a0075e` match two fresh runs byte-for-byte, manifest unchanged; cycle golden unchanged (`56d05ef8…`, `f5167be7…`), one `sg-subgraph-cycle` naming repeated GUID `aaaa0000…0001` after `bbbb0000…0002`, no crash, no surviving `SubGraphNode` in the shader. No code, git, editor, importer or `Assets/` changes were made by the reviewer. `REVIEWED? YES!` applies to these current bytes only; `DONE? NO!` remains because S4-S5 and Director visual sign-off are outstanding.

Tree: 6168098489c44718008a84b5e8d6fbd6a1bff0b1 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 402193ed54c752d8d4268ae6cf7bf3c982f63643 Editor/Core/UnityShaderGraphConverter.cs
Tree: 5b2cc6a72a3725c5dfd348d1f43aaade37157e90 Editor/Core/ShaderGraphNodeTable.cs
Tree: 466c2b554408ba413dda277677b6f9bd569451ed Editor/Core/ShaderGraphModel.cs
Tree: 80a48d51195b57fa46d958e3753d43c10649be36 Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 7fd9b0316d61bf895c771ea72e0b237bce02185b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.shadergraph
Tree: 85a63da3b26932f0780b918c241583dc91b1674b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.shadergraph
Tree: 746e8d4d20198233e7c771596c8c52b530e33715 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 19018198f57a737aa787180cfe3a0f88cd7f3ff9 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 033b0586a211b1bc888e2ed5816f1adfa2903800 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json
Tree: 6901ed32d75cea8dfd3400baa13a031f519d4d81 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.shader
Tree: dacf5458064e21b3f4aa3b3417852b2fac4e62aa Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.diagnostics.json
Tree: b464db55d75b5516a6f0d91126f366781309eef9 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph
Tree: 3931ee0e9f7a398a7c9375ad98af93bb8d537c85 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph.meta
Tree: 4b975553f2a5ab07fd1d90ce541de8e4e4aafba6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph
Tree: 46772d0c458a480b5f1640b0ac85501f5304af2a Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph.meta
Tree: a6d6a94dd7798aa9699762a76b72b7f427eb6a67 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph
Tree: 0cff5e3c22ed3f8d2191a13e4334b5820c053788 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph.meta

#### S3 Formatting Re-check 2026-11-30 18:23
2026-11-30 18:23 - Verdict: no further changes (formatting-only fixture/golden normalization; fresh harness build 0/0, s1/s2 shader + diagnostics raw-byte identical and manifest goldens identical after CR-only checkout normalization, git path-hashes unchanged at `eb5a902a…` / `be7905ff…`, s3/s3-cycle shader/diagnostics/manifest match goldens, water still 1 expected `sg-unresolved-input`, 16 inlined; evidence `.../sg-s3-review/fmt_check.out`, `.../fmt-build.log`; `REVIEWED? YES!`, `DONE? NO!` retained).

Tree: 6168098489c44718008a84b5e8d6fbd6a1bff0b1 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 402193ed54c752d8d4268ae6cf7bf3c982f63643 Editor/Core/UnityShaderGraphConverter.cs
Tree: 5b2cc6a72a3725c5dfd348d1f43aaade37157e90 Editor/Core/ShaderGraphNodeTable.cs
Tree: 466c2b554408ba413dda277677b6f9bd569451ed Editor/Core/ShaderGraphModel.cs
Tree: 80a48d51195b57fa46d958e3753d43c10649be36 Documentation/Unity-To-SBox-Automated/harness/Program.cs
Tree: 0c597c91baa1553a83a3f75cf3871e791d13829b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.shadergraph
Tree: 0465863c611bcff3846d0c9c55011890203a46f8 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.shadergraph
Tree: 746e8d4d20198233e7c771596c8c52b530e33715 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 19018198f57a737aa787180cfe3a0f88cd7f3ff9 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 033b0586a211b1bc888e2ed5816f1adfa2903800 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json
Tree: 6901ed32d75cea8dfd3400baa13a031f519d4d81 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.shader
Tree: dacf5458064e21b3f4aa3b3417852b2fac4e62aa Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.diagnostics.json
Tree: 4f4a2f500e19afa4cb18041feb83d73fc2a4780c Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph
Tree: 2c2bb80eba83e3eb01a4200368e572a27edc0879 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/OceanWaveMask.shadersubgraph.meta
Tree: fdbf7ed3554dd87ff34b586ff3400e2b9fb64c3e Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph
Tree: 46772d0c458a480b5f1640b0ac85501f5304af2a Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-a.shadersubgraph.meta
Tree: 5d3707a4e0513f6fff190524f5de1922dc8bbc03 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph
Tree: 0cff5e3c22ed3f8d2191a13e4334b5820c053788 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/subgraphs/s3-cycle-b.shadersubgraph.meta

#### Re-check 2026-12-01 17:00
2026-12-01 17:00 - Verdict: no further changes (emitter blocker set accepted as this cycle's commit; one Low advisory, no gate, capture or generated shader value affected)

Scope judged: the Shader Graph half of `HEAD c62e6eb` -> working tree — `ShaderGraphModel.cs`, `ShaderGraphNodeTable.cs`, `ShaderGraphEmitter.cs`, `ShaderGraphManifest.cs`, `UnityShaderGraphConverter.cs`, `UnityMaterial.cs`, the 7 regenerated goldens, and the `foliage.shader` -> `foliage_synty.shader` hand-port rename. The importer/report half is judged in the Task 46 entry and the captures in the Task 47 entry.

Independently re-run from this tree (not read out of the journals):
- Harness rebuild `dotnet build ... -c Release --no-incremental`: `Build succeeded. 0 Warning(s), 0 Error(s)`.
- Fixture gate: fresh `--shadergraph` conversions of s1, s2, s3-subgraph, s3-cycle and unsupported-node all exit 0, and every existing golden is byte-identical (`cmp` 0): s1 shader/diagnostics/manifest, s2 shader/diagnostics/manifest, s3-subgraph shader/diagnostics/manifest, s3-cycle shader/diagnostics, unsupported-node diagnostics. The 7 modified goldens are exactly the lines the emitter delta changes (FEATURES `Feature(...)`, PS `StaticCombo(...)` before the include, `RenderState( CullMode, ... )`, `SrgbGammaToLinear` vertex colour, `SafeDivide` replacing `max(b,1e-5)`, `saturate( floatN() )` broadcast, `#if S_ALPHA_TEST` clip, unsupported multi-output `float4` stub = 1).
- `Water.shadergraph` in graph mode exits 2 with one clean `error:` line on stderr and writes nothing — the new hand-port throw is contained by the CLI, not an unhandled exception.
- 13/13 Dev `ShaderCompiler` logs (`.../sg-gates/shadercompile/final2/`) each contain `(1/1)` + `Compiled successfully`; `negative.stdout` is the E30015 control with no `.shader_c`. That is the real compile gate for the new features/combos/render-state/`#if S_ALPHA_TEST` shape.
- Rename is content-preserving, not a rewrite: `git show HEAD:Assets/shaders/foliage.shader` is byte-identical to `Assets/shaders/foliage_synty.shader`; `Assets/shaders/foliage.vmat` `shader` points at the new name; no `water_sg.shader*` in either import tree; all reviewed `.cs` sources BOM-less (`75 73 69`); `git diff HEAD --check` clean.

1. [Low] `Editor/Core/ShaderGraphModel.cs` `SafeDivide` — neither operand is parenthesised: `$"{a} / ( {b} * {keep} + ( 1.0 - {keep} ) )"` with `keep = $"step( 1e-4, abs( {b} ) )"`. `RemapNode` is the only caller that passes a compound divisor (`"{inMax} - {inMin}"`), so the emitted line reads `... / ( 1.000000 - -1.000000 * step( 1e-4, abs( 1.000000 - -1.000000 ) ) + ( 1.0 - step( ... ) ) )` and the product binds to `inMin` alone. It is numerically correct wherever `|inMax - inMin| >= 1e-4` (the guard is then 1 and both parse to `inMax - inMin`), which is every live graph: all six `SafeDivide` lines in the ON output (`clouds_sg`, `foliage_sg`, `polygonshader_sg` ×2, `refractive_transparent_sg` ×2) plus the s2/s3 goldens have `1.000000 - 0.000000`, so no captured pixel or compiled shader is wrong today. It diverges only if a material sets Remap In Min == In Max (guard 0), where the fallback denominator becomes 2 instead of 1 and the remapped value is halved. Fix for a later pass: `$"{a} / ( ( {b} ) * {keep} + ( 1.0 - {keep} ) )"` and `keep = $"step( 1e-4, abs( ( {b} ) ) )"`, then regenerate the goldens and re-run the 13/13 compiler gate. Not blocking: the guard's stated purpose (no near-zero divisor, no NaN) is met and no current graph reaches the divergent branch.

Not claimed: rendered fidelity of the ON path (see Task 47's scope note), subgraph inlining past S3, and Unity reference parity.

Tree hashes at review time (`git hash-object --path=<path> <path>`, HEAD c62e6eb + working tree), every reviewed file:
Tree: 88fe7b280255f3821bdd51262ef136fdedcf8c57 Editor/Core/ImportPlan.cs
Tree: daf8c722c5373e1b19288e5ee7183883bc997ba4 Editor/Core/UnityImport.cs
Tree: db368ee1f761427cadb61410456536795eb67b2f Editor/Core/UnitySceneExport.cs
Tree: 821ef184c88d602f1d9350959f83cc60182ffde1 Editor/ImportAssetPreparation.cs
Tree: c79408a47dd4771508fe0fb9a96d66719251ab2a Editor/UnityPackageWindow.cs
Tree: b87c4d3f5fb408fac77a5c8ba4a0a937e4a41e0c Editor/Core/ShaderGraphEmitter.cs
Tree: bb52c6e1590d9275e31229984ed4868b7b2520f3 Editor/Core/ShaderGraphManifest.cs
Tree: 47c33ed63979a544208652e734b2ee47b1b397fd Editor/Core/ShaderGraphModel.cs
Tree: df5187d6df0dabf7ccfacb5b53a021e35946a97b Editor/Core/ShaderGraphNodeTable.cs
Tree: 4fb9ddba19525cf18d269d026262edb2fc387a8a Editor/Core/UnityMaterial.cs
Tree: fa734b5f0f25b730e8d075da138350ba4c7b7fcd Editor/Core/UnityShaderGraphConverter.cs
Tree: b5855230e9216b829c43a0aa3ab532729e88a726 Assets/shaders/foliage.vmat
Tree: 6cd572b9dd41c50e084484047bd614af0c1e0a44 Assets/shaders/foliage_synty.shader
Tree: bb02a45fca896226721f7618e1002721ee81b7b6 Assets/shaders/foliage_synty.shader.meta
Tree: dd0a6f23349ca24403e2d28f88c10b8825fae64a Assets/shaders/foliage_synty.shader_c
Tree: a35ddafdf700c0187bd68af78d2dd2da053e3b69 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: eb5a902ae6bbdbef6cfe372c3ad6950487af08b6 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.manifest.json
Tree: e315b35425ab096b350bf387adae640a8bc4651f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: be7905ff58ae62fb0266223154f7faed59e696d1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json
Tree: 88a6e5b439bde6c0a814af326e1ad3b50c527cdb Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-cycle.golden.shader
Tree: cb02bd2201b3c6358c46390e1700a238dc187cf1 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 149026c3143c01020fc9f5b978c34b91c75a4b4f Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/unsupported-node.golden.diagnostics.json

## Clarification Q&A
- 2026-11-30 03:44 Director (verbatim): "The last task (I think task 44?) was moved to archive when it should've been started instead. BEgin it, w you acting as Task Master (master.md)."
  Answered: Task 44 is resurrected into the live task set and begun under the Task Master. The archived copy stays untouched as history.
- An (Director 2026-12-01 15:11): begin fixes and code implementation; shader import stays opt-in until emitter fixes are proven.
  Answered: S4/S5 work resumes in this task and Task 46; default remains OFF; no new task created.


## Relevant History
- SyntyForest uses Unity URP Shader Graphs (`Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` and `Water.shadergraph`) whose material behavior (vertex-color dual-surface blending, flat-color noise variation, scrolling depth-faded water, etc.) cannot be expressed by stock `shaders/complex.shader` alone.
- Task 40 (`Assets/shaders/foliage.shader`, 245 lines) and Task 43 (`Assets/shaders/water_surface.shader`) ported subsets of those two specific graphs manually.
- Investigation on 2026-11-29 established that s&box cannot load Unity `.shadergraph` or ShaderLab `.shader` files directly despite both sides using HLSL expressions inside their shaders, and no packaged Unity-to-s&box / Source 2 VFX shader converter library exists on GitHub. However, `.shadergraph` -> VFX `.shader` transpilation is deterministically feasible (~1,500-2,500 LOC in C# covering parsed concatenated JSON, `.shadersubgraph` inlining, topological sort, ~60-100 node templates, and emitted `.vmat` uniform metadata).

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
