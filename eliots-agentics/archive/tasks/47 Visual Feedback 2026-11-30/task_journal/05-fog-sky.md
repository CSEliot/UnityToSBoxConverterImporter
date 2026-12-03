# 05 — Fog ring absent, sky split white/blue (emitter seam)

2026-12-01 22:05. Reopened task 47, shaders-ON path. Scope honoured: only
`Editor/Core/UnitySceneExport.cs` was edited; `UnityUrp.cs` was read and left unchanged (it is
detection/reporting only — no URP-specific defect reached this scene, whose sky and ambient come
from RenderSettings, not from a Volume). Default conversion stays OFF.

Visual baseline for this note: the visual worker's ON round (C1/C3/C4) — "world-azimuth-fixed sky
split, flat white / flat cyan-blue, no vertical gradient, clouds crossing the seam"; no fog ring in
any frame; C4 scarecrow, C2 lily pads and C3 windmills missing versus OFF.

## 1. The sky split is the Synty SKYDOME MESH, not the 2D skybox

Two independent skies are emitted into `demo.scene`, and the mesh one wins because it is geometry:

| emitted object | source | material | colours |
|---|---|---|---|
| `2D Skybox` → `Sandbox.SkyBox2D` (out3 `demo.scene:630183`) | RenderSettings built-in Default-Skybox (`Demo.unity:26`, fileID 10304) | `demo_iup_sky_gradient.vmat` (generated equirect TGA) | zenith `(158,215,255)` → ground `(176,153,107)` |
| `SM_Env_Skydome_01` ×2 (`demo.scene:592858`, `592978`), scale `50,50,67.37` | Unity scene, prefab material override | `skybox_meadows_mat_01.vmat` → generated `imported/shadergraph/skydome_sg.shader` (`demo.scene:592903`, `593023`) | `_Top_Color (0.031,0.267,0.580)` deep blue, `_Bottom_Color (1.000,0.949,0.902)` near-white |

The two colours in the Director's report — white and blue — are exactly this material's
`g_vBottomColor` / `g_vTopColor`. The 2D gradient's colours are light blue and tan, so the visible
sky in C1/C3/C4 is the dome.

The seam is a **world-position axis bug in the generated dome shader**, which is why it is fixed in
world space and cuts across the cloud ring:

```
Assets/imported/shadergraph/skydome_sg.shader:74   float t5 = g_flOffset;
Assets/imported/shadergraph/skydome_sg.shader:75   float3 t6 = m.WorldPosition;
Assets/imported/shadergraph/skydome_sg.shader:77   float t8 = t5 + t7.y;      // "height"
Assets/imported/shadergraph/skydome_sg.shader:78-82  t10 = t8 / max(|distance|) ; saturate ; pow(falloff)
Assets/imported/shadergraph/skydome_sg.shader:86   float4 t16 = lerp( bottomColor, topColor, t15 );
```

The Unity graph read **world Y as height** (Unity is Y-up). s&box is **Z-up**, so in the generated
shader `m.WorldPosition.y` is a *horizontal* axis: the blend weight is a function of distance along
one horizontal direction, i.e. a plane through the world. Everything on one side of the plane is
top colour, everything on the other is bottom colour, with the transition squeezed into
`g_flDistance = 1174` units — visually a flat white plate against a flat blue plate, seam fixed to
world azimuth, clouds crossing it, no vertical gradient. That is the reported frame exactly.

**Ownership:** the fix is one axis remap (Unity world `Y` → s&box world `Z`) in the ShaderGraph
emitter (`Editor/Core/ShaderGraphModel.cs` + the emitter that renders `m.WorldPosition` component
access) — outside this worker's two files. Same class of defect will hit any graph that reads a
world-position axis. Recorded, not edited.

## 2. Owned fix: the generated 2D gradient sky was banded too

Even as the *background* sky, the emitted gradient was two flat plates:

- `SkyGradientTga` split the image at row `round(0.5*(h-1))` with an `if (y <= split)` branch and
  no blend at the seam, and
- `SkyGradientExponent` defaulted to `0.5` (sqrt), which spends the horizon colour by ~row 2 of 8
  in the upper hemisphere.

