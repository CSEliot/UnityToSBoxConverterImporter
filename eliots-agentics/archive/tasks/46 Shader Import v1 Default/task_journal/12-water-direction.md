# 12 — Water plane animating in the wrong direction (world-projection axis mirror)

2026-12-01 22:04. Director symptom (10-shaders-on-feedback.md): "The water plane shaders are
animating in the wrong direction." Shaders-ON only; default stays OFF (untouched).

## Verdict

The defect is a **world-space UV axis pairing error in the hand-port water surface shader**, not a
sign of time and not a generated-Shader Graph route. `Assets/shaders/water_surface.shader` built the
normal-map projection from s&box `m.WorldPosition.xy`, while Unity's graph projects top-down from
`(worldX, -worldZ)`. Under the Unity->s&box basis those are different (mirrored) axes, so the
dual-pan normal animation travelled along the mirrored diagonal of the plane.

Fixed at the source seam in the owned shader (one seam, three lines changed). No generated
`Assets/imported` file was hand-patched, and the emitter (`Editor/Core/UnityWater.cs`) needed no
change because the emitted `.vmat` values were already source-faithful — the wrong math lived in
the shader that every water plane `.vmat` points at.

## Unity source chain (traced, not assumed)

`4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Water.shadergraph`

Normal map is sampled inside the `TopDownProjectionNormal` subgraph
(`SubGraphs/TopDownProjectionNormal.shadersubgraph`, guid `716b4983807af024d8a826495d317506`,
two instances in the graph: `3d70c9f7` and `4f209350`):

| node | evidence |
|---|---|
| `PositionNode` `68f7b1e1`, `m_Space: 4` (absolute world) | multiplication `3fcd24ea` A <- Position, B = `Vector1(1.0)` |
| `MultiplyNode ea54b03c` B = `Vector3Node(-1.0, 1.0, -1.0)`... | literal `Vector3(1,1,-1)` at `dff705fd` (`ay` split) |
| `SplitNode 7a8793ba` -> `Vector2Node 9153c61f` X = Split.**R**, Y = Split.**B** | `Vector2(worldX, -worldZ)` |
| `TilingAndOffsetNode 26f1d90f` UV <- `Multiply d8245b98`; Tiling <- `PropertyNode Tiling` | `uv * Tiling + Offset` |

So **Unity normal UV = (worldX, -worldZ)**, scaled by tiling, plus an offset. (The `Split(G)` /
`sign(NormalVector)` branch feeds UV.x with `sign(worldNormal.y)`, which is `+1` on a horizontal
water plane and does not change the axis pairing.)

Panning: instance of `PolygonGeneric/Shaders/SubGraphs/Panner.shadersubgraph`
(guid `155f6dcfc5af9f14081d4d2a3126b26f`, instance `7b339a85`):

- `Speed` <- `MultiplyNode ba74764b` = `_Normal_Pan_Speed` x **0.02** (B matrix e00 = 0.02).
- Panner body: `AddNode e9f94246` = `UV + MultiplyNode 7fffc868`, and `7fffc868` =
  `Speed * Vector2Node 1f7d9c4a` whose X and Y are **both** `TimeNode 22432c95` -> `Speed*(t, t)`.
- The parent then multiplies that whole offset by `Vector2Node 9670b6ed = (1, -1)` (`2af07eb2` B).

Net Unity pan in UV space: **offset = (+d, -d)** with `d = 0.02 * _Normal_Pan_Speed * time`.

## Axis mapping and the defect

`Editor/Core/UnityWater.cs:437` (unchanged, pre-existing comment/rule): "Unity (x, y, z) maps to
s&box (z, -x, y)" -> `ux = -y`, `uz = x`.
Therefore Unity's `(worldX, -worldZ)` == s&box **`(-y, -x)`** == `-m.WorldPosition.yx`.

Before the fix the shader used `+m.WorldPosition.xy`, i.e. s&box `(x, y)` = Unity `(z, -x)`: the
same plane coordinates, but the UV axes are swapped-plus-negated relative to Unity — a reflection
(det -1), which is exactly why the pattern ran along the mirrored diagonal instead of Unity's.

