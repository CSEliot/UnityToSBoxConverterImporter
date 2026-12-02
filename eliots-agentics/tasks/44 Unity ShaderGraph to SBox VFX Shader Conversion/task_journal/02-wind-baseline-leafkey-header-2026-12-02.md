# 02 — Wind baseline restore, leaf key, properties header (2026-12-02, Lane B)

Round-2 lane-B evidence note. Scope: the three assigned edits plus the scoped gates. No commit, no
editor launch, no import against the live tree, no status.md change, no other lane's file touched.
Project root `C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2` (called `$P`).
Scratch root `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/lane-b-wind`
(called `$S`).

## 1. Files changed

| file | lines | change |
|---|---|---|
| `Assets/shaders/foliage_synty.shader` | 30-37 | `g_flLeafVertexThreshold` moved from the PS block into COMMON, unchanged declaration (was `:143`): the VS wind weight and the PS leaf/trunk split must read one value. |
| same | 55-63 | conversion-OFF baseline restored: `g_bFoliageWindEnabled` `Default( 1 )` -> `Default( 0 )`; comment rewritten from "wind is ON by default" to the opt-in statement. |
| same | 65 | `g_flFoliageWindAmount` `Default( 2.0 ) / Range( 0.0, 30.0 )` -> `Default( 0.0 ) / Range( 0.0, 2.0 )`. |
| same | 67 | `g_flFoliageWindNoiseScale` `Default( 0.02 ) / Range( 0.0, 0.5 )` -> `Default( 1.0 ) / Range( 0.01, 20.0 )`. |
| same | 71-75 | new `g_flFoliageWindHeightScale` (`Default( 100.0 )`, `Range( 1.0, 2000.0 )`) — the height falloff reference. |
| same | 91-100 | `flLeaf` now keys off `g_flLeafVertexThreshold` instead of the literal `0.4`; new `flHeight` falloff multiplied into `flWeight`. |
| same | 161 | PS keeps only a pointer comment; the duplicate declaration is gone. |
| `Editor/Core/ShaderGraphEmitter.cs` | 53, 136-141 | `Emit( ..., int propertyCount, ... )` renamed to `parameterCount`; header writes `parameterCount`; comment states it is the declaration count. |
| `Editor/Core/UnityShaderGraphConverter.cs` | 76-78 | passes `manifest.Parameters.Count` instead of `model.Properties.Count`. |
| `Editor/Core/ShaderGraphNodeTable.cs` | — | NOT changed. Ownership transferred this wave, nothing needed. |
| `Editor/Core/ShaderGraphModel.cs`, `ShaderGraphManifest.cs` | — | NOT changed (round-1 bytes kept). |

Header line 2 of the generated shader, before/after:

```
before:  // Source: Foliage.shadergraph; objects: 1404; nodes emitted: 156; properties: 75.
after:   // Source: Foliage.shadergraph; objects: 1404; nodes emitted: 156; properties: 71.
```

`75` was `model.Properties.Count`; `71` is `manifest.Parameters.Count` (four Unity script globals
declare no parameter — `ShaderGraphManifest.cs:35-39`). The report line still names the four skipped
globals (`sg-pipeline-global`), so nothing is hidden.

Wind mechanism after the change (all inside the existing `if ( g_bFoliageWindEnabled )`):

- leaf weight `saturate( ( i.vColor.b - g_flLeafVertexThreshold ) * 3.0 )` — same threshold the PS
  splits on (`:242`), soft ramp over the first third above it, so a vertex can no longer be a trunk
  to one stage and a leaf to the other (the old `0.4` vs default `0.5` mismatch).
- height falloff `flHeight = saturate( max( i.vPositionOs.z, 0.0 ) / g_flFoliageWindHeightScale );
  flHeight *= flHeight;` — object-space Z above the mesh pivot (the trunk base on these meshes),
  quadratic, mirroring the engine's own trunk bending shape
  (`1-Engine-Builds/Dev/sbox-public/game/core/shaders/common/trunk_bending.hlsl:11-14`). The base is
  now pinned: displacement is exactly 0 at the pivot, so the roots no longer slide.
- `flWeight = lerp( g_flFoliageWindTrunkWeight, 1.0, flLeaf ) * flHeight` feeds both the sway and
  the flutter term.

