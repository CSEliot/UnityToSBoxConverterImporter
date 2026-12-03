# 06 — Fog ring / sky: mechanism corrections and the COLOR0 question (read-only gate)

2026-12-02. Lane A (sky + fog), task 47, shaders-ON fix round 2.
This was a **read-only** gate. **No file was changed by this worker in this gate** — no
`Editor/Core/*.cs`, no generated asset, no `.vmat`, no git operation, no editor, no import,
no NTFY/Signal, no `status.md` write. The deliverable is this note.

Lane ownership used: v2 (parent decision, this turn). `Editor/Core/ShaderGraphEmitter.cs` and
`Editor/Core/ShaderGraphNodeTable.cs` are Lane B's exclusively; the `SgUnityWorldPosition` remap
design that a previous turn of this worker drafted was relayed to Lane B for wave 2 and is **not
implemented here**. `Editor/Core/ShaderGraphModel.cs:539-540` (`PositionExpression` returning
`"m.WorldPosition"`), which is where the emitted `t7.y` actually originates, is also Lane B's.

---

## 1. FALSIFIED: the critic's fog-ring mechanism

`eliots-agentics/review-critic-shaders-on-code.md` finding 2 (and `task_journal/05-fog-sky.md:110-111`)
both state that the generated opacity chain multiplies by a **synthesized** `vMeshColor.w` that the
authored Unity graph "never reads", and that the fix is to "gate or drop" it. **That causal claim is
false, and dropping the term would be a new invented mapping.**

The Unity source graph reads vertex-colour **alpha** into its own `SurfaceDescription.Alpha` block:

| hop | object (`Generic_ParticlesUnlit.shadergraph`) | slot | line |
|---|---|---|---|
| Alpha block | `BlockNode` `888539191d214f4aa99a052667a379c0`, `m_SerializedDescriptor` = `SurfaceDescription.Alpha`, slot object `f6e5f9c4cd684027ba2c086e00bb13e3` (`m_DisplayName` "Alpha", `m_Value` 1.0) | input 0 | 5152 |
| ← multiply | `MultiplyNode` `2868e6dd20bf46b7af8927f4468cec81` | out 2 | 2129 |
| its input 1 | ← `SplitNode` `6ea998863f9343a598c65ef4369368de` | out **4** | 4396 (`m_Name` "Split" at 4401) |
| that Split's `In` | ← `VertexColorNode` `82106289ed3147d08ee7462d41287870` | out 0 | 4878 |

