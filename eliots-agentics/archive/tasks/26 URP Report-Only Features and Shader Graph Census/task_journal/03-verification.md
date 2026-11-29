# Task 26 - verification / evidence round

Date: 2026-11-27 (Jordan local; build UTC recorded below). All paths below are on-disk evidence under
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp26/` unless stated.
No code changed during this evidence round; the harness was rebuilt once more on the final bytes.

## 0. Commands and exit codes

```
dotnet build C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
cd .../harness/bin/Release/net10.0
dotnet harness.dll --scenes C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <urp26>/after/Assets <urp26>/after-report.json > <urp26>/after.log
dotnet harness.dll C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus/Testing/building.unitypackage <urp26>/building <urp26>/building-report.json > <urp26>/building.log
dotnet harness.dll C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus/Testing/city--1.unitypackage <urp26>/city <urp26>/city-report.json > <urp26>/city.log
python3 .../Documentation/Unity-To-SBox-Automated/verify_output.py <urp26>/after/Assets <urp26>/after/Assets/imported
diff -r --strip-trailing-cr <urp25>/base-building-r2 <urp26>/building
diff -r --strip-trailing-cr <urp25>/base-city-r2 <urp26>/city
```

Harness exit codes observed: SyntyForest `--scenes` **1** (31 unresolved source-data issues, expected),
building **0** (0 unresolved), city--1 **1** (3 unresolved, expected). The first line of each console
log is `assets=1930 converted=1655 files=2904 changed=2904`, `assets=15 converted=10 files=24 changed=24`,
`assets=729 converted=776 files=1166 changed=1166`.

## 1. Import Error Outputs gate

Neither harness run printed an `issues:` line (`grep -c 'issues:'` = 0 in `after.log`, `building.log`,
`city.log`): all runs used the default verbose mode, where that digest exists only in `-h/--human`.
The report JSON is authoritative.

| Report | Unresolved | Warnings | Information | Unresolved codes |
| --- | ---: | ---: | ---: | --- |
| `after-report.json` (SyntyForest, --scenes) | **31** | **122** | **7262** | 17 `unassigned-material`, 13 `missing-texture`, 1 `prefab-material-assignment` |
| task-25 `scratch/urp25/after2-report.json` | 31 | 122 | 7246 | identical per-code breakdown |
| `building-report.json` | 0 | 0 | 14 | none |
| `city-report.json` | 3 | 3 | 750 | 2 `ambiguous-material`, 1 `prefab-material-assignment` |

Delta vs task 25: **+16 Information lines, 0 new Unresolved/Warnings, no new category** - 14 graph
census lines + 1 SSR parity line + 1 terrain summary line. The sets of `(Code, Asset)` unresolved
issues are identical (`after-report.json` vs `after2-report.json`; symmetric-difference set empty).
Building/city Information is +1 each for the new SSR parity line; their **generated file trees** are
byte-identical (section 5).

## 2. Shader Graph census (acceptances 1)

`after-report.json` contains exactly **14** lines matching `URP Shader Graph census:`, deduped by graph
asset path and material asset path:

| Graph | Materials | Verified generated paths |
| --- | ---: | --- |
| Clouds | 3 | 3/3 |
| Foliage | 40 | 40/40 |
| Generic_Basic | 24 | 24/24 |
| Generic_Decals | 58 | 58/58 |
| Generic_ParticlesLit | 8 | 8/8 |
| Generic_ParticlesUnlit | 26 | 26/26 |
| Generic_Standard | 13 | 13/13 |
| New Shader Graph | 1 | 1/1 |
| noiseTest | 1 | 1/1 |
| PolygonShader | 5 | 5/5 |
| Refractive_Transparent | 1 | 1/1 |
| Skybox_Generic | 1 | 1/1 |
| SkyDome | 2 | 2/2 |
| Water | 3 | 3/3 |
| **Total** | **186** | **186/186** |

Every line reports `primary_white fallbacks 0`. The importer itself throws `InvalidDataException`
when `UnityUrp.RequireGraphVmatOnDisk` is true and any graph material's staged `.vmat` is missing or
ends in `materials/dev/primary_white.vmat`; no exception occurred.

Exact path-existence probe (output saved to `census-probe.txt`): for each census line, extract
`example generated path <p>`, join `os.path.dirname(report["Destination"])` (the `after/Assets` root)
with `<p>`, and call `os.path.isfile(...)`. Result: **14/14 True**, sum **186**. Example verified:
`after/Assets/imported/synty/pnb_core/shaders/shader graphs_new shader graph.vmat`.

## 3. Field lines already emitted by task 25 (acceptance 2, field half)

Counts from `after-report.json` Information, matching `scratch/urp25/after2-report.json` (202 URP-only
lines in both; **no duplicate line added by task 26**):

| Field | Count | Note |
| --- | ---: | --- |
| `m_LightLayerMask` | 4 | |
| `m_RenderingLayers` | 4 | exact field name only |
| `m_RenderingLayersMask` | 1 | DISTINCT field, `Demo.unity:893187` |
| `m_UsePipelineSettings` | 4 | |
| `m_CustomShadowLayers` | 4 | |

The plan's "5" counts included `Demo_02_BIRP:892771/892773/892774/892775`; that scene was deleted by
the Director (22:55 verbatim: 'I deleted "Demo_02_BIRP.unity" because it stands for "BUILT IN RENDER
PIPELINE" and we're not supporing that.') and BIRP is out of scope. Four occurrences remain in each
field over the four in-scene scenes.

**SSR (code-path inspection).** `UnitySceneExport.UrpEffects` (`UnitySceneExport.cs:740-791`) emits only
`Sandbox.Bloom`, `Sandbox.Vignette`, `Sandbox.AmbientOcclusion`, `Sandbox.ColorAdjustments` and
`Sandbox.Tonemapping`; the URP Volume branch (`:483-527`) adds only those children, so **no URP Volume
override can emit `Sandbox.ScreenSpaceReflections`**. `UnityVolume.cs:689` states the same explicitly.
The only emitter is `UnitySceneExport.CameraPostEffects` (`:796-825`, SSR at `:806`), transcribed from
the engine camera template and a documented no-op (`UnitySceneExport.cs:70-76`). Fresh generated output
has 8 such components across 4 scenes (grep `Sandbox.ScreenSpaceReflections`, all inside camera
post-effect sets), all template parity, none a conversion. The stale generated
`unityimporterplus_branch_2/Assets/imported/scenes/samplescene.scene` carries 2 no-op parity components
at `:78` and `:255`, as the acceptance notes. Source fixture has **0 references to the engine component**
`Sandbox.ScreenSpaceReflections`; the 119 text hits for `_ScreenSpaceReflections*` are Shader Graph /
material float properties (e.g. `Grass_Mat_01.mat:190`, `Aurora.shadergraph:5135`), not components.

## 4. Fog / sky / terrain activation chain (acceptances 3 and 4)

Source (four in-scope scenes):
- `Scenes/SampleScene.unity:17`, `Synty/PolygonGeneric/Scenes/Overview.unity:17`,
  `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Scene/Overview.unity:17` and `.../Scene/Demo.unity:17`:
  `m_Fog: 0` (fog effect disabled). `m_FogMode`/`m_FogDensity` values at `:19-20` are inert while off.
- Each scene's `:29` is `m_SkyboxMaterial: {fileID: 10304, guid: 0000000000000000f000000000000000}`,
  Unity's built-in default skybox (`UnitySceneExport.cs:102-103`), not an authored sky material.
- `.../Scene/Demo.unity:132619-132636`: GameObject `Terrain` is active (`m_IsActive: 1` at `:132636`);
  `--- !u!218 &276425552` at `:132657` is an enabled Terrain component (`m_Enabled: 1`).

Generated output (`after/Assets/imported`, four `.scene` files):
- `grep -rl Sandbox.Fog` = **0 files**. `UnitySceneExport.cs:453` creates a `Sandbox.Fog` only when
  `m_Fog == 1`; source says 0, so absence is activation-faithful, not a missing conversion.
- `grep -rl Sandbox.Terrain` = **0 files**. Unity heightmap/control-map -> `Sandbox.Terrain`
  serialization is UNVERIFIED, so the active source component is intentionally reported, not fabricated.
- Sky is active in output: e.g. `.../scene/demo.scene:678249` object `"Enabled": true` carrying
  `Sandbox.SkyBox2D` with `"__enabled": true` at `:678257`, `SkyMaterial: materials/skybox/skybox_day_01.vmat`
  and `SkyIndirectLighting: true`; this is the built-in default skybox mapping, not fabricated illumination.
- Source `.terrainlayer` files = **28**, generated `.tmat` files = **28**, and one report line says:
  `URP terrain: 28 .terrainlayer material(s) converted to .tmat; Unity Terrain heightmap/control-map
  data is not converted to Sandbox.Terrain (serialisation UNVERIFIED); reported, not converted.`

## 5. building / city--1 byte identity - BASELINE PROVENANCE CORRECTED

The earlier `diff -rq` against `scratch/urp23/base-building` and `scratch/urp23/base-city` reported
differences, but those two trees are **SUPERSEDED as comparison targets** because they hold CRLF text
while the current harness writes LF. Evidence: `base-building/imported/polygoncity/models/sm_bld_officeround_02.vmdl`
is **1891 bytes, 64 CRLF, 86 LF**; the same file in `urp26/building/imported` and in the correct baseline
`urp25/base-building-r2/imported` is **1827 bytes, 0 CRLF, 86 LF**. The difference is 64 carriage returns.

Correct HEAD-code (157fc88) baselines, same NO-`--scenes` mode and LF, are task 25's r2 pair:

```
diff -r --strip-trailing-cr <urp25>/base-building-r2 <urp26>/building   # EXIT 0, diff-building-r2.txt 0 lines
diff -r --strip-trailing-cr <urp25>/base-city-r2      <urp26>/city      # EXIT 0, diff-city-r2.txt 0 lines
```

Both sides: building **24 files / 24 files**, city--1 **1166 files / 1166 files**, byte-identical.
Per-code Unresolved is unchanged: building **0**, city **3** = 2 `ambiguous-material` +
1 `prefab-material-assignment`. Neither baseline tree was deleted or modified.

## 6. Gates 6 - compile and output validation

- Compile: `build-final.txt` (and `build.txt`): **0 Warning(s), 0 Error(s)** from
  `dotnet build ... --no-incremental`. Final rebuild ran **2026-11-26T22:24:26Z to 22:24:28Z** after the
  implementation; no Editor/Core file changed after it.
- `verify_output.py after/Assets after/Assets/imported` (`verify-after.txt`):
  **checked 1627 files, 0 problems** (only `engine?` informational lines).

## 7. Evidence index

`after-report.json`, `after.log`, `building-report.json`, `building.log`, `city-report.json`, `city.log`,
`census-probe.txt`, `verify-after.txt`, `build.txt`, `build-final.txt`, `diff-building-r2.txt`,
`diff-city-r2.txt`, `diff-building.txt` / `diff-city.txt` (superseded EOL-only comparisons),
plus the pre-edit `UnityUrp.cs.baseline` / `UnityImport.cs.baseline` copies.
