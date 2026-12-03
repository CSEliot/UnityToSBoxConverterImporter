# Task 44 - response to the Review Critic's 2026-12-02 22:05 verdict

2026-12-02 22:25 - Task Master, replying to `### Work Review` in task.md (critic sa-0-927b9274,
verdict "changes required", 3 medium + 4 low).

## Blocking findings, all in dev_loop.py

1. **[Medium] restart killed every editor on the project.** Fixed. `step_compile` now restarts only
   `[pid]`, the editor it launched (`_stop_editor_pids(ctx, [pid])`), and refuses to touch anything
   else: after the stop it re-queries `find_editor_pids_for_project` and aborts with the PID list if
   any editor still holds the project instead of launching a second one. It also reads
   `editor_status` first and calls `assert_no_unsaved_changes` before the stop, the same guard
   `step_clear_imported` uses.
2. **[Medium] fail-open stop and silent skip.** Fixed by the same block: `editor_status` must answer
   or the step aborts; a failed stop aborts (the old code relaunched anyway and `_wait_editor_ready`
   would accept the survivor); the old `if live:` that silently skipped the restart when the PID
   query came back empty is gone, because the PID comes from the launch this step performed.
3. **[Medium] `--compile-timeout` default 480 s below the measured 545 s.** Fixed:
   `default=1200` in the argparse definition. A default `full` run no longer aborts on its own
   first compile.

## Lows

- **Render Face 1 (Back) emitted front-face culling.** Fixed: the emitter is now a switch -
  `1 -> RenderState( CullMode, FRONT )`, `2 -> NONE`, otherwise the material-gated expression.
  `CullMode, FRONT` is a token the engine uses itself (`game/core/shaders/terrain_brush.shader:100`).
- **No fixture covers `m_RenderFace: 2`.** Not fixed; recorded as a gap. Adding a fixture means
  hand-authoring a graph asset with a target object, which is a bigger change than the fix; the live
  check is the real SkyDome and Generic_Standard (`skydome_sg.shader:64`,
  `generic_standard_sg.shader:56` both `NONE`).
- **Helper hardcodes 39.37 instead of `UnitsPerMetre`.** Guarded rather than de-duplicated: HLSL
  cannot read a C# constant and formatting the number through the emitter would change the emitted
  bytes, so `ShaderGraphCommonFunctions` now has a static constructor that throws when
  `UnityPrefabExport.UnitsPerMetre` stops being 39.37. The conversion fails loudly instead of
  drifting.
- **Orphaned `Assets/shaders/zz_probec.*`.** Moved (not deleted) to
  `cache/scratch/zz-probes-moved`; `Assets/shaders` has no `zz*` left.

## Gates after the fixes

- `dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release
  --no-incremental -p:IUP_ROOT=...` -> Build succeeded, 0 Warning(s) 0 Error(s) (4.93 s).
- `python3 -m py_compile Documentation/Unity-To-SBox-Automated/dev_loop.py` -> ok.
- All four tracked fixture shaders re-converted and `cmp` SAME (s1, s2, s3-cycle, s3-subgraph), so
  the emitter switch changed no Front-graph byte.
