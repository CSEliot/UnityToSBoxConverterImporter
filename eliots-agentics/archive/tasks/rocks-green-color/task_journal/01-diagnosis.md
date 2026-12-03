# 2026-11-30 Diagnosis: rocks render green (Phase 1, read-only)

## Scope / assets the Director sees

- PNB rock prefabs under `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Prefabs/SM_Env_Rock_*.prefab`: 19 main rock/cliff/ground/pile/round prefabs override slot 0 with material guid `b635a8976224c5a4fad12d705bcf5e00` = `Materials/Rock_Grass_Triplanar_Meadow_01.mat` (verified by `propertyPath: m_Materials.Array.data[0]` in each wrapper prefab). Three small-rock prefabs use `c6030e4939d206544a563fc12dc8518f` = `PolygonNatureBiomesMeadow_Mat_01.mat`.
- Generated output `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/`: 32 rock `.vmdl` (incl. mirror variants) remap 29 times to `materials/rock_grass_triplanar_meadow_01.vmat`, 3 times to `materials/polygonnaturebiomesmeadow_mat_01.vmat`. Example `models/sm_env_rock_01.vmdl:54-55`: `from = "nature5.vmat"` -> `.../rock_grass_triplanar_meadow_01.vmat`.
- `Rock_Triplanar_Meadow_01.mat` (guid `ec0a4f0953908a441bfa225eea26fbe4`) is NOT referenced by any prefab (grep over `Assets` finds only its own `.meta`); no `.vmat` was generated for it. Only the grass-topped rock material exists in the output.
- PolygonGeneric rocks are NOT the green assets: all 15 `sm_gen_env_rock*.vmdl` remap to `materials/alts/generic_01_a.vmat`, whose `TextureColor` is `textures/alts/generic_01_a.png` (whole-image mean 130/127/125, neutral) and whose source prefab material guid `2a95f9ff80948c643a57b9e94a98eb3f` is not the grass material.

## Exact chain (Unity source -> generated)

`Rock_Grass_Triplanar_Meadow_01.mat` (Shader Graph `PolygonShader.shadergraph`, guid `19e269a311c45cd4482cf0ac0e694503`):

- `_Enable_Triplanar_Texture: 1`, `_Triplanar_Top_To_Side_Difference: 0.2`, `_Triplanar_Tiling_Top/Side/Bottom: {20,20}`.
- `_Triplanar_Texture_Top` guid `6064e4e3e79a3a1408ee2059beaa066b` -> `.../Terrain/Grass_Texture_01.png`.
- `_Triplanar_Texture_Side` and `_Triplanar_Texture_Bottom` guid `39b4fe910d1f8744295ef435fdc0e725` -> `.../Terrain/RockWall_Texture_01.png`.
- `_Triplanar_Normal_Texture_Top` guid `cab96a62a647e024a9868ca6bb815a34` -> `Ground_Normals_01.png`; Side/Bottom guid `521ceafff1ffd164294938dd33dbc3ab` -> `RockWall_Normals_01.png`.
- `_Color: {1,1,1,1}`, `_Color_Tint: {1,1,1,0}`, `_EmissionColor` black.
- Graph declares three distinct texture properties and a `UnityEditor.ShaderGraph.TriplanarNode` (`m_Name: "Triplanar"`, object `9a42fedfaef04eb1aba0979eeeddb5a8`) plus `Split Triplanar` subgraph nodes, i.e. top/side/bottom are blended by surface orientation in Unity.

Generated `materials/rock_grass_triplanar_meadow_01.vmat`:

- `shader "shaders/complex.shader"`; `g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"`; `TextureColor ".../terrain/grass_texture_01.png"`; `TextureNormal ".../terrain/ground_normals_01.png"`; `TextureTranslucency ".../terrain/grass_texture_01_iup_opacity.png"`; `F_ALPHA_TEST 1`, `g_flAlphaTestReference 0.500`; `g_flModelTintAmount 1.000`.
- No rockwall texture is bound anywhere in that `.vmat`; all three triplanar albedo slots collapse to the grass top texture.

Pixel evidence (Pillow, full 2048x2048 images):

