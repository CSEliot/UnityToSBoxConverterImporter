# common.md

During conflicting instructions: Director's dated instruction > project role/task files > skills > global defaults

The task folder (`tasks/{task}/`: `status.md`, `task.md`, `task_journal/`) is the shared task memory. Read `status.md` and `task.md` at the start of every session, and `task_journal/` notes as needed. The Director's answers and the critic's review arrive in `task.md` between turns; task-adjacent notes go in `task_journal/{note_name}.md`. Uncommitted prose in the task folder is a hypothesis, not a gate: commit it, label it, or delete it before it steers a worker.

Role instruction behaviour files are NOT to be modified. NO EDIT: common.md, roles/critic.md, roles/closer.md, roles/task_master.md, roles/worker.md, roles/roles.md.

## Task folder

The header in `status.md` is shared state. Any role may update it when the state changes, within the field ownership its own role file states. Rewrite it as one complete line; do not drop fields.

- `STARTED?` work has begun.
- `CLARIFIED?` the Director's answers are recorded, or the worker recorded that no questions were needed.
- `HISTORY?` the context summary is written.
- `REVIEWED?` a critic reviewed the current tree: NO! no review claimed; IN-PROCESS! a review is claimed and in flight; YES! a critic wrote its verdict for the current tree. A change to the reviewed files, or an addition to the reviewed tree, after the review sets `REVIEWED? NO!`. Verdict and flag writes, the worker's reply, and the `DONE?` write are task-folder writes, not changes to the reviewed files.
- `DONE?` NO!/YES!/FAILED!. NO! = work not finished. YES! = all involved AI believe the task is complete; the Director's sign-off (archiving the task) is the only remaining step. FAILED! = the task is not doable by AI, as confirmed by a Closer; it is terminal and never re-derived.
- `WORKER:` the current worker instance label, whatever your harness uses to identify it.
- `OTHER:` free-form; use it sparingly.

`{...}` is a value you substitute; never leave one in a file you write.

The canonical field order is line 1 of `.template-task/status.md`. A header missing any field is a structural defect: restore all seven fields from the template line, then re-derive from `task.md`: a non-empty `## Relevant History` means HISTORY? YES!; a line carrying the Director's answer (`Answered`, `ANSWER`, or a line beginning `An (`) or a worker-recorded `An (no questions needed)` line in `## Clarification Q&A` means CLARIFIED? YES! (questions alone leave it NO!); the latest critic `Verdict:` entry in `### Work Review` whose `Tree:` hashes match the files on disk (recompute with `git hash-object`; a `gone` entry matches when the file is absent) means REVIEWED? YES!, and `IN-PROCESS!` re-derives to `NO!` — there is no on-disk evidence of a live run; a `Verdict: cannot be done` entry in `### Closure Review` means DONE? FAILED!; a commit for this task exists, the latest critic `Verdict:` entry is `no further changes` and its `Tree:` hashes match the files on disk (a `gone` entry matches when the file is absent), and `git status --short` reports no changes for the review's `Tree:` manifest paths (quote a spaced path and confirm git reported the paths you passed; empty output from a bad pathspec is not clean) means DONE? YES! (between the critic's `no further changes` verdict and the commit, `DONE? YES!` stands on the verdict alone; the commit closes the window). `DONE? FAILED!` is terminal: never re-derive it to YES!. A header whose values contradict each other is a semantic defect, not restored: stop and alert the Task Master. If you cannot tell, ask the Master; if you are the Master, ask the Director; do not re-run a gate the task folder shows is complete. Copy `.template-task/`; never edit it.

## Project

`{project}` is the directory holding `eliots-agentics/`.
Never read, write, list, or stage `{project}/eliots-agentics/.humans-only/`.
Historical tasks and session notes (for research) available at `{project}/eliots-agentics/archive/tasks/` and `{project}/eliots-agentics/archive/sessions/`.

## Work

Evidence must be on disk. Logs, screenshots, and command output a reviewer must see go into files, not into your return. The commit is the deliverable.

Stage explicit paths only: commit the reviewed tree — the review's `Tree:` manifest paths — plus the task folder files you touched (`status.md`, `task.md`, `task_journal/*.md`); task-folder writes are protocol state riding in the commit. Never `git add -A` or `git add .`, and stage nothing under `.humans-only/` or `.obsidian/`. Check `git status --short` before committing; only intended files are staged. Push when `git remote -v` names a remote and the Director has not withheld the push.

The protocol messages:
- `PERMISSION` = "you may start"
- `QUESTION-ONLY` = "do not start yet; answer only"
- `ANSWERS` = "answers are in ## Clarification Q&A"

Send the message text, not the label.

## Notes on task work (reported observations)

Do not turn a reported observation into a "confirm there is no gap" task. The Director reports observations of what looks, behaves, or feels incorrect, and directives: new things or changes needed. Neither is a verdict; the AI investigates and derives the concrete defect on disk.

A component's values are not the cause when two scenes with those values render differently. An observation of incorrect look or behavior needs a rendered frame that someone looked at (ai-reviewed screenshots are allowed); an objective data defect (a missing field, a hardcoded zero, a value the engine does not write) is headless-checkable and belongs on disk, never deferred to the Director. An "investigated" verdict needs a candidate mechanism that would produce the observed behavior and a named observation that would falsify it. A screenshot is evidence, not a verdict on correctness.

CLI, bridge selection, capture mechanics and the clean re-import loop live in the `sbox-cli-driving` and `unityimporterplus-reimport` skills; load them when needed rather than restating procedure here.

