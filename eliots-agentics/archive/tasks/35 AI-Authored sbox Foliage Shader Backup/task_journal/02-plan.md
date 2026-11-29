# Task 35 plan - AI-authored s&box Foliage shader (SECONDARY ALTERNATIVE BACKUP)

Turn mode: QUESTION-ONLY (Master, 2026-11-27 05:19). This file is the plan only. No code or asset edits, no ShaderCompiler run, no git, no editor launch, no status.md/task.md rewrite this turn. The gate stays queued behind task 32's build gate.

## 1. Route: standalone `.shader`, not a `complex.shader` drop-in

Chosen: a standalone `Assets/shaders/foliage.shader` built on the verified `game/templates/material.shader` skeleton (FEATURES -> MODES -> COMMON -> VertexInput/PixelInput -> VS -> PS, modern `Material` / `ShadingModelStandard::Shade` class layer). It remains a secondary alternative backup: no Editor/Core edits, no generated-asset edits, no wiring into `.vmat` output, no replacement of any generated asset.

Why not the drop-in (evaluated after reading skill reference `references/legacy-surface-materials.md`): the `complex.shader` family route (template `game/core/shaders/vertex_color.shader`, `vr_shared_standard_*` include family) inherits every existing `.vmat` parameter name, which is attractive for a one-line repoint, but `complex.shader` ships only as `.shader_c`; exact feature/combo parity has to be reconstructed from strings/grep, the legacy `vr_*.fxc` layer is sparsely documented, and combo permutations inflate an already 68-115 s offline gate. With no editor available and a hard budget of two gate runs on a 0-pagefile host, the minimal modern template is the lower-risk compile target. The drop-in is the documented fallback if the standalone cannot preserve the generated `.vmat` values.

Portability measure for the one-line repoint: declare the shader's texture/colour inputs under the names already present in generated foliage `.vmat` files (`TextureColor`, `g_vColorTint`; float4 uses `Default4`, pitfall 15), so switching only the `shader "..."` line does not silently drop the existing base texture and tint. New look values get their own `g_fl*` / `g_v*` names under a `Foliage` UI group.

All includes, globals (`g_flTime`), samplers (`g_sAniso` et al.) and annotation macros will be verified against `game/core/shaders/` and `system.fxc` before writing the shader; nothing hand-written from memory (source-of-truth sections 3, 4, 6 and pitfalls 1, 2, 12, 14, 15, 16, 18).

## 2. Unity behaviours reproduced (from graph behaviour, never from JSON conversion)

Read-only source: `C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` (concatenated JSON objects; decode each separately). Verified names: `Vertex Color`, `Simple Noise`, `Time`, `Position`, `Color Noise Large Freq`, `Leaf Noise Color`, `Enable Emission`, `Enable Strong Wind`, `Light Wind Use Leaf Fade`, `SurfaceDescription.BaseColor`, `Multiply`, `UV`, `Sample Texture 2D`; floats `_Leaf_Flat_Color`, `_Leaf_Flat_Color_Switch`, `_Use_Color_Noise`, `_Use_Vertex_Color_Wind`, `_WindNoiseScale`, `_JitterAmount`, `_JitterFreq`, `_AlphaClip`.

1. Alpha clip - sample `Sample Texture 2D` alpha and discard below a threshold; expose `g_flFoliageAlphaClip` (slider 0..1, default 0.5, 0 = no clip). Prefer the engine's `F_ALPHA_TEST` path and its reference uniform if the verified template exposes one; otherwise an explicit `clip()` in both the Forward PS and the Depth PS so shadows match. Verify the exact macro name in engine source first. (Unity `_AlphaClip`.)
2. Leaf base colour - `g_vLeafBaseColor` (`UiType(Color)`, `Default3`, group `Foliage/Color`) multiplies the sampled base colour that feeds `SurfaceDescription.BaseColor`; `g_flLeafFlatColorSwitch` (0..1, default 0) selects flat `g_vLeafBaseColor` over the texture, matching `_Leaf_Flat_Color` / `_Leaf_Flat_Color_Switch`. Existing `g_vColorTint` from generated vmats stays in the product. (Unity `_Leaf_Base_Color` behaviours.)
3. Two-frequency colour-noise tint - two `Simple Noise` evaluations: `Color Noise Large Freq` (broad, low frequency) and `Leaf Noise Color` (fine, per-leaf), combined by `Multiply` into albedo. Tweakables: `g_flColorNoiseLargeScale`, `g_flColorNoiseFineScale`, `g_flColorNoiseStrength` (sliders, group `Foliage/Noise`); exact numeric defaults are illustrative, not recoverable from the graph, and are labelled as such. UV domain by default (matches the `UV` nodes); `F_FOLIAGE_NOISE_WORLD` feature (0 = UV, 1 = object/world) is a NEW MAPPING, developer-tweakable, off by default, because Synty palette-UV meshes can render UV noise flat (skill reference palette-UV trap). `_Use_Color_Noise` maps to a `g_flUseColorNoise` 0..1 toggle default 1.
4. Vertex-colour leaf tint - Unity `Vertex Color` node multiplied into the base colour. Do NOT declare a raw `float4 vColor : COLOR0`; a missing COLOR0 stream can default to black and zero the albedo. Use the engine `vVertexColor` interpolant from the verified vertex-input include, with `g_flFoliageVertexTintStrength` slider. Because s&box `vVertexColor` is not Unity's COLOR0 stream, this substitution is labelled a NEW MAPPING and gated by `F_FOLIAGE_VERTEX_COLOR`, default 0 (off); the generated vmat's `g_vColorTint` still carries the tint when off. (Unity `_Use_Vertex_Color_Wind`-adjacent vertex-colour path.)
5. Time-driven wind vertex offset with toggle - VS offset of vertex position driven by engine `g_flTime` and object-space position noise, before `FinalizeVertex`, mirrored in the Depth pass so shadows move with the leaves. Tweakables: `g_flWindAmount` (`_JitterAmount`), `g_flWindFreq` (`_JitterFreq`), `g_flWindNoiseScale` (`_WindNoiseScale`), `g_vWindDirection`; toggle `F_FOLIAGE_WIND` / `g_flWindEnabled`, default 0 (off, conservative backup), with any `StaticCombo` declared in the VS block (pitfall 3). No C# driver, no Editor/Core change.

