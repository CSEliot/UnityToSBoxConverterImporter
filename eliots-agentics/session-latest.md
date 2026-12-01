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

## 2026-12-01 21:26 - Director shaders-ON feedback
- Director feedback with shaders ON, verbatim: "No errors, good! Warnings should be addressed or we decide they're useless warnings and we build in ignores for them. The water plane shaders are animating in the wrong direction. The rocks don't fit their geometry and ... appear to be flattened into the terrain??? Wasn't there a shader mimicking wind? Is it not functioning because of the missing wind/weather simulating script?"
- This is direct-result feedback on Tasks 44/46, so it is treated as critic findings: reopen the live tasks rather than create new ones. No default-on flip is authorized.
- Live tree state at 21:26: Dev editor PID 19840 open, 13 generated `.shader` files and 137 generated vmat refs present, i.e. shaders ON in the Director's session. `Documentation/export-report-synty-forest-6.json` (17:58) is the fresh shaders-ON export to census.
- Master will re-read role/task files, record the feedback, spawn a role-less session-archive pass, and ask the Director which warnings set/policy and whether to use the open editor read-only or a scratch ON import before any large test round.
- `eliots-agentics/common.md` still carries the uncommitted Director edit with the embedded `--PYTHON...` instruction-like string; re-read, not acted on, left unstaged.

## 2026-12-01 21:30 - Director answers and additional shaders-ON feedback
- Director answers: begin fixes now; handle importer report warnings by census, fix real ones, ignore the rest with documented suppressions; use the open Dev editor read-only for logs/screenshots; no Director screenshots currently.
- Additional Director feedback: "I can't see the fog ring. The sky/skybox is cut in half, white and blue. Which is DEFINITELY incorrect."
- Full symptom set to investigate: water plane animation wrong direction; rocks flattened into terrain / not fitting geometry; wind shader apparently not functioning and whether missing wind/WeatherControl script is the cause; fog ring absent; sky/skybox split white/blue; importer report warnings census and disposition.
- Tasks 44/46/47 reopened (`REVIEWED? NO! DONE? NO!`); no new task created. Default stays OFF; this is an ON-path fix round only.
