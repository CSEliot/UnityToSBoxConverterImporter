# 01-plan

STATUS: plan only. No production work this run. Awaiting PERMISSION from the Master.

## 0. Ground confirmed read-only this run (so the plan is not built on guesses)

- Routing: the three materials resolve to shaders/water_surface.shader on disk - water_mat_basic.vmat (1012 B), water_lake.vmat (1012 B), water_stream.vmat (1308 B). The registry lives in Editor/Core/ShaderReplacementRegistry.cs; UnityWater.cs holds no duplicate predicate.
- The emitted colours are source-faithful, not silent defaults. Water_Lake.mat _Shallow_Color (0.474510, 0.541177, 0.274510) equals the vmat g_vShallowColor; _Deep_Color (0.141176, 0.337255, 0.164706) equals g_vDeepColor; _Deep_Height 2.34 m x 39.3701 = 92.126 equals g_flDeepHeight; _Very_Deep_Height 5.85 m = 230.315 equals g_flVeryDeepHeight. Water_Mat_Basic carries genuinely different authored values (1.16 m / 4.00 m / near-white foam tint) and its vmat differs the same way, so ExtractProfile is reading the .mat, not falling back.
- Channel coverage today: basic and lake carry all 24 non-Flow keys the shader declares; stream carries 28 because it also has F_SCROLLING_OVERLAY 1 plus the four Flow keys. Gate item 1 may therefore already be satisfied - it gets PROVEN mechanically in Phase A, not assumed.
- Structural fact that reframes the defect: water_surface.shader is a MANUAL COMPOSITOR. It sets RenderState( BlendEnable, false ), DepthWriteEnable false, writes alpha 1.0, and blends the background itself by sampling g_tFrameBufferCopyTexture (PS lines 191-235). So m.Opacity never reaches the blend unit; the opacity knobs can only change the arithmetic through flTotalCoverage. "Opaque" and "milky" are therefore arithmetic outcomes of vWaterColor/vFoamAdd/vRefraction, not a blend-state bug.

## 1. Phase A - settle sampled-vs-declared headlessly (no editor)

A1. Build a declaration -> consumption table for every uniform in water_surface.shader: declared at line N, consumed at line M, or consumed nowhere. Deliverable: task_journal/02-channel-audit.md.
A2. Script the vmat-vs-shader channel diff (declared keys that no vmat sets) and run it over all three vmats. This is gate item 1, on disk, with counts.
A3. Rank candidate mechanisms for "opaque milky white" and name the observation that kills each:

- M1 framebuffer copy unavailable/stale/white -> vTransmitted = white x (1 - flTotalCoverage), and coverage at base opacity is 0.941 x 0.75 x g_flOpacityScale ~ 0.70, so a 0.30 white wash plus surface = milky. KILLED IF white survives g_flRefractionStrength 0.
- M2 depth texture absent -> the shader falls back to flWaterDepth = g_flVeryDeepHeight, which paints the VERY DEEP colour (0.149, 0.208, 0.122 - dark green), i.e. M2 predicts DARK, not white; a white frame falsifies M2 as the cause and demotes it to a secondary check. Recording this now so the first capture cannot be over-read.
- M3 shore-edge mask stuck at 1 across the whole plane (Depth::GetWorldPosition returning the water surface itself, so vertical and ray depth both ~0) -> flEdgeMask 1, foam colour added at opacity 0.257 (lake) and flFoamAlpha 0.257 folded into coverage -> near-opaque pale plane. This is the only mechanism that explains OPAQUE and PALE together. KILLED IF forcing g_flShoreEdgeOpacity 0 / thickness 0 leaves the plane pale.
- M4 specular blowout on a smooth surface (roughness 0.224 lake, 0.078 basic) under the scene sun. KILLED IF roughness 1.0 leaves the white.

No culprit is chosen on paper. Phase A narrows to one mechanism by three single-knob diagnostic captures, and the fix is written against the survivor.

## 2. Phase B - editor probe and captures (only after PERMISSION)

- Probe before touching the editor: tasklist | grep -i sbox-dev plus the ProcessId/CommandLine check. Never a second editor on this project; never close an editor I did not launch.
- Harness: dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -p:IUP_ROOT=<project> --no-incremental
- Loop: env -u PYTHONPATH python3 Documentation/Unity-To-SBox-Automated/dev_loop.py ...
- Frames land in Documentation/Unity-To-SBox-Automated/captures/<date>/ ; camera 2 is compared against Documentation/unity-camera-2-pond-sunlight-reflection-grasses_on_waters_edge.png as a band (mean/percentile luminance and hue spread over the water region), camera 7 is a sanity frame only.

## 3. Phase C - the fix, expected shape (subject to what Phase A proves)

- Touch water_surface.shader and UnityWater.ToWaterSurfaceVmat only. No WaterBody volume change (Director: PLANE-ONLY). No fog-ring colour stream (Director: deferred).
- Carry the Unity channels that are genuinely missing rather than only mis-scaled. Candidate list to settle in Phase A: _Enable_Shore_Foam has no gate in the shader (a .mat with it 0 still foams), _Shore_Edge_Transparency and _Shore_Edge_Foam_Intensity have no destination, and _Ocean_Wave_* is inert because _Enable_Ocean_Wave is 0 in all three materials - that last one gets recorded as out of scope WITH that evidence instead of ported blind.
- Every new knob lands as an exposed .vmat property (Stylistic Task Notes), with a shared helper rather than a fourth copy of the same colour conversion (DRY).
- Re-import, regenerate the three vmats, confirm no new material-compile failures.

## 4. Gates and their artefacts

G1 every declared channel present on the 3 water vmats -> task_journal/02-channel-audit.md (script output, counts per vmat).
G2 a camera-2 capture measured against the Unity reference band -> task_journal/03-capture-comparison.md plus the PNGs it names.
G3 no new material-compile failures -> before/after slice of sbox-dev.log in task_journal/04-compile-check.md.

## 5. Risks I am planning around

- One white frame is not a diagnosis: M1/M3/M4 predict different single-knob responses, so Phase A spends three captures before editing.
- The shader already carries a known 2x pan-speed divergence from Unity (comment at PS lines 134-137). It is not this task's defect and rescaling it would rewrite every water vmat, so it stays out of scope.
- If Phase A finds all channels present and all four mechanisms die, the finding is "the emit is correct and the defect is elsewhere" - that goes back to the Master as evidence, not as a speculative shader rewrite.
