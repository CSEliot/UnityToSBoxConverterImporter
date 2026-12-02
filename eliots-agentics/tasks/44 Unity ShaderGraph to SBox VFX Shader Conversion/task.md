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

#### Code Review 2026-12-02

2026-12-02 - Verdict: changes required

Scope judged: the shaders-ON fix round at HEAD e2eb2e7, Shader Graph half - `Editor/Core/ShaderGraphManifest.cs`, `Editor/Core/ShaderGraphModel.cs` (`ShaderGraphPipelineGlobals`, `TryEngineExpression`), `Editor/Core/UnityShaderGraphConverter.cs` (`sg-pipeline-global`), and the hand-port wind in `Assets/shaders/foliage_synty.shader` plus its rebuilt `.shader_c`. Full reasoning, evidence and the other three folders' findings: `eliots-agentics/review-critic-shaders-on-code.md`.

- [Medium] `Assets/shaders/foliage_synty.shader:56-63` - the wind defaults (`g_bFoliageWindEnabled` 0 -> 1, amount 0.0 -> 2.0 with range 0..30, noise scale 1.0 -> 0.02) also change the conversion-OFF path, because foliage is always routed to the hand port (`Editor/Core/UnityMaterial.cs:547`); the 2.0-inch amplitude is invented and the journal calls the look a first pass. Record it as a baseline change, or default the checkbox off and let the .vmat opt in.
- [Medium] `Assets/shaders/foliage_synty.shader:79-95` - `flLeaf` hardcodes 0.4 while the PS split uses `g_flLeafVertexThreshold < Default( 0.5 )` (`:143`, `:224`), so the comment's "same key as the PS" is false at the default; and the displacement has no height falloff, so the trunk base slides by 0.25 x amplitude. Use the property and pin the base.
- [Medium] `Assets/shaders/foliage_synty.shader_c` - shipped sha256 `bc4de5209d6dcbe0a7435ab09db7de716bb1090f538f89da31ec0fee12bc2e37` (305,982 B) is not the gated `3b554baa...` (305,880 B) recorded at `task_journal/08-wind-weather.md:77-78`; both `.shader_c` were rewritten 2026-12-01 23:56 with no journal entry. Re-record the hashes of the shipped bytes.
- [Low] `Assets/imported/shadergraph/foliage_sg.shader:2` - the header still says `properties: 75` after four script globals were dropped from the manifest; emit the parameter count so the dropped set is visible.
- Passes verified: `ConversionEnabled` still false (`Editor/Core/ShaderGraphSettings.cs:23`); the four changed `.cs` files are BOM-less and LF; `git diff --check` clean; `g_vWindDirection` is a real per-view member (`core/shaders/vr_common.fxc:34`) and the hand port compiles (`cache/scratch/sg-on-feedback/critic-on/foliage-compile.log`); the 13 generated shaders compile 13/13 with a negative control (`cache/scratch/wind-weather/shadercompile-final.log`); no generated `_sg` shader references `g_vWindDirection`, so the engine-expression half is unexercised rather than broken.

Hash form used for every line below: `git hash-object --path=Assets/shaders/foliage_synty.shader Assets/shaders/foliage_synty.shader`

Tree: 89eb6cf1f0b0c47c582094fe3e9457479f2b9d47 Assets/shaders/foliage_synty.shader
Tree: 96e23df4fa3b63e7c730e4e50ebd6843c54ea252 Assets/shaders/water_surface.shader
Tree: bf383abe0659f680534df3ed18b8cc943b28a4df Assets/shaders/foliage_synty.shader_c
Tree: 6c4d728f6ad298e4823344b0f640a20a89d5a411 Assets/shaders/water_surface.shader_c
Tree: 7ba95d72761030bb604a45641ab20b7ce677914b Editor/Core/ShaderGraphManifest.cs
Tree: 1765ce7d9ecac60a0f7c3ec0fc9a4e4336ac43f2 Editor/Core/ShaderGraphModel.cs
Tree: 80b85662b91b329b643a8b62bb06aa2d8ef25a76 Editor/Core/UnityImport.cs
Tree: e152503d5f11b1fa9e37e6c66bc29f9f8c745f32 Editor/Core/UnityMaterial.cs
Tree: 65ac3da1efb9a4aa360aa97b78ce15f857c17692 Editor/Core/UnitySceneExport.cs
Tree: ad21ad54bf454248a53c9f79e6944298abd9693f Editor/Core/UnityShaderGraphConverter.cs

Not marked REVIEWED; `status.md` untouched by this review.

#### Master note 2026-12-02 04:05 - contradicted finding, do not re-raise

Finding 9 of the 2026-12-02 code review ("Editor/Core/UnitySceneExport.cs is CRLF on all 1352 lines") is CONTRADICTED by the Task Master's own on-disk check: a carriage-return count over that file returns 0 across 1352 lines, so it is LF. The evidence auditor's whole-directory count (15 LF / 21 CRLF across 36 Editor/Core files) is a different scope and does not support this finding. Do NOT normalise it and do NOT re-raise it in the next review. Full record: eliots-agentics/review-critic-shaders-on-code-transcript.md and the 04:00 note in session-latest.md.

#### Sky Remap / Render Face / Loop Restart Review 2026-12-02 22:05

