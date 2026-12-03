# NPOT texture normalization fix (Task Worker, 2026-11-30) — iterations 1-2 SUPERSEDED by iteration 3 below

## Files changed
- `Editor/Core/UnityImport.cs` ONLY. No editor launch, no live `Assets` write, no git operations.
- Added `PngDimensions` (pure C# signature + big-endian IHDR width/height read), `IsPowerOfTwo`, and
  `PaddedTextureVtex`, a verbatim transcript of the engine's `PaddedTexture` DMX keyvalues2 recipe
  (`engine/Tests/Sandbox.Test.Engine/ContentBuild/Sources.cs`): `CDmeVtex`, `CDmeImageProcessor`
  `FillToPowerOfTwo`, output-channel `m_mipAlgorithm "Box"`, original size kept as the display rect.
- Staging-seam branch: for a copied `UnityAssetKind.Texture` PNG whose IHDR is NPOT, write
  `Path.ChangeExtension(asset.Path, ".vtex")` beside the copied texture with `m_fileName = imported/<asset.Path>` (lowercased).
- Derived channels: record each generated channel's future relative name at `generatedFiles.Add`, then
  after `extractChannels(channelRequests, cancel)` and BEFORE `generatedFiles.Complete`, write a
  `Path.ChangeExtension(relative, ".vtex")` for every NPOT generated PNG. `TextureTranslucency` opacity maps are bound directly,
  so the 200x200 FX circles need their source AND opacity sidecars.
- The Master's LOD unit fix (`UnityLod.cs` and the `UnityImport.cs` comments) is preserved untouched.
  Both edited sources remain BOM-less (`75 73 69` on line 1).

## Gates
- Harness build: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental`
  => `0 Warning(s)`, `0 Error(s)`, exit 0 (`<scratch>/build.log` in the accepted run below).
- Fresh scratch import (no live `Assets`): `harness.exe --scenes -h --folders '*' C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <scratch> <scratch>/import-report.json`
  => `assets=1931 converted=1706 files=3056 changed=3056`;
  `issues: unresolved=50 warnings=141 info=10158`; exit 1 is the documented unresolved source-data signal.
  Previous Master baseline: `converted=1656 files=3006 info=10105`; +50 files = 46 source + 4 opacity
  sidecars, and the remaining 3 info lines are from concurrent ShaderGraph work in the same tree.
- `verify_output.py <scratchRoot> <scratchRoot>/imported` => `checked 1630 files, 0 problems`, exit 0.
- Scratch root (all logs, report and output for the FINAL accepted iteration-2 run):
  `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/npot-fix-run5`.
  Earlier native-path attempts (`npot-fix-run`, `npot-fix-run2`) failed exit 2 because `channels.py` was
  transiently missing from `harness/bin/Release/net10.0` during concurrent harness builds; run4 was
  superseded by a `m_fileName` self-reference fix. All evidence above and below is from run5.

## Sidecar census (final scratch tree)
- 50 `.vtex` sidecars total: 46 copied NPOT source PNGs + 4 NPOT generated `_iup_opacity.png` channels.
- Every NPOT PNG has a sidecar (50/50); every POT PNG has none (0/267). POT control
  `polygonnaturebiomes_meadow_texture_01_saturated.png` (4096x4096) has no sidecar.
- 200x200 source/opacity pairs (both sidecars present):
  - `imported/synty/pnb_core/textures/fx_circle.vtex`
  - `imported/synty/pnb_core/textures/fx_circle_iup_opacity.vtex`
  - `imported/synty/polygongeneric/textures/fx/generic_circle_01.vtex`
  - `imported/synty/polygongeneric/textures/fx/generic_circle_01_iup_opacity.vtex`
  - `imported/synty/polygonnaturebiomes/pnb_meadow_forest/fx/fx_textures/fx_circle_01.vtex`
  - `imported/synty/polygonnaturebiomes/pnb_meadow_forest/fx/fx_textures/fx_circle_01_iup_opacity.vtex`
- 2560x2560: `imported/synty/polygongeneric/textures/fx/fire/gen_fireframes_grey_01.vtex`
  (and its `_iup_opacity.vtex`).

## Exact sidecar text: 200x200 source (`fx_circle.vtex`)
```
<!-- dmx encoding keyvalues2_noids 4 format vtex 1 -->
"CDmeVtex"
{
	"m_inputTextureArray" "element_array"
	[
		"CDmeInputTexture"
		{
			"m_name" "string" "inputTexture0"
			"m_fileName" "string" "imported/synty/pnb_core/textures/fx_circle.png"
			"m_colorSpace" "string" "srgb"
			"m_fileExt" "string" ""
			"m_nMinBitsPerChannel" "int" "-1"
			"m_typeString" "string" "2D"
			"m_imageProcessorArray" "element_array"
			[
				"CDmeImageProcessor" { "m_algorithm" "string" "FillToPowerOfTwo" "m_stringArg" "string" "" "m_vFloat4Arg" "vector4" "0 0 0 0" }
			]
		}
	]
	"m_outputTypeString" "string" "2D"
	"m_outputFormat" "string" "RGBA8888"
	"m_outputClearColor" "vector4" "0 0 0 0"
	"m_nOutputMinDimension" "int" "0"
	"m_nOutputMaxDimension" "int" "0"
	"m_textureOutputChannelArray" "element_array"
	[
		"CDmeTextureOutputChannel"
		{
			"m_inputTextureArray" "string_array" [ "inputTexture0" ]
			"m_srcChannels" "string" "rgba"
			"m_dstChannels" "string" "rgba"
			"m_mipAlgorithm" "CDmeImageProcessor" { "m_algorithm" "string" "Box" "m_stringArg" "string" "" "m_vFloat4Arg" "vector4" "0 0 0 0" }
			"m_outputColorSpace" "string" "srgb"
		}
	]
	"m_vClamp" "vector3" "0 0 0"
	"m_bNoLod" "bool" "0"
}
```

## Exact sidecar text: 200x200 opacity sibling (`fx_circle_iup_opacity.vtex`)
Identical to the block above with `"m_fileName" "string" "imported/synty/pnb_core/textures/fx_circle_iup_opacity.png"`.

## Exact sidecar text: 2560x2560 (`gen_fireframes_grey_01.vtex`)
Identical to the block above with `"m_fileName" "string" "imported/synty/polygongeneric/textures/fx/fire/gen_fireframes_grey_01.png"`.

## Scope correction / MAX_PATH disposition
- The 2560x2560 NPOT source is `gen_fireframes_grey_01.png`, not
  `polygonnaturebiomes_meadow_texture_01_saturated.png`; the latter is 4096x4096 POT on disk.
- The saturated vmat failure is NOT an NPOT reject: the editor log reports
  `Path is too long, 264 > MAX_PATH (260)` while writing its staged `.vtex_c`. That is an
  engine/Windows path-length limitation, out of scope for this NPOT fix. No sidecar was added for it.
- No editor compile re-check was possible under this task's no-launch constraint; the 8 original
  content-compile failures are addressed structurally through sidecars for every NPOT PNG, but the
  final editor compile verdict remains the Director's re-import.

## Iteration-2 evidence (material repointing; supersedes "sidecar alone")
- Manual live experiment (Director): a sidecar beside the PNG is ignored by the resource compiler,
  which emits `<name>_png_<hash>.generated.vtex`; the 7 NPOT vmats still failed. Hand-editing
  `fx_circle.vmat` to `TextureColor "imported/synty/pnb_core/textures/fx_circle.vtex"` and
  `TextureTranslucency "imported/synty/pnb_core/textures/fx_circle_iup_opacity.vtex"` removed that
  vmat's failure after recompile. Iteration 2 implements that repointing generally.
- Implementation: sidecar outputs use stem names (`Path.ChangeExtension(..., ".vtex")`) while
  `m_fileName` still names the PNG; a case-insensitive `paddedTextures` set of emitted content-relative
  `.vtex` refs drives a `Padded` helper. Both the local `Resolve(guid)` return and the
  `PrepareChannels` callback return use it; generated-channel tokens are mapped in the document
  write loop after `ResolveDocument`, covering all `.vmat`/`.tmat`, water companions and terrain tmats.
  POT refs are never in the set and remain `.png`.
- Final run5 assertions: 265 `.vmat`/`.tmat` scanned; 0 references to NPOT PNGs remain; 48 distinct
  NPOT `.vtex` refs; 0 `.vtex` refs whose source PNG is POT; 214 POT PNG refs stay `.png`; 50 sidecars
  on disk with no self-referencing `m_fileName`. All 7 originally failing vmats now point at `.vtex`
  for both color and opacity.
- Exact POT control that stayed `.png`: `imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rock_texture_01.png`
  in `imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rock_texture_01.vmat` and
  `imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/terrain_meadow_rock_01.tmat`;
  also `imported/synty/polygongeneric/textures/generic_rock.png` in `generic_rock.vmat`.

## Iteration 3 — the .vtex route is DISPROVEN; replaced by staged POT resizing
- Live editor evidence (Director): after the iteration-2 repointing, the material compiler rejects every
  repointed material with `.vtex files not yet supported as an input texture type`; the live content
  compile regressed from 7 NPOT failures to 48 `describe failed` materials. Sidecars and `.vtex`
  material references are therefore wrong and fully removed. The live tree's bad `.vtex` refs were
  NOT touched; a reimport regenerates them.
- Removed from `Editor/Core/UnityImport.cs`: `PaddedTextureVtex`, `paddedTextures`, the `Padded(...)`
  helper, both `.vtex` writes, and all `Padded` wrappers in `Resolve`, the `PrepareChannels` callback
  and the document write loop. `PngDimensions` and `IsPowerOfTwo` remain; added `NextPowerOfTwo`.
- Added Core record `NpotTextureRequest( string Path, int Width, int Height )` and optional
  `Action<IReadOnlyList<NpotTextureRequest>, CancellationToken> resizeNpot` on `UnityImport.Run`,
  `UnityImport.PrepareFiles` and `ImportMergePlan.Prepare`.
- After channel extraction and BEFORE `generatedFiles.Complete`, every staged PNG (copied textures via
  the `files` list and derived channels via `channelRequests`) is IHDR-checked; NPOT images are sent in
  ONE batch with TARGET POT dimensions. A null callback adds an `npot-texture-unresized` warning;
  otherwise one Information line per file records `WxH -> PWxPH` and `conversions` is incremented.
- Editor path: `Editor/TextureChannels.cs` `ResizeNpotBatch` decodes with `Bitmap`, calls
  `Resize(width,height,true)` and writes `ToPng()` back to the same staged path; wired from
  `Editor/UnityPackageWindow.cs` as `resizeNpot: TextureChannels.ResizeNpotBatch`.
- Harness path: `harness/channels.py --resize <json>` uses Pillow
  `Image.resize((W,H), Image.LANCZOS)` and saves PNG in place; `harness/Program.cs` passes
  `resizeNpot: ResizeNpot`. An intermediate probe caught requests carrying ORIGINAL rather than POT
  dimensions (files re-encoded but still NPOT); fixed before the accepted run.

### Commands and counts (final accepted evidence, 2026-11-30)
- `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental`
  => `0 Warning(s)`, `0 Error(s)`, exit 0.
- `py -3 Documentation/Unity-To-SBox-Automated/make_editor_check.py <project> <Dev game dir> <scratch>/out`
  then `cd <scratch>/out && dotnet build editor-check.csproj -c Release` => `20 Warning(s)`, `0 Error(s)`,
  exit 0. This proves COMPILATION ONLY; it does not exercise the GUI or the engine compiler, and no
  editor was launched.
- `harness.exe --scenes -h --folders '*' C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <scratch>/import <scratch>/import/import-report.json`
  => `assets=1931 converted=1706 files=3006 changed=3006`;
  `issues: unresolved=50 warnings=141 info=10158`; exit 1 = documented source-data gaps.
- `verify_output.py <scratch>/import <scratch>/import/imported` => `checked 1630 files, 0 problems`, exit 0.
- Scratch root: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/npot-resize-final`
  (build logs in the root, import logs/report in `import/`).
- Assertions: 317 staged PNGs, 0 NPOT; 265 `.vmat`/`.tmat` documents, 0 `.vtex` refs, 411 `.png` refs;
  50 Information resize lines (e.g. `fx_circle.png: 200x200 resized to 256x256`,
  `gen_fireframes_grey_01.png: 2560x2560 resized to 4096x4096`); 0 `npot-texture-unresized` warnings.
- Log set `<scratch>/import/log-set.txt` = harness stdout + report JSON + verify output;
  `grep -icE 'non-power-of-two|\.vtex files not supported|vtex not supported'` => 0. No live editor log
  was regenerated, so this is a headless log set, not a claim about the live editor.
- POT control proof: source `Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Terrain/Rock_Texture_01.png`
  and staged `imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rock_texture_01.png` have the
  same SHA-256 prefix `23a21df6743e37f7`; the staged file remains 2048x2048 POT and is still referenced
  as `.png` by `rock_texture_01.vmat` and `terrain_meadow_rock_01.tmat`.
- MAX_PATH remains a separate engine/Windows limitation for the saturated vmat; no editor/live Assets
  write and no git operations were performed in any iteration.
