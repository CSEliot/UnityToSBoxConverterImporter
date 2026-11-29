# 03 - Implementation & Headless Verification Evidence

Date: 2026-11-29 (Task 40 Worker `32f69df4-83c9-4cfc-98fd-523a5fcf411c`)

## Files Changed
1. `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader` (BOM-less, LF, 246 lines):
   - Reads mesh vertex colour `float4 vColor : COLOR0 < Semantic( Color ); >;` in `VertexInput` and passes `vMeshColor : TEXCOORD8` to `MainPs` (leaving `i.vVertexColor` intact for `extraShaderData.vTint` / `ModelRenderer.Tint`).
   - Separates leaves (`i.vMeshColor.b > g_flLeafVertexThreshold`, default `0.5`) from trunks (`<= g_flLeafVertexThreshold`) across albedo, opacity, normal map, roughness, metalness, and UV tiling/offset (`g_vLeafTiling`/`g_vLeafOffset` vs `g_vTrunkTiling`/`g_vTrunkOffset`).
   - Implements `_Leaf_Flat_Color` albedo replacement (`g_bLeafFlatColor == 1`) plus two-frequency world-space colour noise (`g_bUseColorNoise`, `g_flColorNoiseSmallFreq`, `g_flColorNoiseLargeFreq`, `g_flNoiseWorldScale` = `0.0127` matching `0.5 / 39.3701` inches-to-metres) with `FoliageSimpleNoise` (3 octaves) and `FoliageContrast` (`midpoint = 0.21763764`), plus `Multiply` blend when `g_bLeafFlatColor == 0` (`BlendMode.Multiply == 13` in Unity ShaderGraph).
   - Samples separate `TextureTrunkColor` / `TextureTrunkTranslucency` / `TextureTrunkNormal`, preserves `F_ALPHA_TEST`, `F_RENDER_BACKFACES` (`i.face` normal flip), `F_TRANSLUCENT`, and `Depth( S_MODE_DEPTH )` alpha-clip parity via `ShadingModelStandard::Shade( m )`.
2. `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader_c` (`296,522` bytes): compiled offline via Dev `ShaderCompiler.exe`.
3. `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityImport.cs` (BOM-less, LF, 1,339 lines):
   - Records `material.ShaderGraphPath` from `shaderGraphAssetPaths` alongside `material.IsShaderGraph = true`.
4. `{cseliot}/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityMaterial.cs` (BOM-less, LF, 736 lines):
   - Keeps `UnityMaterial.DefaultShader = "shaders/complex.shader"` untouched.
   - Exposes `UnityMaterial.FoliageShader = "shaders/foliage.shader"`, `ShaderGraphPath`, and `IsFoliageShaderGraph`.
   - Extracts trunk opacity (`"trunk_opacity"`) from `_Trunk_Texture` alongside leaf opacity (`"opacity"`) in `PrepareChannels`.
   - Routes `IsFoliageShaderGraph` materials through `FoliageVmat( resolve )` in `ToVmat`, emitting all leaf/trunk textures, flat/noise colors, noise frequencies, tiling/offset, and `_Leaf_Metallic`/`_Trunk_Metallic`/`_Leaf_Smoothness`/`_Trunk_Smoothness` (removing the stale `_Metallic = 0.132` leak).

## Gate Results

### 1. Dev `ShaderCompiler.exe` (Positive + Negative Control)
- Command: `C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\bin\managed\ShaderCompiler.exe -f -s <tmp>\foliage.shader` (and negative control `<tmp>\foliage_broken.shader` with `+ g_flUndefinedNegControl`).
- Good compile (`GOOD_EXIT=0`): `VFX_PROGRAM_VS - 64 combos on 1 thread`, `VFX_PROGRAM_PS - 16 combos on 1 thread`, `Compiled successfully in 2 minutes, 1 second.`, `foliage.shader_c` = `296,522` bytes.
- Negative control (`BAD_EXIT=1`): rejected with `error[E30015]: undefined identifier 'g_flUndefinedNegControl'` at `zz-iup-foliage-gate/foliage_broken.shader:244:45`.
- Temp folder under `<game>\zz-iup-foliage-gate` removed after copying `.shader_c`; full logs in scratch (`shader-gate/good.stdout.txt`, `shader-gate/broken.stdout.txt`).

### 2. Release `harness.csproj` Build
- Command: `$env:DOTNET_PROCESSOR_COUNT='1'; dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"`
- Result: `Build succeeded. 0 Warning(s), 0 Error(s)`.

### 3. Offline Editor Compile (`make_editor_check.py`)
- Command: `py -3 Documentation/Unity-To-SBox-Automated/make_editor_check.py ... C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game <scratch>/editor-check` followed by `dotnet build <scratch>/editor-check/editor-check.csproj -c Release --no-incremental -p:UseSharedCompilation=false`.
- Result: `22 Warning(s), 0 Error(s)` (all warnings are pre-existing XML comment / SDK warnings).

### 4. `building` and `city--1` Baseline Regression (HEAD Mirror vs Working Tree)
- `building.unitypackage` (no `--scenes`): HEAD `assets=15 converted=10 files=24 changed=24` (exit `0`), Working `assets=15 converted=10 files=24 changed=24` (exit `0`); `only_head: []`, `only_work: []`, **`byte_diffs: 0`**.
- `city--1.unitypackage` (no `--scenes`): HEAD `assets=729 converted=776 files=1166 changed=1166` (exit `1`), Working `assets=729 converted=776 files=1166 changed=1166` (exit `1`); `only_head: []`, `only_work: []`, **`byte_diffs: 0`**.

