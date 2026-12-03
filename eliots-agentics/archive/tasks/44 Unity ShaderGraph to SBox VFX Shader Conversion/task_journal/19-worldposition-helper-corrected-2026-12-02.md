# Task 44 - parent correction: the world-position helper was wrong, re-derived from the source

2026-12-02 18:58 - Task Master. This supersedes the helper text described in
`17-sky-worldposition-remap-2026-12-02.md`; the direction of that note's fix is right, its formula was
not.

## What was wrong

Worker sa-0-7aae0d27 landed

```
return float3( sboxWorld.z, sboxWorld.x, -sboxWorld.y );
```

and described it, in the shader's own comment, as the inverse of "sbox = ( -unity.y, unity.z, unity.x )".
Both statements contradict the code they cite.

Authoritative source, read directly:

- `Editor/Core/UnityPrefabExport.cs:249`
  `Position( u ) => new[] { u[2] * UnitsPerMetre, -u[0] * UnitsPerMetre, u[1] * UnitsPerMetre }`
  i.e. **sbox = ( unity.z, -unity.x, unity.y ) * UnitsPerMetre**.
- `Editor/Core/UnityPrefabExport.cs:27` `UnitsPerMetre = 39.37` (s&box units are inches).
- `UnityImport.cs:1197` and `UnityPrefabExport.cs:248` say the same in words ("Unity x, y, z are s&box
  -y, z, x"; "Z up, X forward, Y left").

The landed expression is a cyclic rotation of the correct vector, so it fed the graph Position node
`sbox.x` as Unity Y (a horizontal axis, Unity depth) and never divided by UnitsPerMetre. Consequences:
every graph whose Position node is non-object now reads a horizontal axis as height and a world scale
39.37x too large, so gradient constants such as the sky dome's `g_flOffset 32.3 / g_flDistance 1174`
(metres) saturate immediately.

## Correct inverse

ux = -sbox.y / 39.37, uy = sbox.z / 39.37, uz = sbox.x / 39.37, so

```
float3 SgUnityWorldPosition( float3 sboxWorld )
{
    return float3( -sboxWorld.y, sboxWorld.z, sboxWorld.x ) / 39.37;
}
```

Spot-checked against the forward map: unity (1,0,0) -> sbox (0,-39.37,0) -> back (1,0,0); unity
(0,1,0) -> sbox (0,0,39.37) -> back (0,1,0); unity (0,0,1) -> sbox (39.37,0,0) -> back (0,0,1).

Landing: `Editor/Core/ShaderGraphEmitter.cs:43-53`, comment rewritten to name the source and the unit
scale. Build after the edit: 0 Warning(s) 0 Error(s) (8.39 s).

## Fixtures

Re-converted all 7 fixtures: only `s2` and `s3-subgraph` moved (the helper body). Regenerated
`s2.golden.shader` and `s3-subgraph.golden.{shader,diagnostics.json,manifest.json}` from the fresh
output; `cmp` re-verified SAME for all four, other fixtures untouched.

## Why the first review missed it

The first gate checked that the call was emitted and that the build passed; it did not re-derive the
formula from `UnityPrefabExport.Position`. A generated shader that compiles proves syntax, not
geometry. This note exists so the next reviewer checks the arithmetic against the emitter that writes
s&box positions rather than against the worker's own comment.

## Live-tree status

The first shaders-ON loop run (18:26-18:47, `scratch/dev-loop-on-2026-12-02`) imported and compiled the
WRONG helper into `Assets/imported/shadergraph/*`, and its four captures are tainted by it. Its report,
compile result and frames are kept as evidence of that run only. A second full ON run with the corrected
helper is in progress (`scratch/dev-loop-on2-2026-12-02`); the live tree is only current once that
report and its captures exist.
