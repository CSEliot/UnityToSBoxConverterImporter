#!/usr/bin/env python3
"""Deterministic, guardrail-protected dev/import/compile/playtest loop for unityimporterplus."""

from __future__ import annotations

import argparse
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time


DEFAULT_SCENE = "imported/synty/polygonnaturebiomes/pnb_meadow_forest/scene/demo.scene"
DEFAULT_SUBFOLDERS = "*"


def _workspace_sbox_root() -> Path:
    here = Path(__file__).resolve()
    # .../1-SBox/2-Projects/<repo>/Documentation/Unity-To-SBox-Automated/dev_loop.py
    for parent in here.parents:
        if (parent / "1-Engine-Builds" / "Dev" / "sbox-public" / "game").is_dir():
            return parent
    return here.parents[4] if len(here.parents) > 4 else here.parent


def default_project_dir() -> Path:
    return Path(__file__).resolve().parents[2]


def default_engine_dir() -> Path:
    return _workspace_sbox_root() / "1-Engine-Builds" / "Dev" / "sbox-public" / "game"


def default_unity_src() -> Path:
    sbox_root = _workspace_sbox_root()
    return sbox_root.parent / "4-Unity" / "2-Projects" / "SyntyForest"


class LoopContext:
    def __init__(
        self,
        *,
        execute: bool,
        project_dir: Path,
        sbproj: Path,
        engine_dir: Path,
        sbox_exe: Path,
        sbox_cli: Path,
        unity_src: Path,
        scene_rel: str,
        out_dir: Path,
        harness_timeout: int,
        compile_timeout: int,
        cli_timeout: int,
        import_shaders: bool = False,
    ) -> None:
        self.execute = execute
        self.project_dir = project_dir
        self.sbproj = sbproj
        self.engine_dir = engine_dir
        self.sbox_exe = sbox_exe
        self.sbox_cli = sbox_cli
        self.unity_src = unity_src
        self.scene_rel = scene_rel
        self.out_dir = out_dir
        self.harness_timeout = harness_timeout
        self.compile_timeout = compile_timeout
        self.cli_timeout = cli_timeout
        self.import_shaders = import_shaders
        self.out_dir_created = False

    def mutate(self, desc: str, fn):
        """Single mutation choke point: dry-run never alters files, processes, or editor state."""
        if not self.execute:
            print(f"[DRY-RUN] {desc}")
            return None
        print(f"[EXEC] {desc}")
        return fn()

    def ensure_out_dir(self) -> None:
        if not self.execute or self.out_dir_created:
            return
        self.out_dir.mkdir(parents=True, exist_ok=True)
        self.out_dir_created = True


def _run_checked(
    argv: list[str],
    *,
    cwd: Path | None = None,
    timeout: int = 60,
    env: dict[str, str] | None = None,
    stage: str = "command",
    allowed_exits: tuple[int, ...] = (0,),
) -> subprocess.CompletedProcess[str]:
    try:
        proc = subprocess.run(
            argv,
            cwd=str(cwd) if cwd else None,
            env=env,
            text=True,
            encoding="utf-8",
            errors="replace",
            capture_output=True,
            timeout=timeout,
        )
    except subprocess.TimeoutExpired as exc:
        raise SystemExit(
            f"ABORT (timeout after {timeout}s during '{stage}'): step is idempotent, inspect logs and re-run."
        ) from exc
    if proc.returncode not in allowed_exits:
        msg = (
            f"ABORT ({stage} exited {proc.returncode}): {' '.join(argv)}\n"
            f"--- stdout ---\n{proc.stdout[-2000:]}\n--- stderr ---\n{proc.stderr[-2000:]}"
        )
        raise SystemExit(msg)
    return proc


def find_project_sbproj(project_dir: Path) -> Path:
    if not (project_dir / "Editor" / "Core" / "UnityImport.cs").is_file():
        raise SystemExit(f"ABORT: {project_dir} does not look like a unityimporterplus project.")
    sbprojs = sorted(project_dir.glob("*.sbproj"))
    if not sbprojs:
        raise SystemExit(f"ABORT: no .sbproj file found under {project_dir}.")
    preferred = project_dir / f"{project_dir.name}.sbproj"
    return preferred if preferred in sbprojs else sbprojs[0]


