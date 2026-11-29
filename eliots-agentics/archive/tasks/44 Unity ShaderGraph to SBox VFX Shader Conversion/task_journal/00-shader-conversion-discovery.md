# Discovery Notes: Unity ShaderGraph to s&box VFX Shader Conversion

Recorded 2026-11-29 from direct inspection of `SyntyForest` and `unityimporterplus_branch_2`. Intended as handoff context for a standalone conversation picking up Task 44.

## 1. Why Hand-Ported Shaders Differed From Unity (Foliage Comparison)
- `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader` (`245` lines) is a **behavioral subset**, NOT a 1-to-1 conversion of `{cseliot}/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` (`1,173,636` bytes, `1,404` concatenated JSON objects, `75` shader properties, `41` distinct node classes).
- **Ported in `foliage.shader`**:
  - `VertexColor.b > 0.5` leaf/trunk split (`COLOR0` -> `TEXCOORD8`).
  - `_Leaf_Flat_Color` albedo replacement (`_Leaf_Base_Color`) + two-frequency world-space color noise (`_Leaf_Noise_Color` / `_Leaf_Noise_Large_Color`).
  - Separate leaf vs trunk textures, opacity maps, normal maps, metallic/roughness, UV tiling/offset.
  - `F_ALPHA_TEST` + `Depth( S_MODE_DEPTH )` clip parity + `F_RENDER_BACKFACES` normal flip.
- **Omitted in `foliage.shader`**:
  - Frosting/snow overlay (`_Enable_Frosting`, height/falloff/world-normals).
  - Multi-layer Synty wind (`Breeze`, `Light_Wind`, `Strong_Wind`, `Wind_Twist`, `Gale_Bend`, global weather controller; replaced with simple optional sine wave off by default).
  - Dual emissive masks + pulse animation (`_Enable_Emission`, `_Emissive_2_*`, `_Enable_Pulse`).
  - Separate leaf/trunk AO textures and per-region normal tiling/strength.
  - Custom HLSL function `getLODCrossFade`.

## 2. Measured Complexity of Real Unity Graphs in `SyntyForest`
1. `Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph`:
   - `1,173,636` bytes, `1,404` concatenated JSON objects, `75` shader properties, `0` `SubGraphNode`s, `1` `CustomFunctionNode` (`getLODCrossFade`).
   - Top node types across `41` distinct classes: `PropertyNode` (84), `MultiplyNode` (46), `BranchNode` (29), `SplitNode` (21), `Vector1Node` (19), `AddNode` (13), `LerpNode` (12), `BlockNode` (12), `SampleTexture2DNode` (10), `Vector2Node` (9), `VertexColorNode` (8), `PositionNode` (8), `TilingAndOffsetNode` (8), `TimeNode` (5), `Vector3Node` (5).
2. `Assets/Synty/PNB_Core/Shaders/Water.shadergraph`:
   - `1,294,722` bytes, `1,497` concatenated JSON objects, `76` shader properties, `0` `CustomFunctionNode`s, `16` `SubGraphNode` instances across `5` subgraphs (`Depth Fade`, `Ocean Wave Mask`, `Panner`, `Top Down Projection`, `Top Down Projection Normal`).
   - Top node types across `44` distinct classes: `PropertyNode` (83), `MultiplyNode` (59), `Vector1Node` (23), `SaturateNode` (23), `AddNode` (21), `SubGraphNode` (16), `DivideNode` (13), `RemapNode` (13), `BranchNode` (12), `BlockNode` (12), `Vector2Node` (11), `OneMinusNode` (9), `LerpNode` (7), `PowerNode` (7), `TimeNode` (7).

## 3. Shader Languages & Native s&box Compatibility
- **Unity Shader Graph** (`.shadergraph` / `.shadersubgraph`): concatenated top-level JSON objects defining nodes, slots, edges, groups, properties, and `BlockNode` master stack outputs; Unity compiles this into ShaderLab + URP/HDRP/Built-in HLSL.
- **Hand-written Unity Shaders** (`.shader`): ShaderLab wrapper syntax around HLSL/CG + Unity/URP includes (`Core.hlsl`, `Lighting.hlsl`, `UnityCG.cginc`).
- **s&box Source 2 VFX** (`.shader`): structured sections (`HEADER`, `FEATURES`, `MODES`, `COMMON`, `VS`, `PS`) whose bodies are HLSL compiled to SPIR-V/Vulkan via `ShaderCompiler.exe`, plus Source 2's own `.shdrgrph` node graph format.
- **Does s&box support Unity formats directly?** **No.** Despite HLSL math inside both, `.shadergraph` JSON schemas, VFX vs ShaderLab wrappers, lighting/material structs (`common/pixel.hlsl`, `ShadingModelStandard::Shade` vs URP Lit), texture/sampler declarations (`CreateInputTexture2D` / `Texture2D` channel packing), depth/refraction buffers, and coordinate systems (s&box Z-up inches vs Unity Y-up metres) are incompatible.