2026-12-02 22:05 - Verdict: changes required (the remap, Render Face parity, the goldens and the rendered symptom all pass; three fail-open defects in the new `step_compile` restart block remain)

Scope judged: HEAD `e2eb2e7` -> working tree, shader-graph half only - `Editor/Core/ShaderGraphDocument.cs`, `ShaderGraphModel.cs`, `ShaderGraphEmitter.cs`, `ShaderGraphSubgraphResolver.cs`, `UnityShaderGraphConverter.cs`, `ShaderGraphManifest.cs`, the 4 regenerated goldens, and `Documentation/Unity-To-SBox-Automated/dev_loop.py`. `UnityImport.cs`, `UnityMaterial.cs`, `UnitySceneExport.cs` carry the wider shaders-ON round and are judged in their own entries; `UnityPrefabExport.cs` was read here only as the authoritative axis map (its own diff is a collider comment).

Independently verified, not taken from the journals:
- Axis map: `UnityPrefabExport.cs:249` is `sbox = ( u[2], -u[0], u[1] )`, `UnitsPerMetre = 39.37` at `:27`. The emitted helper `float3( -sboxWorld.y, sboxWorld.z, sboxWorld.x ) / 39.37` round-trips (1,0,0), (0,1,0), (0,0,1) and (3.5,-7.25,11) to <1e-9, so it is the exact inverse including signs and the metre scale. Journal 17's `( z, x, -y )` was wrong; journal 19's correction is what is on disk, and no live shader contains the old body.
- Goldens: rebuilt the harness (`Build succeeded. 0 Warning(s) 0 Error(s)`), converted s1/s2/s3-subgraph/s3-cycle/unsupported-node/dead-edge twice into `cache/scratch/t44-critic-20261202`; all 11 tracked goldens `cmp` 0, run1 vs run2 byte-identical, dead-edge exit 0, truncated exit 2. Reading the four golden diffs against journal 18's attribution: s2 = helper block + `t24` wrap only; s3-subgraph = helper + `t0` wrap + `properties: 8 -> 6` + the `g_vWindDirection`/`g_flGaleStrength` declarations, `float t8 = g_flGaleStrength` -> `0.000000` and UiGroup renumber, with one grouped `sg-pipeline-global` replacing the per-node line. `_GaleStrength` is `0.0` in the fixture, so the literal is the graph's own default. Nothing unexplained.
- Render Face: 12 of 13 live shaders read `RenderState( CullMode, NONE )` (`skydome_sg.shader:64`, `generic_standard_sg.shader:56`), `foliage_sg.shader:59` keeps the feature ternary; the source graphs are Foliage 0 and Water/Clouds/SkyDome/PolygonShader/Generic_Standard 2, so Both/Front matches Unity. Only two `new GraphModel(` sites exist and both pass the value; the inliner's `subModel` (`ShaderGraphSubgraphResolver.cs:172`) is used for nodes/properties only, so a subgraph's own value cannot leak.
- Rendered symptom, from the frames themselves (not the pixel tables): `dev-loop-on2-2026-12-02/shot-04-camera-4.png` (19:05, pre-fix) is a flat saturated red sky over normally lit terrain - the error material journal 20 describes. `dev-loop-on3-2026-12-02/shot-04-camera-4.png` (21:17, corrected helper + restart, skydome `.shader` 21:02 / `.shader_c` 21:15) is a smooth vertical deep-blue-to-pale-horizon gradient, no checker and no hard arc. The `on3` stdout log shows the restart really ran (`restarting ... (PIDs [46376])`, ready after 210 s) before the four captures; the current engine log has 0 `Error creating shader` and 0 `Error opening shader`.
- Dry-run placement: the restart sits inside the `ctx.mutate`-wrapped `_compile`, so a dry run only prints the step line; the editor guard at `:488` is pre-existing. `py_compile` on `dev_loop.py` OK; `git diff --check` clean on every scoped path.

Findings:

