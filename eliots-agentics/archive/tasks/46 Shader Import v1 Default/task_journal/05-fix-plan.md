# Fix plan: Director-validated baseline to green 10-step dev loop

## Director input (2026-12-01 15:11)
- Furthest LODs are correct.
- All shader-broken side-effects are gone because import-shaders is off by default.
- Water shows a single sun reflection.
- Asked whether the Dev build should still produce MAX_PATH errors.
- Authorized fixes and code implementation.
- Process: 10-step dev loop powered by `dev_loop.py`, Master role, screenshot validation against `Documentation/unity-camera-*.png`, NTFY on completion.

## MAX_PATH answer
The Dev fork fixes editor-launcher long paths, not the native resource compiler's staging writes. The
Dev log still shows `Path is too long, 264 > MAX_PATH (260)` for the 4096 saturated meadow texture
under `.sbox/build/staging/...`. The latest content summary failure at 14:55 is different:
`shaders/foliage.vmat: describe failed` from missing `lod_cards/treemeadow_02.tga`. Both are
recorded; the final gate must drive content errors to zero without hiding either.

## Ten-step Master loop
1. Re-read live role/task files and record Director validation.
2. Write this plan, update status headers, and append the Director answer to task Q&A.
3. Spawn parallel workers with strict file ownership and no git/editor/live-asset writes.
4. Build harness and offline editor-compile gates; verify worker diffs do not overlap.
5. Run `dev_loop.py full --execute` with the Dev engine, `--folders '*'`, long compile timeout,
   1920x1080 captures, and a fresh scratch out-dir.
6. Verify evidence on disk: exact harness stdout, fresh report JSON `Unresolved`/`Warnings`/
   `Information` and per-`Code` counts, delta vs prior round, `verify_output.py` 0 problems,
   content compile 0 errors, 4 captured PNG hashes.
7. Vision-compare the 4 captured shots against the 4 Documentation reference renders; record
   per-camera verdicts and flag regressions.
8. Spawn Review Critic on the reviewed tree; fix findings; if reviewed files change, set
   `REVIEWED? NO!` and repeat critic.
9. Commit/push explicit paths only; verify `Tree:` hashes and clean staged status.
10. Send final NTFY ping and report to Director.

`dev_loop.py full` internally runs clear-imported, reconcile, import, compile and capture; step 5
uses those five phases. The ten steps above are the Master evidence/review loop around it.

## Worker file ownership
- Worker A (importer/report gates): `Editor/Core/ImportPlan.cs`,
  `Editor/Core/UnityImport.cs`, `Editor/Core/UnitySceneExport.cs`,
  `Editor/ImportAssetPreparation.cs`, `Editor/UnityPackageWindow.cs`.
  No `ShaderGraph*.cs`, no `UnityMaterial.cs`.
- Worker B (Shader Graph emitter): `Editor/Core/ShaderGraphModel.cs`,
  `Editor/Core/ShaderGraphNodeTable.cs`, `Editor/Core/ShaderGraphEmitter.cs`,
  `Editor/Core/UnityMaterial.cs`, `Editor/Core/UnityUrp.cs`,
  `Editor/Core/UnityShaderGraphConverter.cs`, fixtures/goldens, and the hand-port shader path rename.
  No `UnityImport.cs`, `UnitySceneExport.cs`, `ImportPlan.cs`, `ImportAssetPreparation.cs`.
- Worker C (reference-vision oracle): read-only, 4 Documentation thumbnails, returns target-look
  report. No code edits.
- Role-less housekeeping worker: session archive only. No task/role/code files.

## Fix order
A. Importer/report gates while shader import stays OFF:
   1. TMAT terrain-only; remove 217 spurious non-terrain tmat files.
   2. `ImportAssetPreparation` content-build race and repair-tool filter.
   3. Sky-gradient texture single owner; remove `*.tga.vtex` duplicate identity.
   4. Normalize `treemeadow_02.tga` RLE at the staging seam.
   5. Keep report `ShaderGraphConversion` state.
B. Shader Graph emitter blockers while default stays OFF:
   1. Unconnected UV slots -> `i.vTextureCoords.xy`, with `sg-uv-defaulted` diagnostic.
   2. Unknown-node zero stubs -> white multiply identity on albedo/multiply paths only.
   3. Forward `F_*` flags and emit Feature/StaticCombo/RenderState/BlendMode/unlit path.
   4. Fix normal-map declarations, clip gating, glass/FX allow-list, vertex color/sRGB, temp bugs,
      dead `water_sg.shader`, and hand-port foliage shader path shadowing.
   5. Update S1/S2/S3 goldens; prove 14 generated shaders compile with `--import-shaders`.

## Non-negotiables
- Shader import remains default OFF until every 10-step gate is green and Director signs off.
- No new task folder; Tasks 44, 46, 47 are reopened. Task 45 stays planning-only.
- No hand edits to `Assets/imported`; regenerate from fixed HEAD via dev_loop.
- No `rm`; move files aside.
- No Signal. NTFY only.
- Stage explicit paths; role files and unrelated working-tree churn stay unstaged.
