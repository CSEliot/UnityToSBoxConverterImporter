# 13-status

2026-12-03, Task Worker. Closure note for this run. No code was edited and nothing was committed; this run existed to produce note 12 and this record.

## Uncommitted state a reviewer inherits

- `Editor/Core/UnityWater.cs` — modified, +19 / −5, all inside `ToWaterVolumeVmat`. Three things changed: fog colour now reads `_Deep_Color`; fog end now reads `_Very_Deep_Height`; the Underside section was removed and replaced by a comment naming the suppressed keys and why they have no consumer.
- Two sidecars refreshed from that code (untracked build output, not in git): `Assets/imported/synty/polygonnaturebiomes/pnb_meadow_forest/materials/water_lake.water.vmat` and `.../water_stream.water.vmat`. Each now carries `WaterFogColor` from the deep stop, `WaterFogDepthRange [0.000 230.315]`, `Opacity 0.941`, and no Underside or foam keys.
- Backups of the pre-refresh sidecars, with checksums: `C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/iup-483/backup/pre-refresh/` plus `SHA256SUMS.txt` beside them. Both pre-refresh files hash to `96da9083740a4ca46b7128fb73cc78ff09f18192bd17177b7b0080088d550524`, i.e. the two sidecars were byte-identical before the change, so a diff of the pair is also a diff of old against new.
- Capture under measurement: `Documentation/Unity-To-SBox-Automated/captures/a48.3-water-after/shot-02-camera-2-after.png`.
- Measurement script used for the numbers in note 12: `.../scratch/iup-483/measure_pond.py` (region mask over the pond, luma = Rec.709, p10/p50/p90 against the Unity reference constants in the script header).

## Gate position

The task gate asks for a camera-2 capture measured against the Unity reference band. After the change the pond sits at luma 165.3 against a reference of 100.0 with p10–p90 81.9–125.0, so it is still outside the band and the gate is **not** met. `DONE?` stays `NO!`; note 12 ends in a decision request, not a completion claim.

## What a reviewer must look at

1. The `UnityWater.cs` diff itself: that both derived values really are `_Deep_Color` and `_Very_Deep_Height`, and that the suppression comment names a consumer that does not exist rather than merely asserting it.
2. The two sidecars: keys present, keys absent. In particular no `Underside*`, no foam, `Opacity` still 0.941, and no tuned constant smuggled in (the only inputs are `WaterFogColorScale 1.0` and `UnitsPerMetre 39.3701`).
3. The capture beside the Unity reference band, and the numbers in note 12 section 4. They should agree with `measure_pond.py` output, not with a recollection.
4. Whether note 12's three options are stated as a trade-off. They are deliberately not ranked; if the reviewer thinks one should be picked, that is a Director call, not a worker one.
5. The rest of the dirty tree. `Assets/shaders/foliage_synty.shader`, `Editor/Core/UnityMaterial.cs` and `Documentation/Unity-To-SBox-Automated/harness/Program.cs` are modified by sibling work; confirm none of those edits sit on the water path before attributing them here.