def verify_engine_install(engine_dir: Path) -> tuple[Path, Path]:
    is_win = os.name == "nt"
    exe = engine_dir / ("sbox-dev.exe" if is_win else "sbox-dev")
    cli = engine_dir / "bin" / "managed" / ("sbox-cli.exe" if is_win else "sbox-cli")
    if not exe.is_file() or not cli.is_file():
        raise SystemExit(
            f"ABORT: invalid s&box Dev engine install at {engine_dir} (missing {exe.name} or {cli.name})."
        )
    return exe, cli


def find_editor_pids_for_project(sbproj: Path) -> list[int]:
    sbproj_norm = str(sbproj.resolve()).replace("/", "\\").lower()
    if os.name == "nt":
        ps = (
            'Get-CimInstance Win32_Process -Filter "name=\'sbox-dev.exe\'" '
            '| Select-Object ProcessId,CommandLine | ConvertTo-Json -Compress'
        )
        proc = _run_checked(
            ["powershell", "-NoProfile", "-Command", ps],
            timeout=15,
            stage="query sbox-dev processes",
        )
        raw = proc.stdout.strip()
        if not raw:
            return []
        parsed = json.loads(raw)
        items = parsed if isinstance(parsed, list) else [parsed]
        pids: list[int] = []
        for item in items:
            cmd = (item.get("CommandLine") or "").replace("/", "\\").lower()
            pid = item.get("ProcessId")
            if pid and sbproj_norm in cmd:
                pids.append(int(pid))
        return pids
    proc = subprocess.run(
        ["pgrep", "-af", "sbox-dev"],
        text=True,
        capture_output=True,
        timeout=10,
    )
    pids = []
    target = str(sbproj.resolve())
    for line in proc.stdout.splitlines():
        if target in line:
            head = line.strip().split(None, 1)[0]
            if head.isdigit():
                pids.append(int(head))
    return pids


def cli_list(ctx: LoopContext) -> list[dict]:
    proc = _run_checked(
        [str(ctx.sbox_cli), "--list"],
        timeout=ctx.cli_timeout,
        stage="sbox-cli --list",
    )
    raw = proc.stdout.strip()
    if not raw:
        return []
    data = json.loads(raw)
    return data if isinstance(data, list) else []


def cli_call(ctx: LoopContext, tool: str, payload: dict | None = None, *, check: bool = True) -> tuple[int, str, str]:
    arg_json = json.dumps(payload or {}, separators=(",", ":"))
    argv = [
        str(ctx.sbox_cli),
        "--connect",
        str(ctx.sbproj).replace("\\", "/"),
        "--call",
        tool,
        arg_json,
    ]
    proc = _run_checked(
        argv,
        timeout=ctx.cli_timeout,
        stage=f"sbox-cli {tool}",
        allowed_exits=(0,) if check else (0, 1, 2),
    )
    return proc.returncode, proc.stdout.strip(), proc.stderr.strip()


def get_editor_status(ctx: LoopContext) -> dict | None:
    rc, out, _ = cli_call(ctx, "editor_status", {}, check=False)
    if rc != 0 or not out:
        return None
    try:
        return json.loads(out)
    except json.JSONDecodeError:
        return None


def assert_no_unsaved_changes(ctx: LoopContext, status: dict | None = None) -> None:
    st = status if status is not None else get_editor_status(ctx)
    if st and st.get("SceneHasUnsavedChanges") is True:
        raise SystemExit(
            f"ABORT (exit 3): SceneHasUnsavedChanges is true on '{st.get('ActiveScene')}'. "
            "Save or discard manual editor edits before running an automated step."
        )


def _stop_editor_pids(ctx: LoopContext, pids: list[int]) -> None:
    for pid in pids:
        if os.name == "nt":
            env = dict(os.environ, MSYS2_ARG_CONV_EXCL="*")
            _run_checked(
                ["taskkill", "/PID", str(pid), "/F"],
                env=env,
                timeout=15,
                stage=f"taskkill PID {pid}",
                allowed_exits=(0, 128),
            )
        else:
            subprocess.run(["kill", "-TERM", str(pid)], timeout=10, check=False)
    for _ in range(15):
        if not find_editor_pids_for_project(ctx.sbproj):
            break
        time.sleep(1)


