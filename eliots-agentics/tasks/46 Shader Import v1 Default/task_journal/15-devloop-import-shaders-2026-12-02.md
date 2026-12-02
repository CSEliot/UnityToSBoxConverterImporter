# 15 — dev_loop.py `--import-shaders` passthrough (2026-12-02)

Worker evidence note. Scope: `Documentation/Unity-To-SBox-Automated/dev_loop.py` only.
No `Editor/Core/*.cs`, no generated asset, no harness/import/editor run, no git add/commit/push.

Director requirement: shader-import-ON is the required mode for all future tests/validations.
`harness/Program.cs:191` does `if (cmd.ImportShaders) ShaderGraphSettings.Enable(); else Disable();`
so a loop validation that never passes `--import-shaders` silently validates shaders-OFF.

## Change

1. `LoopContext.__init__` gains keyword `import_shaders: bool = False` and `self.import_shaders`.
2. `parse_args` adds `--import-shaders` (`action="store_true"`, `default=False`) inside the loop that
   builds every subparser (`clear-imported`, `reconcile`, `import`, `compile`, `capture`, `full`).
3. `step_import` builds `harness_argv = [str(harness_exe)]`, appends the literal `"--import-shaders"`
   when `ctx.import_shaders` is true, then extends with the unchanged legacy tail
   (`--scenes -h --folders <subfolders> <unity_src> <project>/Assets <report>`).
   When false, nothing is inserted — argv construction is identical to the previous inline list.
4. `main` passes `import_shaders=args.import_shaders`.
5. `mutate` description gains the suffix ` [--import-shaders]` only when the flag is on, so a dry-run
   log line states the mode; the off-path string is byte-identical to before.

## Diff

```
$ cd /c/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
$ git diff -- Documentation/Unity-To-SBox-Automated/dev_loop.py
diff --git a/Documentation/Unity-To-SBox-Automated/dev_loop.py b/Documentation/Unity-To-SBox-Automated/dev_loop.py
index 4d67b68..7b19c75 100644
--- a/Documentation/Unity-To-SBox-Automated/dev_loop.py
+++ b/Documentation/Unity-To-SBox-Automated/dev_loop.py
@@ -58,6 +58,7 @@ class LoopContext:
         harness_timeout: int,
         compile_timeout: int,
         cli_timeout: int,
+        import_shaders: bool = False,
     ) -> None:
         self.execute = execute
         self.project_dir = project_dir
@@ -71,6 +72,7 @@ class LoopContext:
         self.harness_timeout = harness_timeout
         self.compile_timeout = compile_timeout
         self.cli_timeout = cli_timeout
+        self.import_shaders = import_shaders
         self.out_dir_created = False
 
     def mutate(self, desc: str, fn):
@@ -436,17 +438,20 @@ def step_import(ctx: LoopContext, subfolders: str) -> Path:
             stage="dotnet build harness",
         )
         # harness exits 1 when unresolved source gaps exist; check conversion-skipped in report JSON
+        harness_argv = [str(harness_exe)]
+        if ctx.import_shaders:
+            harness_argv.append("--import-shaders")
+        harness_argv += [
+            "--scenes",
+            "-h",
+            "--folders",
+            subfolders,
+            str(ctx.unity_src),
+            str(ctx.project_dir / "Assets"),
+            str(report_path),
+        ]
         proc = _run_checked(
-            [
-                str(harness_exe),
-                "--scenes",
-                "-h",
-                "--folders",
-                subfolders,
-                str(ctx.unity_src),
-                str(ctx.project_dir / "Assets"),
-                str(report_path),
-            ],
+            harness_argv,
             cwd=ctx.project_dir,
             timeout=ctx.harness_timeout,
             stage="harness import",
@@ -471,8 +476,9 @@ def step_import(ctx: LoopContext, subfolders: str) -> Path:
         for line in vo.stdout.splitlines()[-3:]:
             print(f"  {line}")
 
+    shader_note = " [--import-shaders]" if ctx.import_shaders else ""
     ctx.mutate(
-        f"Build Release harness + import {ctx.unity_src.name} (--folders {subfolders}) + run verify_output.py",
+        f"Build Release harness + import {ctx.unity_src.name} (--folders {subfolders}){shader_note} + run verify_output.py",
         _import,
     )
     return report_path
@@ -747,6 +753,12 @@ def parse_args(argv: list[str]) -> argparse.Namespace:
         sp.add_argument("--harness-timeout", type=int, default=300)
         sp.add_argument("--compile-timeout", type=int, default=480)
         sp.add_argument("--cli-timeout", type=int, default=30)
+        sp.add_argument(
+            "--import-shaders",
+            action="store_true",
+            default=False,
+            help="Run the harness with --import-shaders (enables Shader Graph conversion; default off).",
+        )
     return parser.parse_args(argv)
 
 
@@ -780,6 +792,7 @@ def main(argv: list[str]) -> int:
         harness_timeout=args.harness_timeout,
         compile_timeout=args.compile_timeout,
         cli_timeout=args.cli_timeout,
+        import_shaders=args.import_shaders,
     )
 
     extra_views = args.extra_views.resolve() if args.extra_views else None
```

