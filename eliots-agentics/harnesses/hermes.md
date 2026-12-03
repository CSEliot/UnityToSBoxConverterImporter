# harnesses/hermes.md

Hermes mechanics for this protocol. The role files carry protocol only; this file maps it onto Hermes. Another harness gets its own file here.

- Dispatch = delegate_task spawn: pass absolute paths and everything a child needs (children see nothing of the parent's conversation). Re-engage = delegate_task continue with the same id — the instance keeps its conversation and benefits from the provider's cached input, so prefer it over a fresh spawn. Replace = spawn fresh.
- An id known dead — expired id, changed route, missing transcript — skips re-engagement: spawn fresh. A refused continue is usually transient: retry once. Truncation (truncated true) is not failure: continue with "you were cut off at the iteration limit; re-read the task folder and finish the current gate". Children have a bounded per-turn tool budget; a stopped child is usually budget, not refusal.
- A parked worker's record lives `delegation.resumable_ttl_hours` (48h default) from the moment it stops: raise it before a gap you expect, not after.
- The notify channel is whatever `session-latest.md` records as live. Today both Signal and NTFY are suspended (known AI bug; archive/sessions/112-director-suspends-signal-ntfy-ai-bug.md) and the CLI chat is the only answer channel. Voluntary status pings are allowed whenever useful, through the live channel only.
- The session housekeeping helper and the archive run are role-less dispatches: pass no role files, pass the instructions inline.
