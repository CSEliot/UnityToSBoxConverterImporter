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

## 2026-12-01 15:11 - Director validated baseline and authorized fixes
- Director: furthest LODs correct; all shader-broken side-effects gone with import-shaders off by default; water shows a single sun reflection; asked whether /Dev/ should still produce MAX_PATH errors.
- Master finding: /Dev/ fixes editor-launcher long paths, not native resource-compiler staging writes; Dev log still has `Path is too long, 264 > MAX_PATH (260)` for the 4096 saturated meadow texture. The 14:55 content failure is `shaders/foliage.vmat: describe failed` from missing `lod_cards/treemeadow_02.tga`, not MAX_PATH.
- Director: begin fixes/code implementation using the 10-step `dev_loop.py` loop, Master role, screenshot validation against Documentation references, NTFY on completion.
- Master: NTFY start ping sent HTTP 200; Tasks 44/46/47 reopened; Task 45 remains planning-only; no new task created.



