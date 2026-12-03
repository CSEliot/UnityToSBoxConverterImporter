# Director feedback on 3A, 2026-12-02 (verbatim + dispositions)

Director real turn, six numbered items. Verbatim key phrases are quoted; the full message is in the CLI transcript.

## @1 Screenshots / read
Director: "Screenshots looking fresh, we're getting closer! The deltas in 194-3a-visual-read-2026-12-02.md are correct ... our subagents are very well capable of identifying the state of these screenshots each and their differences. I trust this screenshot method loop in terms of automating the porting process."
DISPOSITION: accepted. The screenshot + ai-read loop is trusted; keep using it.

## @2 Import log noise
Director: the lines `Synty/PolygonNatureBiomes/PNB_Meadow_Forest/Terrain/Mat_Dirt_Cracked_Leaves_Heavy_01.mat: Texture tiling/offset needs manual adjustment.` and `... SM_Env_Tree_Birch_01.prefab: SM_Env_Tree_Birch_01: MeshCollider without a converted mesh on the same object was skipped.` "need to be resolved or muted as useless info." The `SM_Gen_Chr_Street_Male_04.prefab: ... 7 bone object(s) ...` lines are "fine for now as importing characters and animated PCs and such are not on the todo-list."
VERIFIED IN 3A REPORT: 25 occurrences of "Texture tiling/offset needs manual adjustment", 12 of "MeshCollider without a converted mesh", 14 of "bone object(s) with other components". Bone lines are OUT OF SCOPE. The other two are new work: resolve at source or reclassify as Information with a documented reason.
DISPOSITION: dispatched to a warning-cleanup worker (Editor/Core/UnityImport.cs and whichever harness file emits them).

## @3 Code diff
Director: "What exactly do you want from me here?"
DISPOSITION: nothing. Item 3 was an inventory of what was available to look at, not a request. No answer needed.

## @4 Wind
Director: the wind shader "is going to depend(or perhaps just can be written by?) on the code-importing stage, at least somewhat, as I see in Unity there's a script to control wind speeds. I'm giving a visual read right now of a shaders-on import. stand by."
DISPOSITION: noted. Wind work (seam 6, per-mode key) is PAUSED; no wind changes this round until the Director reports back.

## @5 Rocks
Director: "Yup rocks still flattened. .... wait I guess there haven't been any changes yet to critique?"
ANSWER: wave 1 DID change code (foliage wind defaults, leaf key, height falloff, properties header, water pan rate, warnings census), but NOT the rocks - the rocks route-around in UnityMaterial.cs was explicitly left untouched. The four captures are also shaders-OFF, so they do not exercise the ON path at all. Rocks flattening is unchanged in either mode.

## @6 Shaders ON - CORRECTED BY DIRECTOR
Director: "This appears to be that the critic did a look-test w shaders-off. My comment on the sky issue was w shaders on. We're focusing on getting shaders working so all tests and validations should be w shader importing on."
FACT CHECK (verified on disk): 3A import-report.json says `"ConversionEnabled": false`. The 3A look-test WAS shaders-OFF.
ROOT CAUSE: Documentation/Unity-To-SBox-Automated/dev_loop.py `step_import` invokes the harness as `[--scenes -h --folders <subfolders> <unity-src> <Assets> <report>]` and passes NO shader flag. harness/Program.cs:191 calls `ShaderGraphSettings.Disable()` unless `--import-shaders` is present; the harness supports `--import-shaders` (Program.cs:29). `grep -i shader dev_loop.py` is empty: the loop has no shader option at all. So every dev_loop.py validation so far has been OFF, and the ON path was never exercised by the loop.
DISPOSITION: new work. Add an `--import-shaders` passthrough to dev_loop.py, then re-run the 3A validation with shader importing ON and re-do the ai-read on ON frames. Dispatched to a loop worker.
BINDING RULE from now on (Director, 2026-12-02): all tests and validations run with shader importing ON.

## Still open
Wave 2 seams (sky remap, seam 6 vertex-stage wind, fog ring, natureshd, per-mode wind key, 2x pan scale, six renderers), a fresh Review Critic on the ON tree, the commit, and DONE? flips under 1A. No terminal verdicts; no commit.
