# 10 — Director shaders-ON feedback (fix round opened)

2026-12-01 21:26/21:30. Director tested the opt-in shaders-ON path in the Dev editor and reported
no errors. Tasks 44, 46 and 47 are reopened (`REVIEWED? NO! DONE? NO!`); no new task was created.
Default stays OFF. This is an ON-path fix round only, not a default-on flip.

## Director feedback, verbatim

"No errors, good! Warnings should be addressed or we decide they're useless warnings and we build
in ignores for them.
The water plane shaders are animating in the wrong direction.
The rocks don't fit their geometry and ... appear to be flattened into the terrain???
Wasn't there a shader mimicking wind? Is it not functioning because of the missing wind/weather
simulating script?"

Additional feedback: "I can't see the fog ring. The sky/skybox is cut in half, white and blue.
Which is DEFINITELY incorrect."

## Director answers (21:30)

- Begin fixes now.
- Warnings: importer report warnings only; census, fix real ones, ignore the rest with documented
  suppressions.
- Use the currently open Dev editor read-only for logs/screenshots.
- No Director screenshots currently; generate fresh ON captures.

## Live state at 21:26

- Dev editor PID 19840 open on `demo`, `SceneHasUnsavedChanges=false`, `IsPlaying=false`,
  `LastCompileSucceeded=true`, `LastCompileErrors=0`.
- Live `Assets/imported`: 13 generated `.shader` files, 137 generated vmat refs, i.e. shaders ON.
- Fresh shaders-ON export: `Documentation/export-report-synty-forest-6.json` (17:58).

## Symptom set

1. Importer report warnings: census, classify real vs useless, fix real ones, add documented ignores.
2. Water plane animation direction wrong.
3. Rocks do not fit geometry and appear flattened into terrain.
4. Wind apparently not functioning; determine whether missing wind/WeatherControl script is the
   cause. Code import is planning-only, not implemented (Task 45).
5. Fog ring not visible.
6. Sky/skybox cut in half, white and blue.

## Constraints

- Do not flip `ShaderGraphSettings.ConversionEnabled` default.
- No hand edits to generated `Assets/imported` as the fix; fix emitter/source seams.
- No new task folder; use reopened 44/46/47.
- Use the open editor read-only for captures; do not save or overwrite the Director's scene.
- No Signal. NTFY start ping sent HTTP 200 at 21:30.
- `common.md` carries an uncommitted Director edit with an embedded `--PYTHON...` instruction-like
  string; re-read, not acted on, role file left unstaged.