def _launch_editor_detached(ctx: LoopContext) -> int:
    sbproj_str = str(ctx.sbproj.resolve())
    if os.name == "nt":
        # WmiPrvSE spawns outside any IDE/agent terminal Job Object so the editor stays up across commands.
        cmd_line = f'"{ctx.sbox_exe}" -project "{sbproj_str}"'.replace("'", "''")
        work_dir = str(ctx.project_dir).replace("'", "''")
        ps = (
            f"$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create "
            f"-Arguments @{{CommandLine='{cmd_line}'; CurrentDirectory='{work_dir}'}}; "
            f"if ($r.ReturnValue -ne 0) {{ throw \"Win32_Process.Create failed: $($r.ReturnValue)\" }}; "
            f"$r.ProcessId"
        )
        proc = subprocess.run(
            ["powershell", "-NoProfile", "-Command", ps],
            text=True,
            capture_output=True,
            timeout=15,
        )
        if proc.returncode == 0 and proc.stdout.strip().isdigit():
            return int(proc.stdout.strip())
        creationflags = 0x00000008 | 0x00000200 | 0x01000000  # DETACHED | NEW_GROUP | BREAKAWAY
        try:
            child = subprocess.Popen(
                [str(ctx.sbox_exe), "-project", sbproj_str],
                cwd=str(ctx.project_dir),
                stdin=subprocess.DEVNULL,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                creationflags=creationflags,
                close_fds=True,
            )
            return child.pid
        except PermissionError:
            child = subprocess.Popen(
                [str(ctx.sbox_exe), "-project", sbproj_str],
                cwd=str(ctx.project_dir),
                stdin=subprocess.DEVNULL,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                creationflags=0x00000008 | 0x00000200,
                close_fds=True,
            )
            return child.pid
    child = subprocess.Popen(
        [str(ctx.sbox_exe), "-project", sbproj_str],
        cwd=str(ctx.project_dir),
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        start_new_session=True,
        close_fds=True,
    )
    return child.pid


def _wait_editor_ready(ctx: LoopContext, *, expect_assets_compile: bool = False) -> dict:
    deadline = time.monotonic() + ctx.compile_timeout
    log_path = ctx.engine_dir / "logs" / "sbox-dev.log"
    imported_root = ctx.project_dir / "Assets" / "imported"
    last_report = 0.0
    start = time.monotonic()

    while time.monotonic() < deadline:
        live_pids = find_editor_pids_for_project(ctx.sbproj)
        elapsed = int(time.monotonic() - start)
        if elapsed >= 20 and not live_pids:
            tail = ""
            if log_path.is_file():
                tail = "\n".join(log_path.read_text(encoding="utf-8", errors="replace").splitlines()[-20:])
            raise SystemExit(f"ABORT: sbox-dev exited unexpectedly during startup/compile.\n{tail}")
        st = get_editor_status(ctx)
        if st and not st.get("IsCompiling") and st.get("LastCompileSucceeded") is True:
            print(
                f"Editor ready after {elapsed}s: ActiveScene={st.get('ActiveScene')!r}, "
                f"Tools={st.get('ToolCount')}, Errors={st.get('LastCompileErrors')}"
            )
            return st
        if expect_assets_compile and time.monotonic() - last_report >= 30:
            c_count = sum(1 for _ in imported_root.rglob("*_c")) if imported_root.is_dir() else 0
            print(f"  +{elapsed}s compiling... *_c={c_count}")
            last_report = time.monotonic()
        time.sleep(5)

    raise SystemExit(
        f"ABORT (timeout after {ctx.compile_timeout}s waiting for editor readiness/compile). "
        "Re-run when compile settles."
    )


def step_clear_imported(ctx: LoopContext) -> None:
    imported_dir = (ctx.project_dir / "Assets" / "imported").resolve()
    expected_parent = (ctx.project_dir / "Assets").resolve()
    if imported_dir.name != "imported" or imported_dir.parent != expected_parent:
        raise SystemExit(f"ABORT: refused unsafe imported path {imported_dir}")

    pids = find_editor_pids_for_project(ctx.sbproj)
    if pids:
        st = get_editor_status(ctx)
        assert_no_unsaved_changes(ctx, st)
        ctx.mutate(
            f"Stop sbox-dev PID(s) {pids} for {ctx.sbproj.name}",
            lambda: _stop_editor_pids(ctx, pids),
        )

    backup_dir = ctx.out_dir / "backup-imported"
    if not imported_dir.exists():
        print(f"No {imported_dir} directory present; nothing to move.")
        return

    def _move():
        ctx.ensure_out_dir()
        if backup_dir.exists():
            raise SystemExit(f"ABORT: backup destination {backup_dir} already exists.")
        shutil.move(str(imported_dir), str(backup_dir))
        if imported_dir.exists():
            raise SystemExit(f"ABORT: {imported_dir} still exists after move.")

    ctx.mutate(f"Move {imported_dir} -> {backup_dir}", _move)


