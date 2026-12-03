# Task 46 - tiling warnings collapsed to one Information line (Director call)

2026-12-02 18:35 - Task Master. Director answered the open question in CLI: "And yes tile warnings",
i.e. accept the recommendation to mute the class while keeping the trace.

## Change

`Editor/Core/UnityImport.cs:351-354`, the `texture-tiling-offset` warning rule:
`WarningDisposition.Keep` -> `WarningDisposition.Collapse`, with the reason rewritten to record both
the real loss and the decision:

> a .vmat has one g_vTexCoordScale/Offset pair, so a bound slot whose Unity scale/offset differs from
> the albedo slot's keeps the albedo transform; the loss is real but has exactly one cause per
> material, so the per-material copies collapse into one line naming three of them (Director,
> 2026-12-02: mute the class, keep the trace)

Collapse is the existing mechanism used by `meshcollider-skipped`: the per-object Warning lines are
dropped, and the report carries ONE Information line with the category, its count, up to three
samples and the reason, so nothing disappears without a trace.

## Why not fix it instead

Checked again before changing: the engine has one UV transform per material
(`game/core/shaders/vr_shared_standard_vs_code.fxc:27` declares `g_vTexCoordScale`, `:66` applies it to
`vTextureCoords`), the standard shader path has no per-texture transform, and a repo-wide search finds
no per-texture transform key in .vmat. The 24 affected SyntyForest materials really do lose their
non-albedo slot transforms (`Mat_Dirt_01.mat`: `_BaseMap` 2x2 bound, `_BumpMap` 1x1 bound), so a fix
would need a custom shader per material, not an importer change.

## Gate

`dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-incremental
-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2`
-> `Build succeeded. 0 Warning(s) 0 Error(s)` (5.47 s), run after the edit.

## Expected report effect (to be confirmed by the running ON import)

Warnings 30 -> 6 with the six `renderer-skipped-no-model` lines unchanged, and one new Information
line reading roughly `texture-tiling-offset: 24 warning(s) collapsed into this one line ...`. Confirmed
against the live report when the shaders-ON 3A round finishes; this note is not that confirmation.
