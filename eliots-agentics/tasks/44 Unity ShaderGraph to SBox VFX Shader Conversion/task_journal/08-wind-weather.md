# 08 — Wind: why the foliage was static, and what was fixed

2026-12-01. Answers the Director's shaders-ON question — "Wasn't there a shader mimicking
wind? Is it not functioning because of the missing wind/weather simulating script?" — and lands the
fix in owned files only. Default stays OFF; no code import, no new task, no git/editor/live-asset
hand edits.

## 1. Answer

**It is not (only) the missing script, and porting `WeatherControl` would not have made the foliage
move.** Three separate breaks, in the order the render path hits them:

| # | Break | Where | Effect |
|---|---|---|---|
| a | The rendered shader is the hand port, and its wind was `Default( 0 )` with amplitude `Default( 0.0 )`; the .vmat route writes no wind key | `Editor/Core/UnityMaterial.cs:499`, `Assets/shaders/foliage_synty.shader:50-51` (before), `UnityMaterial.cs:722-733` | Wind branch never executes: static foliage, no diagnostic |
| b | The generated path drops the vertex stage entirely: every `VertexDescription.*` block becomes `sg-unsupported-block` and `MainVs` is a passthrough | `Editor/Core/ShaderGraphEmitter.cs:63-68, 162-168` → `Assets/imported/shadergraph/foliage_sg.shader:43-48` | No displacement code exists at all, so uniforms could not help |
| c | Unity's wind genuinely needs `WeatherControl`: the graph's Position block is `Lerp( objectPos, windChain, Branch( _Use_Global_Weather_Controller, saturate( _WindIntensity ), 0 ) )`, and `_WindIntensity`/`_GaleStrength`/`_WindDirection` are `overrideHLSLDeclaration` globals only that script writes | `Foliage.shadergraph:19742` (Position block), `:19247`, `:28239-28242`, `:36977-36984`; `Grass_Mat_01.mat:220` `_Use_Global_Weather_Controller: 1`; `WeatherControl.cs:32-34`; `Demo.unity:749982-749983` `windIntensity: 0.172` | In Unity, without the script the blend weight is 0 → Unity foliage is static too — so the Director's memory is of a scene where the script was running |

What s&box already has, and Unity does not: a per-view wind vector the engine updates every frame
(`core/shaders/vr_common.fxc:34-35` `g_vWindDirection`, `g_vWindStrengthFreqMulHighStrength`), used
by the engine's own foliage shader at `core/shaders/foliage.shader:144`. The generator never consumed
it. **So: (a) and (b) are the causes; (c) explains Unity; (d) — a `WeatherControl`/`CameraHotkeySwitch`
port — is NOT required for s&box wind and was not implemented.** The generated-shader gap is a
converter feature (vertex-stage emission), not code import.

A fourth defect found while tracing (b): the emitter minted `g_vWindDirection` as a **material**
uniform with `Default3( 0, 0, 0 )` — the exact name of the engine's per-view cbuffer member. Had the
vertex stage ever been emitted, the material's zero would have shadowed the real wind.

## 2. Fix 1 — hand port: wind on by default, driven by the engine view buffer

`Assets/shaders/foliage_synty.shader`, VS block. Before:

```hlsl
	// NEW MAPPING: optional wind displacement, OFF by default.
	bool g_bFoliageWindEnabled < UiType( CheckBox ); UiGroup( "Foliage,10/Wind,10" ); Default( 0 ); >;
	float g_flFoliageWindAmount < Default( 0.0 ); Range( 0.0, 2.0 ); UiGroup( "Foliage,10/Wind,20" ); >;
	float g_flFoliageWindFreq < Default( 1.0 ); Range( 0.0, 10.0 ); ...
	float g_flFoliageWindNoiseScale < Default( 1.0 ); Range( 0.01, 20.0 ); ...
	float3 g_vFoliageWindDirection < UiType( Color ); Default3( 1.0, 0.0, 0.0 ); ...
	...
		float3 vPositionWs = o.vPositionWs.xyz;
		float flPhase = dot( vPositionWs, g_vFoliageWindDirection.xyz ) * g_flFoliageWindNoiseScale + g_flTime * g_flFoliageWindFreq;
		float flWave = sin( flPhase );
		vPositionWs += g_vFoliageWindDirection.xyz * ( flWave * g_flFoliageWindAmount );
```

