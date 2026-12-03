# 04 — Director shaders-ON visual feedback (reopened)

2026-12-01 21:26/21:30. Director tested shaders ON and reported no errors, then listed six visual
defects. Task 47 is reopened (`REVIEWED? NO! DONE? NO!`) rather than creating a new task.

Verbatim feedback:

- "No errors, good! Warnings should be addressed or we decide they're useless warnings and we build in ignores for them." (warnings disposition belongs to Task 46)
- "The water plane shaders are animating in the wrong direction."
- "The rocks don't fit their geometry and ... appear to be flattened into the terrain???"
- "Wasn't there a shader mimicking wind? Is it not functioning because of the missing wind/weather simulating script?"
- "I can't see the fog ring."
- "The sky/skybox is cut in half, white and blue. Which is DEFINITELY incorrect."

Director answers: begin fixes now; importer report warnings census/fix/ignore; use the open Dev
editor read-only for logs/screenshots; no Director screenshots currently, generate fresh ON captures.

Baseline note: the prior four 1920x1080 dev_loop captures were shaders OFF. They cannot prove any
ON-path behaviour. This round must capture ON frames from the Director's open editor and compare
against `02-reference-oracle.md` plus the new symptom list above. Unity visual parity remains
withheld until the Director signs off; do not claim it from serialized values or compile gates.