## 2. Gate output (verbatim)

Harness build, current sources, private output dir (no shared `bin/` to clash with another worker):

```
export TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp
dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release -o "$S/harness-out" \
  -p:IUP_ROOT=$P
-> Build succeeded.
   0 Warning(s)
   0 Error(s)
```

Scoped whitespace check:

```
git diff --check -- Assets/shaders/foliage_synty.shader Editor/Core/ShaderGraphEmitter.cs \
  Editor/Core/ShaderGraphNodeTable.cs Editor/Core/ShaderGraphModel.cs Editor/Core/ShaderGraphManifest.cs \
  Editor/Core/UnityShaderGraphConverter.cs
-> warning: in the working copy of '...', LF will be replaced by CRLF the next time Git touches it
   (one such warning per file; no whitespace error, no "trailing whitespace"/"blank line at EOF")
   diffcheck_exit=0
```

Encoding (LF, BOM-less) measured on bytes, not with `grep -cU` (that count was misread once this
session as "cr=304" — it counts every line in binary mode and is not a CR count):

```
python -c "b=open(f,'rb').read(); print(b.count(b'\r\n'), b.count(b'\n')-b.count(b'\r\n'), b[:3]==b'\xef\xbb\xbf')"
Assets/shaders/foliage_synty.shader      bytes 15828 crlf 0 bare_lf 304 bom False
Editor/Core/ShaderGraphEmitter.cs        bytes  9686 crlf 0 bare_lf 195 bom False
Editor/Core/UnityShaderGraphConverter.cs bytes  5032 crlf 0 bare_lf  90 bom False
```

Real graph, fresh conversion (proves the header change):

```
"$S/harness-out/harness.exe" --shadergraph \
  C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph \
  --subgraphs C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders \
  "$S/conv-after"
-> foliage_exit=0
   // THIS FILE IS AUTO-GENERATED by unityimporterplus ShaderGraph converter (S2a).
   // Source: Foliage.shadergraph; objects: 1404; nodes emitted: 156; properties: 71.
```

Fixture goldens (the emitter change must not move settled output):

```
s1                      shader_cmp=0
s2                      shader_cmp=0
s3-cycle (--subgraphs)  shader_cmp=0
unsupported-node        .golden.shader does not exist (diagnostics-only fixture) -> cmp exit 2, unchanged behaviour
s3-subgraph (--subgraphs) shader_cmp=1  <-- PRE-EXISTING drift, see below
```

## 3. Pre-existing golden drift (NOT caused by this change)

`s3-subgraph.golden.shader` was already stale before this wave: round 1's script-global skip changed
its body, and the golden was never regenerated.

```
diff "$S/fx-s3s2/s3-subgraph.shader" "$P/Documentation/.../s3-subgraph.golden.shader"
2c2
< // Source: s3-subgraph.shadergraph; objects: 40; nodes emitted: 21; properties: 6.
---
> // Source: s3-subgraph.shadergraph; objects: 40; nodes emitted: 21; properties: 8.
62,63c62,65
< 	float g_flWaveNoiseScale < UiGroup( "ShaderGraph,50" ); Default( 0.000000 ); >;
< 	float g_flWaveNoiseAmount < UiGroup( "ShaderGraph,60" ); Default( 0.000000 ); >;
---
> 	float3 g_vWindDirection < UiGroup( "ShaderGraph,50" ); Default3( 0.000000, 0.000000, 0.000000 ); >;
> 	float g_flGaleStrength < UiGroup( "ShaderGraph,60" ); Default( 0.000000 ); >;
> 	float g_flWaveNoiseScale < UiGroup( "ShaderGraph,70" ); Default( 0.000000 ); >;
> 	float g_flWaveNoiseAmount < UiGroup( "ShaderGraph,80" ); Default( 0.000000 ); >;
77c79
< 		float t8 = 0.000000;
---
> 		float t8 = g_flGaleStrength;
```

The declaration/body hunks are round 1's `ShaderGraphPipelineGlobals` skip (the fixture carries
`_WindDirection` and `_GaleStrength` as properties). Only line 2 of that file is attributable to this
wave, and only because that fixture has 2 script-global properties (8 graph properties, 6 declared).
Regenerating `s3-subgraph.golden.shader` is a golden-file item outside this lane's write list —
reported, not done.

