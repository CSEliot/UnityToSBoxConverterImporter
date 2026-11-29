# Session

## Director Notes

===!!!NOTICE!!!===
SIGNAL AI BUG EXISTS. SIGNAL USE IS BANNED, ALL OTHER SIGNAL INSTRUCTIONS ANYWHERE TO BE IGNORED
===!!!END OF NOTICE!!!===

Branch rename decision (Director 2A, 2026-11-26 22:27): NO branch rename wanted. Branch urp_6_7_support is correct for the Unity 6.7 target. Task 29 "Clarify Unity 6.3 URP Support Scope" is REJECTED because its 6.3 premise was falsified by the 22:04 reversal. Recorded by the Task Master on the Director's 2A answer.

Validation and Testing Specification: Use the projects build cli, use screenshots to validate, etc.

C:\cseliot\1-Development\4-Unity\2-Projects\unity_samples_oracle and C:\cseliot\1-Development\1-SBox\2-Projects\sbox_samples_oracle are the 2 1-to-1 comparison projects, focusing on terrain.

C:\cseliot\1-Development\1-SBox\2-Projects\unityimporterplus_branch_2\Documentation contains screenshots made from each of the 4 cameras from unity for reference.

In each samples oracle project is a txt file in the Scenes folder, explaining how the terrain got the shape it did. The process was very similar but the output is much less similar.

TERRAIN + EMISSION DECISIONS (recorded by the Task Master on the Director's chat instruction 2026-11-27 01:03; Director answer to "Add them to Director Notes?" was "Yes - add the three decisions to ## Director Notes (Master patches only that block)"):
P0a: do NOT extend the two oracle projects. Director 2026-11-26 23:59: "unity_samples_oracle and sbox_samples_oracle are up to parity in terms of assiting w terrain importing. No further work by Director will be done on them. And no screenshots exist, I do not consider them helpful for comparing the 2 oracles."
P0b: ADD a terrain implementation task as its own numbered task (Director answer 2026-11-27 00:46 "1A, 2A", option 1A). Task 31 "Terrain Import Implementation (step 2)" opened; report-only task 26 stays report-only and unamended.
P0c: ONE canonical Unity build: 6000.7.0b10 (rev 4f3c1c5c4346) / URP 17.7.0, for SyntyForest and the Unity oracle (parent-verified on disk). sbox_samples_oracle is an s&box project and has no Unity version.

## Task Master Notes

## 2026-11-29 16:25 - Task 43 Dev Loop & Import Error Outputs
- `dev_loop.py full --execute` (`scratch/task43-loop`) passed cleanly on `/Dev/` `sbox-dev`: `assets=1931 converted=1656 files=3006`, `issues: unresolved=50 warnings=141 info=10105` (`ambiguous-material:12, lod-card-unresolved:7, missing-texture:13, prefab-material-assignment:1, unassigned-material:17`), `verify_output.py` `checked 1630 files, 0 problems`, Dev compile `1953 *_c / 0 Errors / 0 Warnings`, `water_stream.vmat_c` (`5164` B) and `water_lake.vmat_c` (`4499` B) built.
- Disposition vs `task42-loop` baseline: **NO REGRESSION** (`+0` unresolved, `+0` warnings, `+0` info, no new error categories).
- Visual verification (`shot-01`..`shot-04` + `task43-capture-2` `shot-05`..`shot-06`): winding rivers and tilted canyon outlet render translucent depth-tinted water with visible submerged boulders, shoreline contact foam, and scrolling flow streaks while preserving Tasks 40–42 cleanly.