def step_reconcile(ctx: LoopContext) -> None:
    pids = find_editor_pids_for_project(ctx.sbproj)
    if pids:
        raise SystemExit(
            f"ABORT: editor already open for {ctx.sbproj.name} (PIDs {pids}); stop it before reconcile."
        )

    def _reconcile():
        pid = _launch_editor_detached(ctx)
        print(f"Launched detached sbox-dev (PID={pid}) to reconcile asset DB...")
        _wait_editor_ready(ctx, expect_assets_compile=False)
        live = find_editor_pids_for_project(ctx.sbproj)
        if live:
            _stop_editor_pids(ctx, live)
        remaining = [e for e in cli_list(ctx) if Path(e.get("project", "")).resolve() == ctx.sbproj.resolve()]
        if remaining:
            raise SystemExit(f"ABORT: bridge still lists project after stop: {remaining}")

    ctx.mutate(f"Launch Dev sbox-dev ({ctx.engine_dir}) -> wait ready -> stop cleanly", _reconcile)


def step_import(ctx: LoopContext, subfolders: str) -> Path:
    if not ctx.unity_src.is_dir():
        raise SystemExit(f"ABORT: Unity source project directory not found: {ctx.unity_src}")
    pids = find_editor_pids_for_project(ctx.sbproj)
    if pids:
        raise SystemExit(
            f"ABORT: editor is still running for {ctx.sbproj.name} (PIDs {pids}); close it before import."
        )
    harness_csproj = ctx.project_dir / "Documentation" / "Unity-To-SBox-Automated" / "harness" / "harness.csproj"
    harness_exe = (
        ctx.project_dir
        / "Documentation"
        / "Unity-To-SBox-Automated"
        / "harness"
        / "bin"
        / "Release"
        / "net10.0"
        / ("harness.exe" if os.name == "nt" else "harness")
    )
    verify_py = ctx.project_dir / "Documentation" / "Unity-To-SBox-Automated" / "verify_output.py"
    report_path = ctx.out_dir / "import-report.json"

    def _import():
        ctx.ensure_out_dir()
        env = dict(os.environ, DOTNET_PROCESSOR_COUNT="1")
        _run_checked(
            [
                "dotnet",
                "build",
                str(harness_csproj),
                "-c",
                "Release",
                "--no-restore",
                "--no-incremental",
                "-p:UseSharedCompilation=false",
                f"-p:IUP_ROOT={ctx.project_dir}",
            ],
            cwd=ctx.project_dir,
            env=env,
            timeout=180,
            stage="dotnet build harness",
        )
        # harness exits 1 when unresolved source gaps exist; check conversion-skipped in report JSON
        harness_argv = [str(harness_exe)]
        if ctx.import_shaders:
            harness_argv.append("--import-shaders")
        harness_argv += [
            "--scenes",
            "-h",
            "--folders",
            subfolders,
            str(ctx.unity_src),
            str(ctx.project_dir / "Assets"),
            str(report_path),
        ]
        proc = _run_checked(
            harness_argv,
            cwd=ctx.project_dir,
            timeout=ctx.harness_timeout,
            stage="harness import",
            allowed_exits=(0, 1),
        )
        for line in proc.stdout.splitlines():
            if line.startswith(("assets=", "issues:", "  ")):
                print(f"  {line}")
        rep = json.loads(report_path.read_text(encoding="utf-8"))
        skips = [i for i in rep.get("Unresolved", []) if i.get("Code") == "conversion-skipped"]
        if skips:
            raise SystemExit(f"ABORT: harness reported {len(skips)} conversion-skipped error(s): {skips[:3]}")
        scene_file = ctx.project_dir / "Assets" / ctx.scene_rel
        if not scene_file.is_file():
            raise SystemExit(f"ABORT: expected scene missing after import: {scene_file}")
        vo = _run_checked(
            [sys.executable, "-B", str(verify_py), str(ctx.project_dir / "Assets"), str(ctx.project_dir / "Assets" / "imported")],
            cwd=ctx.project_dir,
            timeout=120,
            stage="verify_output.py",
        )
        for line in vo.stdout.splitlines()[-3:]:
            print(f"  {line}")

    shader_note = " [--import-shaders]" if ctx.import_shaders else ""
    ctx.mutate(
        f"Build Release harness + import {ctx.unity_src.name} (--folders {subfolders}){shader_note} + run verify_output.py",
        _import,
    )
    return report_path


