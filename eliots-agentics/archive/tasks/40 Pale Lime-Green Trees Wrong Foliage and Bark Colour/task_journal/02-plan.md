# 02 - Implementation Plan (Recon)

## Root Cause Summary
Both wrong foliage color and wrong bark color on the SyntyForest birch trees (`SM_Env_Tree_Birch_01..03` -> `Tree_Birch_Mat_01.mat`, `Card_Tree_Birch_01..03.mat`), the pond island tree (`SM_Env_Tree_Fruit_03` -> `Tree_Mat_01.mat`, `Card_Tree_Fruit_03.mat`), and bushes (`SM_Env_Bush_01..02` -> `Tree_Mat_01.mat`) come from the same architectural mismatch between `Synty/PNB_Core/Shaders/Foliage.shadergraph` and `shaders/complex.shader`:
1. Each tree LOD mesh uses a single material slot containing both trunk triangles (`VertexColor.b <= 0.5`) and leaf triangles (`VertexColor.b > 0.5`).
2. `UnityMaterial.ToVmat()` emits `shaders/complex.shader`, which has only one `TextureColor` and one `TextureTranslucency`. Because `ColorProperties` checks `_Leaf_Texture` before `_Trunk_Texture`, `_Trunk_Texture` (`Birch_Trunk_Texture.png`, `PolygonNatureBiomes_Meadow_Texture_01.png`) is discarded completely and trunks sample `_Leaf_Texture` (`leafPatch_01.tga`).
3. On `_Leaf_Flat_Color = 1` materials, Unity replaces `_Leaf_Texture` RGB with `_Leaf_Base_Color` modulated by `_Leaf_Noise_Color` and `_Leaf_Noise_Large_Color` (using `_Leaf_Texture.a` only for alpha clip). Task 32 suppressed `_Leaf_Base_Color` in `UnityMaterial.cs` because `complex.shader` multiplies `g_vColorTint * TextureColor`, leaving raw pale sage `leafPatch_01.tga` (`[131.5, 151.4, 100.6]`) lit by blue sky ambient (`SkyColor: 0.55, 1.09, 2.92`) -> pale cyan-mint `[113.8, 169.7, 153.9]` across both canopies and trunks.
4. `UnityMaterial.cs` also reads stale `_Metallic = 0.132` into `g_flMetalness` instead of `Foliage.shadergraph`'s `_Leaf_Metallic` / `_Trunk_Metallic` (`0`).

## Proposed Implementation Options

### Option A (Recommended): Extend `Assets/shaders/foliage.shader` + Route `Foliage.shadergraph` Materials in `Editor/Core/`
1. **Shader (`Assets/shaders/foliage.shader` + recompiled `Assets/shaders/foliage.shader_c`)**:
   - Add `float4 vColor : COLOR0 < Semantic( Color ); >;` to `VertexInput` and pass `float4 vMeshColor : TEXCOORD8;` from `MainVs` to `MainPs` (keeping `i.vVertexColor` for `extraShaderData.vTint` / `ModelRenderer.Tint`).
   - Add `TextureTranslucency`, `TextureTrunkColor`, `TextureTrunkNormal`, `TextureTrunkTranslucency` (default white `1.0` so opaque RGB trunk textures like `Birch_Trunk_Texture.png` are never clipped), and `F_ALPHA_TEST` / `F_RENDER_BACKFACES` handling (including `S_MODE_DEPTH` alpha-clip parity for shadows).
   - Branch on `i.vMeshColor.b > 0.5` (with exposed threshold parameter, default `0.5` matching `ComparisonNode`):
     - **Leaf (`> 0.5`)**: sample `TextureColor` & `TextureTranslucency.r`; if `g_bLeafFlatColor` (`_Leaf_Flat_Color == 1`), replace albedo with `_Leaf_Base_Color` (and two-frequency `Position * 0.5` noise blend toward `_Leaf_Noise_Color` / `_Leaf_Noise_Large_Color` when `g_bUseColorNoise` is enabled); if `g_bLeafFlatColor == 0`, keep `TextureColor` (with optional Overlay noise blend as in `Foliage.shadergraph`). Apply linear-to-sRGB / engine `UiType(Color)` conversion consistently so Unity linear `.mat` colors match s&box linear albedo.
     - **Trunk (`<= 0.5`)**: sample `TextureTrunkColor` & `TextureTrunkTranslucency.r`; support `g_bTrunkFlatColor` (`_Trunk_Flat_Color_Switch`) with `g_vTrunkBaseColor` / `g_vTrunkNoiseColor`.
   - Expose per-region PBR parameters (`g_flLeafRoughness`, `g_flTrunkRoughness`, `g_flLeafMetalness`, `g_flTrunkMetalness`, `g_flAlphaTestReference`, noise scales, and existing wind controls OFF by default) as developer-tweakable editor properties.
   - Compile via `ShaderCompiler` (`Assets/shaders/foliage.shader_c`) and run a negative-control compile failure check.
