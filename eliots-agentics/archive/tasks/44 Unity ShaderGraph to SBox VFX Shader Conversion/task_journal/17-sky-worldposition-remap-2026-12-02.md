# Task 44 - Unity WorldPosition axis remap (sky dome height gradient)

2026-12-02 - Worker note. Branch `urp_6_7_support`, HEAD `e2eb2e7`, no git add/commit, no editor,
no import into `Assets/imported`. Scope: the Shader Graph emitter's Position node only.

## Defect being fixed

`Assets/imported/shadergraph/skydome_sg.shader:75-77` emitted
`float3 t6 = m.WorldPosition; ... float t8 = t5 + t7.y;`. Unity is Y-up, s&box is Z-up, so `m.WorldPosition.y`
is a *horizontal* s&box axis; the sky gradient's "height" was measured sideways.

Authoritative mapping (not invented here):
- `Editor/Core/UnityImport.cs:1197` - "Unity x, y, z are s&box -y, z, x (see UnityPrefabExport.Position)".
- `Editor/Core/UnityPrefabExport.cs:248` - "Unity (left-handed, Y up, Z forward) to s&box (right-handed,
  Z up, X forward, Y left)".

So `sbox = ( -u.y, u.z, u.x )` and the inverse `unity = ( sbox.z, sbox.x, -sbox.y )`.

## Change set (2 files; `ShaderGraphNodeTable.cs` needed no change)

| file:line | change |
|---|---|
| `Editor/Core/ShaderGraphEmitter.cs:43-50` | new `ShaderGraphCommonFunctions.UnityWorldPosition` COMMON helper `SgUnityWorldPosition( float3 sboxWorld )` returning `float3( sboxWorld.z, sboxWorld.x, -sboxWorld.y )` |
| `Editor/Core/ShaderGraphEmitter.cs:52-57` | `Body(...)` is now a `switch` mapping `"SgUnityWorldPosition"` to that body (previously a single `SimpleNoise2D` ternary) |
| `Editor/Core/ShaderGraphModel.cs:539-549` | `PositionExpression`: object space (0) still `i.vPositionOs`; every other space now returns `SgUnityWorldPosition( m.WorldPosition )` and calls `UseCommon` so the helper lands in COMMON |
| `Editor/Core/ShaderGraphModel.cs:598-600` | `WidthOf` treats `SgUnityWorldPosition...` as width 3, so typed block assignment keeps `float3` |

`Editor/Core/ShaderGraphNodeTable.cs:97` already routes `PositionNode` through `context.PositionExpression`
with `OutputTypes["PositionNode"] = "float3"`, so it is untouched (its `git diff HEAD` is empty).

The helper is written into the `COMMON` block, which both `VS` and `PS` include, so a future non-passthrough
vertex stage gets the same Unity-space value. `MainVs` itself is still the S2a passthrough
(`ShaderGraphEmitter.cs:178-184`) and evaluates no graph node.

Note on pre-existing uncommitted work: `git diff HEAD` on these two files also carries hunks that are not
mine (`ShaderGraphModel.cs` @@752/@@781, `ShaderGraphEmitter.cs` @@63/@@146 - the parent's in-flight
shaders-ON round). I did not touch or revert them.

## Proof 1 - build gate (verbatim)

Command:

```
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
```

Output tail:

```
  All projects are up-to-date for restore.
  harness -> C:\cseliot\1-Development\1-SBox\2-Projects\unityimporterplus_branch_2\Documentation\Unity-To-SBox-Automated\harness\bin\Release\net10.0\harness.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:05.00
```

Exit 0. Log: `cache/scratch/sg-sky-remap/build.log`.

## Proof 2 - sky dome re-converted headlessly into scratch

```
dotnet .../harness.dll --shadergraph "C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonGeneric/Shaders/SkyDome.shadergraph" \
  --subgraphs "C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonGeneric/Shaders" \
  "C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-sky-remap/after"
```

Exit 0, writes `SkyDome.shader` / `.diagnostics.json` / `.manifest.json` only to scratch. Graph's Position
node is `m_Space: 2` (world) at `SkyDome.shadergraph:532`.

Emitted helper, `scratch/sg-sky-remap/after/SkyDome.shader:25-30` (inside `COMMON`):

```hlsl
	float3 SgUnityWorldPosition( float3 sboxWorld )
	{
		// Unity is Y-up, s&box is Z-up: sbox = ( -unity.y, unity.z, unity.x ).
		// Graph position nodes are authored against Unity axes, so undo that basis swap.
		return float3( sboxWorld.z, sboxWorld.x, -sboxWorld.y );
	}
```

Before (`Assets/imported/shadergraph/skydome_sg.shader:74-77`, i.e. the shader generated at HEAD):

```hlsl
			float t5 = g_flOffset;
			float3 t6 = m.WorldPosition;
			float3 t7 = t6;
			float t8 = t5 + t7.y;
```

After (`scratch/sg-sky-remap/after/SkyDome.shader:80-83`):

```hlsl
			float t5 = g_flOffset;
			float3 t6 = SgUnityWorldPosition( m.WorldPosition );
			float3 t7 = t6;
			float t8 = t5 + t7.y;
```

