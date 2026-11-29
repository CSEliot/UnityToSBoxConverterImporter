# Pre-fix failing assertions (parent-run 2026-11-27 05:19)

## A1 - no shader exists (FAILS as required)
Command: search for Assets/shaders/ and foliage.shader under C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2
Result: no Assets/shaders/ directory, no foliage.shader, no foliage.shader_c, no foliage.vmat. The deliverable is absent, so the task's assertion 1 FAILS as required.

## A2 - shader compiler is present (context)
- C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/bin/managed/ShaderCompiler.exe (with .dll, .deps.json, .runtimeconfig.json)
- D:/SteamLibrary/steamapps/common/sbox/bin/managed/ShaderCompiler.exe
The offline gate must copy the .shader UNDER the game root; a shader outside it is silently skipped (3-Documentation/3-Research/shader-authoring-in-sbox.md section 6).

## A3 - Unity Foliage graph behaviour (context, verified by grep)
C:/cseliot/1-Development/4-Unity/2-Projects/SyntyForest/Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph contains "Vertex Color" nodes, "Simple Noise", "Time", "Position", "Color Noise Large Freq", "Leaf Noise Color", "Enable Emission", "Enable Strong Wind", "Light Wind Use Leaf Fade", "SurfaceDescription.BaseColor", "Sample Texture 2D", "Multiply", "UV". It is concatenated JSON objects (json.load fails with "Extra data" at line 6860); decode each object separately. 25 .shadergraph files exist in the Unity project.

## Not yet run (worker must run before claiming done)
- Good-copy ShaderCompiler run with full stdout and .shader_c.
- Broken-copy negative control with an error[E...] line and source line number.
- .vmat shader line grep and editor-settings exposure check.
- Grep proving no Assets/imported/ file was modified.