def step_compile(ctx: LoopContext) -> None:
    pids = find_editor_pids_for_project(ctx.sbproj)
    if pids:
        raise SystemExit(
            f"ABORT: editor already running for {ctx.sbproj.name} (PIDs {pids}); cannot do fresh launch compile."
        )

    def _compile():
        pid = _launch_editor_detached(ctx)
        print(f"Launched detached sbox-dev (PID={pid}) to compile freshly imported assets...")
        _wait_editor_ready(ctx, expect_assets_compile=True)
        time.sleep(3)
        scene_c = ctx.project_dir / "Assets" / (ctx.scene_rel + "_c")
        if not scene_c.is_file():
            cli_call(ctx, "asset_compile", {"path": ctx.scene_rel, "full": True}, check=True)
        if not scene_c.is_file():
            raise SystemExit(f"ABORT: compiled scene missing: {scene_c}")
        _, cs_out, _ = cli_call(ctx, "compile_status", {}, check=True)
        cs = json.loads(cs_out)
        proj_compilers = [c for c in cs.get("Compilers", []) if ctx.project_dir.name.lower() in (c.get("Name") or "").lower()]
        for c in proj_compilers:
            print(f"  compiler {c['Name']}: success={c['Success']} errors={c['Errors']} warnings={c['Warnings']}")
            if not c["Success"] or c["Errors"]:
                raise SystemExit(f"ABORT: compiler failed for {c['Name']}: {c}")

        # Shader resources compiled INSIDE a running editor never enter that session's resource
        # index: every material referencing them then reports
        #   MaterialCompiler LoadVfxAndFeatureCombo: Error opening shader "<path>.shader"
        # and renders the engine's red/black error checker (measured 2026-12-02: five generated
        # ShaderGraph shaders, the skydome among them, while the same tree renders correctly after
        # a restart). Restart ONCE, and only the editor this step launched: a hand-opened editor
        # would be someone else's unsaved work, so it is checked and refused, never killed.
        st = get_editor_status(ctx)
        if not st:
            raise SystemExit("ABORT: editor_status did not answer before the compile restart.")
        assert_no_unsaved_changes(ctx, st)
        print(f"  restarting the editor so shaders compiled in this session are indexed (PID {pid})")
        _stop_editor_pids(ctx, [pid])
        remaining = find_editor_pids_for_project(ctx.sbproj)
        if remaining:
            raise SystemExit(
                f"ABORT: editor(s) {remaining} still running for {ctx.sbproj.name} after the compile "
                f"restart; refusing to launch a second one against the same project."
            )
        restarted = _launch_editor_detached(ctx)
        print(f"Launched detached sbox-dev (PID={restarted}) after the compile restart...")
        _wait_editor_ready(ctx, expect_assets_compile=False)

    ctx.mutate(f"Launch Dev sbox-dev ({ctx.engine_dir}) and compile all imported assets", _compile)


def _quat_norm(q: list[float]) -> list[float]:
    n = math.sqrt(sum(c * c for c in q))
    return [c / n for c in q] if n > 1e-8 else [0.0, 0.0, 0.0, 1.0]


def _quat_mul(a: list[float], b: list[float]) -> list[float]:
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return [
        aw * bx + ax * bw + ay * bz - az * by,
        aw * by - ax * bz + ay * bw + az * bx,
        aw * bz + ax * by - ay * bx + az * bw,
        aw * bw - ax * bx - ay * by - az * bz,
    ]


