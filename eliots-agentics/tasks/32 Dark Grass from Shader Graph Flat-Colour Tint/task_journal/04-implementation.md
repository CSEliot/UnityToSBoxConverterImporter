# Implementation (worker, 2026-11-27)

## Stage 1 - which Unity value feeds the Branch (settled before editing)

Graph evidence (already on disk in `03-failing-assertions-rerun.md`): `BlockNode SurfaceDescription.BaseColor`
<- Redirect <- `BranchNode(0fa1c221)`; its True arm comes from `BranchNode(f4d5735b)`, whose Predicate
socket is wired directly to `PropertyNode(Leaf Flat Color)`. That property object is
`UnityEditor.ShaderGraph.Internal.BooleanShaderProperty`, reference `_Leaf_Flat_Color`, default
`false`. The material field feeding it is `Grass_Med_Mat_01.mat:182 _Leaf_Flat_Color: 1` (and the same
in the other Foliage materials).

The graph contains ZERO occurrences of `_LEAFFLATCOLOURSWITCH_ON`, `_LEAF_FLAT_COLOR_ON` or
`FlatColourSwitch`. The `_LEAFFLATCOLOURSWITCH_ON` string appears only in the `.mat` keyword lists,
where all 17 materials with `_Leaf_Flat_Color: 1` place it in `m_InvalidKeywords` (explicitly OFF).
It is a stale keyword from an older graph version and CANNOT be the predicate of the current graph's
Branch. **Finding: the float `_Leaf_Flat_Color` is the real input. Unity's flat-colour arm IS active;
the defect is purely multiply-versus-replace, not a disabled keyword.** This disconfirms the
"keyword OFF means the tint is harmless" reading of the earlier evidence and is reported, not hidden.

## Fix (Editor/Core/UnityMaterial.cs only)

A faithful "flat colour replaces albedo" emulation in s&box would need a synthetic white albedo
plus the flat colour as `g_vColorTint`; the white albedo is NOT recoverable from Unity. Per the
brief, that is labelled **NEW MAPPING, developer-tweakable, OFF by default, reported to the Master
for Director authorization instead of shipped**.

What IS recoverable is the source albedo texture and the neutral tint already used by the code.
The shipped minimal fix suppresses the bad multiply: `g_vColorTint` stays `[1 1 1 1]` while
`TextureColor` remains the source's already-coloured grass albedo, so the grass is no longer
double-darkened.

- Added developer-tweakable `public bool UrpShaderGraphFlatColourTint { get; set; } = false;`.
  Turning it on restores the legacy flat-colour copy (the opt-in is the NEW MAPPING; off by default).
- In `ToVmat`, inside the existing `if ( IsShaderGraph )` block, the leaf/trunk flat-colour tint is
  allowed only when there is no resolved albedo to multiply, or when that developer opt-in is on.
  The rule is scoped with `( Pipeline == UnityPipeline.Urp || IsShaderGraph )`: Shader Graph
  materials are `Unknown` by design, so a strict Urp-only gate would make the correction unreachable;
  this is the same exception the graph's AlphaTest/emission rules already use. No non-Shader-Graph
  material is touched.
- `UnityImport.cs` unchanged; no member was deleted or renamed (grep for the new property found
  only its declaration and its one call site).

Exact `git diff -- Editor/Core/UnityMaterial.cs`:

```diff
@@ -103,6 +103,17 @@ public sealed class UnityMaterial
 	public double UrpParallaxScale { get; set; } = 1;
 	public bool UrpParallaxInvert { get; set; } = false;
 
+	/// <summary>
+	/// NEW MAPPING (URP Shader Graph foliage): copy a graph flat-colour property into g_vColorTint.
+	/// Developer opt-in, OFF by default. Foliage.shadergraph feeds SurfaceDescription.BaseColor from a
+	/// Branch whose predicate is the _Leaf_Flat_Color Boolean property (a material m_Floats value):
+	/// TRUE uses the flat colour INSTEAD of albedo, FALSE samples the albedo texture. s&box's
+	/// g_vColorTint MULTIPLIES TextureColor, so copying the flat colour over an already-coloured
+	/// albedo double-darkens foliage. Suppression uses only source-recoverable values; a faithful
+	/// "replace albedo" emulation would need a synthetic white albedo, which is not recovered data.
+	/// </summary>
+	public bool UrpShaderGraphFlatColourTint { get; set; } = false;
+
@@ -402,13 +413,22 @@
 	if ( Colors.TryGetValue( "_BaseColor", out var baseColor ) || colorProperty == "_Diffuse" && Colors.TryGetValue( "_MainColor", out baseColor ) || Colors.TryGetValue( "_Color", out baseColor ) ) tint = baseColor;
 	if ( IsShaderGraph )
 	{
-		if ( (colorProperty == "_Leaf_Texture" || colorProperty == null) && (Number( "_Leaf_Flat_Color", 0 ) == 1 || Number( "_LeafFlatColourSwitch", 0 ) == 1)
+		// M1 (confirmed by the Foliage.shadergraph Branch walk): the flat colour REPLACES albedo
+		// in Unity, while g_vColorTint MULTIPLIES TextureColor in s&box. Do not copy a flat colour
+		// onto an already-coloured albedo. The opt-in is the only way to restore the legacy copy,
+		// and it is scoped to the URP graph path: Shader Graph materials are Pipeline == Unknown
+		// by design, so `(Pipeline == UnityPipeline.Urp || IsShaderGraph)` is the same exception
+		// other graph rules use. Non-Shader-Graph output is untouched.
+		var flatTintAllowed = colorProperty == null || ( Pipeline == UnityPipeline.Urp || IsShaderGraph )
+			&& UrpShaderGraphFlatColourTint;
+		if ( (colorProperty == "_Leaf_Texture" || colorProperty == null) && flatTintAllowed
 			&& (Number( "_Leaf_Flat_Color", 0 ) == 1 || Number( "_LeafFlatColourSwitch", 0 ) == 1)
 			&& (Colors.TryGetValue( "_Leaf_Base_Color", out var leafColor ) || Colors.TryGetValue( "_LeafBaseColour", out leafColor ))
 			&& leafColor.Take( 3 ).Any( v => v > 0 ) )
 			tint = new[] { leafColor[0], leafColor[1], leafColor[2], 1.0 };
 		else if ( colorProperty == "_Trunk_Texture" && (Number( "_Trunk_Flat_Color_Switch", 0 ) == 1 || Number( "_TrunkFlatColourSwitch", 0 ) == 1)
 			&& (Colors.TryGetValue( "_Trunk_Base_Color", out var trunkColor ) || Colors.TryGetValue( "_TrunkBaseColour", out trunkColor ))
-			&& trunkColor.Take( 3 ).Any( v => v > 0 ) )
+			&& trunkColor.Take( 3 ).Any( v => v > 0 ) && flatTintAllowed )
 			tint = new[] { trunkColor[0], trunkColor[1], trunkColor[2], 1.0 };
```

Format checks after the edit: `UnityMaterial.cs` no BOM, LF 592 / CRLF 0; `UnityImport.cs` no BOM,
LF 1159 / CRLF 0; the four CRLF Core files unchanged (CRLF counts 217 / 202 / 2029 / 1149).
