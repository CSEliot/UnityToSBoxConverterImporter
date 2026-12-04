# 12-answer-to-director

2026-12-03, Task Worker. Two questions, in order: what code alone can read off the Unity water, and what we suppressed versus derived on the sBox WaterBody route.

## 1. What we can determine from code alone

All of it comes from the water_lake material plus the scene YAML. No frame is needed to read any of these numbers.

**The three colour stops** (sRGB, as authored in water_lake.mat):
- shallow `_Shallow_Color` = 0.4745 / 0.5412 / 0.2745
- deep `_Deep_Color` = 0.1412 / 0.3373 / 0.1647
- very deep `_Very_Deep_Color` = 0.1490 / 0.2078 / 0.1216

**The two depth heights:** `_Deep_Height` 2.34 m and `_Very_Deep_Height` 5.85 m — the depths where the ramp changes stop.

**Opacity:** `_Base_Opacity` 0.941, `_Shallows_Opacity` 0.819, `_Shore_Edge_Opacity` 0.429.

**Shore foam and edge:** `_Shore_Foam_Intensity` 0.504, `_Shore_Edge_Foam_Intensity` 1.0, `_Shore_Foam_Color_Tint` 0.6171 / 0.6981 / 0.5631, `_Shore_Edge_Thickness` 0.233, `_Shore_Edge_Transparency` 0.487.

**Surface detail:** `_Normal_Tiling` 5, `_Normal_Intensity` 0.152, `_Normal_Pan_Speed` 1, `_Smoothness` 0.776. Caustics, distortion and the ocean-wave terms are all disabled in the source, so there is nothing to carry across for them.

**Blend mode the material declares:** SrcBlend 5, DstBlend 10, ZWrite 0 — standard alpha blending, transparent.

**Per-instance size and place, from demo.unity:** PrefabInstance `m_Modifications` gives local scale 1.7002 / 1.7002 / 2.5235 and local position -4.15 / 1.75 / 138.18. That is the pond we are looking at, and it is enough for the importer to size and place the volume.

**What the sBox WaterBody actually has a slot for** (shaders/water.shader): SurfaceColor (one colour), Opacity, g_fRoughness, RefractionStrength, WaterFogColor (one through-surface colour), WaterFogDepthRange [start, end], WaterFogDepthCurve, WaterFogDistance, WaterFogAttenuationDistance, and DetailNormal / DetailScale / DetailSpeed / DetailStrength. There is no second or third colour stop, no shallows-opacity or shore-edge term, and no foam term.

So the shape of the problem is: three stops in, two colour slots out; two depth heights in, one range out; foam and the shore edge have nowhere to go at all.

## 2. What we cannot determine

- **The graph's internal alpha formula.** Water.shadergraph is 1.29 MB across 1497 JSON documents. We reached the fragment blocks but did not finish the Alpha chain, so we do not know whether the shipped coverage is simply `_Base_Opacity` or is also multiplied by depth, shore proximity or foam. 0.941 is the authored base, not necessarily the final alpha.
- **Render order and how the mesh is authored.** "Transparent" in the .mat is a material flag. The render queue, whether the pond mesh is a single-sided plane or a closed shape, and how it is put together live in the prefab/mesh, not the material. The volume route does not read the Unity blend mode at all: water.shader is transparent by construction.
- **Foam, entirely** — and not because we cannot read it. A grep of the engine's water.shader and water/*.hlsl returns zero foam terms. Whatever we derive cannot be drawn on this shader. (The plane-port shader water_surface.shader does have foam inputs; the volume path does not.)

## 3. What we now derive vs suppress

**Derived, as pure conversions of authored numbers — nothing tuned:**
- Fog colour = linearised `_Deep_Color` → 0.0177 / 0.0930 / 0.0231. The middle stop, because that is the colour Unity shows across the body of the water. The old code took the very-deep stop, so the only colour it could express was the deepest one.
- Fog end = `_Very_Deep_Height` 5.85 m × 39.3701 = 230.315 units (was 92.126 from 2.34 m). Fog now reaches full where Unity is fully very-deep, instead of saturating at the middle of the ramp.

**Carried unchanged and still derived:** SurfaceColor from `_Shallow_Color`, Opacity 0.941, g_fRoughness 0.078 (1 − 0.776, × the importer's 0.35 roughness scale), the detail keys, and caustics off because Unity's are off.

**Suppressed, with the reason written beside the code:**
- Underside colour and opacity: Unity's graph authors no underside. The old values were an echo of the fog colour, and its opacity was 0, so removing them changes nothing on screen while stopping the sidecar from claiming an authored value that does not exist.
- Foam keys: no consumer on this shader. They stay out rather than sit in the file looking like a look decision.
- Opacity is deliberately neither re-derived nor suppressed: it stays at the authored 0.941 until the alpha chain is traced. Guessing it would bake an invented number into the pipeline.

## 4. What the change did and did not buy

Same camera 2, pond pixels only. Capture: Documentation/Unity-To-SBox-Automated/captures/a48.3-water-after/shot-02-camera-2-after.png

| | before | after | Unity reference |
| --- | --- | --- | --- |
| mean luma | 197.6 | 165.3 | 100.0 |
| mean RGB | 196.4 / 203.0 / 147.3 | 163.4 / 172.0 / 104.2 | 116.9 / 100.0 / 63.1 |
| std | 0.14 | 0.15 | — |
| span | 2.8 | 2.1 | p10 81.9 – p90 125.0 |

In plain terms:
- It moved 32.3 luma darker, toward the band, and did not arrive: still 65.4 above Unity's 100.0 and outside the p10–p90 band entirely.
- The cast changed shape. Red and blue are now both about 45 too high (+46.5 and +41.1) while green is 72 too high, so the plate reads too green and too bright rather than milky white. Before, all three channels were 80-plus too high; now one channel does most of the damage.
- Nothing structural moved. std 0.15 and span 2.1 across the whole patch means the pixels are effectively one tone: no depth gradient, no visible bottom, no softening at the edge. The eye still sees a flat opaque sage plate cut out against the bank.

This is what a single-colour fog over a near-opaque surface can do. It moves the tint; it cannot build a ramp.

## 5. The honest options left

1. **Finish the alpha-chain trace.** Cost: one focused pass over the 1.29 MB graph with the parser that already exists — roughly half a run. Buys: whether 0.941 is the shipped coverage or whether alpha is depth- or shore-modulated, i.e. whether transparency can ever reveal the bed. Without it, opacity is a default by omission.
2. **Accept the ceiling and write it down.** One fog colour plus one surface colour cannot express a three-stop ramp on this shader, so the volume route tops out at a flat tint. Cost: no code — a stated limitation in the 48.5 binding decision. It is final for every qualifying body, not just this pond.
3. **Leave the volume path for cases like this.** Route qualifying water to the plane port (water_surface.shader), which does have depth, foam, fresnel and refraction inputs. Cost: it reverses the Director's 21:30 answer where a qualifying body uses the WaterBody and overrides the hand port; it also reopens the plane-versus-volume mesh question and needs a fresh parity capture.

No recommendation is being made. Option 1 is the only one that removes an unknown. Option 2 is the only one that costs nothing. Option 3 is the only one that can produce the missing gradient, and it is a scope decision rather than a shader one.
