# How to use the AI-authored Foliage shader - SECONDARY ALTERNATIVE BACKUP

This shader is an ALTERNATIVE BACKUP, not the primary fix path. The primary fix remains the objective, headless material-mapping work in tasks 32/33/34. This task did NOT wire into generated `.vmat` output, did NOT change `Editor/Core`, and did NOT replace or modify any generated asset. Every file under `Assets/imported/` was left untouched.

## Worked one-line repoint (Master A1, 2026-11-27 05:40)

Worked example target:
`C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/lod_cards/treemeadow_02.vmat`

Its current shader line is:

	shader "shaders/complex.shader"

Exact steps:

1. Make a copy of that `.vmat` (or a material copy in the editor) so the generated asset itself is never edited.
2. Open the copy in a text editor and find the `shader "..."` line inside `Layer0` (line 5 in the generated file).
3. Change ONLY that line to:

	shader "shaders/foliage.shader"

4. Leave every other line alone. Keep `F_ALPHA_TEST 1`, `g_flAlphaTestReference "0.500"`, `g_flAntiAliasedEdgeStrength "1.000"`, `g_vColorTint`, `TextureColor` and `TextureTranslucency`: the backup shader consumes all of them through `Material.CommonInputs.hlsl` and the engine's alpha-to-coverage path.
5. Save the copy, select the mesh in the editor, and assign the copy in its ModelRenderer material slot. The `.vmat` references the `.shader` source path; the engine loads the compiled `shaders/foliage.shader_c` shipped beside it.
6. To revert, change that one line back to `shader "shaders/complex.shader"`.

Alternative target, in prose: the same one-line change can be tried on `materials/plants/grass_mid_01.vmat` under the same imported folder. It is another opt-in test target, not a reason to swap every generated foliage material.

The `.vmat` shader-line convention was verified before writing the deliverable: engine-authored and generated `.vmat` files use the source path `shader "shaders/complex.shader"` (e.g. `game/addons/content/Assets/materials/sbox/wall/wallpaper_a.vmat` and the generated `treemeadow_02.vmat`). A few core/debug vmats use a `.shader_c` path, but the project convention here is the source path.

## Where the look values appear in the editor

Select the mesh -> ModelRenderer -> material slot using the copied material -> Material Editor. The shader's `UiGroup("Foliage,...")` values appear in one **Foliage** group with subgroups:

- **Color** (`Foliage,20/Color`): `g_vColorTint` (4-component tint already carried by the generated material), `g_flModelTintAmount`, `g_vLeafBaseColor`, `g_bFoliageFlatColor` checkbox. `g_flAlphaTestReference` and `g_flAntiAliasedEdgeStrength` remain in the engine's **Translucent** group when `F_ALPHA_TEST` is on; `g_flAlphaTestReference` is the alpha cutoff.
- **Noise** (`Foliage,30/Noise`): `g_flFoliageUseColorNoise`, `g_flFoliageColorNoiseStrength`, `g_flFoliageColorNoiseLargeScale`, `g_flFoliageColorNoiseFineScale`, `g_bFoliageNoiseWorld` checkbox (the two-frequency tint: Unity "Color Noise Large Freq" + "Leaf Noise Color").
- **Vertex** (`Foliage,40/Vertex`): `g_bFoliageVertexTint` checkbox, `g_flFoliageVertexTintStrength`.
- **Alpha** (`Foliage,50/Alpha`): `g_flFoliageAlphaClipBias`.
- **Wind** (`Foliage,10/Wind`): `g_bFoliageWindEnabled` checkbox, `g_flFoliageWindAmount`, `g_flFoliageWindFreq`, `g_flFoliageWindNoiseScale`, `g_vFoliageWindDirection`.

Director-confirmed defaults (2026-11-27 05:42): wind toggle **OFF** (no motion until enabled); `g_vLeafBaseColor` **white** so the generated `g_vColorTint` drives the look.

Every value not recoverable from the Unity source is labelled `NEW MAPPING` in shader comments and is developer-tweakable and OFF/neutral by default: wind (off, amount 0), colour-noise strength (0; the two scales are inert until it is raised), world/object noise domain (off; UV is the Unity graph domain), vertex-colour tint (off), alpha clip bias (0). The wind frequencies/scales are behaviour ports, not recovered numeric constants.

Behaviours NOT reproduced, tracked as Post-Task Follow Ups rather than silently omitted: emission mask (`Enable Emission`), strong-wind / light-wind leaf-fade variant (`Enable Strong Wind`, `Light Wind Use Leaf Fade`), card billboarding.

A compile gate proves COMPILATION, not APPEARANCE. No in-editor visual test was performed by this task; no claim is made that the look matches the Unity reference.

Open: final in-editor look check on a material copy is the Director's.
