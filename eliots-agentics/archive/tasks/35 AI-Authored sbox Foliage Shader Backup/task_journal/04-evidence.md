# Evidence - AI-authored Foliage backup shader (task 35)

All paths absolute. This file records the two real offline ShaderCompiler runs, their full stdout, the compiled artifact, and the `.vmat` shader line. No editor was launched. No importer CLI, harness, verify_output.py, byte-identity diff or `Assets/imported/` regeneration was run (Director standing constraint 2026-11-27: all visual/editor testing is the Director's).

## Gate invocation note (why the path uses backslashes)

A first invocation using a forward-slash absolute path was a no-op:

	"C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe" -f -s "C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-iup-foliage-gate/foliage.shader"
	-> "Finished in 0 seconds", no .shader_c produced.

Cause, read from `engine/Tools/ShaderCompiler/Program.cs`: `-s` means **single-threaded**, not "single shader". The shader path is a positional argument compared case-insensitively but literally against `Directory.EnumerateFiles(wd, "*.shader")` results, which use Windows backslashes. That invocation compiled nothing and is not one of the two compiling gate runs. The two runs below are the budgeted good copy and broken negative control.

## Gate setup

	GATE="C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/zz-iup-foliage-gate"
	mkdir -p "$GATE"
	cp "C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.shader" "$GATE/foliage.shader"

## Run 1 - good copy (COMPILES)

Exact command as issued (stderr merged, stdout teed to `gate-good.stdout.txt` in the gate folder):

	set -o pipefail; SC='C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\bin\managed\ShaderCompiler.exe'; GATE='C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\zz-iup-foliage-gate'; "$SC" -f -s "$GATE\foliage.shader" 2>&1 | tee "$GATE/gate-good.stdout.txt"; echo "GOOD_EXIT=${PIPESTATUS[0]}"

Full stdout:

	(1/1) zz-iup-foliage-gate\foliage.shader
		VFX_PROGRAM_VS - 8 combos on 1 thread
		37%	75%	VFX_PROGRAM_PS - 4 combos on 1 thread
		25%	75%	100%05:55:49 engine/V Shared shader storage: 4 variant expansions verified against original hashes
	05:55:49 engine/V Shared shader table: 4 modules, 30268 raw bytes, 3656 compressed bytes
	05:55:49 engine/V   vs: 4 unique shaders, 4 deduped (50.0%), 0 KB written
	05:55:50 engine/V Shared shader storage: 4 variant expansions verified against original hashes
	05:55:50 engine/V Shared shader table: 4 modules, 549604 raw bytes, 70083 compressed bytes
	05:55:50 engine/V   ps: 4 unique shaders, 0 deduped (0.0%), 1 KB written
		Compiled successfully in 15 seconds.
	Finished in 15 seconds

`GOOD_EXIT=0`. `foliage.shader_c` was produced beside the gate copy.

## Run 2 - broken copy (NEGATIVE CONTROL, REJECTED)

Broken copy made with `cp` from the good copy, then one line changed to reference an undefined identifier at source line 144. Exact command as issued:

	set -o pipefail; SC='C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\bin\managed\ShaderCompiler.exe'; GATE='C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\zz-iup-foliage-gate'; "$SC" -f -s "$GATE\foliage_broken.shader" 2>&1 | tee "$GATE/gate-broken.stdout.txt"; echo "BROKEN_EXIT=${PIPESTATUS[0]}"

Full stdout:

	(1/1) zz-iup-foliage-gate\foliage_broken.shader
		VFX_PROGRAM_VS - 8 combos on 1 thread
		50%	87%	VFX_PROGRAM_PS - 4 combos on 1 thread
	05:56:22 engine/V error[E30015]: undefined identifier
	                    --> zz-iup-foliage-gate/foliage_broken.shader:144:66
	                     |
	                 144 | m.Opacity = saturate( m.Opacity + g_flFoliageAlphaClipBias ) + g_flFoliageUndefinedNegativeControl;
	                     |                                                                ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^ undefined identifier 'g_flFoliageUndefinedNegativeControl'.
	                 ----'
	                 error[E39999]: import failed due to compilation error
	                 fatal error[E40003]: compilation ceased
	                 abort compilation: fatal error[E40003]: compilation ceased
	error[E30015]: undefined identifier
	   --> zz-iup-foliage-gate/foliage_broken.shader:144:66
	    |
	144 | m.Opacity = saturate( m.Opacity + g_flFoliageAlphaClipBias ) + g_flFoliageUndefinedNegativeControl;
	    |                                                                ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^ undefined identifier 'g_flFoliageUndefinedNegativeControl'.
	----'
	error[E39999]: import failed due to compilation error
	fatal error[E40003]: compilation ceased
	abort compilation: fatal error[E40003]: compilation ceased
		Compile failed.
	Finished in 6 seconds
	Failed to build 1 shaders!
		C:\cseliot\1-Development\1-SBox\1-Engine-Builds\Dev\sbox-public\game\zz-iup-foliage-gate\foliage_broken.shader

`BROKEN_EXIT=1`, with `error[E30015]` and source line number 144. The negative control passed.

## Compiled artifact and `.vmat` grep

	cp "$GATE/foliage.shader_c" "$PROJ/foliage.shader_c"
	shader_c bytes (gate/project): 229118 / 229118

`Assets/shaders/foliage.shader_c` is present at 229118 bytes beside `Assets/shaders/foliage.shader`; `.gitignore` whitelists `!*.shader_c`.

Command: `grep -n 'shader ' "C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2/Assets/shaders/foliage.vmat"`

	5:	// Verified convention: engine-authored and generated .vmat files reference the .shader source path,
	6:	// not the compiled artifact. The compiled foliage.shader_c ships beside the .shader regardless.
	7:	shader "shaders/foliage.shader"

The effective shader line is `shader "shaders/foliage.shader"` (source path, matching real engine-authored and generated vmats).

New text files were checked for BOM and line endings: first bytes `2f 2f 20 41` (`// A`, no BOM) and CR count 0 (LF only) for `foliage.shader` and `foliage.vmat`.

## Scratch gate disposition (moved, never deleted)

The scratch folder was MOVED aside, not deleted (no `rm`, `del` or recursive delete was used):

	C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/zz-iup-foliage-gate-2026-11-27-0556/zz-iup-foliage-gate/
	  foliage.shader           6732 bytes
	  foliage.shader_c        229118 bytes
	  foliage_broken.shader    6770 bytes
	  gate-good.stdout.txt      729 bytes
	  gate-broken.stdout.txt   1547 bytes

The source `game/zz-iup-foliage-gate/` no longer exists.

## Assertions

1. No s&box Foliage shader existed in the project before this task - confirmed absent by the parent run; the deliverable now exists.
2. Shipped shader compiles offline and produces a `.shader_c` - PASS (Run 1, 229118 bytes).
3. Broken copy is rejected with a loud error and line numbers - PASS (Run 2, `error[E30015]`, line 144).
4. `.vmat` references the new shader and look values are exposed as editor settings - PASS: grep above; `UiGroup("Foliage,...")` settings documented in `03-how-to-use.md`.
5. No generated `.vmat` under `Assets/imported/` was modified by this task - PASS: no tool call in this task wrote under `Assets/imported/`; no importer CLI/harness regeneration was run. (No git status check was run this turn.)

A compile gate proves COMPILATION, not how the shader LOOKS. No claim is made that the Unity look is matched. Perceptual sign-off stays with the Director.

Open: final in-editor look check on a material copy is the Director's.
