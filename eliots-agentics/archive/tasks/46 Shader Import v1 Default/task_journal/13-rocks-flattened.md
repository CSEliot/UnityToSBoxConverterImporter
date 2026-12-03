# 13 — Rocks do not fit their geometry (shaders ON)

2026-12-01 21:55. Worked from `10-shaders-on-feedback.md` symptom 3, verbatim:

> "The rocks don't fit their geometry and ... appear to be flattened into the terrain???"

Scope: ON-path fix only. `ShaderGraphSettings.ConversionEnabled` stays false; no default-on flip. No
new task. No git, no editor, no hand edit of `Assets/imported`, no live-asset patches, no Signal/NTFY.

## Verdict

**A generated-shader binding defect, not a texture-selection or UV-scale defect.**

The meadow rock `sm_env_rock_01` binds `rock_grass_triplanar_meadow_01.vmat`, which with shaders ON
points at the generated `imported/shadergraph/polygonshader_sg.shader`. That generated shader cannot
express Unity's triplanar orientation blend, and it fails in three ways that together read exactly as
"texture does not fit the geometry / flattened into the terrain":

1. **No surface-orientation weight.** The three face weights are constants, not `abs(worldNormal)`
   terms. Top weight is `1.0` and Side weight is `1.0`, so both faces are added at full strength and
   then saturated; Bottom is forced to `0.0`:
   - `polygonshader_sg.shader:188` `float t35 = 1.000000;`
   - `:189` `float t36 = saturate( t35 );`
   - `:190` `float t37 = t34 * t36;` — Top weight, always `t14.y` = `1.0`
   - `:186` `float4 t33 = t14.x * t32;` — Side weight, always `1.0`
   - `:204` `float t51 = t34 * t50;` — Bottom weight, `t50 = 1 - t36 = 0`, always `0.0`
   - `:224` `float4 t71 = saturate( t70 );` — the two full-strength faces are summed then clamped
2. **Degenerate Side projection.** The Side face is sampled from a constant U, i.e. one texture
   column for every pixel on every vertical face:
   - `:175` `float t22 = t21.z * 0.000000;`
   - `:176` `float2 t23 = float2( t22, t21.y );`
   A rock is mostly vertical faces, so its visible surface becomes a vertical smear of a single
   texel column — the "doesn't fit the geometry" reading.
3. **Zero triplanar normal.** With `g_bEnableTriplanarNormals 1` the blended normal addend is a zero
   vector, and the result is normalised from zero:
   - `:337` `float3 t184 = ( t181 ? float3( t183 ) : t179 );` where `t183 = t182 = 0.000000`
   - `:338` `float3 t185 = normalize( float3( ( t180.xy + t184.xy ) * 0.5, t180.z * t184.z ) );`
   `g_bEnableNormalTexture` is `0` on this material, so `t180 = (0,0,1)` and `:338` evaluates to
   `normalize( float3( 0, 0, 0 ) )`. The shading model receives an undefined normal, which is also
   why the same path previously reported rocks as black.

**Why the existing safety net did not fire.** `UnityMaterial.ApplyTriplanarSingleFace`
(`Editor/Core/UnityMaterial.cs:452`) already reduces a Shader Graph triplanar material to one authored
face for the hand-port route, and the Director validated that the OFF path's rock albedo was correct
(`47 Visual Feedback/task_journal/01-diagnosis.md:56`). But `ToVmat` returns into
`ConvertedGraphVmat` **before** the single-face selection runs, so with shaders ON the material kept
all three faces and handed the blend to the generated shader. The OFF-validated route was simply
bypassed.

## Ruled out

- **Face selection / normal-map declaration.** The source material's face wiring is correct and the
  emitter reproduces it faithfully. `rock_grass_triplanar_meadow_01.mat:69-80` binds
  `_Triplanar_Texture_Top` = guid `6064e4e3…` and `_Triplanar_Texture_Side`/`_Bottom` = guid
  `39b4fe91…`; the emitted vmat resolves those to `grass_texture_01.png` and
  `rockwall_texture_01.png` respectively (`rock_grass_triplanar_meadow_01.vmat:12-14`). Source and
  output agree; nothing is swapped.
- **UV scale / terrain layer tiling.** Terrain `.tmat` `UVScale` is already per-layer and sane from
  the earlier fix — `mud_gravel` 14.76375, `cobblestone` 3.69094, `dirt` 4.92125, `dirt_cracked`
  2.460625 against `TerrainTileUnitsInches = 32`. And the rock is not a terrain splat at all: it is a
  separate VMDL whose material remap is `nature5.vmat` ->
  `materials/rock_grass_triplanar_meadow_01.vmat`
  (`sm_env_rock_01.vmdl`, `MaterialGroupList`), so terrain tiling cannot reach it.
- **Alpha test deleting the rock.** `m.Opacity = t84.w` (`:369`) reads the base texture, and with the
  base texture unbound that was fragile. It is not the cause of the *shape* symptom and it becomes
  well-defined after this fix: `rockwall_texture_01.png` is mode `RGB` at 2048x2048 (no alpha
  channel), so the sampled alpha is 1.0 and `clip( m.Opacity - 0.5 )` cannot discard it.

## Fix

Ownership respected: only `Editor/Core/UnityMaterial.cs` was edited. The shader emitter
(`ShaderGraphEmitter.cs` / `ShaderGraphNodeTable.cs`) is a different owner's file and has no triplanar
node handler at all (`grep -n "Triplanar" Editor/Core/ShaderGraph*.cs` = 0 hits), so the correct seam
here is the vmat, not the shader text.