def _quat_rotate_vec(q: list[float], v: list[float]) -> list[float]:
    qx, qy, qz, qw = q
    vx, vy, vz = v
    tx = 2.0 * (qy * vz - qz * vy)
    ty = 2.0 * (qz * vx - qx * vz)
    tz = 2.0 * (qx * vy - qy * vx)
    return [
        vx + qw * tx + (qy * tz - qz * ty),
        vy + qw * ty + (qz * tx - qx * tz),
        vz + qw * tz + (qx * ty - qy * tx),
    ]


def _parse_vec(val, default: list[float]) -> list[float]:
    if isinstance(val, str):
        parts = [float(x) for x in val.split(",") if x.strip()]
        if len(parts) == len(default):
            return parts
    elif isinstance(val, list) and len(val) == len(default):
        return [float(x) for x in val]
    return list(default)


def collect_scene_cameras(scene_path: Path) -> list[dict]:
    doc = json.loads(scene_path.read_text(encoding="utf-8"))
    found: list[dict] = []

    def walk(objs: list[dict], p_pos: list[float], p_rot: list[float], p_scale: list[float]) -> None:
        for o in objs:
            l_pos = _parse_vec(o.get("Position"), [0.0, 0.0, 0.0])
            l_rot = _quat_norm(_parse_vec(o.get("Rotation"), [0.0, 0.0, 0.0, 1.0]))
            l_scale = _parse_vec(o.get("Scale"), [1.0, 1.0, 1.0])

            scaled = [l_pos[i] * p_scale[i] for i in range(3)]
            rotated = _quat_rotate_vec(p_rot, scaled)
            w_pos = [p_pos[i] + rotated[i] for i in range(3)]
            w_rot = _quat_norm(_quat_mul(p_rot, l_rot))
            w_scale = [p_scale[i] * l_scale[i] for i in range(3)]

            for comp in o.get("Components", []):
                if comp.get("__type") == "Sandbox.CameraComponent":
                    found.append(
                        {
                            "name": o.get("Name") or "Camera",
                            "guid": o.get("__guid"),
                            "enabled": bool(o.get("Enabled", True)) and bool(comp.get("__enabled", True)),
                            "is_main": bool(comp.get("IsMainCamera", False)),
                            "fov": float(comp.get("FieldOfView", 60.0)),
                            "pos": w_pos,
                            "rot": w_rot,
                        }
                    )
            if o.get("Children"):
                walk(o["Children"], w_pos, w_rot, w_scale)

    walk(doc.get("GameObjects", []), [0.0, 0.0, 0.0], [0.0, 0.0, 0.0, 1.0], [1.0, 1.0, 1.0])

    def sort_key(cam: dict):
        m = re.search(r"(\d+)", cam["name"])
        return (0 if cam["is_main"] else 1, int(m.group(1)) if m else 999, cam["name"])

    found.sort(key=sort_key)
    return found


def _slug(name: str) -> str:
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-") or "view"