After (`:47-95`):

```hlsl
	bool g_bFoliageWindEnabled < UiType( CheckBox ); UiGroup( "Foliage,10/Wind,10" ); Default( 1 ); >;
	float g_flFoliageWindAmount < Default( 2.0 ); Range( 0.0, 30.0 ); ...      // 2 inches of sway
	float g_flFoliageWindNoiseScale < Default( 0.02 ); Range( 0.0, 0.5 ); ...  // cycles per inch
	float g_flFoliageWindTrunkWeight < Default( 0.25 ); Range( 0.0, 1.0 ); ... // trunk rows move 25%
	...
		float3 vWindDirection = g_vWindDirection.xyz;
		if ( dot( vWindDirection, vWindDirection ) < 1e-6 )
			vWindDirection = g_vFoliageWindDirection;          // only if the view buffer is unset
		vWindDirection = normalize( vWindDirection );

		float flLeaf = saturate( ( i.vColor.b - 0.4 ) * 3.0 ); // same key as the PS leaf/trunk split
		float flWeight = lerp( g_flFoliageWindTrunkWeight, 1.0, flLeaf );
		float flPhase = dot( vPositionWs.xy, vWindDirection.xy ) * g_flFoliageWindNoiseScale
			+ g_flTime * g_flFoliageWindFreq;                  // world-space phase decorrelates instances
		float flGust = 0.75 + 0.25 * sin( g_flTime * g_flFoliageWindFreq * 0.31 );
		float flSway = sin( flPhase ) * flGust * g_flFoliageWindAmount * flWeight;
		vPositionWs += vWindDirection * flSway;
		vPositionWs += float3( -vWindDirection.y, vWindDirection.x, 0.0 )
			* ( sin( flPhase * 1.7 ) * 0.25 * g_flFoliageWindAmount * flWeight * flLeaf );
```

Amplitude is a material value, not a global, so the foliage moves even in a scene that never
populated the wind buffer; the engine direction wins whenever it is set, which is the same channel
`core/shaders/foliage.shader` uses. Rebuilt artifact (owned, shipped):

```
Assets/shaders/foliage_synty.shader     sha256 aed0261ef2af07fe8b96e051c047854f0aadfef651a16803adf725b7a9f9e547
Assets/shaders/foliage_synty.shader_c   sha256 3b554baa8a4fb23bc6ceed600f5d906d90bf3ce5088235e6653a11afedb27219  (305,880 B)
```

## 3. Fix 2 — emitter: Unity script globals are no longer zero material uniforms

`Editor/Core/ShaderGraphModel.cs`: new `public static class ShaderGraphPipelineGlobals`
(`References`, `IsScriptGlobal`, `TryEngineExpression` mapping `_WindDirection` →
`g_vWindDirection.xyz`, `Describe` for the report line). `ShaderGraphEmitContext.PropertyExpression`
returns the engine expression / the graph's serialized default and **never** calls `Uniform()` for
these; `ShaderGraphManifest` skips them so no parameter or declaration is emitted;
`UnityShaderGraphConverter.Convert` adds **one** `sg-pipeline-global` diagnostic per graph instead of
one `sg-unsupported-node` per node.

Emitted shader, before → after (`foliage_sg.shader`, 321 → 317 lines, `properties: 75` unchanged):

```diff
- float3 g_vWindDirection < UiGroup( "ShaderGraph,290" ); Default3( 0.000000, 0.000000, 0.000000 ); >;
- float  g_flGaleStrength < ... UiGroup( "ShaderGraph,620" ); Default( 1.000000 ); ... >;
- float  g_flWindIntensity < UiGroup( "ShaderGraph,650" ); Default( 0.000000 ); >;
- bool   g_bUseGlobalWeatherController < ... UiGroup( "ShaderGraph,690" ); Default( 0.000000 ); >;
```

