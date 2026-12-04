# 04-master-handoff

MASTER NOTE 2026-12-03 19:05: sbox-dev.exe PID 60692 (plus its sbox-launcher.exe parent 22736) survived the first worker's cap and is STILL RUNNING against this project. It was launched by us for 48.3, so it is ours, not the Director's. Reuse it - never launch a second editor on this project. The background compile process the worker started (proc_98f867e299ed) was killed with its parent; poll the editor instead (Documentation/Unity-To-SBox-Automated/make_editor_check.py or the CLI's own status) rather than re-running compile from scratch.
