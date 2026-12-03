# 2026-11-30 Fix: triplanar Shader Graph rock albedo/normal (Phase 2)

## Files changed

Only `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Editor/Core/UnityMaterial.cs`.
`UnityImport.cs`, `UnityLod.cs`, all other code, `Assets/imported/`, and git state were not touched by this worker.

- `:137` new `public enum TriplanarFace { Side, Bottom }`.
- `:145-146` named developer knobs `PreferTriplanarSideTextures` (default true; false restores legacy first-wins) and `TriplanarSingleTextureFace` (default `Side`; `Bottom` makes Bottom preferred with Side as fallback).
- `:417-452` `ApplyTriplanarSingleFace`: applies ONLY to `IsShaderGraph` materials whose first-wins property is `_Triplanar_Texture_Top` / `_Triplanar_Normal_Texture_Top` and whose `_Enable_Triplanar_Texture` / `_Enable_Triplanar_Normals` are 1. It picks the authored Side face, falls back to Bottom, and emits one labelled NEW MAPPING Information line with the chosen face(s) and the single-texture limitation.
- `:479-485` albedo/normal use independent selections; global `ColorProperties` / `NormalProperties` arrays are untouched, and legacy `colorProperty` still drives tint and UV scale/offset, so material naming and prefab slot remaps stay stable.
- `:532`, `:545` `TextureColor` / `TextureNormal` consume the selected paths.

## Harness build gate

Command: `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=<project> --no-incremental`.

- First two attempts failed **outside `UnityMaterial.cs`**: concurrently edited `ShaderGraphDocument.cs` (missing `Newtonsoft.Json.Linq` usings), `ShaderGraphModel.cs` (missing `System.IO`, static `Refs` via instance), and harness `Program.cs:128` (`CS9135`). Waited and retried per instruction, then a later build succeeded: `0 Warning(s)`, `0 Error(s)`, `harness -> .../harness/bin/Release/net10.0/harness.dll`. Logs: `$TMPDIR/harness-build.log`, `harness-build-retry.log`, `harness-build-final.log` (MSYS `/tmp`, i.e. the session scratch dir); final log shows the passing gate.
- Another worker's concurrent rebuild removed `harness.runtimeconfig.json`, so the run used a scratch copy of the built `harness.dll` + `channels.py` with a scratch-generated `harness.runtimeconfig.json` under `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/rocks-fix-run1/harnessbin/`. No project file was edited for this workaround.

## Scratch import gate

Command: `dotnet exec --runtimeconfig <scratch>/harnessbin/harness.runtimeconfig.json <scratch>/harnessbin/harness.dll --scenes -h --folders '*' C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <scratch>/out <scratch>/report.json`.

- Fresh scratch root: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/rocks-fix-run1/` (new `out/`, no reuse of live `Assets/imported`).
- Output: `assets=1931 converted=1702 files=3052 changed=3052`; `issues: unresolved=50 warnings=141 info=10154` (harness exits 1 whenever unresolved > 0, expected; these are pre-existing source-data gaps, not conversion failures from this rule). Log `import.log`, report `report.json` in the scratch root.

Required rock assertion (fresh `out/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/rock_grass_triplanar_meadow_01.vmat`):

```
22: TextureColor "imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rockwall_texture_01.png"
36: TextureNormal "imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rockwall_normals_01.png"
```

Grass/ground normals are gone; `g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"`, shader still `shaders/complex.shader`.

Report line (3 materials: Mud_Triplanar_Meadow_01, Rock_Grass_Triplanar_Meadow_01, Rock_Triplanar_Meadow_01):

```
NEW MAPPING (Shader Graph triplanar): albedo = Side face (_Triplanar_Texture_Side); normal = Side face (_Triplanar_Normal_Texture_Side). s&box's single-texture complex.shader route cannot reproduce Unity's orientation blend. Controlled by PreferTriplanarSideTextures / TriplanarSingleTextureFace.
```

`Generic_Triplanar_Grass_01` correctly did NOT change: its first-wins albedo is `_Base_Texture` (already the Side GUID `e2da4f...`, `generic_dirt.png`), not Top, so the targeted rule is gated off.

## Control unchanged proof (previous output = live `Assets/imported`, read only)

- `synty/polygongeneric/materials/generic_rock.vmat`: md5 `7bb12d77fcc42b9b24382895461eb4b4` live == scratch.
- `synty/polygonnaturebiomes/pnb_meadow_forest/materials/polygonnaturebiomesmeadow_mat_01.vmat`: md5 `81849d848188722f9fbed921adf065d2` live == scratch.
- Slot remap/path stability: `synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_rock_01.vmdl`: md5 `83f76c011e1f20eaf301789ed5f5a5d9` live == scratch.
- Full `.vmat` census: 237 live, 235 byte-identical, 2 changed (`rock_grass_triplanar_meadow_01.vmat`, `mud_triplanar_meadow_01.vmat`), 0 missing. The Mud change is the same targeted triplanar rule (its grass top was likewise selected over side/bottom).

## Blockers / remaining work

- Transient concurrent-worker edits blocked the first two builds and removed the harness runtime config; resolved by waiting, rebuilding, and isolating the runner in scratch. No remaining blocker to the headless gate.
- Live `Assets/imported` was deliberately NOT regenerated (task constraint). The Director's re-import plus rendered frame is the sole visual sign-off; a single-texture s&box route cannot reproduce Unity's orientation blend, as the emitted Information line states.

## 2026-11-30 05:00 live reimport + play capture (dev_loop final)
- Full live reimport and play capture completed; frames under
  `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/devloop-final/shot-01-main-camera-1.png`
  and `shot-03-camera-3.png`.
- `shot-01`: rocks read pale grey/off-white/pinkish-tan stone against the green terrain; no grass-green boulders.
- `shot-03`: rocks around the pond read grey/blue-grey/tan; remaining artifacts are low-detail/smeared single-side texture and green moss/colour bleed, not the reported all-green albedo.
- Distant trees/bushes are visibly more simplified than foreground vegetation, consistent with the restored LOD thresholds.
- Visual sign-off still the Director's; the code fix and live frame evidence are complete.