Report line, fresh ON import (`report.json` → Information):

```
ShaderGraph conversion: Foliage (Synty/PNB_Core/Shaders/Foliage.shadergraph) - 40 material(s);
generated shader imported/shadergraph/foliage_sg.shader; 156 node(s) emitted; 12 diagnostic(s)
(sg-pipeline-global 1, sg-unsupported-block 4, sg-unsupported-node 7); bound to generated .vmat
```

## 4. The missing C4 scarecrow / C2 lily pads / C3 windmills — not alpha, not scene loss

Investigated as alpha-tested content dropping out on the ON path. The alpha hypothesis does **not**
hold for these three props:

| Check | Value | Source |
|---|---|---|
| Scarecrow + windmills material | `PolygonNatureBiomesMeadow_Mat_01.mat` → `Generic_Basic.shadergraph`; lily pads → `Generic_01_A.mat` → `Generic_Standard.shadergraph` | prefab `m_Materials` GUIDs `c6030e49…`, `2a95f9ff…` |
| Unity alpha mode | both `m_ValidKeywords: _ALPHATEST_ON`, `_AlphaClip: 1`, only `_Albedo_Map` bound | `Generic_01_A.mat:37,95`; `PolygonNatureBiomesMeadow_Mat_01.mat:11,57` |
| Source albedo alpha | `Generic_01_A.png` RGBA 4096², extrema **255…255**; `PolygonNatureBiomes_Meadow_Texture_01.png` extrema 0…255, zero-fraction **0.000** | PIL, source PNGs |
| Separate cutout map | `_iup_opacity` present in **0 of 106** `_ALPHATEST_ON` materials | grep over `Assets/**/*.mat` |
| Scene presence (ON output) | scarecrow 2, windmills 8, `Lillies_01` 131 references in `demo.scene` | `tasks/47 …/05-fog-sky.md:123-134` |

So the props are **not** dropped instances and their cutout data is not in the albedo, so a
generated-shader alpha channel could not restore a cutout that Unity itself does not use. The seam
that does exist, and that stays with the material worker: the generated path binds no opacity input
at all while the hand port does (`TextureTranslucency`, `foliage_synty.shader:78-98`), so any graph
material that *does* rely on a separate opacity map cannot clip on the ON path. `UnityMaterial.cs` is
not in this turn's ownership and was left untouched.

Cross-worker findings recorded here, not edited (owned by the sky/fog worker):

- **SKYDOME MESH world-Y → s&box-Z mapping** — the split sky is the Synty skydome mesh
  (`demo.scene:592858, 592978`, scale `50,50,67.37` → `skydome_sg.shader`), and the height term is
  built from `m.WorldPosition` Y at `skydome_sg.shader:75-82`; a world-Y→Z axis swap moves the
  gradient, not the skybox (`tasks/47 …/05-fog-sky.md:12-33`).
- **Generated particles-unlit `vMeshColor.w` defaults to 1** — `generic_particlesunlit_sg.shader:120`
  multiplies opacity by `i.vMeshColor.w`, a term the authored Unity graph never reads
  (`05-fog-sky.md:106-112`); relevant to the fog-ring opacity, in the emitter I share.
- **`natureshd` `_iup_unassigned` seam** — `env_cloudring_larger_02.vmdl` remaps `natureshd.vmat` to
  `env_cloudring_larger_02_iup_unassigned.vmat` because the FBX material slot did not resolve, while
  the sibling cloud ring resolves to `cloud_mat_01.vmat` (`05-fog-sky.md:113-116`). Reported, not
  edited.

## 5. Gates (real output, this tree)

```
export TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
-> Build succeeded. 0 Warning(s) 0 Error(s)
   (first attempt failed MSB3027: another worker's harness.exe held bin/…/harness.exe; built after it exited)
```

Fresh scratch ON import (`scratch/wind-weather/on-import-1`):