## Verification (a) — parse/plan path on every subcommand, `full` included

`argparse` uses one loop for all six subparsers, so the flag exists on all of them; proven by calling
the real `parse_args` (no engine/editor/import work):

```
$ python3 C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/probe_shader_flag.py
=== (a) parse path: every subcommand, flag present and absent ===
clear-imported  with flag -> import_shaders=True   without -> import_shaders=False
reconcile       with flag -> import_shaders=True   without -> import_shaders=False
import          with flag -> import_shaders=True   without -> import_shaders=False
compile         with flag -> import_shaders=True   without -> import_shaders=False
capture         with flag -> import_shaders=True   without -> import_shaders=False
full            with flag -> import_shaders=True   without -> import_shaders=False
```

CLI registration on the `full` subparser:

```
$ python3 Documentation/Unity-To-SBox-Automated/dev_loop.py full --help
usage: dev_loop.py full [-h] [--execute] [--engine ENGINE] [--project PROJECT]
                        [--unity-src UNITY_SRC] [--scene SCENE] [--out-dir OUT_DIR]
                        [--folders FOLDERS] [--extra-views EXTRA_VIEWS] [--width WIDTH]
                        [--height HEIGHT] [--play-wait PLAY_WAIT] [--shot-wait SHOT_WAIT]
                        [--harness-timeout HARNESS_TIMEOUT]
                        [--compile-timeout COMPILE_TIMEOUT]
                        [--cli-timeout CLI_TIMEOUT] [--import-shaders]

options:
  ...
  --cli-timeout CLI_TIMEOUT
  --import-shaders      Run the harness with --import-shaders (enables Shader Graph
                        conversion; default off).
```

## Verification (b) — harness argv, flag off vs on

The probe stubs `dev_loop._run_checked` and `find_editor_pids_for_project`, aborts at the
`harness import` stage, and prints the real argv that `step_import` assembled. No dotnet build,
no harness, no editor, no import was executed.

```
=== (b) harness argv built by step_import ===
[EXEC] Build Release harness + import Unity-To-SBox-Automated (--folders *) + run verify_output.py
[EXEC] Build Release harness + import Unity-To-SBox-Automated (--folders *) [--import-shaders] + run verify_output.py
import_shaders=False:
  ['...\\harness\\bin\\Release\\net10.0\\harness.exe', '--scenes', '-h', '--folders', '*', '...\\Documentation\\Unity-To-SBox-Automated', '...\\unityimporterplus_branch_2\\Assets', '...\\import-report.json']
import_shaders=True:
  ['...\\harness\\bin\\Release\\net10.0\\harness.exe', '--import-shaders', '--scenes', '-h', '--folders', '*', '...\\Documentation\\Unity-To-SBox-Automated', '...\\unityimporterplus_branch_2\\Assets', '...\\import-report.json']

off == pre-change argv: True
on == legacy argv with --import-shaders at argv[1]: True
only added element: ['--import-shaders']
elements removed: []
```

`pre-change argv` in the probe is a hand-written literal (exe, `--scenes`, `-h`, `--folders`, `*`,
unity src, `<project>/Assets`, report path), not derived from the new code, so the `off == pre-change
argv: True` line is an independent check that the default path is unchanged. The `on` list is exactly
that literal with `--import-shaders` inserted at index 1, i.e. immediately after the harness exe.

## Static checks

```
$ python3 -m py_compile Documentation/Unity-To-SBox-Automated/dev_loop.py
py_compile OK
$ git diff --check -- Documentation/Unity-To-SBox-Automated/dev_loop.py
(no output)   # note only: "LF will be replaced by CRLF" advisory from git, pre-existing file state
$ git status --short -- Documentation/Unity-To-SBox-Automated/
 M Documentation/Unity-To-SBox-Automated/dev_loop.py
```

`py_compile` was run with `python3` (3.13) and the resulting
`Documentation/Unity-To-SBox-Automated/__pycache__/dev_loop.cpython-313.pyc` was deleted afterwards;
the directory itself pre-dated this work (it held a `unity_scene_to_sbox.cpython-314.pyc` from Nov 25).

## Argv before / after (plain)

- before: `harness.exe --scenes -h --folders * <unity_src> <project>/Assets <report.json>`
- after (flag on): `harness.exe --import-shaders --scenes -h --folders * <unity_src> <project>/Assets <report.json>`
- after (flag absent): identical to before.

`harness/Program.cs:121` matches `--import-shaders` anywhere in the argument vector, so position 1 is
legal and does not disturb the `--scenes` / `-h` / `--folders` / positional parsing.

## Unverified

- No real harness import, editor launch, compile, or capture was performed (task prohibits it), so the
  end-to-end shaders-ON loop run and the resulting generated shader/material diffs are not evidenced here.
- No `full`/`import` invocation was executed even in dry-run: `main()` calls `verify_engine_install` and
  bridge helpers before `step_import`, and a dry-run does not reach argv construction, so the probe above
  was used instead of a live CLI run.
- Nothing was staged, committed, or pushed; `status.md`/`task.md` header flags were not touched.