- `Editor/Core/UnityMaterial.cs:489-502` — doc comment recording the three measured defects above and
  stating the mapping is a NEW MAPPING, not recovered Unity data.
- `Editor/Core/UnityMaterial.cs:504` — new `ApplyTriplanarToGeneratedShader( resolve, values )`.
  Gated on `PreferTriplanarSideTextures` and `_Enable_Triplanar_Texture == 1`, so it is opt-out for
  any project that wants the legacy bindings.
- `Editor/Core/UnityMaterial.cs:526-532` — it binds the authored face through the generated shader's
  own base-texture path on the mesh's own UVs (`g_vBaseTiling` taken from the source `m_Scale`), and
  clears both triplanar flags, which is also what makes `:338` well-formed again.
- `Editor/Core/UnityMaterial.cs:879` — call site in `ConvertedGraphVmat`, immediately before the vmat
  text is assembled; the per-material outcome is added to `Information`.

No shader source was touched, so the Dev ShaderCompiler output for the 13 generated shaders is
unchanged by this fix; only vmat property bindings moved.

## Measured before / after

`rock_grass_triplanar_meadow_01.vmat`, generated from the same Unity source:

| key | before (live ON tree, HEAD e2eb2e7) | after (scratch ON, post-fix) |
|---|---|---|
| `g_bEnableTriplanarTexture` | `:21` `"1"` | `:77` `"0"` |
| `g_bEnableTriplanarNormals` | `:44` `"1"` | `:78` `"0"` |
| `g_bEnableBaseTexture` | `:23` `"0"` | `:79` `"1"` |
| `TextureBaseTexture` | absent | `:80` `"imported/synty/polygonnaturebiomes/pnb_meadow_forest/terrain/rockwall_texture_01.png"` |
| `g_vBaseTiling` | `:25` `"[1.000000 1.000000]"` | `:81` `"[1.000000 1.000000]"` |

The three `TextureTriplanarTexture*` bindings are deliberately left in place and untouched; they are
now unused by the shading path but still describe the source faithfully.

Report delta, same flags (`--import-shaders`, folder import, no `--scenes`):

- `Unresolved` 44 — unchanged (the HEAD 43 codes plus the one deliberate water `sg-conversion-skipped`).
- `Warnings` 129, `Information` 2226.
- New Information line present for `Generic_Triplanar_Grass_01.mat` (and the same class of line for
  `Mud_Triplanar_Meadow_01.mat` and `Rock_Grass_Triplanar_Meadow_01.mat`):
  `NEW MAPPING (Shader Graph triplanar, generated shader): albedo = Side face (TextureBaseTexture from _Triplanar_Texture_Side) on mesh UVs; g_bEnableTriplanarTexture/g_bEnableTriplanarNormals 0. …`
- `ShaderGraphConversion {ConversionEnabled: true, ReplaceHandPorts: true, GeneratedShaders: 13}`.
- Four materials carry `g_bEnableTriplanarTexture "1"` in the tree
  (`generic_triplanar_grass_01`, `mud_triplanar_meadow_01`, `rockwall_texture_01`,
  `rock_grass_triplanar_meadow_01`), so the change is scoped to exactly those four.

## Commands and gates

Build (required before any import):
```
export TMPDIR=C:/Users/Eliot/AppData/Local/Temp TMP=… TEMP=…
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
```
-> `Build succeeded. 0 Warning(s) 0 Error(s)`, 3.98 s.

Fresh scratch ON import:
```
OUT=C:/Users/Eliot/AppData/Local/Temp/iup-on-13
dotnet Documentation/Unity-To-SBox-Automated/harness/bin/Release/net10.0/harness.dll \
  --import-shaders C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest "$OUT/out" "$OUT/on-report.json"
```
-> exit 0, 13 generated shaders, 4 Unity scenes not converted (scene import off, expected).

Generated-output verification:
```
python Documentation/Unity-To-SBox-Automated/verify_output.py "$OUT/out" "$OUT/out/imported"
```
-> `checked 1592 files, 0 problems`, exit 0. (`engine?` lines naming `materials/default/default_*.tga`
are informational, not problems.) 1592 is this scratch tree's own count and is not comparable to the
live tree's 1634, which carries editor-side artefacts.

| gate | result |
|---|---|
| harness build, 0 warnings 0 errors | PASS |
| fresh scratch ON import exits 0 | PASS |
| `verify_output.py` 0 problems | PASS — 1592 files |
| emitted vmat carries the single-face binding | PASS — lines 77-81 above |
| `Unresolved` unchanged at 44 | PASS — no new code |
| Dev ShaderCompiler | NOT RUN — no `.shader` source changed; 13 generated shaders are byte-identical to the reviewed ON set |
| rendered ON frame of the rocks | NOT CAPTURED — perceptual sign-off remains the Director's |

## Open items

- One frame of the rocks with shaders ON from the Director's editor is still the only proof of the
  visual outcome; this note claims the mechanism and the emitted bytes, not the render.
- The generated triplanar transcription itself (`:175`, `:188-190`, `:204`, `:337-338`) is unfixed and
  belongs to the shader-emitter owner. This change routes around it; any future graph that reaches
  triplanar through a different node shape will hit the same class of defect, and the correct long-term
  fix is a real `TriplanarNode` handler emitting `abs(worldNormal)` weights and a valid normal blend.