Emitted asset, same scene, before → after (row = texel row, RGB):

| | size | upper rows | distinct upper rows | max adjacent step | zenith | horizon | ground |
|---|---|---|---|---|---|---|---|
| before | 32×16 | 9 | 9 | **11** | `(158,215,255)` | `(181,215,224)` | `(176,153,107)` |
| after | 128×64 | 33 | 28 | **4** | `(158,215,255)` | `(181,213,221)` | `(176,153,107)` |

(the max adjacent step is measured in 8-bit levels; more rows is also what makes the ramp survive a
narrow-FOV camera instead of landing on one texel)

Change, `Editor/Core/UnitySceneExport.cs`:

- `SkyGradientWidth` 32 → **128**, `SkyGradientHeight` 16 → **64** (2:1 equirect kept; the image is
  constant in longitude, so it still compresses to a couple of blocks).
- `SkyGradientExponent` 0.5 → **1.0**, with the doc comment stating it is taste only and must not be
  used to hide banding.
- `SkyGradientTga` (was 269-307, now ~272-320): the ramp is driven by **elevation angle**
  (`theta = ±(v - horizon)/(side) * π/2`) and the blend weight is the vertical component of the view
  direction, `1 - sin(theta)` above the horizon and `-sin(theta)` below it. Both halves meet at
  `weight = 1` on the horizon row, so there is no unblended step at any resolution or horizon
  fraction, and the ground half no longer clamps to a flat plate.

No vmat key change: `SkyTexture` is what the engine's own skybox materials use
(`game/core/materials/skybox/skybox_day_01.vmat`), and `SkyBox2D`'s `g_tSkyTexture` read
(`engine/Sandbox.Engine/Scene/Components/Render/SkyBox2D.cs:61`) resolves through the same slot for
those materials. The generated gradient vmat keeps `shader "shaders/sky.shader"`, exposure biases
`0.000`, `Tint 1,1,1,1`.

## 3. Fog ring: present, material makes it invisible — outside ownership

The ring is **not** lost by the scene conversion. `demo.scene` places it twice:

```
imported/synty/polygonnaturebiomes/pnb_meadow_forest/scene/demo.scene:617191  "__Prefab": "imported/synty/pnb_core/prefabs/sm_env_fog_ring_01.prefab"
imported/synty/polygonnaturebiomes/pnb_meadow_forest/scene/demo.scene:617251  (second instance, "SM_Env_Fog_Ring_01 (1)")
```

with the model `imported/synty/pnb_core/models/sm_env_fog_ring_01.vmdl` (single `RenderMeshFile`,
`import_filter.exclude_by_default = true` + exception list holding the model's own mesh name, i.e.
nothing filtered) and the FBX slot `lambert1.vmat` remapped to
`imported/synty/pnb_core/materials/gradient_fog.vmat`. Placement, scale and remap are intact.

That material is `F_TRANSLUCENT 1` on a generated graph shader, and its opacity chain is what
decides visibility:

```
gradient_fog.vmat            shader "imported/shadergraph/generic_particlesunlit_sg.shader"  F_TRANSLUCENT 1
generic_particlesunlit_sg.shader:81   float4 t1 = g_tAlbedoMap.Sample( ..., i.vTextureCoords.xy );
generic_particlesunlit_sg.shader:118  float t35 = t9.w * t34;      // albedo alpha * softness * camera fade
generic_particlesunlit_sg.shader:120  float t38 = t35 * t37.w;     // * i.vMeshColor.w
generic_particlesunlit_sg.shader:123  m.Opacity = t38;
```

`i.vMeshColor.w` is the mesh's vertex-colour alpha, which the authored Unity graph never reads — the
emitter synthesized that term. A Synty mesh whose colour stream carries alpha 0 therefore renders
fully transparent (`m.Opacity = 0`). A second, related fallback is visible one directory over:
`imported/synty/pnb_core/models/env_cloudring_larger_02.vmdl` remaps `natureshd.vmat` to
`env_cloudring_larger_02_iup_unassigned.vmat` — an opaque grey default-colour material — because that
FBX's material slot did not resolve, while the sibling `sm_env_cloud_ring_01` resolves the same slot
to `cloud_mat_01.vmat`.