def step_capture(ctx: LoopContext, extra_views_path: Path | None, width: int, height: int, play_wait: float, shot_wait: float) -> Path | None:
    scene_file = ctx.project_dir / "Assets" / ctx.scene_rel
    views: list[dict] = []
    if scene_file.is_file():
        views = collect_scene_cameras(scene_file)
    elif ctx.execute:
        raise SystemExit(f"ABORT: scene file not found for capture: {scene_file}")

    if extra_views_path:
        extras = json.loads(extra_views_path.read_text(encoding="utf-8"))
        for idx, ev in enumerate(extras, start=1):
            views.append(
                {
                    "name": ev.get("name", f"Extra View {idx}"),
                    "guid": None,
                    "enabled": True,
                    "is_main": False,
                    "fov": float(ev.get("fov", 60.0)),
                    "pos": [float(v) for v in ev["pos"]],
                    "rot": [float(v) for v in ev["rot"]] if "rot" in ev else None,
                    "look_at": [float(v) for v in ev["look_at"]] if "look_at" in ev else None,
                }
            )
    if ctx.execute and not views:
        raise SystemExit(f"ABORT: no Sandbox.CameraComponent cameras found in {scene_file}")

    if ctx.execute:
        pids = find_editor_pids_for_project(ctx.sbproj)
        if not pids:
            raise SystemExit(f"ABORT: no running Dev editor found for {ctx.sbproj.name}; run 'compile' first.")
        st = get_editor_status(ctx)
        if not st:
            raise SystemExit("ABORT: editor_status did not answer on live Dev editor.")
        assert_no_unsaved_changes(ctx, st)

    manifest_path = ctx.out_dir / "manifest.json"

    def _capture():
        ctx.ensure_out_dir()
        st_now = get_editor_status(ctx)
        assert_no_unsaved_changes(ctx, st_now)
        if st_now and st_now.get("IsPlaying"):
            raise SystemExit("ABORT: editor is already in play mode; refusing to hijack active session.")

        active_path = (st_now or {}).get("ActiveScenePath") or ""
        if active_path.replace("\\", "/").lower() != ctx.scene_rel.replace("\\", "/").lower():
            cli_call(ctx, "open_scene", {"path": ctx.scene_rel.replace("\\", "/")}, check=True)
            time.sleep(2.0)
        assert_no_unsaved_changes(ctx)

        scene_c = ctx.project_dir / "Assets" / (ctx.scene_rel + "_c")
        if not scene_c.is_file():
            cli_call(ctx, "asset_compile", {"path": ctx.scene_rel.replace("\\", "/"), "full": True}, check=True)

        cli_call(ctx, "play_start", {}, check=True)
        records: list[dict] = []
        try:
            time.sleep(play_wait)
            script_path = ctx.out_dir / "move_cam.cs"
            for idx, view in enumerate(views, start=1):
                px, py, pz = view["pos"]
                if view.get("look_at"):
                    lx, ly, lz = view["look_at"]
                    rot_expr = f"Rotation.LookAt( new Vector3( {lx:.6f}f, {ly:.6f}f, {lz:.6f}f ) - new Vector3( {px:.6f}f, {py:.6f}f, {pz:.6f}f ), Vector3.Up )"
                else:
                    rx, ry, rz, rw = view["rot"]
                    rot_expr = f"new Rotation( {rx:.8f}f, {ry:.8f}f, {rz:.8f}f, {rw:.8f}f )"
                cs_body = (
                    "var scene = Sandbox.Game.ActiveScene;\n"
                    "if ( scene == null ) return \"NO_ACTIVE_SCENE\";\n"
                    "var cam = scene.Camera;\n"
                    "if ( cam == null ) return \"NO_CAMERA\";\n"
                    f"cam.WorldPosition = new Vector3( {px:.6f}f, {py:.6f}f, {pz:.6f}f );\n"
                    f"cam.WorldRotation = {rot_expr};\n"
                    f"cam.FieldOfView = {view['fov']:.2f}f;\n"
                    "return $\"{cam.GameObject.Name} pos={cam.WorldPosition} fov={cam.FieldOfView}\";\n"
                )
                script_path.write_text(cs_body, encoding="utf-8")
                _, pose_out, _ = cli_call(
                    ctx,
                    "run_csharp",
                    {"path": str(script_path).replace("\\", "/")},
                    check=True,
                )
                time.sleep(shot_wait)
                _, shot_out, _ = cli_call(
                    ctx,
                    "camera_screenshot",
                    {"width": width, "height": height, "includeUi": False},
                    check=True,
                )
                m = re.search(r"([A-Za-z]:[^\"\r\n]+\.png|/[^\"\r\n]+\.png)", shot_out)
                if not m:
                    raise SystemExit(f"ABORT: camera_screenshot output contained no PNG path: {shot_out!r}")
                src_png = Path(m.group(1))
                if not src_png.is_file():
                    raise SystemExit(f"ABORT: screenshot file does not exist: {src_png}")
                dst_png = ctx.out_dir / f"shot-{idx:02d}-{_slug(view['name'])}.png"
                shutil.copy2(src_png, dst_png)
                records.append(
                    {
                        "index": idx,
                        "name": view["name"],
                        "fov": view["fov"],
                        "pos": view["pos"],
                        "rot": view.get("rot"),
                        "look_at": view.get("look_at"),
                        "probe": pose_out,
                        "source_png": str(src_png),
                        "file": str(dst_png),
                        "bytes": dst_png.stat().st_size,
                    }
                )
                print(f"  captured {dst_png.name} ({dst_png.stat().st_size} bytes) <- {view['name']}")
        finally:
            cli_call(ctx, "play_stop", {}, check=False)

        post = get_editor_status(ctx)
        assert_no_unsaved_changes(ctx, post)
        manifest = {
            "project": str(ctx.sbproj),
            "engine": str(ctx.engine_dir),
            "scene": ctx.scene_rel,
            "timestamp": time.strftime("%Y-%m-%d %H:%M:%S"),
            "editor_status_after": post,
            "shots": records,
        }
        manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")

    names = ", ".join(v["name"] for v in views)
    ctx.mutate(f"Play-capture {len(views)} view(s) [{names}] into {ctx.out_dir}", _capture)
    return manifest_path


