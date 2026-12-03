# Task 44 - root cause and fix: shaders compiled inside a running editor are never indexed

2026-12-02 19:35 - Task Master. Follows journal 20 (the "Error creating shader" blast radius).

## Root cause, proven

A `.shader_c` produced by `asset_compile` inside a running editor never enters that editor
session's resource index. Every material that references it fails at
`MaterialCompiler LoadVfxAndFeatureCombo(1278): Error opening shader "<path>" from mod
"local.unityimporterplus_branch_2"` and renders the engine's red/black error checker. The shader
itself is fine; the session's file/resource list is stale.

Proof, in order:

1. Repro with a throwaway shader and material: `zz_probeb_sg.shader` (a copy of
   `generic_basic_sg.shader` with a constant magenta PS body) + `zz_probeb.vmat`. The shader
   compiled (`zz_probeb_sg.shader_c` present, 34 KB) and the material then failed with
   `Error opening shader`, plus `Error loading resource file "imported/shadergraph/zz_probeb_sg.shader_c"
   (ERROR_FILEOPEN: File not found)` from the resource system - the file exists on disk.
2. Closed the editor, relaunched only the editor (`dev_loop.py compile --execute`, which leaves a
   fresh editor up). The same tree, no asset change: `asset_thumbnail` on
   `skybox_meadows_mat_01.vmat` no longer returns the checker, the log contains zero
   `Error creating shader` lines, and a fresh capture shows the sky as a real gradient:
   `shot-04-camera-4.png` top band is `(0,112,181)` deep blue with 161 distinct colours, against
   exactly two pure-red values `(112,0,0)` / `(170,0,0)` before the restart.
3. The hand-made probes were moved out to `cache/scratch/zz-probes-moved` (not deleted) and their
   `.vmat_c`/`.shader_c`/`.meta` sidecars with them.

So journal 20's five failing shaders were not content defects. Nothing in the emitter, the
parameter block, the feature flags or the compiled bytes is wrong.

## Fix landed in the loop

`Documentation/Unity-To-SBox-Automated/dev_loop.py`, `step_compile`: after the project compilers
report success, the function now stops the editor it launched and relaunches it, waiting for
readiness, and leaves that fresh editor up for `step_capture`:

```python
live = find_editor_pids_for_project(ctx.sbproj)
if live:
    print(f"  restarting the editor so shaders compiled in this session are indexed (PIDs {live})")
    _stop_editor_pids(ctx, live)
    pid = _launch_editor_detached(ctx)
    print(f"Launched detached sbox-dev (PID={pid}) after the compile restart...")
    _wait_editor_ready(ctx, expect_assets_compile=False)
```

Verified end to end: `dev_loop.py compile --execute` printed the restart and left a ready editor
(pid 50448); `dev_loop.py capture --execute` then produced frames whose sky is the blue gradient
(`shot-04` top `(0,111,181)`), i.e. the same result as the manual restart, now automatic.

Cost: one extra editor start per compile (174 s measured). `--compile-timeout` must be high enough
for the FIRST start plus compile; use `--compile-timeout 900` on the full loop.

## First honest ON read (restart run)

`dev-loop-restart-2026-12-02` and `dev-loop-patched-2026-12-02`, four 1920x1080 frames each:

- Sky: real vertical gradient now (pale horizon -> light blue -> deep blue zenith). Camera 4 shows
  a hard curved arc where the saturated zenith meets the lighter mid sky, and a grey/white band at
  the horizon that reads as a fog ring; the zenith is far too blue for the sunset reference. Those
  are the next visual items, not material errors.
- No red/black checkers anywhere in the four frames.
- Camera 1 looks down at the terrain from outside: flat grey background plus a pink band at the top
  edge (the sky dome seen from above), and the terrain reads as a cut-off island with stretched
  cliff sides. Not yet compared against the Unity reference.
