using System;
using System.Collections.Generic;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>Which replacement route a material takes. <c>None</c> means no signature fired.</summary>
public enum ShaderReplacementKind
{
	None = 0,
	WaterSurface,
	Glass,
	Foliage
}

/// <summary>
/// One entry of the replacement library: the evidence that identifies a common Unity shader use case
/// and the s&amp;box shader that replaces it.
///
/// The match is a conjunction of a REQUIRED property set (the graph's own vocabulary - all must be
/// present, so a material cannot match on one coincidental name), a set of CORROBORATING property
/// names that only raise confidence, and optional trait requirements read from the same material.
/// <see cref="GraphStems"/> is a corroborator as well: a graph file name is evidence, not a gate.
/// </summary>
public sealed class ShaderReplacementRule
{
	/// <summary>Stable identifier used in reports, knobs and evidence notes (lowercase, hyphenated).</summary>
	public string Name { get; init; }

	public string DisplayName { get; init; }

	public ShaderReplacementKind Kind { get; init; }

	/// <summary>Project path of the hand-built s&amp;box shader that replaces the Unity one.</summary>
	public string ReplacementShader { get; init; }

	/// <summary>Every one of these properties must be present in the material (AND).</summary>
	public IReadOnlyList<string> RequiredProperties { get; init; } = Array.Empty<string>();

	/// <summary>
	/// Alias groups, AND across groups and OR inside one: a group matches when the material carries
	/// ANY of its spellings. WHY: the emitter a rule routes to already accepts synonyms (the water
	/// body ramp reads <c>_Shallow_Color</c> or <c>_Water_Shallow_Color</c>), so a rule written as an
	/// AND over one spelling detects fewer materials than the hand port can render.
	/// </summary>
	public IReadOnlyList<IReadOnlyList<string>> RequiredPropertyGroups { get; init; } = Array.Empty<IReadOnlyList<string>>();

	/// <summary>Optional properties; each hit raises confidence, a miss never fails the rule.</summary>
	public IReadOnlyList<string> CorroboratingProperties { get; init; } = Array.Empty<string>();

	/// <summary>Graph file names (no extension) that corroborate this rule.</summary>
	public IReadOnlyList<string> GraphStems { get; init; } = Array.Empty<string>();

	public bool RequireTranslucent { get; init; }

	/// <summary>True for routes whose discriminator is the ABSENCE of a bound colour texture (glass).</summary>
	public bool RequireNoBoundColorTexture { get; init; }

	/// <summary>
	/// Confidence floor for a rule whose gates already passed: the weakest admissible evidence. The
	/// registry default is 0.50 precisely so corroboration has to move the number - see the scale in
	/// <see cref="ShaderReplacementRegistry.Evaluate"/>.
	/// </summary>
	public double BaseConfidence { get; init; } = 0.50;

	/// <summary>Per-rule floor, raised above <see cref="ShaderReplacementRegistry.MinConfidence"/> if needed.</summary>
	public double MinConfidence { get; init; } = 0.70;
}

/// <summary>A routing decision. <see cref="None"/> (no rule) is the standard generated/plain path.</summary>
public sealed class ShaderReplacementMatch
{
	public static readonly ShaderReplacementMatch None = new( null, 0, null );

	public ShaderReplacementMatch( ShaderReplacementRule rule, double confidence, string evidence )
	{
		Rule = rule;
		Confidence = confidence;
		Evidence = evidence;
	}

	public ShaderReplacementRule Rule { get; }

	public bool IsMatch => Rule != null;

	public ShaderReplacementKind Kind => Rule?.Kind ?? ShaderReplacementKind.None;

	public string Name => Rule?.Name;

	public string ReplacementShader => Rule?.ReplacementShader;

	public double Confidence { get; }

	/// <summary>Which signals fired, e.g. <c>3 required gate(s) present, 3/10 corroborating, graph 'Foliage'</c>.</summary>
	public string Evidence { get; }
}