## Change (only file: `Assets/shaders/water_surface.shader`, PS body, section 1)

`Assets/shaders/water_surface.shader:121-131` before:

```
		float2 vBaseNormalUv = g_bWorldSpaceNormals
			? ( m.WorldPosition.xy * g_flWorldMetersPerUnit * g_flNormalTiling )
			: ( i.vTextureCoords.xy * g_flNormalTiling );
		float2 vPan = float2( 0.7071, 0.7071 ) * ( g_flTime * g_flNormalPanSpeed );
```

after:

```
		float2 vProjectedNormalUv = -m.WorldPosition.yx;   // unity (x,-z) in s&box axes
		float2 vBaseNormalUv = g_bWorldSpaceNormals
			? ( vProjectedNormalUv * g_flWorldMetersPerUnit * g_flNormalTiling )
			: ( i.vTextureCoords.xy * g_flNormalTiling );
		float2 vPan = float2( 0.7071, -0.7071 ) * ( g_flTime * g_flNormalPanSpeed );
```

Why the pan sign changed too: it is the same UV seam. Unity's own pan is `(+d, -d)` **in its UV
space**; once the UV space is the Unity pairing, a diagonal pan must be `(+0.7071, -0.7071)`. The
old `(+,+)` was a diagonal that only looked plausible in the mirrored space. The counter-panning
second layer (`vN2`, `vBaseNormalUv*1.37 - vPan*0.83`) is unchanged in form and now counter-pans in
the correct space.

Flow overlay (`:169`, `uv*tiling - direction*time`) was checked and **left alone**: Unity computes
`Offset = OneMinus(_Scrolling_Texture_Direction * Time)` on a `TilingAndOffset`, i.e. `-dir*t`,
which is the same sign as ours. It is also off for the visible plane (`Water_Lake.mat:126`
`_Enable_Top_Scrolling_Texture: 0`), so it is not this symptom.

## Before / after emitted and consumed values

| item | before | after |
|---|---|---|
| world UV source (world-space normals on) | `m.WorldPosition.xy` = unity (z, -x) | `-m.WorldPosition.yx` = unity (x, -z) |
| pan vector (UV space) | `(+0.7071, +0.7071) * t * speed` | `(+0.7071, -0.7071) * t * speed` |
| Unity equivalent | mirrored (det -1) vs Unity | identical to Unity |
| `water_lake.vmat` `g_flNormalTiling` / `g_flNormalPanSpeed` | `0.200` / `0.040` | `0.200` / `0.040` (unchanged — emitter untouched) |
| generated `shadergraph/*_sg.shader` count | 13 | 13 |
| `water_sg.shader` | absent | absent (water is hand-port-owned) |
| `verify_output.py` | 1634 files / 0 problems | 1634 files / 0 problems |
| `Assets/shaders/water_surface.shader_c` | 229955 B | 231335 B, md5 `d4e6ce89ba289cfbde201a25996313d4` |

Shader source md5 after fix: `a12b0a2ffcc0fec938de1e22777c8460`.

## Gates run (all green)

1. Dev ShaderCompiler (the source changed, so the committed `_c` had to be rebuilt — a stale `_c`
   silently wins over the `.shader`):

```
G=C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game
cp <repo>/Assets/shaders/water_surface.shader $G/zz-watergate/water_surface.shader
cd $G && ./bin/managed/ShaderCompiler.exe -f -s "C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\zz-watergate\water_surface.shader"
 -> (1/1) zz-watergate\water_surface.shader
 -> VFX_PROGRAM_VS - 16 combos / VFX_PROGRAM_PS - 4 combos
 -> "Compiled successfully in 32 seconds.", exit 0, water_surface.shader_c 231335 B written
cp $G/zz-watergate/water_surface.shader_c <repo>/Assets/shaders/water_surface.shader_c
```

2. Harness rebuild (Hermes `TMPDIR=/tmp` makes MSBuild exit 127 on Windows, so the Temp vars are
   exported first):