## 4. Hand-port compile gate: PENDING, not proven

`Assets/shaders/foliage_synty.shader_c` is STALE against the edited source. The shipped bytes are the
pre-edit compile: 305,982 B, md5 `d854202f4fa76573ab5acdcacdd10bbe`,
sha256 `bc4de5209d6dcbe0a7435ab09db7de716bb1090f538f89da31ec0fee12bc2e37`, mtime 2026-12-01 23:56.
These values identify the stale artifact only; they are not a gate result for the current source and
must not be quoted as one.

What was tried, in order (`$GAME = 1-Engine-Builds/Dev/sbox-public/game`):

1. Copy of the edited source as `$GAME/zz-lane-b-handport/foliage_synty.shader`,
   `ShaderCompiler.exe -f -s <windows backslash path>`: exit 0, log 23 bytes, `Finished in 0
   seconds`, NO `.shader_c`. Folder moved out to `$S/zz-lane-b-handport-moved`.
2. Copy as `$GAME/zz-lane-b-final/foliage_synty.shader`: identical result (exit 0, 0 s, no `_c`).
3. Copy as `$GAME/zz-lane-b-final/foliage_synty_lb.shader` (unique name, to rule out a name-keyed
   cache): identical result.
4. Direct in-place compile of `$P/Assets/shaders/foliage_synty.shader`: exit 0, `Finished in 0
   seconds`, `_c` untouched (still 305,982 B, mtime 23:56).
5. Control that DID compile, one call earlier: the same edited source copied as
   `$GAME/zz-lane-b-ctl/ctl.shader` produced
   `(1/1) zz-lane-b-ctl\ctl.shader` ... `Compiled successfully in 1 minute, 49 seconds` and a
   310,552 B `ctl.shader_c`. That run's stdout was piped through `head -20` and not tee'd, and the
   folder was then deleted with the probe, so **no on-disk log and no artifact survive** for it. It is
   transcript-only evidence and is therefore not claimed as a gate.

Conclusion actually supportable: the compiler accepted the edited source once (310,552 B), but no
`.shader_c` for the final source is on disk and no saved log proves it. The single-file compile mode
is returning "Finished in 0 seconds" with no output for every invocation since, so the re-gate needs a
working compiler invocation (the queue-style run that preceded attempt 5 is the only shape observed to
work today). Until then `Assets/shaders/foliage_synty.shader_c` must be treated as stale/absent for
this source. Lane C measured 310,564 B on a fresh compile of the same source; the 12-byte gap against
my 310,552 B is consistent with the embedded `GUID` block being keyed to the compile path/name (the
same +102 B effect the code review recorded), i.e. the shipped `_c` must be produced from the path the
project actually uses, which attempt 4 failed to do.

## 5. Side effect to disclose

`ShaderCompiler.exe --help` is NOT a help flag: it started a queue compile of 124 queued shaders and
began with other workers' probe folders (`zz-critic-f\foliage_synty.shader` then
`zz-critic-w\water_surface.shader`). The run was cut short by the `head -25` pipe closing. It compiled
and rewrote `.shader_c` files inside `$GAME/zz-critic-f/` and `$GAME/zz-critic-w/` (both pre-existing
scratch probe folders, not project assets). No project asset outside this lane was written. The stray
`$GAME/zz-lane-b-final` folder was removed.

## 6. Unverified / open

1. `foliage_synty.shader_c` re-gate — PENDING (section 4). Shipped `_c` is stale.
2. Wind look: amplitude default is 0 by design, so no rendered frame exercises the new falloff; the
   height falloff's effect is unrendered. `g_flFoliageWindHeightScale` Default 100.0 in is a material
   tunable, explicitly not a Unity-derived value (the comment at `:71-74` says so); no Unity anchor
   exists for it.
3. `g_flLeafVertexThreshold` moved to COMMON compiles in the one successful compiler run
   (section 4, attempt 5) but that run is transcript-only; no on-disk compile log proves the COMMON
   placement.
4. `s3-subgraph.golden.shader` is stale (section 3) and was not regenerated — outside this lane.
5. Vertex-stage ShaderGraph emission (seam 6) is not implemented this wave; design only, reported
   separately.
6. No ON/OFF visual capture was taken and none is claimed.