## 4. Ecosystem / GitHub Research
No packaged Unity-to-s&box (or Unity-to-Source 2 VFX) shader converter exists online. Closest open-source references:
- `2youyou2/shader-graph` (`https://github.com/2youyou2/shader-graph`): imports Unity `.shadergraph` files into Cocos Creator Effect shaders (~100 core nodes implemented) - proves `.shadergraph` DAG transpilation is straightforward.
- `Unity-Technologies/ShaderGraph` (`https://github.com/Unity-Technologies/ShaderGraph`): canonical JSON schema and `ShaderGraphImporter.cs` HLSL codegen reference for every built-in node.
- `Ali3nSystems/Shader-Graph-Extras-for-sbox` (`https://github.com/Ali3nSystems/Shader-Graph-Extras-for-sbox`): community custom nodes/HLSL functions for s&box `.shdrgrph` (not a Unity converter).

## 5. Recommended Converter Architecture (Deterministic Scope vs Hard Boundaries)
- **Target Scope (Medium difficulty, ~1,500-2,500 LOC in C#)**: Unity `.shadergraph` + `.shadersubgraph` -> s&box VFX `.shader` (NOT `.shdrgrph`, because direct VFX `.shader` generation compiles headlessly with `ShaderCompiler`, isn't limited by missing `.shdrgrph` nodes, and emits predictable `g_*` uniform names for `UnityMaterial`).
  1. **Parser**: Concatenated JSON stream reader (`JsonTextReader` / `Utf8JsonReader` loop over top-level objects) + `.shadersubgraph` asset GUID resolver & inliner.
  2. **Graph IR & Topo Sort**: Reachability pruning from active `BlockNode` targets (Vertex `Position`/`Normal`/`Tangent` + Fragment `BaseColor`/`Normal`/`Metallic`/`Smoothness`/`Occlusion`/`Emission`/`Alpha`/`AlphaClipThreshold`), topological ordering, SSA-style HLSL temp variables, type promotion (`float` -> `float2`/`float3`/`float4`).
  3. **Deterministic Node Table (~60-100 core nodes)**: Math, trigonometry, noise (`SimpleNoise`, `GradientNoise`, `Voronoi`), color/blend/contrast/remap, UV (`TilingAndOffset`, `Rotate`, `RadialShear`), `SampleTexture2D` / `UnpackNormal`, `VertexColor`, `Position` / `Normal` / `ViewDirection` (with exposed Y-up metres -> Z-up inches & handedness transforms), `Branch` / `Comparison`, `Time`, `FresnelEffect`, `SceneDepth` / `SceneColor`.
  4. **Uniform & Material Manifest**: Map sanitized Unity `_PropertyName` -> s&box `g_*` parameter name, UI type/group, color space (`UiType(Color)` vs `Linear`), and default value so `UnityMaterial` automatically binds `.mat` overrides to the generated `.shader` / `.vmat`.
  5. **Compile Verification**: Optional/automatic invocation of `ShaderCompiler.exe` (or editor asset compile) on generated `.shader` files.
- **Explicit Non-Goals / Edge Cases to Surface Cleanly**:
  - **Out of initial scope**: Arbitrary hand-written Unity ShaderLab/HLSL (`.shader`) files (requires full ShaderLab + preprocessor + HLSL AST + URP/UnityCG include emulation + multi-pass/GrabPass translation).
  - **CustomFunctionNode & Pipeline Globals (~10-20% long tail)**: Inline HLSL snippets calling URP internals (`GetMainLight()`, `SampleSH()`, `getLODCrossFade`), plus runtime C#-driven shader globals (`_WindDirection`, `_TerrainHeightMap`, `BakedGI`), require an explicit compat shim, documented fallback stub, or structured warning in `ImportReport`.