```
export TMPDIR=C:/Users/Eliot/AppData/Local/Temp TMP=... TEMP=...
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release \
  -p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2 --no-incremental
 -> 0 Errors, 2 Warnings (both MSB3061 "unable to delete harness.exe/.dll - locked by harness (34568)",
    i.e. another worker's import holds the binary; harness.exe was rebuilt anyway at 21:59)
```

3. Fresh scratch shaders-ON import (new output root, no reuse of the 21:35 tree):

```
harness.exe -h --import-shaders --scenes --folders '*' \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest \
  <scratch>/sg-on-feedback/on-import-2/Assets \
  <scratch>/sg-on-feedback/on-import-2/report.json
 -> assets=1931 converted=1706 files=3033 changed=3033
 -> issues: unresolved=44 warnings=7 info=10324
    unassigned-material 17, missing-texture 13, ambiguous-material 12,
    prefab-material-assignment 1, sg-conversion-skipped 1 (the deliberate water skip)
 -> exit 1 (expected: unresolved > 0)
```

4. `verify_output.py "…/on-import-2/Assets" "…/on-import-2/Assets/imported"`
   -> **`checked 1634 files, 0 problems`**.
5. Route check: `imported/shadergraph/` = 13 files, none matching `water` (no `water_sg.shader`);
   `water_lake.vmat` still `shader "shaders/water_surface.shader"` with the same Normal block.

Note on the warning count: the same ON import at 21:35 reported `Warnings 135`; this run reports
`warnings=7 / info=10324`. That is worker 5's warnings-census work landing in
`Editor/Core/UnityImport.cs` between the two runs (warnings reclassified/ignored), not a change from
this fix — file counts, converted count, the five unresolved codes and the 13 generated shaders are
identical.

## Residuals (not fixed here, stated so they are not mistaken for the direction fix)

- Normal **tiling magnitude**: Unity `Remap(_Normal_Tiling, 0..1 -> 0..0.04)` clamps this corpus's
  `_Normal_Tiling = 5` to `0.04` cycles/metre, while `UnityWater.cs:229` emits `5 * 0.04 = 0.200`
  (5x larger texels). That is a scale question, not direction, and it changes every water vmat, so
  it is left as a separate decision.

> **CORRECTION 2026-12-02 — the tiling bullet above is wrong and the emitter is right.**
> `Remap` lerps, it does not clamp. Traced on disk in
> `4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Water.shadergraph`: `PropertyNode`
> `e6132dba39da4e4588bb77505f3784fe` reads `_Normal_Tiling` and feeds `RemapNode`
> `5ba97b8d`, whose own slots carry `In Min Max = (0, 1)` and `Out Min Max = (0, 0.03999999910593033)`;
> its `Out` feeds a `MultiplyNode` and then the `Offset` slot of BOTH `TopDownProjectionNormal`
> instances (`3d70c9f7`, `4f209350`). Unity's Remap is
> `lerp(OutMin, OutMax, (In-InMin)/(InMax-InMin))` with no saturate, so `_Normal_Tiling = 5`
> (`Water_Lake.mat:146`, `Water_Stream.mat:147`) maps to `0.2` cycles/metre — exactly
> `5 * 0.04 = 0.200` from `UnityWater.cs:229` and exactly the `g_flNormalTiling 0.200` in
> `water_lake.vmat`. There is no 5x discrepancy and no tiling change is warranted; the only defect was
> this sentence. The original bullet is kept as the dated record of what was believed at 22:04.

- `g_flWorldMetersPerUnit = 0.0254` (inches->metres) is applied to s&box world inches, matching the
  Unity cycles/metre intent; unchanged.
- A shader compile proves syntax only. The visual sign-off (does the plane now drift the same way as
  the Unity reference) is the Director's; the frame evidence available in this round is the ON
  capture set at `<scratch>/sg-on-feedback/capture/manifest.json`, taken before this fix.

## Files touched

- `Assets/shaders/water_surface.shader` (modified)
- `Assets/shaders/water_surface.shader_c` (rebuilt, shipped beside the source)
- this journal. `Editor/Core/UnityWater.cs` was read only, not modified.