Both are material/shader-emitter seams (`UnityMaterial.cs`, `ShaderGraphModel.cs`/ShaderGraph
emitter), not scene-conversion seams: `Editor/Core/UnitySceneExport.cs` only writes the prefab
instance patch and the model path, and both are correct in the generated scene. Recorded here with
the exact lines; not edited under this brief.

## 4. Missing props are not scene loss

Verified against the ON output, the objects the visual worker reports missing are all in
`demo.scene` with their prefabs and material overrides:

- scarecrow: matched name marks in `demo.scene` (2 occurrences, source `Demo.unity` 1);
- windmills: 8 prefab references (source scene 4);
- lily pads (`Lillies_01`): 131 references (source scene 66).

So C2/C3/C4 are render/material binding (same generated-shader family as §3), not dropped
instances. The scene emitter's instance patch, `Materials.indexed` override and transforms are
present; `LostInstances` for this scene is unchanged from the previous round.

## 5. Gates run (this turn, this tree)

```
export TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/.../unityimporterplus_branch_2 --no-incremental -o <scratch>/fog-sky/bin
  -> Build succeeded, 0 Warning(s), 0 Error(s)
  (the repo-local bin/Release harness.exe was locked by another worker's harness pid 34084, so the
   gate was built to a private -o directory instead of killing a sibling process)

dotnet <scratch>/fog-sky/bin/harness.dll --import-shaders --scenes \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest <scratch>/fog-sky/out3 <scratch>/fog-sky/report3.json
  -> completed; exit 1 = report carries unresolved issues (the tool's documented signal, unchanged
     from the 16:01 ON round)

python Documentation/Unity-To-SBox-Automated/verify_output.py <scratch>/fog-sky/out3 <scratch>/fog-sky/out3/imported
  -> "checked 1634 files, 0 problems"

python Documentation/Unity-To-SBox-Automated/make_editor_check.py <project> <Dev game dir> <scratch>/fog-sky/editor-check
dotnet build <scratch>/fog-sky/editor-check/editor-check.csproj -c Release
  -> 0 Error(s), 23 Warning(s) (all pre-existing XML-comment/bool-style warnings)
```

Evidence paths (all on disk):
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/fog-sky/`
(`out3/imported/synty/polygonnaturebiomes/pnb_meadow_forest/scene/demo.scene`,
`.../scene/demo_iup_sky_gradient.tga`, `report3.json`, `import3.stdout`, `editor-check.stdout`).

Before/after of the emitted texture is measurable inside the run:
`out2` = the first (wrong) formula, `out3` = final. `out2` had the ground half clamped to one flat
colour (a bug in the first attempt, fixed before the final run); only `out3` is evidence.

Caveat on evidence scope: the working tree also carries other workers' in-flight edits under
`Editor/Core` (`ShaderGraphModel.cs`, `UnityImport.cs`, `UnityMaterial.cs`,
`UnityShaderGraphConverter.cs`, `ShaderGraphManifest.cs`). The build and the ON import above
compiled and ran that whole tree, not `HEAD` + this one file, so the 0/0 build and 1634/0 verify
are a statement about the tree as it stood at 22:00, not about this change in isolation. The only
file this worker edited is `Editor/Core/UnitySceneExport.cs` (`git diff --stat`: 40 insertions,
20 deletions), and `git status` shows no other path attributable to it.

## 6. Still open (not this worker's files)

1. `ShaderGraph` emitter: map a graph's world-position **Y** (Unity up) to s&box **Z**. This is the
   actual "sky cut in half" cause and will also affect any other graph reading world position.
2. `UnityMaterial`/model-material resolution: the `natureshd.vmat` slot that resolves to
   `_iup_unassigned.vmat` on `Env_CloudRing_Larger_02.fbx`.
3. Generated particles-unlit opacity: drop the synthesized `vMeshColor.w` term (or default it to 1)
   so a mesh without vertex colours is not fully transparent — this is the fog ring.
4. A fresh ON four-camera capture after (1)-(3) is the only proof the Director's frame is clean;
   nothing in this note claims the sky or the ring now looks right in engine.
