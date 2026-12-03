# Task 44 — S2 research summary (2026-11-30)

Read-only research for S2. Full measured reports live in scratch:

- Node census: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s2-node-census.md`
- VFX schema + ShaderCompiler gate: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-s2-shader-schema.md`

## Graph census

| Metric | Foliage | Water | Combined |
|---|---:|---:|---:|
| Top-level objects | 1,404 | 1,497 | 2,901 |
| Properties | 75 | 76 | 151 |
| Nodes | 359 | 381 | 740 |
| Distinct node types | 42 | 46 | 63 (25 shared) |
| Edges | 386 | 407 | 793 |
| Active blocks | 12 | 12 | 24 |

The proposed 25-row S2 table covers 680/740 nodes (91.89%): 343/359 Foliage and 337/381 Water.
Remaining stubs: `CustomFunctionNode`, `SceneDepthNode`, `SceneColorNode`, `SubGraphNode`,
gradient nodes, `KeywordNode`, and pipeline/script globals (`_WindDirection`, `_Terrain*`,
`_GaleStrength`, `_WindIntensity`, `_Use_Global_Weather_Controller`, `unity_LODFade.x`).

## S2 prerequisites found by the census

1. Inputs must resolve by serialized slot `m_Id`, not list position (`Vector1Node X#1` is at list index 0).
2. Literals live on the input slot's `m_Value`; S1 `Vector1Node` read the node's always-zero `m_Value`.
3. One temp per node collapses multi-output slots; `SplitNode`, `SampleTexture2DNode` and `TimeNode`
   need per-output expressions (`Output(node, slotId)`).
4. `Uniform` was scalar-only; the manifest must emit typed `g_fl/g_b/g_v/g_t` parameters.

## VFX schema and gate

- `HEADER`/`FEATURES` are optional; a PS-only shader compiles. The emitter uses `HEADER`, `FEATURES`,
  `MODES { Forward(); Depth(); }`, `COMMON`, `VertexInput`/`PixelInput`, a `VS` passthrough and `PS`
  with `Material m = Material::Init(i)` / `ShadingModelStandard::Shade(m)`.
- Uniform annotations: `Default`/`Default2/3/4`, `Range`/`Range2/3/4` with all minima then all maxima,
  `UiType( Slider | Color | CheckBox )`, `UiGroup( "Group,10/Sub,20" )`.
- Dev ShaderCompiler command (the shader must live under the game root, and the path must use
  Windows backslashes; a forward-slash path is silently skipped with exit 0 and no `_c`):

```
C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\bin\managed\ShaderCompiler.exe -f -s C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\zz-sg-s2\shader.shader
```

Positive probe: exit 0, `(1/1)`, `Compiled successfully`, `.shader_c` produced.
Broken control: exit 1, `error[E30015]`, no `.shader_c`.
A green compile proves syntax only; it does not prove emitted values or visual parity.

## Slice split

- S2a: foundation fixes + `ShaderGraphEmitter` + `ShaderGraphManifest`, S1 shader compiles.
- S2b: 25-row node table + compact S2 fixture/goldens + ShaderCompiler gate.
- S3: subgraph inlining. S4: importer/`.vmat` integration. S5: Foliage/Water fidelity and render A/B.