- Generated `grass_texture_01.png`: whole-image mean RGB (103.0, 119.2, 36.0), green-dominant pixel fraction 1.00 on a 256x256 downsample; md5 equal to Unity source `Grass_Texture_01.png` (`ef784ac8135d6d4714ff3dade914768f`) -> texture conversion is faithful, the file really is grass green.
- Generated `rockwall_texture_01.png`: mean (148.2, 128.2, 107.0), green-dominant fraction 0.00; md5 equal to Unity source (`e5ec9df5203261e57e14b64c3448a50f`). The correct rock-coloured texture was imported but never bound by the rock material.
- `grass_texture_01_iup_opacity.png` and `rockwall_texture_01_iup_opacity.png`: RGBA extrema all (255,255) -> no alpha cutout/clipping and no opacity-as-colour signal.
- FBX byte probe on PNB rock models and a Generic rock: `LayerElementColor` count 0 -> no vertex-colour layer feeding a tint.

## Verdict (high-confidence structural mechanism, final visual sign-off still Director's)

The green comes from **albedo slot selection for a triplanar Shader Graph material**: `UnityMaterial.ColorProperties` lists `_Triplanar_Texture_Top` before `_Triplanar_Texture_Side`/`_Triplanar_Texture_Bottom`, and `Texture(resolve, ColorProperties)` returns the first bound property. For `Rock_Grass_Triplanar_Meadow_01` that first property is `Grass_Texture_01.png` (green). s&box `complex.shader` has a single `TextureColor`, no triplanar blend, so every face of the rock is painted with the up-facing grass texture; Unity blends that grass only onto upward-facing surfaces and uses `RockWall_Texture_01.png` on sides/bottom. The same first-wins rule picks `Ground_Normals_01.png` instead of `RockWall_Normals_01.png`. Not the cause: tint/vertex colour (`g_vColorTint` white, no FBX colour layer), opacity (all 255), texture colour-space conversion (generated PNG md5 == Unity source), foliage-material reuse (the material really is the Unity-assigned rock material), shader route (`complex.shader` is the importer's normal route).

## Exact fix sites

1. `Editor/Core/UnityMaterial.cs:66-71` `ColorProperties` and `:73-78` `NormalProperties`: the triplanar top entries precede side/bottom; `:465` writes `TextureColor` from `Texture(resolve, ColorProperties)` and `:485` writes `TextureNormal` from `Texture(resolve, NormalProperties)`. Fix here: for materials whose shader graph is `PolygonShader.shadergraph` and which author triplanar slots (`_Enable_Triplanar_Texture: 1`), select the rock side/bottom texture (guid `39b4fe910d1f8744295ef435fdc0e725` for PNB Meadow) as base albedo and `RockWall_Normals_01` as normal, or implement a labelled triplanar NEW MAPPING with a developer-tweakable override; keep the grass texture only as an explicit top/overlay knob. Do not silently reorder the arrays for every Shader Graph material.
2. `Editor/Core/UnityImport.cs:93` (`parsed.ColorTextureGuid` naming) and `:490-510` (slot remaps): keep the material path/remap stable so all 19 rock prefabs still resolve to one material; regenerate `Assets/imported/.../rock_grass_triplanar_meadow_01.vmat` from fixed HEAD (generated tree is gitignored and Director-owned, no hand edit as a deliverable).
3. Stated caveat: a single-texture substitute cannot reproduce Unity's orientation blend. If a triplanar-capable shader route is chosen instead, repointing the shader changes its channel contract and needs verification that every bound channel is consumed.

## Falsifying observation

- If a rendered s&box rock whose `.vmat` `TextureColor` is repointed to `rockwall_texture_01.png` (mean 148/128/107) still renders green, this albedo-selection mechanism is falsified and the colour must come from lighting/vertex data/shader instead.
- If Unity's own render of `SM_Env_Rock_01` shows grass over the whole mesh (not just upward faces), the green is source-authored and the importer is faithful; then the task premise is wrong.
- If `_Triplanar_Texture_Side` also resolved to `Grass_Texture_01.png` or `g_vColorTint` were non-white, the chain above would be falsified. Both are false on disk.

## Diagnosis path

Read task folder + `unityimporterplus` skill and `references/urp-support.md` -> enumerated `*rock*` in Unity source and generated tree -> resolved material GUIDs and per-prefab slot overrides -> compared Unity `.mat` texture GUIDs with generated `.vmat` lines -> Pillow means/md5/alpha extrema and FBX colour-layer byte probe -> inspected `PolygonShader.shadergraph` properties/TriplanarNode -> identified `UnityMaterial.cs` first-wins property lists as the fix seam. No code/asset edits, no import, no editor launch, no git operations.
