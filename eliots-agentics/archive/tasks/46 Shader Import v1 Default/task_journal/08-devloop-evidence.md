# 08 — 10-step dev_loop evidence (shaders OFF)

2026-12-01 16:42:53. `dev_loop.py full --execute` on the Dev build, 1920x1080, four scene
cameras. Out dir:
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/sg-gates/devloop-final-1630`.

## Import Error Outputs gate

The harness itself does NOT print an `issues:` line. `dev_loop.py` prints a derived summary:

```
assets=1931 converted=1706 files=3020 changed=3020
issues: unresolved=43 warnings=134 info=10224
    unassigned-material: 17
    missing-texture: 13
    ambiguous-material: 12
    prefab-material-assignment: 1
```

Fresh `import-report.json` (authoritative):
- `ShaderGraphConversion`: `false / false / 0` (default OFF).
- `Unresolved`: 43, codes `unassigned-material 17`, `missing-texture 13`,
  `ambiguous-material 12`, `prefab-material-assignment 1`.
- `Warnings`: 134. `Information`: 10224. `Files`: 3020.

Previous same-HEAD baseline (`sg-gates/off-report.json`, taken before the live loop):
- `Unresolved`: 43, identical per-code split.
- `Warnings`: 134. `Information`: 10224. `Files`: 3020.

Comparison: zero growth in Unresolved or Warnings, zero new categories, zero Information
growth in this same-HEAD round. The 56-line Information increase against the older
`d2b30c0` baseline is fully attributed to the type-10 RLE TGA normalization notes, not a new
import state. No `issues:` line exists in the harness; the report JSON is the gate.

`verify_output.py`: `checked 1634 files, 0 problems` (exit 0, zero MISSING lines).

## Content compile

`sbox-dev.log`:
- `16:41:40 Content local.unityimporterplus_branch_2: 1661 compiles, 1 failed, 3 blocked, 0 adopted, 1664 described, 0 removed, 0 unsupported`
- `16:41:40 Content build: 0 describe misses`
- `16:42:33 Content build: 4 compiles, 0 adopted, 0 failed, 0 blocked, 0 removed`

The one first-pass failure is the known engine-side MAX_PATH case:
`polygonnaturebiomes_meadow_texture_01_saturated.vmat: compile failed` /
`Path is too long, 264 > MAX_PATH (260)` on the native resource-compiler staging write.
Three kites were blocked by it. The follow-up build at 16:42:33 reports 0 failed / 0 blocked;
the saturated `.vmat_c` and all three kite `.vmdl_c` files have 16:42 mtimes. No new
`compile failed`, `MAX_PATH`, `describe failed`, `non-power-of-two`, or `.vtex not supported`
line appears after 16:42:33. `compile_status`: all 12 compilers `Success=true`, 0 errors;
project and project.editor compilers 0 warnings too. Known engine Vfx noise, not a compile
failure: `VfxReadAndPrepForCrc ... Error masking unused parts` appears at 16:37:10 for
`foliage_synty.shader_c` and at 16:37:24 for the unchanged `water_surface.shader_c`; the same
line hit every generated `_sg.shader_c` in older logs. It is Vfx loader noise, not a
project-caused shader compile failure.

`editor_status` after capture: `ActiveScene='demo'`,
`ActiveScenePath='imported/synty/polygonnaturebiomes/pnb_meadow_forest/scene/demo.scene'`,
`SceneHasUnsavedChanges=false`, `IsPlaying=false`, `IsCompiling=false`,
`LastCompileSucceeded=true`, `LastCompileErrors=0`, `ToolCount=130`.

## On-disk live tree

- generated `.shader`: 0. generated `.vmat` shader refs: 0.
- `.tmat`: 28. `*.tga.vtex`: 0. sky gradient TGA: 4. sky gradient VMAT: 4.
- `lod_cards/treemeadow_02.tga`: imageType 2 (uncompressed), 32 bpp, descriptor 0x08.
- `Assets/shaders/foliage.vmat` -> `shaders/foliage_synty.shader`.
- `Assets/shaders/foliage_synty.shader`, `.meta`, and `.shader_c` exist; old
  `foliage.shader` / `foliage.shader_c` are gone from the live tree (moved aside before the
  rename).
- Dev editor PID 13844 still open on the project, one editor only.

## Captures

`manifest.json` lists four shots at 1920x1080. All four SHA-256/MD5 hashes are distinct:

```
1c8826150430a6601e8dfc6400b3a2ea  shot-01-main-camera-1.png (4991310 B)
b8a7b3d2fea5c86e393826a2bc96ac82  shot-02-camera-2.png (2228235 B)
f796596d82d76170d0863c30c15d06ed  shot-03-camera-3.png (4067264 B)
f0b60b0db7f83ad8446787549c0bd680  shot-04-camera-4.png (2671293 B)
```

## Unrelated working-tree churn (not staged)

`Documentation/EXPORTREPORT-FULL-CITY.json` deletion,
`Libraries/based.pathtool/.sbox/build/records/66df062f375baea8.json` modification,
`.obsidian/`, `Documentation/archive/`, older export/import reports, and pre-existing
`.meta` files are not part of this deliverable. Role files are unmodified and will stay
unstaged.

## Status

Default stays OFF. All 10-step Master loop gates through step 6 are green. Step 7
(ai-reviewed screenshot read) is in `tasks/47 .../task_journal/03-visual-validation.md`.
Step 8 (Review Critic) and step 9 (commit/push) follow; step 10 is the final NTFY.