Not reproduced, recorded in Post-Task Follow Ups rather than silently omitted: emission mask (`Enable Emission`), strong-wind / light-wind leaf-fade variant (`Enable Strong Wind`, `Light Wind Use Leaf Fade`), card billboarding. Each is a candidate for a later task.

Any other value not recoverable from the Unity source is labelled NEW MAPPING in shader comments and in `03-how-to-use.md`, is developer-tweakable, and defaults off.

## 3. Editor settings and where they appear

Every look value is a material parameter with `UiType` / `Range` / `Default{,3,4}` / `UiGroup` annotations (source-of-truth section 4), serialized in `Assets/shaders/foliage.vmat`. In the Material Editor they appear on the object's material: select the mesh -> ModelRenderer -> material slot using `foliage.vmat` -> Material Editor -> group **Foliage**, subgroups **Color** (leaf base colour, flat-colour switch, g_vColorTint), **Noise** (two scales, strength, UV/world feature), **Alpha** (clip threshold), **Wind** (amount, frequency, noise scale, direction, on/off). Feature switches appear as the shader's Feature checkboxes/dropdowns on the same material and are also settable as `F_*` lines in the `.vmat`. `03-how-to-use.md` will state this path literally.

## 4. Offline compile gate (exact absolute paths; deferred to a later turn)

Good copy - the shader must be UNDER the game root or it is silently skipped:

```
mkdir -p "C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-iup-foliage-gate"
cp "C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader" "C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-iup-foliage-gate/foliage.shader"
"C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe" -f -s "C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-iup-foliage-gate/foliage.shader"
```

Expect "Compiled successfully" plus `foliage.shader_c` beside the copy; budget 68-115 s per run, never in parallel with a Roslyn/Pillow build, and do not read a slow run as a hang. Copy the produced `.shader_c` to `Assets/shaders/foliage.shader_c` (`.gitignore` whitelists `!*.shader_c`).

Broken-copy negative control - copy the same shader to `zz-iup-foliage-gate/foliage_broken.shader` with one deliberate syntax error (undefined identifier), run the same command once, and require exit 1 plus an `error[E...]` line with a source line number. Two runs total; no third.

After both runs, remove the scratch gate folder. No editor launch (4A check first in any later editor round), no new tooling beyond this scratch gate copy, no staging of Director-side files. The gate proves compilation only, not appearance; perceptual sign-off stays with the Director.

## 5. Owned deliverables (four paths)

1. `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader` (BOM-less LF)
2. `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.vmat` (BOM-less LF; `shader "shaders/foliage.shader_c"`)
3. `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader_c` (copied from gate output)
4. This task folder's journal notes: `task_journal/02-plan.md` (this file), `task_journal/03-how-to-use.md` (literal one-line repoint steps plus ALTERNATIVE BACKUP statement; primary fix remains tasks 32/33/34), `task_journal/04-evidence.md` (exact commands, full stdout of both runs, `.shader_c` size, `.vmat` shader-line grep; BOM-less LF).

Untouched: `Editor/Core/`, `Assets/imported/`, `.sbproj`, both export-report JSONs, `Libraries/based.pathtool/.sbox/build/records/66df062f375baea8.json`, `status.md`, `task.md`, Hermes skills/memory/config.

## 6. Questions for the Director

1. Which generated foliage `.vmat` should be the worked repoint example in `03-how-to-use.md`: `materials/lod_cards/treemeadow_02.vmat` (the tree-colour symptom from 03:5x), or a grass material such as `materials/plants/grass_mid_01.vmat` as well?
2. Should the wind toggle default OFF (conservative backup: no motion until enabled) or ON (closer to the Unity graph behaviour)?
3. Should `g_vLeafBaseColor` default to white so the existing generated `g_vColorTint` drives the look, or to the Unity `_LeafBaseColour` value of the chosen target (tree: `0.262745 0.405660 0.000000`)?