```
harness.exe -h --import-shaders --scenes --folders '*' \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
  <scratch>/wind-weather/on-import-1/Assets <scratch>/wind-weather/on-import-1/report.json
-> assets=1931 converted=1706 files=3033
   ShaderGraphConversion {ConversionEnabled: True, ReplaceHandPorts: True, GeneratedShaders: 13}
   imported/shadergraph/*.shader = 13, water_sg.shader = 0 (hand-port owned)
```

```
python Documentation/Unity-To-SBox-Automated/verify_output.py <out>/Assets <out>/Assets
-> checked 1634 files, 0 problems
```

Dev ShaderCompiler, all 13 generated shaders (`scratch/wind-weather/shadercompile-final.log`,
probes moved out of the game root to `scratch/wind-weather/probe-moved/`):

```
SUMMARY pass=13 fail=0
clouds_sg 45288 | foliage_sg 302018 | generic_basic_sg 222058 | generic_decals_sg 215729
generic_particleslit_sg 230208 | generic_particlesunlit_sg 49591 | generic_standard_sg 229384
new_shader_graph_sg 199800 | noisetest_sg 201516 | polygonshader_sg 309514
refractive_transparent_sg 275496 | skybox_generic_sg 42061 | skydome_sg 43626   (bytes of new _c)
```

Each line asserted `(1/1) <name>`, `Compiled successfully`, exit 0 and a fresh non-zero `.shader_c`.
Hand port compiled the same way: `(1/1) zz-wind-gate\foliage_synty.shader`, `Compiled successfully in
2 minutes, 15 seconds`, 305,880 B `_c`.

Negative control (undefined identifier inside `MainPs`, not a global-scope parse error):

```
error[E30015]: undefined identifier
error[E39999]: import failed due to compilation error
fatal error[E40003]: compilation ceased
EXIT=1, no .shader_c
```

Offline editor compile (editor code changed):

```
python Documentation/Unity-To-SBox-Automated/make_editor_check.py <project> <Dev game> <scratch>/wind-weather/editor-check
dotnet build <scratch>/wind-weather/editor-check/editor-check.csproj -c Release
-> 23 Warning(s), 0 Error(s)   (all pre-existing CS1570 '&box' XML-entity warnings, incl. UnityMaterial.cs)
```

## 6. Files

- `Assets/shaders/foliage_synty.shader` (+ its `.shader_c`) — wind on by default, engine-driven.
- `Editor/Core/ShaderGraphModel.cs` — `ShaderGraphPipelineGlobals`, `PropertyExpression`.
- `Editor/Core/ShaderGraphManifest.cs` — skip script globals.
- `Editor/Core/UnityShaderGraphConverter.cs` — one grouped `sg-pipeline-global` line per graph.
- Not touched: `UnityMaterial.cs` (rocks worker, already modified in the worktree), `UnitySceneExport`,
  `UnityUrp`, `UnityImport`, `ImportPlan`, `UnityWater`, `UnityTerrain`, `water_surface.shader`,
  `common.md`, role files, fixtures/goldens (fixture graphs carry no texture or wind properties, so
  this diff leaves the S1/S2/S3 goldens byte-identical).

## 7. Open

- Vertex-stage ShaderGraph emission (Position/Normal/Tangent blocks) is the only way the **generated**
  `foliage_sg.shader` can reproduce the graph's own wind chain; it is not emitted today and the
  material is routed to the hand port regardless (`UnityMaterial.cs:499`). Not a code-import item.
- `sg-pipeline-global` currently describes `_GaleStrength`, `_WindIntensity`,
  `_Use_Global_Weather_Controller` as "left at the graph's serialized default"; if the vertex stage
  is ever emitted, those need a deliberate mapping decision (`g_vWindStrengthFreqMulHighStrength.x`
  is the only engine-side strength channel).
- Wind look (amplitude 2 in, 25% trunk weight, gust depth) is a first pass; it is compile-proven, not
  yet looked at in a fresh ON capture.
