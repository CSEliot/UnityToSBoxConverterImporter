# 03 compile fix — restore parked files, editor assembly green

Date: 2026-12-03 (Master turn). Prior state: my two new files broke the editor assembly with CS0102 and
CS0103, which blocked sibling task 48.3 from loading the editor. The Master parked both files to
`cache/scratch/t49-hold-20261203T1930/Editor/Core/` and reverted my six tracked edits to HEAD as
`wip-49.patch` in that directory.

## Restore

Copied (not moved) `UnityCode.cs` and `UnityScriptPort.cs` back from the holding directory into
`Editor/Core/`. The holding copies stay as the known-good snapshot.

## Fixes

1. **CS0102** — `UnityScriptPort.cs` had `public string Template { get; init; }` at `:39` and a static
   helper `static string Template( string body )` at `:447`; same name in one type. Renamed the static
   helper to `FileText` and its call sites to match: `:52, :103, :143, :184, :225, :454`. The `Template`
   property keeps its name.
2. **CS0103** — `UnityCode.cs` used `InvalidDataException`/`Path` without `using System.IO;`. Added it
   after `System.Globalization`.

## Proof

`make_editor_check.py` → scratch `t49-editorcheck/editor-check.csproj`, then
`dotnet build -c Release --no-incremental` with `TMPDIR=TMP=TEMP=C:/Users/Eliot/AppData/Local/Temp`:

    Build succeeded.
    30 Warning(s)   (all pre-existing CS1570/CS1573/MSB9008)
    0 Error(s)

Committed these two files alone so the tree is never left broken for 48.3.