/// <summary>
/// Task 48.1 - the replacement library. Ordered rules decide which hand-built s&amp;box shader a
/// recognized Unity use case gets; the order IS the precedence and mirrors the pre-library behaviour
/// (water, then glass, then foliage), so introducing the library cannot silently reorder routes.
///
/// A generated <c>_sg.shader</c> binds only when <see cref="ShaderReplacementMatch.None"/> comes back;
/// that ordering lives in <see cref="UnityMaterial.ToVmat"/> and is the single routing authority the
/// Director answered YES to on 2026-12-03. Detection always runs; it is not switchable, so a route
/// change is proven by the import diff, not by an A/B toggle.
/// </summary>
public static class ShaderReplacementRegistry
{
	/// <summary>
	/// Global confidence floor. A rule still has to pass its own gates; this floor is what lets the
	/// score REJECT a gate-passing rule that has no corroborating evidence (base 0.50), so the number
	/// in the report separates a strong match from a marginal one instead of being a constant.
	/// Policy value only: no harness flag or editor control sets it yet (the shaders-on gate is
	/// produced by two builds, which is what <c>--import-shaders</c> plus HEAD-vs-working-tree runs are).
	/// </summary>
	public static double MinConfidence { get; set; } = 0.70;

	/// <summary>Share of the score earned by proportional corroborator coverage (0..1 of the list).</summary>
	public static double CorroboratorWeight { get; set; } = 0.40;

	/// <summary>Flat bonus for a graph file name that corroborates the rule.</summary>
	public static double GraphStemBonus { get; set; } = 0.10;

	/// <summary>Upper bound of the confidence scale.</summary>
	public static double MaximumConfidence { get; set; } = 1.0;

	/// <summary>
	/// Precedence order. WHY these exact property sets: they are the Foliage.shadergraph and
	/// Water.shadergraph property vocabularies as serialized into real .mat files (SyntyForest,
	/// measured 2026-12-03: 40/40 foliage and 3/3 water materials match, 0 false positives across
	/// all 217 materials), not an invented list. A user project that authors the same vocabulary
	/// matches; a project that only borrows one name does not.
	/// </summary>
	public static IReadOnlyList<ShaderReplacementRule> Rules { get; } = new[]
	{
		new ShaderReplacementRule
		{
			Name = "water-surface",
			DisplayName = "Water surface (depth-graded still water)",
			Kind = ShaderReplacementKind.WaterSurface,
			ReplacementShader = "shaders/water_surface.shader",
			RequireTranslucent = true,
			// The palette spellings this rule's own emitter accepts (UnityWater.ResolveBodyRamp,
			// UnityWater.cs:536-544): the plain names and the _Water_-prefixed aliases. Written as alias
			// groups so a project using the prefixed palette is detected instead of silently keeping the
			// generated route; all three materials here use the plain names, so this is byte-neutral.
			RequiredPropertyGroups = new[]
			{
				new[] { "_Shallow_Color", "_Water_Shallow_Color" },
				new[] { "_Deep_Color", "_Water_Deep_Color" },
				new[] { "_Very_Deep_Color", "_Water_Very_Deep_Color" }
			},
			CorroboratingProperties = new[]
			{
				"_Shore_Edge_Thickness", "_Shore_Foam_Noise_Texture", "_Shallows_Opacity",
				"_Deep_Height", "_Very_Deep_Height", "_ShorelineHeight", "_ShorelineFade",
				"_Enable_Shore_Foam"
			},
			GraphStems = new[] { "Water" }
		},
		new ShaderReplacementRule
		{
			Name = "glass",
			DisplayName = "Window glass",
			Kind = ShaderReplacementKind.Glass,
			ReplacementShader = "shaders/glass.shader",
			RequireTranslucent = true,
			RequireNoBoundColorTexture = true,
			// The rule IS its predicate: a translucent material with no colour texture bound. There is
			// no property vocabulary to corroborate, so it scores at the top of its own scale.
			BaseConfidence = 1.0,
			MinConfidence = 1.0
		},
		new ShaderReplacementRule
		{
			Name = "foliage-wind",
			DisplayName = "Breeze / foliage wind",
			Kind = ShaderReplacementKind.Foliage,
			ReplacementShader = "shaders/foliage_synty.shader",
			// WHY these three and NOT the two textures: UnityMaterial records a property only when it
			// carries a value, so an UNBOUND texture slot is invisible to the signature. In the real
			// corpus 14 of the 40 foliage materials bind no trunk texture at all (_Trunk_Texture is
			// recorded on 26/40) and one binds no leaf texture, so a texture requirement drops a third
			// of the family and silently re-routes it to the generated shader. These three names are
			// the graph's own leaf/shading vocabulary and are recorded on 40/40, with 0 of the other 177
			// materials carrying all three.
			RequiredProperties = new[] { "_Leaf_Smoothness", "_ColourNoiseScale", "_LeafBigNoiseAmount" },
			CorroboratingProperties = new[]
			{
				"_Leaf_Texture", "_Trunk_Texture", "_JitterAmount", "_Leaf_Noise_Large_Color",
				"_Leaf_Normal", "_Trunk_Normal", "_Breeze_Strength", "_Light_Wind_Strength",
				"_Strong_Wind_Strength", "_Wind_Twist_Strength", "_WindNoiseScale", "_Enable_Breeze"
			},
			GraphStems = new[] { "Foliage" }
		}
	};