1. [Medium] `Documentation/Unity-To-SBox-Automated/dev_loop.py:518-524` - the restart stops *every* `sbox-dev.exe` whose command line names the project, not the PID `_launch_editor_detached` returned, and `_stop_editor_pids` uses `taskkill /F` with no `SceneHasUnsavedChanges` check (contrast `step_clear_imported:352-359`, which calls `assert_no_unsaved_changes` first). Today's run killed only its own editor (`PIDs [46376]`), but the window is the whole compile (545 s on `on3`) and the Director routinely opens this project by hand, so a hand-opened editor with unsaved scene edits is force-killed without warning. Fix: keep the launched PID and kill only it plus its children, and run `assert_no_unsaved_changes` on any live PID outside that set before killing.
2. [Medium] `dev_loop.py:251-254,518-524` - the stop is fail-open. `_stop_editor_pids` polls 15 s then returns regardless, a second editor is launched, and `_wait_editor_ready` is equally satisfied by the survivor's status: the step can end with two editors on one project and capture from the stale-index session the restart exists to fix, with no error. Same shape at `:519`, `if live:` with no else, so a failed process query (decoded as UTF-8 in `_run_checked`, so a non-ASCII project path or a relative `-project` spelling yields no match) silently skips the restart. Fix: after the stop, `if find_editor_pids_for_project(ctx.sbproj): raise SystemExit(...)`; print or abort instead of skipping silently when no editor is found.
3. [Medium] `dev_loop.py:768` - `--compile-timeout` still defaults to 480 s while this project's own measured first start + 1302-shader compile is 545 s (`on3` log line 39), before the restart's 210 s. A default `full` run therefore always aborts inside `_wait_editor_ready` (journal 20 already hit it) and the mitigation exists only as "pass 900" in a journal. Fix: raise the default (>= 1200) or give the restart its own deadline instead of reusing `compile_timeout`.
4. [Low] `Editor/Core/ShaderGraphEmitter.cs:196` - Render Face 1 (Back) falls into the Front branch, emitting `F_RENDER_BACKFACES ? NONE : DEFAULT`, so it draws front faces exactly where Unity draws only back faces, with no diagnostic. Latent: 0 graphs in the Unity project use 1. Fix: emit a reversed-cull state or an `sg-unsupported-render-face` diagnostic for anything other than 0/2.
5. [Low] `fixtures/shadergraph/` + `ShaderGraphDocument.cs:32-47` - no fixture exercises Render Face (every fixture graph has zero `m_RenderFace`), so all four goldens still emit the ternary and the golden gate cannot catch a regression of the `NONE` line; only the real SkyDome conversion covers it. The scan also takes the first `m_RenderFace` in document order across all objects rather than the active target, and `GraphModel(... int RenderFace = 0)` is optional, so a new construction site would silently drop it. Fix: add an `m_RenderFace: 2` fixture with its golden, prefer the active target under `GraphData.m_Targets`, and make the parameter required.
6. [Low] `Editor/Core/ShaderGraphEmitter.cs:43-53` - the helper hardcodes `39.37` while the authoritative constant is `UnityPrefabExport.UnitsPerMetre` (`UnityPrefabExport.cs:27`); the comment names the source but nothing enforces it, so a later unit change drifts the shader silently. Fix: build the helper text from `UnityPrefabExport.UnitsPerMetre` with `CultureInfo.InvariantCulture` (task notes make DRY a priority).
7. [Low] `Assets/shaders/zz_probec.shader_c`, `zz_probec.shader.meta`, `zz_probec.vmat.meta` - untracked leftovers from the journal 21 probe: the shader and vmat are gone but a 34 KB compiled shader for a nonexistent source and two orphan `.meta` files remain, so a `git add -A` would ship them (journal 21 says probes and sidecars were moved out; probeA/probeB were). Fix: move the three files to the scratch probe folder like the others.

