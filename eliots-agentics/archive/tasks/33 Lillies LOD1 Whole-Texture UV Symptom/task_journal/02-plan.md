# Task 33 plan - Lillies LOD1 whole-texture/UV symptom

Turn protocol: QUESTION-ONLY. The Master withheld PERMISSION (task 33 is QUEUED behind task 32 on the shared `Editor/Core` harness compilation unit). This turn writes ONLY this plan. No code edits, no build, no git, no editor launch, no `status.md` rewrite, no commit, no push. Implementation starts only on an explicit `PERMISSION` continuation.

## 1. State read this turn

`common.md`, `roles/worker.md`, task folder `status.md` / `task.md` / `task_journal/01-failing-assertions.md`, parent `SPEC.md`, skill `unityimporterplus` + `references/fbx-source-probing.md`. Header: `STARTED? NO! CLARIFIED? YES! HISTORY? YES! REVIEWED? NO! DONE? NO!`. Per worker.md step 3 the plan is posted now; the Master's explicit target `02-plan.md` overrides the generic `01-plan.md` example. Project root: `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2` (HEAD cd90168).

## 2. Facts already verified on disk (no `Editor/Core` reads while task 32 edits)

- Generated `models/sm_env_lillies_03.vmdl` ALREADY has `RenderMeshFile` `SM_Env_Lillies_03_LOD1` and `SM_Env_Lillies_03_LOD0` plus a two-child `LODGroup` (switch_threshold 0.0, 50.0). Do NOT "add a mesh"; the Director withdrew the missing-model reading.
- Both remaps (`lambert2047.vmat`, `nature4.vmat`) go to `materials/nowind_mat_01.vmat`, whose `TextureColor` is the whole atlas `.../textures/polygonnaturebiomes_meadow_texture_01.png`.
- Generated FBX (confirmed present): `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.fbx`.
- Unity source FBX (confirmed present): `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Lillies_03.fbx`.
- Source `.fbx.meta` (same folder): `materialImportMode: 0`, `materialName: 0`, `materialSearch: 1`, `materialLocation: 1` (Unity auto-generates FBX-embedded material names), `swapUVChannels: 0`, and `meshes.lODScreenPercentages: [0.25, 0.01]`. No standalone `.mat` named `lambert2047` / `nature4` exists under the Unity `Assets/` tree - they are FBX-embedded names, so resolution must go through the embedded Material nodes, the model's material dependencies, and any prefab-embedded material, not a filename search alone.
- `blender` is NOT on this host's PATH and no Blender Foundation install was found. This blocks the M1 probe as written; see Question 3.
- While task 32 is mid-edit, all evidence comes from generated artifacts, the two FBX files, the `.fbx.meta`, the Unity source assets and the report JSONs - never live `Editor/Core/*.cs`.

## 3. Failing assertions, run BEFORE any fix (task.md "Failing assertions")

- F1 (A1, context): confirm both LOD nodes and the LODGroup exist in the generated `.vmdl`; this is NOT the failure.
- F2 (A2, must FAIL): LOD1 material does not reference the whole atlas - already fails via the `nowind_mat_01.vmat` remap; re-confirm from current output.
- F3 (A3, must FAIL): LOD1 and LOD0 mesh UV extents are not both the full 0..1 atlas - OPEN, decided by the Blender probe in §4 (source and generated FBX).
- F4 (A4, must FAIL): the two LODs are not forced onto one material that suits only LOD0 - already fails via both remaps pointing at `nowind_mat_01.vmat`.
- F5 (positive, after fix): a fresh same-HEAD import prints the source UV bounds / material guid beside the generated value, proving the new path ran (a 0/0 compile or an unchanged-output diff is not proof).

## 4. P0 probe - exact headless Blender UV bounding box (decides M1)

Scratch script, written to scratch only and NEVER committed:
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/uv_bbox_probe.py`

```python
# scratch only; never committed
import bpy, sys, os
argv = sys.argv[sys.argv.index("--") + 1:]
fbx = argv[0]
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=fbx)
print("PROBE_IMPORTED", os.path.abspath(fbx),
      sorted(o.name for o in bpy.data.objects if o.type == 'MESH'))
for obj in sorted(bpy.data.objects, key=lambda o: o.name):
    if obj.type != 'MESH':
        continue
    key = obj.name.upper()
    if 'SM_ENV_LILLIES_03_LOD0' not in key and 'SM_ENV_LILLIES_03_LOD1' not in key:
        continue
    uv = obj.data.uv_layers.active
    us = [d.uv[0] for d in uv.data] if uv else []
    vs = [d.uv[1] for d in uv.data] if uv else []
    print("PROBE_UV fbx=%s obj=%s verts=%d polys=%d loops=%d dims=%s uv=%s "
          "U=[%.6f,%.6f] V=[%.6f,%.6f]" %
          (os.path.basename(fbx), obj.name,
           len(obj.data.vertices), len(obj.data.polygons), len(obj.data.loops),
           tuple(round(float(x), 4) for x in obj.dimensions),
           uv.name if uv else 'NONE',
           min(us) if us else -1.0, max(us) if us else -1.0,
           min(vs) if vs else -1.0, max(vs) if vs else -1.0))