	/// <summary>First rule in precedence order whose gates pass and whose confidence clears the floors.</summary>
	public static ShaderReplacementMatch Match( UnityShaderSignature signature )
	{
		if ( signature == null ) return ShaderReplacementMatch.None;

		foreach ( var rule in Rules )
		{
			if ( !Evaluate( rule, signature, out var confidence, out var evidence ) ) continue;
			if ( confidence < Math.Max( MinConfidence, rule.MinConfidence ) ) continue;
			return new ShaderReplacementMatch( rule, confidence, evidence );
		}

		return ShaderReplacementMatch.None;
	}

	/// <summary>
	/// Gate-and-score one rule. The scale is deliberately additive over evidence, so a report line
	/// carries information: <c>BaseConfidence</c> 0.50 once every gate passes, plus
	/// <see cref="CorroboratorWeight"/> scaled by the share of corroborators present, plus
	/// <see cref="GraphStemBonus"/> for a matching graph name, capped at
	/// <see cref="MaximumConfidence"/>. A gate-passing rule with no corroboration scores 0.50 and is
	/// therefore BELOW <see cref="MinConfidence"/> - the floor can reject, and two materials of the
	/// same rule can land on different numbers (7/12 corroborators 0.83 vs 12/12 1.00).
	/// </summary>
	public static bool Evaluate( ShaderReplacementRule rule, UnityShaderSignature signature, out double confidence, out string evidence )
	{
		confidence = 0;
		evidence = null;
		if ( rule == null || signature == null ) return false;
		if ( rule.RequireTranslucent && !signature.IsTranslucent ) return false;
		if ( rule.RequireNoBoundColorTexture && signature.HasBoundColorTexture ) return false;
		if ( rule.RequiredProperties.Any( property => !signature.Has( property ) ) ) return false;
		if ( rule.RequiredPropertyGroups.Any( group => !group.Any( signature.Has ) ) ) return false;

		var corroborating = rule.CorroboratingProperties.Count;
		var hits = signature.CountPresent( rule.CorroboratingProperties );
		var stemHit = rule.GraphStems.Any( stem => string.Equals( stem, signature.GraphStem, StringComparison.OrdinalIgnoreCase ) );

		confidence = rule.BaseConfidence;
		if ( corroborating > 0 ) confidence += CorroboratorWeight * hits / corroborating;
		if ( stemHit ) confidence += GraphStemBonus;
		confidence = Math.Min( MaximumConfidence, confidence );

		evidence = $"{rule.RequiredProperties.Count + rule.RequiredPropertyGroups.Count} required gate(s) present"
			+ (corroborating > 0 ? $", {hits}/{corroborating} corroborating" : ", trait predicate")
			+ (stemHit ? $", graph '{signature.GraphStem}'" : "");
		return true;
	}
}
