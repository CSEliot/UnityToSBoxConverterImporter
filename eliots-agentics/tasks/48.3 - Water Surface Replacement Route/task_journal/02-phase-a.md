# 02-phase-a

PHASE A - headless audit (no editor). Evidence produced by a scratch script over the shader, the three vmats and the three Unity .mat sources.

## A1 Declaration -> consumption, Assets/shaders/water_surface.shader

30 uniforms declared, 30 consumed. Zero declared-but-unused channels.

uniform / type / decl line / consumption sites
g_tWaterNormal Texture2D 61 139,140
g_tScrolling Texture2D 64 184 (inside #if S_SCROLLING_OVERLAY only)
g_tFrameBufferCopyTexture Texture2D 72 202
g_vShallowColor float3 75 163
g_vDeepColor float3 76 164
g_vVeryDeepColor float3 77 165
g_flShallowsOpacity float 78 168
g_flBaseOpacity float 79 168
g_flWaterOpacityScale float 80 168
g_bColorUniformsAreSrgb bool 81 113
g_flDeepHeight float 84 160,161,200
g_flVeryDeepHeight float 85 151,161
g_flDepthVerticalWeight float 86 157
g_flShoreEdgeThickness float 87 173,175
g_flShoreEdgeOpacity float 88 173,176,177
g_vShoreFoamColor float3 89 176
g_flNormalMapScaleFactor float 92 141
g_flNormalTiling float 93 128,129
g_flNormalPanSpeed float 94 138
g_bWorldSpaceNormals bool 95 127
g_flWorldMetersPerUnit float 96 128
g_flRoughness float 99 208
g_bEnableFresnel bool 100 194
g_flFresnelPower float 101 195
g_flFresnelStrength float 102 195
g_flRefractionStrength float 103 201
g_flScrollingOpacity float 106 185
g_vScrollingDirection float2 107 183
g_vScrollingTiling float2 108 183
g_vScrollingTint float3 109 185

Engine-side globals the shader also consumes (not declared in this file): g_flTime, g_flOpacityScale (168), g_vFrameBufferCopyInvSizeAndUvScale (202), g_sAniso, g_sTrilinearClamp, g_bFogEnabled, g_bWireframeMode, g_vWireframeColor.

Verdict A1: the depth path is NOT declared-only. Depth::GetNormalized and Depth::GetWorldPosition both feed flWaterDepth (150-158), which feeds the colour ramp, the shore-edge mask and the refraction mask. g_tFrameBufferCopyTexture is sampled at 202 and reaches the output through vTransmitted (223). Nothing in the shader is dead.

## A2 vmat channel diff, this is gate G1

| vmat | bytes | keys set | features |
| water_mat_basic.vmat | 1012 | 25 incl. TextureNormal | none |
| water_lake.vmat | 1012 | 25 incl. TextureNormal | none |
| water_stream.vmat | 1308 | 30 incl. TextureNormal, TextureScrolling | F_SCROLLING_OVERLAY 1 |

- All 24 non-Flow uniforms are set on all three vmats.
- The four Flow uniforms (g_flScrollingOpacity, g_vScrollingDirection, g_vScrollingTiling, g_vScrollingTint) plus TextureScrolling are absent from basic and lake, and present on stream with F_SCROLLING_OVERLAY 1. That is correct, not a gap: the shader reads them only inside `#if ( S_SCROLLING_OVERLAY )`.
- TextureNormal / TextureScrolling are the CreateInputTexture2D parameter names (lines 60 and 63), the legal .vmat key for g_tWaterNormal / g_tScrolling. They are not undeclared keys.
- g_bFogEnabled is set on all three and is an engine global supplied by common/pixel.hlsl, legal.

Verdict G1: PASS at baseline. Every channel the shader consumes is present on all three vmats. The plan's gate item 1 was already satisfied; the defect cannot be missing channels, so it must be in the arithmetic or in an engine-supplied input (depth chain, framebuffer copy).

## A3 Unity .mat census (values available to the emit)

key / Water_Mat_Basic / Water_Lake / Water_Stream
_Enable_Shore_Foam 1 1 1
_Shore_Edge_Opacity 0.09 0.429 0.429
_Shore_Edge_Transparency 0.487 0.487 0.487
_ShoreEdgeTransparency 0.58 0.58 0.58
_Shore_Edge_Foam_Intensity 1 1 1
_Shore_Foam_Intensity 0.504 0.504 0.504
_ShoreEdgeGradientIntensity 0.254 0.254 0.254
_Enable_Shore_Waves 1 1 1
_Enable_Shore_Wave_Foam 1 1 1
_Enable_Global_Foam 0 0 0
_ShorelineFade 0 100 100
_Enable_Ocean_Wave 0 0 0
_Enable_Top_Scrolling_Texture 0 0 1
_Enable_Caustics 1 0 0
_Enable_Distortion 0 0 0
_Smoothness 0.776 0.776 0.776

_Enable_Ocean_Wave is 0 in all three, so _Ocean_Wave_* (height/speed/foam) is inert serialized data. Out of scope with that evidence, as planned.

## A4 The measured defect, from the run-7 frame already on disk

File Documentation/Unity-To-SBox-Automated/captures/on6c-2026-12-03/shot-02-camera-2.png, inner-pond patch x 0.30-0.60, y 0.62-0.85:

  s&box  meanRGB 214.5 219.0 173.9  luminance mean 214.8  p10 214.5  p50 214.7  p90 215.3
  Unity  meanRGB 116.9 100.0  63.1  luminance mean 100.9  p10  81.9  p50  95.9  p90 125.0

Two facts, not one:
1. The s&box plane is about 2.1x the reference luminance and its hue is wrong (reference is warm brown-tan, ours is pale yellow-green).
2. The s&box patch is FLAT to +/-0.4 of 255 over a 384x248 patch while the reference spans 43 luminance levels. The plane has no spatial variation at all, so whatever produces the colour is a constant over the pond, and it is saturating. A milky-white look plus zero variance is the signature of a blown-out term, not of a colour-mapping error.

The ai-read of the same frame agrees on the parts that matter for the ranking: strong specular sun glint present, island/tree shadows visible on the water, NO foam band at the shoreline, and no visible riverbed under the shallow edges.

## A5 Mechanism ranking, each with the observation that kills it

M1 (rank 1) The framebuffer-copy sample is not the scene. vTransmitted = vRefraction * (1 - coverage) * (1 - fresnel). If g_tFrameBufferCopyTexture is unbound or holds a flat/white target, that term is a constant. The engine makes the copy only for objects flagged WantsFrameBufferCopyTexture AND IsTranslucent (engine/Sandbox.SceneRenderer/Native/StandardPipeline.cs:229 AddObjectFlagsRequiredMask; MeshRenderFeature.Lists.cs:151,184 route such objects into MeshRuns.Refraction), and the SceneObject doc says the copy happens "if the pass allows for it". So a translucent mesh that is not in the Refraction run list samples whatever is bound by default. Prediction: a flat, non-scene colour in the transmitted share. FALSIFIED IF the diagnostic blue channel (refraction luminance) shows terrain/waterbed structure, i.e. varies with the scene behind the plane.
   Correction to the plan's falsifier: g_flRefractionStrength cannot kill M1, because it only offsets the sample UV (line 201), never scales the contribution. The real falsifier is reading the sample's chroma directly, or forcing coverage to 1.

M2 (rank 4) Depth path dead -> flWaterDepth falls back to g_flVeryDeepHeight (151) -> very-deep colour. Prediction: DARK olive, not pale. Already falsified by the measured 214.8 luminance and the ai-read. Keep as a control only: the diagnostic red channel (step on flSceneDepthNorm) proves whether the path is live, which decides whether the depth grading can work at all after the colour is fixed.

M3 (rank 2) Shore-edge mask stuck at 1. If the depth buffer at the water pixel contains the water plane itself, flVertical and flRayDist are both ~0, so flWaterDepth 0 -> flEdgeMask 1 everywhere -> vFoamAdd = foam colour * 0.257 and flFoamAlpha 0.257 into coverage (176,177,178). Prediction: uniform pale wash, shoreline indistinguishable, no foam band because foam is everywhere. That matches all three observed traits. FALSIFIED IF setting g_flShoreEdgeOpacity 0 and g_flShoreEdgeThickness 0 leaves the plane pale, or if the diagnostic green channel shows water depth well above the 9.17 in shore thickness.

M4 (rank 3) Specular blowout. vSpecular is added at line 221 with NO coverage and NO fresnel scaling, and roughness 0.224 on a mirror-smooth plane under a warm sun of Intensity 3 with SkyColor (0.548, 1.092, 2.924). An unscaled additive specular is the one term that can saturate a whole plane and clip to a constant. FALSIFIED IF g_flRoughness 1.0 leaves the plane bright, or if the diagnostic shows specular luma small.

M5 (added this phase, rank 2 joint) Fog-weighted scatter. g_bFogEnabled is 1 on all three vmats. flFogWeight = saturate(coverage + fresnel*(1-coverage)) is about 0.73 at base opacity, and line 232 replaces that share of the surface with vScatter. A 73%-weight fog mix over a near-constant-surface plane produces exactly a flat washed plate. The scene's DirectionalLight carries FogMode Enabled, FogStrength 1, LightColor (1, 0.324, 0.133) warm and Intensity 3. FALSIFIED IF g_bFogEnabled 0 leaves the plane unchanged, or if the diagnostic fog-luma channel is small.

No culprit is chosen here. The ranking is a capture plan, not a verdict.

## A6 The diagnostic that settles all five in two frames (one editor session)

Temporary diagnostic output, to be removed before the real fix:
  blue  = saturate( luma( vRefraction ) )            does the framebuffer copy hold the scene?
  green = saturate( flWaterDepth / g_flVeryDeepHeight )  is water depth real, or ~0 (foam everywhere)?
  red   = step( 0.0001, flSceneDepthNorm )           is the depth chain bound at all?

Second frame, same session, same shader file with the term readout swapped:
  red   = saturate( luma( vDiffuse ) )
  green = saturate( luma( vSpecular ) )
  blue  = saturate( luma( vScatter ) * flFogWeight )

Read rules up front, so the first capture cannot be over-interpreted:
- flat blue channel that matches the scene behind the plane -> M1 killed, look elsewhere.
- flat blue at 0 or 1 -> M1 confirmed as an input problem, and the fix is an engine-side binding question, not a colour constant.
- green near 0 across the interior -> M3 confirmed (depth is self-referencing), and the fix is the depth comparison, not the foam colour.
- green tracking the riverbed shape -> M3 killed.
- specular luma dominating -> M4; fog luma*weight dominating -> M5.