```

Exact commands (run once per FBX, tee each to a scratch evidence file, e.g. `.../scratch/urp-symptoms/lillies-uv-probe.txt`; `--factory-startup` removes addon variance, names matched case-insensitively because Blender's FBX importer can rename nodes):

```
blender --background --factory-startup --python C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/uv_bbox_probe.py -- C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/models/sm_env_lillies_03.fbx
blender --background --factory-startup --python C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/uv_bbox_probe.py -- C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Models/SM_Env_Lillies_03.fbx
```
(If Blender is installed but its executable is not on PATH, invoke the absolute `blender.exe` path found under `Program Files/Blender Foundation/...` in place of `blender`, and record that path in the evidence file. If Blender is unavailable entirely, use the bounded pure-Python v7500 node reader of `references/fbx-source-probing.md` in scratch to decode the `LayerElementUV` `f` array for the same two named Model nodes - same decision rule, same evidence file - and flag the substitution to the Master; never commit either script.)

Decision rule for M1 (F3): M1 is CONFIRMED only if LOD1's UV bbox spans essentially the full atlas (U and V widths >= ~0.98) while LOD0's is a strict sub-rectangle, in the Unity SOURCE FBX (the generated FBX must agree; a source sub-rect plus a generated full-atlas would instead implicate the FBX rewrite stage). M1 is FALSIFIED if the source LOD1 UVs are already a sub-rect (the whole-texture look then comes from material selection/texture, not UV extent) or if both LODs span the full atlas in the source. Record the literal printed U/V bounds and mesh dimensions; never fabricate values. `dims` and `polys` also settle whether LOD1 is a real 3-D mesh or a flat billboard card (feeds M3).

## 5. Resolving `lambert2047.vmat` / `nature4.vmat` to Unity `.mat` (decides M2)

1. Read `Documentation/export-report-synty-forest-2.json` Information/Unresolved lines for the lillies FBX to see which material name the dependency inference chose and why, plus any `unassigned-material` / `ambiguous-material` entry.
2. Grep the Unity SyntyForest `Assets/` tree (`rg -n "lambert2047|nature4|_Leaf_Texture"`) for these embedded names and for prefab-embedded materials; the `.fbx.meta` shows no standalone `.mat`, so expect the names to come from FBX Material nodes and the model's renderers.
3. With the scratch bounded v7500 node reader (`references/fbx-source-probing.md`), walk `Objects` children named `Material` and `Model`, print the ID -> name map, the literal name offsets (`d.find(b'lambert2047')`, `d.find(b'nature4')`), and each `Connections` `C` triple `('S','OO'),('L',materialID),('L',lodModelID)`. That triple is the decisive binding of material to LOD0 vs LOD1 (a `.vmdl` `MaterialGroupList` is model-global and cannot show it).
4. Resolve each material's `_Leaf_Texture` / `_MainTex` guid to a texture asset path via the `guid:` in its `.meta`, then compare that path with the generated `nowind_mat_01.vmat` `TextureColor` (`.../polygonnaturebiomes_meadow_texture_01.png`). F2 (M2 falsifier): if the resolved guids name the SAME whole atlas, M2 is FALSIFIED; if they name a distinct sub-region texture, M2 is CONFIRMED and the dependency-inference/material-selection path in `UnityImport.cs` is the target.
5. Cross-check source `lODScreenPercentages: [0.25, 0.01]` and `swapUVChannels: 0` from the `.fbx.meta` against the generated `switch_threshold 0.0 / 50.0`; note whether the source LOD thresholds were ignored (a NEW MAPPING question) without changing anything yet.

## 6. Mechanism decision table (named falsifier decides each)

| Mechanism | Named falsifier | Confirm signal | Falsify signal | Fix direction if confirmed |
|---|---|---|---|---|
| M1: LOD1 FBX UVs cover full 0..1 (card); Unity picks a sub-region via UV1/vertex colour/other material; s&box applies one material + UV0 to both | F1 = headless Blender UV bbox, LOD0 vs LOD1, source AND generated FBX (§4) | Source LOD1 U/V width ~1 with LOD0 a sub-rect | Source LOD1 already a sub-rect, or both full | `UnityModel.cs` / `UnityImport.cs`: select or author the LOD1 sub-region (developer-tweakable under `Pipeline == Urp`), keep both existing RenderMeshFile nodes |
| M2: dependency inference chose the atlas-carrying `nowind_mat_01` for this FBX (same class as the 12 ambiguous grass entries) | F2 = resolve embedded names to `.mat` and compare `_Leaf_Texture` guid to generated `TextureColor` (§5) | Resolved guid points to a sub-region texture, not the atlas | Resolved guid points to the same whole atlas | `UnityImport.cs` material selection / `UnityMaterial.cs` slot remap, gated URP |
| M3: switch_threshold 50.0 shows a legitimate billboard LOD1 up close; orientation from the Unity graph | F3 = source LOD1 geometry from the Blender `polys`/`dims` output + source `lODScreenPercentages` + Director's observation distance | LOD1 is a flat card AND Director saw it near the 50.0 switch | LOD1 is a full 3-D mesh (falsifies billboard claim) | Do NOT invent a mesh/UV fix; revisit exposure/LOD thresholds as a NEW MAPPING, ask Director |

Winning mechanism is established with its named falsifier BEFORE any code choice. If two mechanisms survive, report the conflict to the Master rather than stacking fixes. Do not assume "missing model" and do not fabricate UV values or guids.

## 7. Fix policy (only after PERMISSION and a confirmed mechanism)

- Owner files: `Editor/Core/UnityImport.cs`, `Editor/Core/UnityModel.cs`, `Editor/Core/UnityMaterial.cs`. Do NOT read live `Editor/Core` files while task 32's worker is mid-edit; re-read once the edit lands.
- EOL/BOM: BOM-less LF on `UnityMaterial.cs`, `UnityImport.cs`, `UnityTerrain.cs`; BOM-less CRLF on `UnityArchive.cs`, `ImportPlan.cs`, `UnityPrefabExport.cs`, `UnitySceneExport.cs`. Check first bytes and line endings before and after.
- Gate every new rule on `Pipeline == Urp`; route new paths through `UnityImport.DiskPath`; expose any NEW MAPPING (UV sub-rect, LOD threshold, card material) as a developer-tweakable property; portability and DRY.
- Keep the existing LOD0/LOD1 mesh nodes and LODGroup; never add a mesh. LEAVE IT COMPILING; if the cap approaches, revert the partial change rather than ship half a file. Grep call sites before deleting any member.

## 8. Gates on the final reviewed bytes (deferred to the implementation turn)

Harness `harness.csproj` single-processor (`DOTNET_PROCESSOR_COUNT=1`, `--no-restore --no-incremental`, `-p:UseSharedCompilation=false`, `-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`) 0W/0E; `building` / `city--1` byte-identity against same-HEAD same-mode same-EOL baselines; `verify_output.py <outRoot> <outRoot>/imported` 0 problems; fresh SyntyForest import into scratch with a dedicated evidence file (Unresolved/Warnings/Information counts, per-code Unresolved, comparison to the previous round, attribute deltas by mode/decode counts); F5 positive assertion; rebuild harness then regenerate live `Assets/imported/` from the fixed HEAD before claiming the symptom moved. No new checker/harness, no editor launch, no push.

## 9. Hygiene at commit time (not this turn)

Stage explicit paths only: changed `Editor/Core/*.cs` plus the touched task-folder files (`task.md`, `task_journal/*.md`). Leave `unityimporterplus_branch_2.sbproj`, `Documentation/export-report-synty-forest.json`, `Documentation/export-report-synty-forest-2.json`, `Libraries/based.pathtool/.sbox/build/records/66df062f375baea8.json` and `Assets/imported/` unstaged. Signal USE IS BANNED; NTFY only. No editor launch (4A), no push, no `status.md` rewrite this turn.

## 10. Questions for the Director (relay via Master)

1. PERMISSION gate: task 33 is QUEUED behind task 32's shared `Editor/Core` harness build gate - confirm I may take the single implementer slot on the next turn once that gate closes; this turn wrote only this plan and left every status flag untouched.
2. M3 input: at roughly what camera distance / zoom did you see the whole-texture LOD1? The source `.fbx.meta` has `lODScreenPercentages [0.25, 0.01]` while the generated `.vmdl` uses `switch_threshold 0.0 / 50.0`; the observation distance decides whether LOD1 being shown up close explains the symptom.
3. Blender: headless Blender is not on this host's PATH and no install was found. Do you authorize installing Blender for the M1 UV probe, or should I extract the same UV bounding boxes with the bounded pure-Python v7500 FBX reader from `references/fbx-source-probing.md` (scratch only) - same decision rule, no new committed tooling?
4. NEW MAPPING: if M1 or M2 wins and the fix needs a new LOD1 UV-subregion / card-material mapping not recovered from Unity, do you authorize enabling it by default under `Pipeline == Urp`, or must it stay developer-tweakable and off by default per the standing rule?
5. Final sign-off: after the fix lands and I regenerate `Assets/imported/` from the fixed HEAD, will you re-open the editor and confirm the whole-texture LOD1 symptom is gone? No editor launch is allowed in this task's headless gates, so the perceptual close needs your observation.