Not claimed: rendered parity against the Unity reference (the zenith is still more saturated than the sunset reference - journal 22's own read), shader-unit sanity for material-level `g_flOffset`/`g_flDistance` values, view/tangent Position spaces (still silently treated as world), the vertex stage (`MainVs` is still a passthrough), and the importer/report half of the round. `status.md` is untouched and `REVIEWED? NO!` stands because this entry requires changes.

Tree hashes at review time (`git hash-object --path=<path> <path>`, HEAD e2eb2e7 + working tree):
Tree: 8b9da2192f581ddde229360b42a994d75f57f3e1 Editor/Core/ShaderGraphDocument.cs
Tree: 046b41ec8c235b4c857973e0f2d89736194538e5 Editor/Core/ShaderGraphEmitter.cs
Tree: 69a4e5179a5015af364a7a70afb41f796ce3d3ec Editor/Core/ShaderGraphModel.cs
Tree: ee87707bbd5743062ae7a084bcf03adabea30998 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 7ba95d72761030bb604a45641ab20b7ce677914b Editor/Core/ShaderGraphManifest.cs
Tree: 9d1baa55f444811a4f439ca848f71d6e77528714 Editor/Core/UnityShaderGraphConverter.cs
Tree: 2ba3e6c312257f7d2ca31a2bbb276bd4b3002be2 Editor/Core/UnityPrefabExport.cs
Tree: 7a0a22c96c5455a441f417d561dce6212d1c4621 Documentation/Unity-To-SBox-Automated/dev_loop.py
Tree: 8a36ff7e8dd0da7c2e0a5599fd26e5de6eb6688b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: ce2365f50e6bac9216cf2ee85703d0c71de49984 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 6e56b78a7d7ffe0a5a5026b4c406f294e0162a57 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 059364d6db0494def4d7c6a625b25333a5326cba Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json
Tree: a35ddafdf700c0187bd68af78d2dd2da053e3b69 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader

#### Round 2 Review 2026-12-02 22:15

2026-12-02 22:15 - Verdict: no further changes (all three [Medium] findings of the 22:05 entry are closed on re-run probes; two [Low] residuals recorded for a later pass, neither blocking)

Scope judged: HEAD `e2eb2e7` -> working tree, the same shader-graph half as the 22:05 entry. The round-2 delta is exactly two files: `Editor/Core/ShaderGraphEmitter.cs` and `Documentation/Unity-To-SBox-Automated/dev_loop.py`. Every other path in the 22:05 Tree list re-hashes to the identical object (list below), so nothing settled there was reopened, and no golden changed in this pass. No code, `Assets/`, importer, editor or git change was made by this review.

Findings from 22:05, verified on the fixed tree:

1. [Medium] CLOSED - `Documentation/Unity-To-SBox-Automated/dev_loop.py:519-530`. The order is `get_editor_status` -> abort if it does not answer -> `assert_no_unsaved_changes(ctx, st)` -> `_stop_editor_pids(ctx, [pid])` -> re-query `find_editor_pids_for_project` -> `SystemExit` if anything remains. Only the PID `_launch_editor_detached` returned (`:495`) enters the stop list, so a hand-opened editor is never killed. Exercised directly with stubbed I/O on the loaded module (`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/t44-r2/probe_restart.py`): happy path call log `query_pids -> launch(1111) -> wait(True) -> cli(compile_status) -> editor_status -> stop([1111]) -> query_pids -> launch(2222) -> wait(False)`; `SceneHasUnsavedChanges: true` -> `SystemExit` exit 3 with no `stop` and no second `launch`; status `None` -> `ABORT: editor_status did not answer before the compile restart.` with no `stop`/`launch`.
2. [Medium] CLOSED - no fail-open relaunch and no silent skip. Same probe, stop-is-a-no-op scenario with an editor surviving: `... -> stop([1111]) -> query_pids` then `ABORT: editor(s) [4242] still running for fake.sbproj after the compile restart; refusing to launch a second one against the same project.` - launch count 1, not 2. The conditional wrapper is gone: `grep -n "if live"` hits only `step_reconcile:389`, so `step_compile` restarts unconditionally and an empty PID query can no longer skip the restart (the PID comes from the launch this step performed).
3. [Medium] CLOSED - `dev_loop.py:777` `--compile-timeout` default is `1200`, above the 545 s measured first start+compile and above 545 s + the 210 s restart; it still flows to `_wait_editor_ready` through `LoopContext.compile_timeout` (`:313`, `:807`).
4. [Low, 22:05 items 4/6/7] CLOSED. Render Face is a three-way switch at `ShaderGraphEmitter.cs:205-210`: `1 -> RenderState( CullMode, FRONT )`, `2 -> RenderState( CullMode, NONE )`, everything else keeps the `F_RENDER_BACKFACES ? NONE : DEFAULT` ternary. Probe: copies of `s2.shadergraph` with one injected `m_RenderFace` key (in the scratch dir, repo untouched) convert exit 0 and emit FRONT / NONE / ternary respectively. `FRONT` is an engine-used token (`game/core/shaders/terrain_brush.shader:100`). The unit guard exists at `ShaderGraphEmitter.cs:17-22` and is reachable: the type has an explicit static constructor (so it is not `beforefieldinit`) and `Body("SgUnityWorldPosition")` is the static member the emitter calls (`:176`); the s2 conversion emits that helper and exits 0, so the guard ran and passed. `Assets/shaders` contains no `zz*` path, `git ls-files Assets/shaders | grep -i zz` is empty, and the 15 moved probe files sit in `cache/scratch/zz-probes-moved`.

Independently re-run gates:
- `python3 -m py_compile Documentation/Unity-To-SBox-Automated/dev_loop.py` -> ok.
- `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=...` -> `Build succeeded. 0 Warning(s) 0 Error(s)` (4.94 s).
- Fresh conversions `cmp` 0 against goldens: s2 shader/diagnostics/manifest (sha256 `a25ea4912b7a4e179d8b09505dcddea1797b33355e4067f862b7ba1f5e934f7a`, `4f53cda1...b945`, `b0834e1956...d277`), s1 3/3, s3-subgraph 3/3, s3-cycle shader + diagnostics. So no Front graph byte moved.
- Live artifacts unchanged and still valid: the 13 `Assets/imported/shadergraph/*_sg.shader` read 12x `RenderState( CullMode, NONE )` plus `foliage_sg` keeping the ternary; no live graph has RenderFace 1, so the new branch obliges no regeneration. Rendered evidence for the underlying symptom is the 22:05 round's `on3` captures (red checker -> correct gradient); no new capture was supplied or claimed for this round, and nothing in this delta can alter those frames.
- All 12 reviewed files LF and BOM-less; `git diff HEAD --check` on the scoped paths exits 0.

Residual (recorded, not blocking):
1. [Low] `Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/` still contains no `m_RenderFace` at all (`grep -rln m_RenderFace` empty), so all goldens keep the ternary and the golden gate cannot see a `FRONT`/`NONE` regression. The journal's cost argument ("hand-authoring a graph asset ... is a bigger change") does not hold: injecting one `"m_RenderFace": 2` key into a copy of `s2.shadergraph` is what produced the passing probe above, so a tracked fixture + golden is a small, mechanical addition for a later pass.
2. [Low] `dev_loop.py:388-390` (`step_reconcile`) still calls `_stop_editor_pids(ctx, live)` on every live editor for the project with no `assert_no_unsaved_changes` and no post-stop re-query, i.e. the same hazard the 22:05 fix removed from `step_compile`. Pre-existing and unmodified by this round; the fix shape is identical (keep the launched PID, guard, assert the query is empty).

Note, not a finding: the `--import-shaders` passthrough now visible in `dev_loop.py`'s diff belongs to Task 46 (`task_journal/15-devloop-import-shaders-2026-12-02.md`) and was not re-reviewed here; `harness/Program.cs:121` accepts the flag.

Not claimed: rendered parity against the Unity reference and the Director's visual sign-off (still open), material-level `g_flOffset`/`g_flDistance` units, view/tangent Position spaces (still treated as world), the vertex stage (`MainVs` is still a passthrough), and the importer/report half of the round. `REVIEWED? YES!` set for these bytes; `DONE? NO!` remains.

Tree hashes at review time (`git hash-object --path=<path> <path>`, HEAD e2eb2e7 + working tree):
Tree: 8b9da2192f581ddde229360b42a994d75f57f3e1 Editor/Core/ShaderGraphDocument.cs
Tree: 052697be921f26b064671cb6de39bc6b7ee38958 Editor/Core/ShaderGraphEmitter.cs
Tree: 69a4e5179a5015af364a7a70afb41f796ce3d3ec Editor/Core/ShaderGraphModel.cs
Tree: ee87707bbd5743062ae7a084bcf03adabea30998 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 7ba95d72761030bb604a45641ab20b7ce677914b Editor/Core/ShaderGraphManifest.cs
Tree: 9d1baa55f444811a4f439ca848f71d6e77528714 Editor/Core/UnityShaderGraphConverter.cs
Tree: 2ba3e6c312257f7d2ca31a2bbb276bd4b3002be2 Editor/Core/UnityPrefabExport.cs
Tree: f820025573757f4463fdfdfe25a65ec4e74d7907 Documentation/Unity-To-SBox-Automated/dev_loop.py
Tree: a35ddafdf700c0187bd68af78d2dd2da053e3b69 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 8a36ff7e8dd0da7c2e0a5599fd26e5de6eb6688b Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: ce2365f50e6bac9216cf2ee85703d0c71de49984 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 6e56b78a7d7ffe0a5a5026b4c406f294e0162a57 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 059364d6db0494def4d7c6a625b25333a5326cba Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json

#### Multi-mesh RenderMeshFile Review 2026-12-03 00:55

2026-12-03 00:55 - Verdict: no further changes (the one-line condition change and the vmdl bytes it writes are correct; two Medium items are follow-ups the Master closes with the in-flight run - a collision check on multi-node models and a correction of journal 11's "only those three" scope claim - and neither requires another edit to `Editor/Core/UnityImport.cs`)

Scope judged: HEAD `e2eb2e7` -> working tree, `Editor/Core/UnityImport.cs` only, current blob `cb0c4041fca3d03583451e1be163f086c59ea236`. Against the previously reviewed blob `80b85662b91b329b643a8b62bb06aa2d8ef25a76` the delta is exactly the `ModelDocument` hunk at `:1782-1786` (two comment lines plus `|| meshes.Length > 1`); the warning-policy block and the `ApplyWarningsPolicy` call sites are the already-reviewed bytes and were not reopened, and no settled finding from the earlier entries or the two Master notes was re-raised. **Rendered validation is explicitly out of scope here** - a full ON validation run is in flight (python pid 4900 / sbox-dev pid 50868) and I ran no harness, no `dev_loop.py`, no editor, and wrote nothing under `Assets/imported`; the fix is judged on the code and on the generated `.vmdl` bytes already on disk, and the frame comparison belongs to the Master's capture.

Independently verified on disk (not read out of the journals):
- Code path read at `:1705-1714` (helper) and `:1744-1786` (call site). The named branch passes `name = m`, the same `filename`, `filter = new[] { m }` with `excludeByDefault = true` and the same `scale`; `remaps` stay on the single `DefaultMaterialGroup`, so material remapping is unaffected by splitting the render nodes. `meshes.Length == 0` still takes the unnamed block with `exclude_by_default = false` and an empty list, and a single mesh still takes the unnamed block with one entry - both branch bodies are byte-for-byte the pre-change text, so single-mesh output cannot move.
- `:1751` proves `lodGroups.Length > 0` requires `levels.Length > 1`, i.e. at least two meshes, so the new term is a strict superset of the old condition: no model loses the per-mesh layout and none gains it spuriously.
- Generated bytes, whole corpus: 677 `.vmdl` under `Assets/imported`, 857 `RenderMeshFile` blocks; every one of the 857 has `exclude_by_default = true`, an `exception_list` of exactly **one** entry, and `import_scale = 0.01`; 590 unnamed (single-mesh models, unchanged path) and 267 named. No block anywhere lists two meshes, and no block has an empty list.
- The three reported models (mtime 00:43, i.e. written by the in-flight full run): `sm_bld_windmill_01.vmdl` 2 blocks `SM_Bld_Windmill_01` / `SM_Bld_Windmill_01_Blades_01`, sha256 `6085276568e62d4bdb2cbf7f6900fca871a86fdbca1c01ec4853a6397e6a09b6` (equal to the generator's logged `.iup` hash `6085276568E6` in task 47 journal 11, so these bytes are this code's output); `sm_bld_windmill_02.vmdl` 2 blocks, `7eb7d4885fcaef2abac0d3fdbc11ac51419e4bdbda8e505bdf6df3a5ef3a4cb9`; `sm_bld_warpgate_01.vmdl` 3 blocks, `62fdbfb991f2a35dbc6d18f23f742d22a3389bdf19fc8e68b9522db65362f53c`. Each block names one mesh, filters one mesh and applies `0.01` once, which is the arithmetic inverse of the reported `0.01^N` (windmill 1e-4, warpgate 1e-6).
- Single-mesh spot checks still one unnamed block: `sm_bld_stone_cabin_01.vmdl`, `sm_env_background_hill_01.vmdl`; a formerly-split-by-name example that keeps its blocks: `sm_bld_base_wall_window_01.vmdl` (2).
- No debug instrumentation: `grep -c 'Console.Error.WriteLine' Editor/Core/UnityImport.cs` = 0. Scoped `git diff --check -- Editor/Core/UnityImport.cs` exits 0. File is 1842 lines / 110,785 B, 0 CR bytes (LF), no BOM (`75 73 69`), tab indentation; the new comment sits in the same voice as the bodygroup comment above it. `Assets/imported` is gitignored (`.gitignore:8`), so the regenerated vmdls carry no commit weight and get no Tree line.

Findings:

1. [Medium] `tasks/47 Visual Feedback 2026-11-30/task_journal/11-multi-mesh-rendermeshfile-fix-2026-12-02.md:53-59` - "only those three were multi-mesh in one block" understates the change by an order of magnitude. The 857 blocks partition as 216 named blocks on models that were already per-mesh (bodygroups or >1 distinct `LOD\d` level) and 51 blocks on **25** models that have neither and therefore could only have emitted one unnamed block before this change: 857 - 51 = **806**, exactly the pre-fix block count the note records. So the note's scan number is right and its scope clause is wrong; the visible-in-frame three were the symptom, not the class. The 25 include `sm_gen_prop_keypad_01` (11 blocks, was 0.01^11 = 1e-22), `sm_veh_steam_car_01` (8), `sm_gen_env_skyline_01` (4), the chests/levers/buttons/clock/pipe-valve set, `sm_prop_waterwheel_01` (+ its mirror), `sm_prop_handcart_01`, the fence gate sets, `sm_bld_base_wall_window*`. Fix (documentation, no code): restate journal 11 and the commit/PR note as "25 multi-mesh models, 51 blocks split", and tell the visual round to expect those props to change size or appear - a reviewer comparing frames will otherwise read a now-correct keypad or steam car as a new regression.

2. [Medium] `Editor/Core/UnityImport.cs:1784` - the split newly creates the "more than one `RenderMeshFile` + `PhysicsMeshFromRender`" combination on 13 models (windmill_01/02, warpgate_01, gate_small_01, steam_car_01, keypad_01, chest_01, clock_01, button_01/02, lever_01/02, switch_01) and this corpus has **no** prior instance: every multi-block model before this change had a LOD group or bodygroups and **0** of them carry a physics shape. If `PhysicsMeshFromRender` binds one render node (or keys hulls per node) rather than the whole render list, collision silently becomes partial or absent on exactly the props the fix enlarges, and no captured frame would show it. Fix: close this with the in-flight run, not with a code edit - confirm the ModelDoc compile of `sm_bld_windmill_01.vmdl`, `sm_bld_warpgate_01.vmdl` and `sm_gen_prop_keypad_01.vmdl` and their physics in ModelDoc. If it does bind per node, keep these models on one unnamed block and compensate the scale instead (`import_scale = 0.01^(1/N)`) rather than reverting the split.

3. [Low] `Editor/Core/UnityImport.cs:1784` - `lodGroups.Length > 0` is now dead: `:1751` makes it a subset of `meshes.Length > 1`, so the condition reduces to `bodyGroups.Count > 0 || meshes.Length > 1`. Harmless, but a reader now has to prove the redundancy. Fix whenever the line is next touched: drop the `lodGroups` term, or say in the comment why it stays.

4. [Low] latent input shapes that the new path now materialises as separate nodes, with 0 instances in the current corpus (677 files, 0 duplicate block names): (a) `Editor/Core/UnityModel.cs:387` adds binary-FBX mesh names with no blank or duplicate guard, so two `Model::Mesh` objects sharing a name would emit two identically named `RenderMeshFile` nodes (same mesh compiled twice) and an empty name would emit a node whose one-entry filter matches nothing; the ASCII path at `:314` dedupes but does not skip blanks. (b) a skinned FBX with exactly one skinned mesh plus static meshes has no bodygroups, so it now splits, and the same skeleton would be described by two import nodes instead of one. Fix for a later pass: `.Distinct( StringComparer.OrdinalIgnoreCase )` (and a blank guard) before the `Select` in `ModelDocument`, and skip the split when `info.Skinned && bodyGroups.Count == 0`.

Not claimed: any rendered size, collision behaviour, or ModelDoc compile result for the regenerated models (the in-flight ON run owns that evidence), the warning policy or any finding settled before this entry, and the other modified paths in the working tree (`ShaderGraph*.cs`, `dev_loop.py`, `Assets/shaders/*`, the task docs), which belong to other entries.

Tree hashes at review time (`git hash-object --path=<path> <path>`, HEAD e2eb2e7 + working tree), every reviewed file:
Tree: cb0c4041fca3d03583451e1be163f086c59ea236 Editor/Core/UnityImport.cs

#### Code Review 2026-12-03

2026-12-03 01:57 - Verdict: no further changes (the Channel RGBA fix, the script-global skip and the regenerated s2 goldens hold; one [Low] advisory on a latent fallback, no gate, golden, compiled shader or captured pixel affected)

Scope judged: HEAD `e2eb2e7` -> working tree, the post-22:15 delta only - `Editor/Core/ShaderGraphManifest.cs` (script-global skip at `:35-38`, `Channel( RGBA | RGB )` at `:122-125`) and the regenerated `s2.golden.shader` / `s2.golden.manifest.json`. Every other path in the 22:15 Tree list re-hashes to the identical object at review time (list below), so nothing settled there was reopened; the s3-subgraph goldens on disk are the 22:15 bytes (`ce2365f5…` / `6e56b78a…` / `059364d6…`), i.e. their script-global and property-count changes belong to that settled round, not to this delta. No code, `Assets/`, importer, editor or git change was made by this review; no sbox editor was attached to, closed or launched.

**The symptom itself, from the frames (not from the pixel tables).** Pre-fix `dev-loop-on6b-2026-12-03/shot-06-camera-6.png` (00:57, before the 01:28 RGBA sources): the same ridge carries no windmills at all - hilltops and the tree line are bare, with only grass, rocks and bushes. Post-fix `dev-loop-on6c-2026-12-03/shot-06-camera-6.png`: three windmills standing on the ridge at different distances, the nearest with a dark cylindrical body, brown conical roof, external framing and a lattice blade rotor rendered with material shading, not flat black and not clipped; no hole-like or missing meshes. `shot-05-camera-5.png` likewise shows a windmill tower with conical roof, support legs and a skeletal rotor on a solid grassy hill. `shot-07-camera-7.png` shows a dolmen cluster and standing monoliths in solid periwinkle-grey with soft shadows on the grass - the stones the same bug was discarding - and no invisible bounding-box props. The alpha-tested geometry the bug removed is present and shaded in 3/5/6/7.

**The three attack questions.**

1. Does `Channel( RGBA )` break textures without an alpha channel - at compile, or at `.vmat` binding? No break observed, and not just on paper. (a) The engine's own compiler accepted it: all 13 `Assets/imported/shadergraph/*_sg.shader_c` were rewritten at 01:40-01:41, after their `.shader` sources at 01:28, so every generated graph - RGBA and RGB alike - compiled with the new declaration. (b) `.vmat` binding cannot move: the material key is the first argument of `CreateInputTexture2D` (parsed by `ShaderGraphManifest.TextureInputName`), and this delta changes only the `Channel(...)` token inside the `Texture2D` declaration; e.g. `Assets/imported/synty/pnb_core/materials/birds_02.vmat:15` still binds `TextureAlbedoMap`, and `generic_basic_sg.shader:61/63` still declare `CreateInputTexture2D( TextureAlbedoMap, … )` / `( TextureEmissionMap, … )` unchanged. (c) Semantically BC7 is 8 bpp with or without alpha, so the packed format is unchanged and only the sampled `.w` moves from 0 to the atlas alpha (~255 for these atlases per journal 24) - which is why `clip( m.Opacity - threshold )` now keeps the pixels.
2. Are normal maps correctly left RGB? Yes, in every live artifact: all 12 `RGB` declarations across the 13 generated shaders are exactly the `Linear` + `NormalizeNormals` + `_normal` ones (`foliage_sg:107,109`; `generic_basic_sg:69`; `generic_decals_sg:62`; `generic_particleslit_sg:81`; `generic_standard_sg:69`; `polygonshader_sg:82,112,116,120`; `refractive_transparent_sg:69,73`), and every `Srgb`/`_color` one is `RGBA`. No colour map is RGB and no normal map is RGBA.
3. Does the script-global skip drop a parameter a real graph needs (`g_vWindDirection`, `g_flGaleStrength`)? Not in this corpus. The run-7 report has exactly one `sg-pipeline-global` (Foliage), no generated `_sg` shader declares `g_vWindDirection` or `g_flGaleStrength`, so the engine's per-view wind uniform can no longer be shadowed, and **0** of the imported vmats bind either name (`grep -rl "GaleStrength\|WindDirection" Assets/imported --include=*.vmat` = 0), so no per-material value was lost. Where a graph does use `_GaleStrength`, the literal now emitted is the graph's serialized default, which is also what the removed uniform defaulted to - the s3 fixture golden shows the same `0.000000` value it had before, so the skip is value-neutral there too. `_WindDirection` still resolves to `g_vWindDirection.xyz` through `ShaderGraphPipelineGlobals.TryEngineExpression` (`ShaderGraphModel.cs:762,813-817`), not to a dropped parameter.

**Gates independently re-run from this tree (not read out of the journals).**
- `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=…` -> `Build succeeded. 0 Warning(s) 0 Error(s)` (8.6 s).
- Fresh `--shadergraph` conversions (s1, s2, s3-subgraph and s3-cycle with `--subgraphs fixtures/shadergraph/subgraphs`) all exit 0, and all 11 tracked golden files are byte-identical: `cmp` 0 on s1 shader/diagnostics/manifest, s2 shader/diagnostics/manifest, s3-subgraph shader/diagnostics/manifest, s3-cycle shader/diagnostics. sha256 s2 shader `822fbc849c15c8dccbad3f6e5dd32db162a29b99f77ca3a9ceabf97efc5c787f`, s3-subgraph `88d51a928515f535a6c95f2ef46789cc141aa952acf29a59e494b1aa4b4dfe44`, s1 `3e434b71dfee4d8a1055162feb41c055680c2f954eb78abbbffb472de9301593`, each equal to its golden - so the regenerated s2 goldens are exactly what the current emitter writes, not hand-edited.
- `git diff --check HEAD -- Editor/Core Documentation/Unity-To-SBox-Automated` -> exit 0 (CRLF-conversion warnings only); `ShaderGraphManifest.cs` 7,401 B, 0 CR, no BOM; `s2.golden.shader` 5,092 B and `s2.golden.manifest.json` 2,534 B, both 0 CR, no BOM.
- Live shaders: 13/13 carry the expected split (`RGBA` on every `_color`, `RGB` on every `_normal`), 13/13 have a `.shader_c` newer than the source, and no generated shader references a dropped script global.

Findings:

1. [Low] `Editor/Core/ShaderGraphManifest.cs:56-57` - `UniformName` returns the bare literal `"0.000000"` for any property id it cannot resolve. Before this delta that fallback was unreachable in practice (every graph property got a parameter); the new skip at `:38` makes eight reference names deliberately absent, so the fallback is now the defined behaviour for them. Today nothing hits it - `Uniform()` has exactly one call site (`ShaderGraphModel.cs:765`) and it sits behind the `IsScriptGlobal` guard at `:755`, which returns the engine expression or `Format( property.Default )` first - but the guard lives in the caller and the silent zero lives in the callee, so a future node template or resolver path that resolves a uniform by property id would substitute `0.0` for, say, `_GaleStrength` instead of the graph's serialized default, with no diagnostic. Fix when the line is next touched: move the decision into `UniformName`/`Uniform` (engine expression for `_WindDirection`, `Format( property.Default )` for the rest) and emit one `sg-unresolved-input` if a caller still asks for an id that is neither declared nor a known script global, so the guard cannot be bypassed.

Not claimed: rendered parity against the Unity reference (the open visual items stand - the stones read periwinkle blue in shot-07, the grain field is still absent, the river is still blown out); a per-texture audit that every imported colour map carries a usable alpha (only the frames above prove the sampled cases, and a colour map whose alpha is genuinely 0 inside an `F_ALPHA_TEST` material would still clip, with no diagnostic); the importer report's aggregation, which counts `sg-pipeline-global` but does not carry its message text, so the dropped names are recorded only in the converter's diagnostics payload; and the other modified paths in the working tree (`UnityImport.cs`, `UnityMaterial.cs`, `UnitySceneExport.cs`, `dev_loop.py`, `Assets/shaders/*`), which belong to their own entries.

Note on reviewer output: the conversions were written to `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/t44-critic-20261203/`; because an MSYS-style path was passed to the native harness, a second copy of the same 13 files also landed under `C:\c\Users\Eliot\…\t44-critic-20261203\` outside the repository. No repo path was written; the stray directory still needs deleting (its removal was not approved in this session).

Tree hashes at review time (`git hash-object --path=<path> <path>`, HEAD e2eb2e7 + working tree), every reviewed file:
Tree: 21c6d0901848d7abd4a8629a121b119b6c969bbf Editor/Core/ShaderGraphManifest.cs
Tree: 8b9da2192f581ddde229360b42a994d75f57f3e1 Editor/Core/ShaderGraphDocument.cs
Tree: 052697be921f26b064671cb6de39bc6b7ee38958 Editor/Core/ShaderGraphEmitter.cs
Tree: 69a4e5179a5015af364a7a70afb41f796ce3d3ec Editor/Core/ShaderGraphModel.cs
Tree: ee87707bbd5743062ae7a084bcf03adabea30998 Editor/Core/ShaderGraphSubgraphResolver.cs
Tree: 9d1baa55f444811a4f439ca848f71d6e77528714 Editor/Core/UnityShaderGraphConverter.cs
Tree: 2ba3e6c312257f7d2ca31a2bbb276bd4b3002be2 Editor/Core/UnityPrefabExport.cs
Tree: f820025573757f4463fdfdfe25a65ec4e74d7907 Documentation/Unity-To-SBox-Automated/dev_loop.py
Tree: a35ddafdf700c0187bd68af78d2dd2da053e3b69 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s1.golden.shader
Tree: 93bd9acb7fb53fd8b39572be24dc0a0a06c6a94c Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.shader
Tree: aebaee196f5386509efa0b4066688a9e2ca3fa25 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s2.golden.manifest.json
Tree: ce2365f50e6bac9216cf2ee85703d0c71de49984 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.shader
Tree: 6e56b78a7d7ffe0a5a5026b4c406f294e0162a57 Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.diagnostics.json
Tree: 059364d6db0494def4d7c6a625b25333a5326cba Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/s3-subgraph.golden.manifest.json

## Clarification Q&A
- Answered (Director, 2026-12-02, CLI chat, verbatim "1A, 2B, 3A"): 1A = hold DONE? NO! until blocking fixes land and a fresh critic says no further changes, then close DONE? YES! with an Open: line for the follow-up in-editor look; 2B = fix all six shaders-ON seams now; 3A = full editor validation round after fixes, NTFY doorbell and 4A conditions before start. Full batch: archive/sessions/191-clarification-qa-2026-12-02-1042.md.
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
