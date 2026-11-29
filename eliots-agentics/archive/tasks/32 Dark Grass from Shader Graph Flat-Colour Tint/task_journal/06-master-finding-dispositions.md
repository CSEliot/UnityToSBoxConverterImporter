# Master dispositions on the 2026-11-27 05:52 critic verdict (changes required)

Parent-verified before answering. Full pinned code replacement: C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task32-fix.md

1. [High] flatTintAllowed precedence, colorProperty == null gap - ACCEPTED. Verified at primary source: `C:/cseliot/1-Development/1-SBox/1-Engine-Builds/Dev/sbox-public/game/core/materials/default/default_color.tga` is a 1x1 24-bit TGA whose single pixel is 187/187/187 (light grey, NOT white). So a dark flat-colour tint over that fallback darkens the material, not reproduces a flat colour. With `UrpShaderGraphFlatColourTint` at default false, `colorProperty == null` still made `flatTintAllowed` true, so the OFF-by-default claim was false. Fix: remove the property and the guard entirely; suppression becomes unconditional.

2. [High] 18-file blast radius / 13 tree-LOD-card vmats - REJECTED as a required Director decision, ACCEPTED as a recorded effect. The 13 files carry the SAME confirmed defect (verbatim `_Leaf_Base_Color` tint over an already-coloured albedo). Task 34 has not started and has no baseline; the project rule "Re-baseline a task after its dependencies land" applies. Recorded in task 34's Notes. No scope expansion needing a Director decision.

3. [Medium] flat-versus-textured fidelity gap - ACCEPTED. Disclosed in Editor/Core/UnityMaterial.cs comment, in task 32's Post-Task Follow Ups, and in the closing Open: check line, which must name BOTH the dark-grass symptom and the known appearance difference. No rendered frame exists under the Director's 05:54 order; the gap stays open.

4. [Medium] `(Pipeline == Urp || IsShaderGraph)` widening - ACCEPTED IN SUBSTANCE, resolved by removal. That expression disappears with the property. Suppression stays inside the PRE-EXISTING `if ( IsShaderGraph )` block, which is a correction to existing behaviour, not a new widening. No Director decision owed after the expression is gone.

5. [Medium] `UrpShaderGraphFlatColourTint` not genuinely developer-tweakable - ACCEPTED. The property is removed, so the false claim disappears; suppression is unconditional and documented as such.

GATES under the Director's 2026-11-27 05:54 order: 3-second dotnet build compile gate only (a BUILD gate, not importer CLI), plus static source/generated-file greps. NO harness import runs, byte-identity diffs, verify_output.py, fresh import-report evidence, or Assets/imported regeneration. The Director does all testing.