2. **Importer (`Editor/Core/UnityMaterial.cs` and `Editor/Core/UnityImport.cs`)**:
   - Detect `Foliage.shadergraph` specifically (by graph name/path or `IsShaderGraph` + foliage properties, without changing `UnityMaterial.DefaultShader` = `"shaders/complex.shader"` for any non-foliage or `building`/`city--1` asset).
   - Extract opacity channel for `_Trunk_Texture` only if it actually carries varying alpha (or emit `TextureTrunkTranslucency` when present, defaulting opaque white otherwise).
   - Emit `shader "shaders/foliage.shader"` with `TextureColor` (`_Leaf_Texture`), `TextureTranslucency`, `TextureTrunkColor` (`_Trunk_Texture`), `g_bLeafFlatColor`, `g_vLeafBaseColor`, `g_vLeafNoiseColor`, `g_vLeafNoiseLargeColor`, `g_flColorNoiseSmallFreq`, `g_flColorNoiseLargeFreq`, `g_bUseColorNoise`, `g_bTrunkFlatColor`, `g_vTrunkBaseColor`, and `_Leaf_Metallic`/`_Leaf_Smoothness` (fixing the stale `0.132` metalness).
   - Also check whether ModelDoc keeps `COLOR0` automatically once `foliage.shader` declares `Semantic( Color )` during Dev `sbox-dev` compile (and verify `COLOR` stream count > 0 in `.vmdl_c`).

### Option B (Alternative): Pure `Editor/Core/` FBX Material-Slot Split (Keep `complex.shader`)
- Split polygons in `UnityFbxRewrite.cs` into separate leaf (`VertexColor.b > 0.5`) and trunk (`VertexColor.b <= 0.5`) material slots, and emit paired `_leaf.vmat` (using a generated white-RGB + preserved-alpha copy of `_Leaf_Texture` with flat `g_vColorTint = _Leaf_Base_Color`) and `_trunk.vmat` (`_Trunk_Texture`).
- Downsides: loses two-tone autumn orange/gold leaf noise (`_Leaf_Noise_Color` / `_Leaf_Noise_Large_Color`), cannot separate leaf/trunk shading on mixed LOD billboard cards (`LOD3`), and introduces synthetic FBX slot splitting + derived white textures.

## Verification Gates (Post-Permission)
1. Re-run `01-failing-assertions.md` checks and verify all fail before edits, then pass after edits (including `COLOR` stream > 0 in compiled `.vmdl_c`, `birch_trunk_texture.png` & `polygonnaturebiomes_meadow_texture_01.png` referenced in `.vmat`, flat/noise leaf colors emitted, `g_flMetalness "0.000"`).
2. `DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental -p:IUP_ROOT=...` -> `0 Warning(s), 0 Error(s)`.
3. Offline editor compile check -> `0 Error(s)`.
4. `building` and `city--1` baseline regression checks -> `0` unexpected diffs.
5. `Documentation/Unity-To-SBox-Automated/dev_loop.bat full --execute` -> inspect fresh `shot-01`..`shot-05` against `unity-camera-1`..`4` (confirm warm autumn orange/gold birch foliage + white/dark birch bark in Camera 3, yellow-green island foliage + brown bark in Camera 2, and intact oak trunks/canopies).
6. Adversarial review critic pass before commit.
