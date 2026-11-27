# Worker rerun of task.md failing assertions (2026-11-27, HEAD cd90168, pre-fix)

All commands run from `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`
unless a `cd` is shown. Fixture: `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest`.
Harness built from current (unmodified) HEAD with
`DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"` => `Build succeeded. 0 Warning(s) 0 Error(s)`.

## A1 - generated grass .vmat has a dark tint over a coloured albedo — FAILS

Command:
```
for f in Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/grass_mid_01.vmat Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/grass_01.vmat Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/plants/grass_tall_mat_02.vmat; do echo "--- $f"; grep -n -e g_vColorTint -e TextureColor "$f"; done
```
Output:
```
grass_mid_01.vmat:22: g_vColorTint "[0.124550 0.169811 0.037647 1.000000]"
grass_mid_01.vmat:23: TextureColor "imported/.../textures/plants/grass_mid_01.tga"
grass_01.vmat:22: g_vColorTint "[0.125490 0.168627 0.039216 1.000000]"
grass_01.vmat:23: TextureColor "imported/.../textures/plants/grass_01.tga"
grass_tall_mat_02.vmat:22: g_vColorTint "[0.125490 0.168627 0.039216 1.000000]"
grass_tall_mat_02.vmat:23: TextureColor "imported/.../textures/plants/grass_01.tga"
```
Verdict: FAILS (assertion is "no dark multiply over albedo").

## A2 - tint is a verbatim Unity Shader Graph flat-colour property — FAILS

Command (from SyntyForest):
```
for f in Assets/.../Materials/Plants/Grass_Med_Mat_01.mat Assets/.../Materials/Plants/Grass_Tall_Mat_02.mat; do grep -n -e _Leaf_Base_Color -e _Leaf_Flat_Color -e _LEAFFLATCOLOURSWITCH_ON -e m_ValidKeywords -e m_InvalidKeywords "$f"; done
```
Output (both files): `m_ValidKeywords:` line 27, `m_InvalidKeywords:` line 29,
`- _LEAFFLATCOLOURSWITCH_ON` line 34, `_Leaf_Flat_Color: 1` line 182/183,
`_Leaf_Base_Color: {r: 0.12454951, g: 0.16981131, b: 0.037646845, a: 1}` line 284 and
`{r: 0.1254902, g: 0.16862746, b: 0.039215688, a: 1}` line 285.
Verdict: FAILS. Note the disconfirming detail: `_LEAFFLATCOLOURSWITCH_ON` is in the
explicitly-OFF keyword list while the authoring float reads 1.

## A3 - Foliage.shadergraph wiring (named M1 falsifier) — ASSUMPTION CONFIRMED

Command: inline Python `json.JSONDecoder().raw_decode` over the concatenated JSON objects of
`Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` (1,173,636 bytes, 1404 objects), edges from
`GraphData.m_Edges`, backward walk from `BlockNode SurfaceDescription.BaseColor`. Exact chain:
```
BlockNode(SurfaceDescription.BaseColor) <- RedirectNodeData
  <- BranchNode(0fa1c221) [True] = LerpNode(a7664715)
       <- BranchNode(f4d5735b) Predicate = PropertyNode(Leaf Flat Color, _Leaf_Flat_Color)
          True  = PropertyNode(Leaf Base Color, _Leaf_Base_Color) / Use Color Noise lerp
          False = albedo sample (Leaf Texture / Trunk Texture) blended with colour noise
  <- BranchNode(0fa1c221) [False] = trunk flat-colour branch (Trunk Flat Color Switch predicate)
```
Verdict: M1 CONFIRMED by its named falsifier — the flat colour REPLACES the albedo in a Branch;
it is not a multiply. s&box's `g_vColorTint` multiplies `TextureColor`, so copying the flat
colour onto an already-coloured grass albedo double-darkens it.
Property object: `_Leaf_Flat_Color` = `BooleanShaderProperty`, default `false`, no `_LEAF_FLAT_COLOR_ON`
keyword string in the graph; the material's `_LEAFFLATCOLOURSWITCH_ON` is serialized in
`m_InvalidKeywords`. Census of all 40 Foliage `.mat`: 17 have `_Leaf_Flat_Color: 1` and all 17
carry `_LEAFFLATCOLOURSWITCH_ON` in `m_InvalidKeywords` (explicitly OFF), never in `m_ValidKeywords`.

## A3b - M2 falsifier — M2 FALSIFIED for the reported grass

Command: inline Python over the 12 `ambiguous-material` entries of
`Documentation/export-report-synty-forest-2.json`, matching each FBX guid to its prefab and
reading `propertyPath: m_Materials.Array.data[0]` objectReference guids. Output:
```
Grass_Med_Clump_01/02/03, Grass_Med_Plane_01 -> Grass_Med_Mat_01.mat
Grass_Short_Clump_01/02/03, Grass_Short_Plane_01 -> Grass_Short_Mat_01.mat
Wildflowers_01/02, Wildflowers_Patch_01/02 -> no direct m_Materials override in the wrapper prefab
```
Generated `models/sm_env_grass_med_clump_03.vmdl` remaps both slots to
`materials/plants/grass_mid_01.vmat`; its Unity source is `Grass_Med_Mat_01.mat`. Material
selection is therefore correct for the reported model; the ambiguity is a separate lead, not
the cause of the dark tint. Finding, not discarded.

## A3c - M3 — NOT DISCONFIRMED headlessly, not adopted

No editor launch this round, so no two rendered frames were compared. The objective defect is
in serialized data (a dark multiply over a coloured albedo) and is fixed headlessly; no light,
exposure or scene value is changed. This is recorded as a limit, not as evidence for M3.

## A4 - fresh same-HEAD harness import — FAILS

Baseline run (before any code edit, current HEAD bytes):
```
DOTNET_PROCESSOR_COUNT=1 <harness>/bin/Release/net10.0/harness.exe \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
  C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task32/base-synty/out \
  C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task32/base-synty/report.json
```
Exit 1 (harness exits 1 whenever the report has unresolved issues; treated as data).
`find .../base-synty/out -type f | wc -l` = 2944. Report: Unresolved 43
(missing-texture 13, prefab-material-assignment 1, ambiguous-material 12, unassigned-material 17),
Warnings 128, Information 2083, TextureProcessing 85 source decodes.
Positive source-vs-generated assertion (inline Python; prints both sides):
```
grass_mid_01.vmat | Unity source _Leaf_Base_Color = 0.124550 0.169811 0.037647 1.000000 | generated g_vColorTint = 0.124550 0.169811 0.037647 1.000000 | DARK TINT COPIED = True
grass_tall_mat_02.vmat | Unity source _Leaf_Base_Color = 0.125490 0.168627 0.039216 1.000000 | generated g_vColorTint = 0.125490 0.168627 0.039216 1.000000 | DARK TINT COPIED = True
```
Verdict: FAILS. Report A/B counts are NOT the comparison baseline (different runner and options);
the same-runner baseline above is used for the post-fix round.