### 5. Fresh SyntyForest Scratch Import + `verify_output.py` + `01-failing-assertions.md` Re-check
- Command: `harness.exe --scenes -h --folders '*' C:\cseliot\1-Development\4-Unity\2-Projects\SyntyForest <scratch>\syntyforest-work <scratch>\syntyforest-work.json`
- Result: `assets=1931 converted=1656 files=3003 changed=3003`, `issues: unresolved=50 warnings=141 info=10102` (same 50 source-data unresolved items as baseline).
- `verify_output.py`: `checked 1627 files, 0 problems` (exit `0`).
- `.vmat` audit: `Foliage vmats: 40, Other vmats: 194`:
  - `tree_birch_mat_01.vmat`: `shader "shaders/foliage.shader"`, `TextureColor ".../leafpatch_01.tga"`, `TextureTrunkColor ".../birch_trunk_texture.png"`, `TextureTrunkTranslucency ".../birch_trunk_texture_iup_opacity.png"`, `g_vTrunkTiling "[2.000 2.000]"`, `g_bLeafFlatColor "1"`, `g_vLeafBaseColor "[0.754717 0.655961 0.000000]"`, `g_vLeafNoiseColor "[0.886792 0.649096 0.000000]"`, `g_vLeafNoiseLargeColor "[0.693000 0.370778 0.137907]"`, `g_flLeafMetalness "0.000"`, `g_flTrunkMetalness "0.000"`.
  - `tree_mat_01.vmat`: `shader "shaders/foliage.shader"`, `TextureColor ".../leafpatch_01.tga"`, `TextureTrunkColor ".../polygonnaturebiomes_meadow_texture_01.png"`, `TextureTrunkTranslucency ".../polygonnaturebiomes_meadow_texture_01_iup_opacity.png"`, `g_bLeafFlatColor "1"`, `g_vLeafBaseColor "[0.358949 0.576471 0.078431]"`, `g_flLeafMetalness "0.000"`.
  - `tree_mat_03.vmat`: `shader "shaders/foliage.shader"`, `TextureColor ".../leafpatch_04.tga"`, `TextureTrunkColor ".../polygonnaturebiomes_meadow_texture_01.png"`, `g_bLeafFlatColor "0"`, `g_flLeafMetalness "0.000"`.
  - All A1-A4 assertions in `01-failing-assertions.md` now pass headlessly (`ALL A1-A4 ASSERTIONS PASS`).

## Remaining / Hand-off to Master
- Live `Assets/imported/` regeneration, Dev `sbox-dev` model/material compilation (including confirming `.vmdl_c` retains `COLOR` stream > 0 once bound to `foliage.shader`), and multi-angle runtime play captures (`dev_loop.bat full --execute`) are handed to Master per instructions.
- Commit is held pending Master's `dev_loop` visual verification and Review Critic pass.

## Color-Space Fix (2026-11-29 14:07 - `SrgbGammaToLinear` on `.vmat` Color Uniforms)
- **Root cause**: Visual inspection of the first Dev Loop play captures showed `g_bLeafFlatColor = 1` surfaces (`Tree_Birch_Mat_01`, `Tree_Mat_01`, `Grass_*`) rendering washed-out pale beige/pastel cream because s&box `UiType( Color )` `.vmat` uniforms are NOT auto-linearized by the engine (`vr_shared_standard_ps_code.fxc:368` calls `SrgbGammaToLinear(...)` in PS).
- **Fix in `Assets/shaders/foliage.shader`** (BOM-less, LF, 258 lines):
  - Added `bool g_bColorUniformsAreSrgb < UiType( CheckBox ); Default( 1 ); UiGroup( "Color,5/30" ); >;` and `FoliageColorToLinear( float3 c )` calling `SrgbGammaToLinear( c )`.
  - Linearized `g_vLeafBaseColor`, `g_vLeafNoiseColor`, `g_vLeafNoiseLargeColor`, `g_vTrunkBaseColor`, `g_vTrunkNoiseColor`, and `g_vColorTint.rgb` prior to noise interpolation (keeping `i.vVertexColor.rgb` unchanged because `VS_CommonProcessing` supplies it already linearized from `extraShaderData.vTint`).
- **ShaderCompiler re-gate (`-f -s`)**:
  - Positive compile (`GOOD_EXIT=0`): `64` VS combos, `16` PS combos, `Compiled successfully in 1 minute, 25 seconds.`, `Assets/shaders/foliage.shader_c` = `300,480` bytes (logs in `scratch/shader-gate-srgb/good.stdout.txt`).
  - Negative control (`BAD_EXIT=1`): rejected with `error[E30015]: undefined identifier 'g_flUndefinedNegControl'` at `zz-iup-foliage-gate/foliage_broken.shader:257:45` (`scratch/shader-gate-srgb/broken.stdout.txt`).
- **C# status**: No `.cs` files modified after the previously passing Release `harness.csproj` (`0W/0E`), `make_editor_check.py` (`0E`), and `building`/`city--1` (`0` byte diffs) gates.
