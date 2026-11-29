## Task
Design and build a deterministic Unity Shader Graph (`.shadergraph` / `.shadersubgraph`) to s&box Source 2 VFX (`.shader`) converter library and importer integration for `unityimporterplus`.

### Description
Hand-authored s&box shader ports such as `Assets/shaders/foliage.shader` (Task 40) and `Assets/shaders/water_surface.shader` (Task 43) implement behavioral subsets of Unity Shader Graphs rather than 1-to-1 translations. Because Unity `.shadergraph` assets are serialized typed node DAGs targeting PBR outputs (`Albedo`, `Normal`, `Roughness`, `Metalness`, `Opacity`, `Emission`, vertex displacement), build a deterministic C# `.shadergraph`/`.shadersubgraph` transpiler targeting s&box VFX `.shader` (plus an automatic uniform mapping table so `UnityMaterial` binds `.mat` properties to generated `.vmat` parameters). Keep raw hand-written ShaderLab/HLSL (`.shader`) out of scope for this task unless separately requested.

See `task_journal/00-shader-conversion-discovery.md` for all verified discovery notes, Unity graph metrics (`Foliage.shadergraph`, `Water.shadergraph`), ecosystem references, architecture plan, and edge cases (`CustomFunctionNode`, URP pipeline/script globals, Y-up metres to Z-up inches conversion, headless `ShaderCompiler` gate).

### Work Review


## Clarification Q&A


## Relevant History
- SyntyForest uses Unity URP Shader Graphs (`Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph` and `Water.shadergraph`) whose material behavior (vertex-color dual-surface blending, flat-color noise variation, scrolling depth-faded water, etc.) cannot be expressed by stock `shaders/complex.shader` alone.
- Task 40 (`Assets/shaders/foliage.shader`, 245 lines) and Task 43 (`Assets/shaders/water_surface.shader`) ported subsets of those two specific graphs manually.
- Investigation on 2026-11-29 established that s&box cannot load Unity `.shadergraph` or ShaderLab `.shader` files directly despite both sides using HLSL expressions inside their shaders, and no packaged Unity-to-s&box / Source 2 VFX shader converter library exists on GitHub. However, `.shadergraph` -> VFX `.shader` transpilation is deterministically feasible (~1,500-2,500 LOC in C# covering parsed concatenated JSON, `.shadersubgraph` inlining, topological sort, ~60-100 node templates, and emitted `.vmat` uniform metadata).

## Stylistic Task Notes:
References to variables like X and Y automatically imply that these are to be exposed properties for developer tweaking.
When programming, portability and DRY are a priority.

## Post-Task Follow Ups
