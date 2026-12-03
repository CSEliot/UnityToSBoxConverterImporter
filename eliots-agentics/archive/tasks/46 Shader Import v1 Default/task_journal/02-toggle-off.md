# Task 46 / 47: Import shaders toggle and baseline restoration

## 2026-12-01

Director rejected the shader v1.0 visual result and requested an opt-in "Import shaders" toggle.
Task 48 was moved aside; Tasks 44, 46 and 47 were reopened.

### Toggle implementation
- `ShaderGraphSettings.conversionEnabled` / `replaceHandPorts` default to false.
- `Enable()` sets both true; `Disable()` sets both false.
- Harness adds `--import-shaders`; default runs write no generated shaders. `--no-shadergraph` remains an explicit compatibility disable.
- Editor Advanced block adds `Import shaders (experimental Shader Graph conversion)`; unchecked uses hand-written material routes.
- Headless gates: OFF run 0 generated shaders, 0 vmat refs to generated shaders, all 183 graph materials on hand routes; ON run 14 generated shaders, 183 graph vmats bound, refs resolve. Both `verify_output.py` 0 problems. Harness build 0/0.

### Live baseline restored
- Moved the broken v1.0 `Assets/imported` aside.
- Reimported SyntyForest with the toggle OFF: 0 generated shaders, 0 generated-shader vmat refs, `verify_output.py` 1634 files / 0 problems.
- Cleared the stale `.sbox/build` dependency cache that still referenced deleted generated shaders, then relaunched the Dev editor.
- Dev content compile with shaders OFF: `1246 compiles, 1 failed, 3 blocked, 419 adopted, 1668 described`; the only failure is the known MAX_PATH saturated meadow vmat and its three blocked kites. `editor_status`: compile succeeded, 0 errors.
- Play screenshot `sbox.2026.12.01.06.58.26.png`: trees/bushes visible, rocks not black, no hexagon sun or duplicate sun. Play stopped; editor left open on demo.

### 268-error export
`Documentation/export-report-synty-forest-5.json` has 268 `Completion.Errors`: 256 compiled-resource dependency timeouts (30 s) and 12 resources that never compiled (4 generated sky-gradient `.vtex`, 8 graph vmats). These errors did not reproduce in the shaders-OFF live baseline after the stale build cache was moved aside. Root cause is still under investigation by the error-focused subagents; no claim of a fix yet.

### Investigation findings so far
- Unconnected Unity UV slots are emitted as literal 0, so generated shaders sample texel (0,0); foliage alpha there is 0 and `clip` discards all leaf cards. Fix seam: `ShaderGraphModel.Input` / `GraphSlot` type-aware UV default to `i.vTextureCoords.xy`.
- Unknown-node zero stubs are used as multiply-identity sentinels; Polygonshader albedo becomes `triplanar * 0 * 0 = 0`, so rocks are black. Fix seam: node table / unknown stub should emit a white multiply identity for albedo branches, and UV zeros must also be fixed.
- Generated sky/skydome shaders are lit via `ShadingModelStandard::Shade` with a zero normal and no unlit path; zero-normal lighting on the dome produces the polygon/hexagon artifact. Fix seam: `ShaderGraphEmitter` unlit path and valid normal for sky graphs.
- Emitter-wide: 14/14 generated shaders have no `F_*` features or render states, always use Standard lighting, and 0/14 use real mesh UVs. 183 materials lost hand-port feature flags; 144 `sg-unsupported-*` diagnostics were re-derived (50 block, 93 node, 1 unresolved input).
- Water `water_sg.shader` is a dead artifact bound to 0 vmats after the water route override.

No shader conversion fix has been re-enabled by default; the experimental path stays opt-in until these are fixed and live visual sign-off is given.
