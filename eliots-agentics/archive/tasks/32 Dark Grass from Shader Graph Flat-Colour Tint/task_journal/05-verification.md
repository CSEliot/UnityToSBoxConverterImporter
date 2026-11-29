# Verification evidence - task 32 (2026-11-27, fixed HEAD 4e2abff / code base cd90168)

Scratch root: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task32`.
Baselines in `base-*` were built from the unmodified HEAD code with the same harness, mode and LF EOL;
the housekeeping commit 4e2abff changed no Editor/Core byte.

## Gates (in order)

1. Build, from the FINAL bytes:
   `DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"`
   => `Build succeeded. 0 Warning(s) 0 Error(s)` (log in `build-final-task32` output).
2. building.unitypackage: baseline `base-building/out` 24 files, fixed `after-building/out` 24 files,
   `diff -r` saved to `diff-building.txt`: **0 lines** (byte-identical).
3. city--1.unitypackage: baseline `base-city/out` 1166 files, fixed `after-city/out` 1166 files,
   `diff -r` saved to `diff-city.txt`: **0 lines** (byte-identical). Harness exit 1 is the report's
   unresolved issues, treated as data.
4. Fresh SyntyForest import from the fixed harness into `after-synty/out`: 2944 files (baseline
   also 2944), report `after-synty/report.json`, log `after-synty.log`.
5. `python3 Documentation/Unity-To-SBox-Automated/verify_output.py <after-synty/out> <after-synty/out>/imported`
   => `checked 1589 files, 0 problems`, exit 0 (saved in `verify-after.txt`).
6. Positive source-vs-generated assertion (pre-fix value printed beside the fixed value):

   | generated .vmat | Unity source `_Leaf_Base_Color` | pre-fix `g_vColorTint` | fixed `g_vColorTint` | result |
   |---|---|---|---|---|
   | plants/grass_mid_01.vmat (Grass_Med_Mat_01.mat) | 0.124550 0.169811 0.037647 | 0.124550 0.169811 0.037647 | 1.000000 1.000000 1.000000 | PASS |
   | plants/grass_01.vmat (Grass_Tall_Mat_01.mat; same value in Short/Tall_02) | 0.125490 0.168627 0.039216 | 0.125490 0.168627 0.039216 | 1.000000 1.000000 1.000000 | PASS |
   | plants/grass_tall_mat_02.vmat (Grass_Tall_Mat_02.mat) | 0.125490 0.168627 0.039216 | 0.125490 0.168627 0.039216 | 1.000000 1.000000 1.000000 | PASS |

   Each fixed file still has its source `TextureColor` (grass_mid_01.tga / grass_01.tga), not the
   default colour texture. An initial probe paired grass_01.vmat with the wrong source
   (Grass_Mat_01.mat, value 0.100629/0.283019/0); the correction above was re-derived by grepping all
   `.mat` files for the exact baseline tint and is recorded rather than dropped.
7. Live artifact regeneration: the harness was rebuilt from the fixed bytes BEFORE the run; the old
   `Assets/imported` was moved aside to `live-imported-pre-fix`, then the project-folder import wrote
   a fresh `Assets/imported` (2944 files, log `live-regenerate.log`, report `live-report.json`).
   On-disk Director-visible files now read:
   `grass_mid_01.vmat:22 g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"`,
   `grass_01.vmat:22` same, `grass_tall_mat_02.vmat:22` same, with their grass `.tga` albedos.

## Round counts and comparison (same runner, same options)

| metric | pre-fix baseline (`base-synty/report.json`) | fixed (`after-synty/report.json`) | delta |
|---|---|---|---|
| files on disk | 2944 | 2944 | 0 |
| Unresolved | 43 | 43 | 0 |
| missing-texture | 13 | 13 | 0 |
| prefab-material-assignment | 1 | 1 | 0 |
| ambiguous-material | 12 | 12 | 0 |
| unassigned-material | 17 | 17 | 0 |
| Warnings | 128 | 128 | 0 |
| Information | 2083 | 2083 | 0 |
| TextureProcessing source decodes | 85 | 85 | 0 |

Director-side reports A (2904 files / Unresolved 31 / Warnings 122 / Information 7262 / 3 decodes)
and B (2989 / 43 / 134 / 10089 / 85 decodes) are a different runner and different options; they are
NOT the comparison baseline and their totals are not treated as a regression.

## Blast radius and findings

`diff -rq base-synty/out after-synty/out` changed 18 `.vmat` files and nothing else: 5 grass/plant
foliage files, 13 tree/LOD-card foliage files. All changed bytes are the `g_vColorTint` line only.
The tree files (including lod_cards/treemeadow_02.vmat) share the same stale flat-colour mapping;
task 34 owns the remaining tree-colour judgement, so no extra tree work was done here.

M2 falsified (reported grass resolves to its authored material; the 12 ambiguous entries are a
separate lead). M3 not disconfirmed: no editor/rendered frame this headless round, no lighting or
exposure value changed. Stage 1 finding: the Branch predicate is the `_Leaf_Flat_Color` float, so
Unity's flat-colour arm is genuinely active; the defect is multiply-vs-replace, not a disabled
keyword. A faithful replace needs a synthetic white albedo (not recoverable from Unity) and is
therefore only exposed as an OFF-by-default developer opt-in, reported for Director authorization.
The objective dark-multiply defect is gone in the regenerated live artifact; the final perceptual
sign-off remains the Director's.