`t7` is now `float3( sboxZ, sboxX, -sboxY )`, so `t7.y` is s&box **Z** - the vertical axis - which is Unity
world Y. The rest of the chain (`t8 / g_flDistance` -> `saturate` -> `pow` -> `lerp` between
`g_vBottomColor`/`g_vTopColor`) is unchanged. Diff of old vs new is exactly 7 added/1 changed line
(8 `<>` diff lines, nothing else): `diff Assets/imported/shadergraph/skydome_sg.shader <scratch>/SkyDome.shader`.

## Proof 3 - regression on graphs that use Position nodes

`before` = the committed generated shader in `Assets/imported/shadergraph/` (emitter output at HEAD);
`after` = fresh scratch conversion with the patched harness.

| graph | scratch output | result |
|---|---|---|
| `PNB_Core/Shaders/Foliage.shadergraph` | `scratch/sg-sky-remap/foliage/Foliage.shader` | **unchanged**, `cmp`/`diff` exit 0 (byte-identical) |
| `PolygonGeneric/Shaders/PolygonShader.shadergraph` | `scratch/sg-sky-remap/polygon/PolygonShader.shader` | **changed**: world-position read is now wrapped |
| `PNB_Core/Shaders/Clouds.shadergraph` | `scratch/sg-sky-remap/clouds/Clouds.shader` | **unchanged**, `diff` exit 0 |
| fixture `s1.shadergraph` | `scratch/sg-sky-remap/fix-s1/s1.shader` | **unchanged**, `cmp` 0 vs `s1.golden.shader` (no Position node) |
| fixture `s2.shadergraph` | `scratch/sg-sky-remap/fix-s2/s2.shader` | **changed** (has a world Position node) - golden now stale, see below |

PolygonShader before (`Assets/imported/shadergraph/polygonshader_sg.shader:169`):

```hlsl
			float3 t16 = m.WorldPosition;
```

PolygonShader after (`scratch/sg-sky-remap/polygon/PolygonShader.shader:175`):

```hlsl
			float3 t16 = SgUnityWorldPosition( m.WorldPosition );
```

Foliage unchanged is expected, not a hole in the fix: its `Position` nodes feed the
`VertexDescription.Position` block, which the emitter skips (`Foliage.diagnostics.json` contains
`sg-unsupported-block ... VertexDescription.Position`), so no position expression reaches the emitted PS and
the output is byte-identical. Foliage/Clouds outputs contain zero `m.WorldPosition` / `vPositionOs` reads.

s2 fixture (`s2.golden.shader:123` -> `:129`) has the same 7-line delta:

```hlsl
-		float3 t24 = m.WorldPosition;
+		float3 t24 = SgUnityWorldPosition( m.WorldPosition );
```

plus the 6-line helper block after line 24. `s2.golden.diagnostics.json`, `s2.golden.manifest.json` and
`s1.golden.diagnostics.json` are all `cmp` 0 (no new diagnostics, no new declarations). **The s2 golden was
not regenerated: `Documentation/Unity-To-SBox-Automated/fixtures/shadergraph/` is outside my allowed edit
set.** The fixture gate is red until someone regenerates that one golden with the two hunks above.

## Proof 4 - scoped whitespace gate

```
git diff --check HEAD -- Editor/Core/ShaderGraphEmitter.cs Editor/Core/ShaderGraphModel.cs Editor/Core/ShaderGraphNodeTable.cs
```

Exit **0** (only git's LF->CRLF advisory on the first two files; no whitespace errors). `git status --short`
for the three paths shows `M Editor/Core/ShaderGraphEmitter.cs`, `M Editor/Core/ShaderGraphModel.cs`, and no
`ShaderGraphNodeTable.cs` entry.

## Not done / unproven

- **No ShaderCompiler run.** The new sky shader has not been compiled to `.shader_c`; `SgUnityWorldPosition`
  being accepted by the Dev HLSL compiler is unproven. The helper is plain HLSL (`float3` swizzle/negate), but
  that is reasoning, not evidence.
- **No visual proof.** Nothing has been rendered or looked at; the claim is that the gradient now measures the
  vertical axis, not that the sky looks correct.
- **Units untouched.** The remap is a pure axis change; s&box world position stays in its own units (inches)
  while the Unity graph assumes metres. If absolute scale also matters for `g_flOffset`/`g_flDistance`, that is
  a separate defect and is not addressed here.
- **Non-world spaces are still approximated.** `m_Space` 1 (view) and 3 (tangent) still fall through to the
  world expression (pre-existing behaviour, now the remapped one); no diagnostic is raised for them.
- **Vertex stage unexercised.** `MainVs` is still a passthrough, so a Position node used for vertex
  displacement is not evaluated at all; the helper is merely reachable from both stages.
- **`Assets/imported/shadergraph/*` not regenerated** (Director-owned editor open). The live sky shader on
  disk still has the old `m.WorldPosition` line until the next import.
- **s2 golden stale** (above) and the parent's pre-existing uncommitted hunks in the two files are not mine
  and were not reviewed here.
