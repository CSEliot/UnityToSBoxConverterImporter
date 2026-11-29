# Fix round after 2026-11-27 05:52 critic verdict (worker, 2026-11-27 06:0x)

Pinned scope: C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/urp-symptoms/task32-fix.md and task_journal/06-master-finding-dispositions.md (both read-only). Director 05:54 order: no importer CLI testing; compile gate and static greps only. No other file was edited.

## Edit 1 - deleted the property block

Removed the whole `UrpShaderGraphFlatColourTint` XML-summary + declaration block (including its trailing blank line) from `Editor/Core/UnityMaterial.cs`, leaving the next `/// <summary>` (URP/Lit emission) untouched. Grep after the edit: no occurrence of `UrpShaderGraphFlatColourTint` or `flatTintAllowed` anywhere in `Editor/Core/`.

## Edit 2 - replaced the whole `if ( IsShaderGraph )` body

The leaf/trunk flat-colour branches were removed entirely. The block now keeps only the pre-existing `_Tint` fallback and carries the pinned comment: flat colour REPLACES albedo in Unity while `g_vColorTint` MULTIPLIES `TextureColor`; the no-albedo fallback `default_color.tga` is 1x1 187/187/187 grey, so that path darkens too; suppression is unconditional; a faithful flat-colour look needs a neutral albedo that is not recovered Unity data; KNOWN LIMITATION - Unity's noise-modulated flat colour is not reproduced, s&box shows the textured albedo with a white tint, recorded in task.md.

Exact diff vs HEAD (`git diff -- Editor/Core/UnityMaterial.cs`): one hunk at line 402:
```
-			if ( (colorProperty == "_Leaf_Texture" || colorProperty == null) && (Number( "_Leaf_Flat_Color", 0 ) == 1 || Number( "_LeafFlatColourSwitch", 0 ) == 1)
-				&& (Colors.TryGetValue( "_Leaf_Base_Color", out var leafColor ) || Colors.TryGetValue( "_LeafBaseColour", out leafColor ))
-				&& leafColor.Take( 3 ).Any( v => v > 0 ) )
-				tint = new[] { leafColor[0], leafColor[1], leafColor[2], 1.0 };
-			else if ( colorProperty == "_Trunk_Texture" && (Number( "_Trunk_Flat_Color_Switch", 0 ) == 1 || Number( "_TrunkFlatColourSwitch", 0 ) == 1)
-				&& (Colors.TryGetValue( "_Trunk_Base_Color", out var trunkColor ) || Colors.TryGetValue( "_TrunkBaseColour", out trunkColor ))
-				&& trunkColor.Take( 3 ).Any( v => v > 0 ) )
-				tint = new[] { trunkColor[0], trunkColor[1], trunkColor[2], 1.0 };
-			else if ( tint.Take( 3 ).All( v => Math.Abs( v - 1.0 ) < 1e-6 )
+			// M1 (confirmed by the Foliage.shadergraph Branch walk): the flat colour REPLACES
+			// albedo in Unity, while g_vColorTint MULTIPLIES TextureColor in s&box. Copying
+			// _Leaf_Base_Color / _Trunk_Base_Color as a tint over an already-coloured albedo
+			// double-darkens foliage. The no-albedo fallback is materials/default/default_color.tga,
+			// a 1x1 24-bit TGA whose single pixel is 187/187/187 (light grey, not white), so the
+			// same tint darkens that path too. Suppression is unconditional; a faithful flat-colour
+			// look would need a neutral albedo, which is not recovered Unity data. KNOWN LIMITATION:
+			// Unity's noise-modulated flat colour is not reproduced here - s&box shows the textured
+			// albedo with a white tint. That appearance difference is recorded in task.md.
+			if ( tint.Take( 3 ).All( v => Math.Abs( v - 1.0 ) < 1e-6 )
```
Net effect against HEAD is the removal of the two dark-tint branches; the developer property never existed at HEAD, so it does not appear in this diff.

## Compile gate (allowed)

Command: `DOTNET_PROCESSOR_COUNT=1 dotnet build Documentation/Unity-To-SBox-Automated/harness/harness.csproj -c Release --no-restore --no-incremental -p:UseSharedCompilation=false "-p:IUP_ROOT=C:/cseliot/1-Development/1-SBox/2-Projects/unityimporterplus_branch_2"`
Output: `Build succeeded.` / `0 Warning(s)` / `0 Error(s)` / `Time Elapsed 00:00:04.72`.
Format: `UnityMaterial.cs` no BOM, LF 573 / CRLF 0. No other Core file touched.

## Static greps (allowed)

Existing generated grass `.vmat` files in `Assets/imported` (regenerated in the earlier round, unchanged by this static-only round):
```
grass_mid_01.vmat:22: g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"
grass_mid_01.vmat:23: TextureColor "imported/.../textures/plants/grass_mid_01.tga"
grass_01.vmat:22:     g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"
grass_01.vmat:23:     TextureColor "imported/.../textures/plants/grass_01.tga"
grass_tall_mat_02.vmat:22: g_vColorTint "[1.000000 1.000000 1.000000 1.000000]"
grass_tall_mat_02.vmat:23: TextureColor "imported/.../textures/plants/grass_01.tga"
```
`grep -rl -e 'g_vColorTint "\[0.124550' -e 'g_vColorTint "\[0.125490' Assets/imported --include='*.vmat'` returned no files: no dark tint remains in the live generated artifacts. Per the 05:54 order no importer CLI run, byte-identity diff, verify_output.py, fresh report or Assets/imported regeneration was performed this round; the Director does all visual testing.

## Findings recorded

The 13 tree/LOD-card `.vmat` files carry the same confirmed defect; the Master recorded that effect in task 34's Notes and rejected it as a scope expansion. The flat-versus-textured appearance difference stays open; the closing Open: check must name both the dark-grass symptom and that known difference.