Slot 4 of that `SplitNode` is named **`A`** (`"m_DisplayName": "A"`, and it is the only slot named
`A` in that node's slot list: ids 0 `In`, 1 `R`, 2 `G`, 3 `B`, 4 `A`). So the graph's Alpha is
`albedo.a × baseColor × softness × viewEdge × cameraFade × vertexColor.a`, and the generated shader
says exactly that:

```
Assets/imported/shadergraph/generic_particlesunlit_sg.shader:115   float t35 = t9.w * t34;
Assets/imported/shadergraph/generic_particlesunlit_sg.shader:116-118  float4 t36 = i.vMeshColor; float4 t37 = t36; float t38 = t35 * t37.w;
Assets/imported/shadergraph/generic_particlesunlit_sg.shader:123   m.Opacity = t38;
```

Verdict: `t37.w` is **faithful** to the Unity graph, not synthesized. The critic's finding 2 is
right that the ring is invisible and that no change in the round touched it; its proposed mechanism
and proposed remedy are wrong.

## 2. The actual defect: `sm_env_fog_ring_01` carries no vertex colour stream

```
python -c "b=open('Assets/imported/synty/pnb_core/models/sm_env_fog_ring_01.fbx','rb').read(); print(len(b), b[:22]); print(b.count(b'LayerElementColor'), b.count(b'Colors'))"
-> 29952 b'Kaydara FBX Binary  \x00\x1a'
-> LayerElementColor 0   Colors 0
   (LayerElementUV 2, LayerElementNormal 2 - the file does carry UVs and normals)
```

```
python -: printable-string census of Assets/imported/synty/pnb_core/models/sm_env_fog_ring_01.vmdl_c (4931 B)
-> POSITION, NORMAL, TEXCOORD, bUseCompressedNormalTange, EyePosition, TintColor,
   model_lod0_vertex_count, BaseVertex, model_total_vertex_count
   no COLOR / COLOR0 / vertex-colour token of any kind
```

The material is intact (`Assets/imported/synty/pnb_core/materials/gradient_fog.vmat`:
`shader "imported/shadergraph/generic_particlesunlit_sg.shader"`, `F_TRANSLUCENT 1`,
`g_vBaseColor "[1.000000 1.000000 1.000000 1.000000]"`, so the constant alpha is 1 and is not the
zero), and the model remaps `lambert1.vmat` → `gradient_fog.vmat` correctly.

So the only thing that can take opacity to 0 is the vertex-colour term, and the mesh has no stream
to supply it. Unity's `Vertex Color` node returns `(1,1,1,1)` for a mesh with no colour channel,
which is why the ring is visible in Unity with the same graph. The question for s&box is therefore
what `COLOR0` reads as when the mesh has no such element — answered (or not) in §3.

Consequence for anyone proposing a fix: a shader-side "treat zero as white" fallback, or a
per-material feature that defaults to off, are both **new behaviour with no Unity anchor**, and
neither can be validated without a live ON frame. The faithful fix is a white COLOR stream on the
model (model/FBX emitter, not this lane), or a shader guard whose semantics are first proven.

## 3. What s&box supplies for a missing `COLOR0` — **UNPROVEN**

Plainly: **I could not find the missing-attribute fill path.** It is not in the source on this disk.
What was read, and what it shows:

| file | line(s) | what it says |
|---|---|---|
| `game/core/shaders/common/vertexinput.hlsl` | 1-53 (whole file) | The stock shared input struct declares `PosXyz`, `LowPrecisionUv`, `LowPrecisionUv1`, `OptionallyCompressedTangentFrame`, `TangentU_SignV`, `Curvature`, `BlendWeight`, `MorphIndex`, `InstanceTransformUv`, `BlendIndices`, `LightmapUV`. **No colour attribute at all**, so a shader that adds its own `COLOR0` line is on its own. |
| `game/core/shaders/vertex_color.shader` | 33 | `float4 vColor : COLOR0 < Semantic( Color ); >;` — declared unconditionally, no fallback, no `#if`. |
| `game/core/shaders/foliage.shader` | 48 | Same declaration, same absence of a guard. |
| `engine/Sandbox.Engine/Resources/Mesh/Mesh.VertexBuffer.cs` | 25-34, 56-69, 107-122 | `VertexAttributeType` enum (`Color` = member 4), `VertexAttribute` struct, `GetColorFormat()` (Color+UInt8 → `R8G8B8A8_UNORM`, 3 components → `UNKNOWN`). Describes the *mesh's own* attributes only. |
| `engine/Sandbox.Engine/Resources/Vertex.cs` | 52-57 | The managed `Vertex` layout always declares `Color` (`UInt8`, 4) — irrelevant to a `.vmdl` mesh produced by the model compiler. |
| `engine/Sandbox.Engine/Systems/Render/VertexLayout.cs` | 27-96, 116-181 | Builds a `NativeEngine.VertexLayout` for **managed** vertex structs via `layout.Add(...)` / `layout.Build()`, semantics `position|normal|color|texcoord|tangent|blendweight|blendindices` (`:124-171`). No fill/absence logic; the work is handed to native code. |

The input-layout creation, the match between a material's declared semantics and a mesh's attribute
set, and therefore the value a missing element reads as, all live in the **native** renderer /
shader compiler. This repo (`sbox-public` root listing: `AGENTS.md CLAUDE.md CONTRIBUTING.md
current_goals.md eliots-agentics engine game LICENSE.md README.md SECURITY.md Setup.bat
Setup.sh setup-community-fork.sh`) contains no C++/native source, and no managed file in
`engine/Sandbox.Engine` or `engine/Sandbox.Renderer` contains the string `COLOR0` in a binding
context (`grep -rn "COLOR0\|Color0" --include=*.cpp --include=*.h --include=*.cs engine/` → only
three unrelated `OutColor0` render-target names in `Effects/DepthOfField.cs:156,212,227`).

So: **zero, one, or undefined is not established on disk.** The platform default would be zero
(D3D input assembler zero-fills an element the input layout does not provide), which is consistent
with the observed symptom, but that is a platform-general expectation, not an engine line I can
cite, and I did **not** run any live test (editor launch and import are forbidden this gate).
Falsification test, for whoever may run it: an ON import plus one frame with a debug material whose
`MainPs` returns `i.vColor` clamped to the fog-ring mesh — white proves 1, black proves 0.

## 4. `natureshd.vmat` → `_iup_unassigned.vmat` — still open, unchanged

No code change, no new diagnosis in this gate. It stands exactly as recorded at
`task_journal/05-fog-sky.md:112-116`: `Assets/imported/synty/pnb_core/models/env_cloudring_larger_02.vmdl`
remaps `natureshd.vmat` to `env_cloudring_larger_02_iup_unassigned.vmat` (an opaque grey
default-colour material) because that FBX's material slot did not resolve, while the sibling
`sm_env_cloud_ring_01` resolves the same slot to `cloud_mat_01.vmat`. This is the
`UnityMaterial`/model-material-resolution seam, not a scene-emission seam. **Open.**

## 5. Not proven in this gate

1. Missing `COLOR0` value in s&box — **UNPROVEN**, §3. No engine source on disk; no live test run.
2. That the ring becomes visible with any proposed emitter change — no ON frame exists, and none was
   produced (forbidden).
3. Seam 1 (world-Y → s&box-Z sky remap) — not mine in v2; not implemented by this worker.
4. Seam 3 (`natureshd`) — diagnosed by a previous round, not re-verified here.
5. Line numbers for the `.shadergraph` evidence are the line of the object's `m_ObjectId` /
   `m_Type` field, not of the edge entry: the edge list is a separate top-level `m_Edges` array in
   the same file and was correlated by node id + numeric slot id, not by line.

## 6. Commands used (exact, all read-only)

```
# Unity graph trace (objects parsed with json.JSONDecoder().raw_decode over the whole file)
cd C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonGeneric/Shaders
grep -n '"m_ObjectId": "888539191d214f4aa99a052667a379c0"\|"m_ObjectId": "6ea99886\|"m_ObjectId": "82106289\|"m_ObjectId": "2868e6dd' Generic_ParticlesUnlit.shadergraph
grep -n '"m_DisplayName": "A"' Generic_ParticlesUnlit.shadergraph

# mesh streams
cd C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/pnb_core/models
python -c "b=open('sm_env_fog_ring_01.fbx','rb').read(); print(len(b),b[:22]); print(b.count(b'LayerElementColor'),b.count(b'Colors'))"
python -  # printable-string census over sm_env_fog_ring_01.vmdl_c

# engine source
cd C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public
grep -rn "Semantic( Color" --include=*.hlsl --include=*.fxc --include=*.shader .
grep -rn "COLOR0\|Color0" --include=*.cpp --include=*.h --include=*.cs engine/
grep -rn "VertexAttributeType" --include=*.cs engine/Sandbox.Engine/ | grep -v "/obj/"
```