def parse_args(argv: list[str]) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Deterministic guardrail-protected SyntyForest import/compile/playtest loop (dry-run unless --execute)."
    )
    sub = parser.add_subparsers(dest="cmd", required=True)
    for name in ("clear-imported", "reconcile", "import", "compile", "capture", "full"):
        sp = sub.add_parser(name)
        sp.add_argument("--execute", action="store_true", help="Actually apply state changes (default is dry-run preview).")
        sp.add_argument("--engine", type=Path, default=default_engine_dir(), help="s&box Dev game directory (defaults to /Dev/ fork).")
        sp.add_argument("--project", type=Path, default=default_project_dir(), help="unityimporterplus project root.")
        sp.add_argument("--unity-src", type=Path, default=default_unity_src(), help="Source Unity project directory.")
        sp.add_argument("--scene", default=DEFAULT_SCENE, help="Relative scene path under Assets/.")
        sp.add_argument("--out-dir", type=Path, default=None, help="Scratch directory for backups, reports, and PNGs.")
        sp.add_argument("--folders", default=DEFAULT_SUBFOLDERS, help="Unity Assets/ subfolders for harness --folders.")
        sp.add_argument("--extra-views", type=Path, default=None, help="Optional JSON list of extra camera views for capture.")
        sp.add_argument("--width", type=int, default=1280)
        sp.add_argument("--height", type=int, default=720)
        sp.add_argument("--play-wait", type=float, default=10.0)
        sp.add_argument("--shot-wait", type=float, default=2.0)
        sp.add_argument("--harness-timeout", type=int, default=300)
        sp.add_argument("--compile-timeout", type=int, default=1200)
        sp.add_argument("--cli-timeout", type=int, default=30)
        sp.add_argument(
            "--import-shaders",
            action="store_true",
            default=False,
            help="Run the harness with --import-shaders (enables Shader Graph conversion; default off).",
        )
    return parser.parse_args(argv)


def main(argv: list[str]) -> int:
    args = parse_args(argv)
    project_dir = args.project.resolve()
    sbproj = find_project_sbproj(project_dir)
    engine_dir = args.engine.resolve()
    sbox_exe, sbox_cli = verify_engine_install(engine_dir)
    out_dir = (
        args.out_dir.resolve()
        if args.out_dir is not None
        else Path(tempfile.gettempdir()) / "iup-dev-loop" / time.strftime("%Y%m%d-%H%M%S")
    )

    print(f"Mode     : {'EXECUTE' if args.execute else 'DRY-RUN (pass --execute to mutate)'}")
    print(f"Engine   : {engine_dir}")
    print(f"Project  : {sbproj}")
    print(f"OutDir   : {out_dir}")

    ctx = LoopContext(
        execute=args.execute,
        project_dir=project_dir,
        sbproj=sbproj,
        engine_dir=engine_dir,
        sbox_exe=sbox_exe,
        sbox_cli=sbox_cli,
        unity_src=args.unity_src.resolve(),
        scene_rel=args.scene,
        out_dir=out_dir,
        harness_timeout=args.harness_timeout,
        compile_timeout=args.compile_timeout,
        cli_timeout=args.cli_timeout,
        import_shaders=args.import_shaders,
    )

    extra_views = args.extra_views.resolve() if args.extra_views else None
    if args.cmd == "clear-imported":
        step_clear_imported(ctx)
    elif args.cmd == "reconcile":
        step_reconcile(ctx)
    elif args.cmd == "import":
        step_import(ctx, args.folders)
    elif args.cmd == "compile":
        step_compile(ctx)
    elif args.cmd == "capture":
        step_capture(ctx, extra_views, args.width, args.height, args.play_wait, args.shot_wait)
    elif args.cmd == "full":
        step_clear_imported(ctx)
        step_reconcile(ctx)
        step_import(ctx, args.folders)
        step_compile(ctx)
        step_capture(ctx, extra_views, args.width, args.height, args.play_wait, args.shot_wait)
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
