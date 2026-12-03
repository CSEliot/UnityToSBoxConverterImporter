using System;
using System.Collections.Generic;
using System.Linq;

namespace ImportUnityPackage;

/// <summary>
/// Task 48.1 - the bridge between a material and <see cref="ShaderReplacementRegistry"/>.
///
/// <see cref="Route"/> is the ONLY way the importer decides whether a material belongs to a
/// recognized Unity use case: the plane's <c>.vmat</c>, the <c>.water.vmat</c> volume asset and the
/// <c>WaterBody</c> component all ask this method, so they agree by construction instead of each
/// re-testing a graph's file name.
///
/// WHY no per-material cache: <see cref="UnityMaterial"/> fills its property maps while it is being
/// configured, so a verdict computed early could freeze a half-read material. The signature is a set
/// union over the already-parsed maps, and evaluation is a handful of membership tests, so recomputing
/// is cheaper than reasoning about when it is safe not to.
/// </summary>
public static class UnityShaderHeuristic
{
	/// <summary>The routing decision for one material; <see cref="ShaderReplacementMatch.None"/> when nothing fires.</summary>
	public static ShaderReplacementMatch Route( UnityMaterial material )
	{
		if ( material == null ) return ShaderReplacementMatch.None;
		return ShaderReplacementRegistry.Match( UnityShaderSignature.Of( material ) );
	}

	public static bool IsFoliage( UnityMaterial material ) => Route( material ).Kind == ShaderReplacementKind.Foliage;

	public static bool IsWaterSurface( UnityMaterial material ) => Route( material ).Kind == ShaderReplacementKind.WaterSurface;

	/// <summary>
	/// Grouped report lines, one per rule that fired plus one for the unmatched remainder, so a
	/// 245-asset import (217 .mat + 28 .terrainlayer) stays readable and every count is attributable.
	/// Each rule line carries the confidence RANGE and names the weakest and strongest material, so the
	/// score reads as a measurement (two materials of one rule can differ) instead of a constant.
	/// The remainder is split by source kind: a terrain layer is a material asset here but not a .mat,
	/// and a bare total invites exactly that misreading.
	/// </summary>
	public static IEnumerable<string> Summarise( IEnumerable<(string Path, UnityMaterial Material)> materials )
	{
		var entries = (materials ?? Enumerable.Empty<(string, UnityMaterial)>()).ToList();
		if ( entries.Count == 0 ) yield break;

		var decided = entries.Select( e => (e.Path, e.Material, Route: Route( e.Material )) ).ToList();
		var unmatched = decided.Where( d => !d.Route.IsMatch ).ToList();

		foreach ( var rule in ShaderReplacementRegistry.Rules )
		{
			var hits = decided.Where( d => string.Equals( d.Route.Name, rule.Name, StringComparison.Ordinal ) )
				.OrderBy( d => d.Route.Confidence ).ThenBy( d => d.Path, StringComparer.Ordinal ).ToList();
			if ( hits.Count == 0 ) continue;
			var weakest = hits[0];
			var strongest = hits[^1];
			var samples = string.Join( ", ", hits.Select( h => h.Path ).OrderBy( p => p, StringComparer.Ordinal ).Take( 3 ) );
			var spread = weakest.Route.Confidence == strongest.Route.Confidence
				? $"confidence {weakest.Route.Confidence:F2}"
				: $"confidence {weakest.Route.Confidence:F2}-{strongest.Route.Confidence:F2} (weakest '{weakest.Path}' {weakest.Route.Evidence}; strongest '{strongest.Path}' {strongest.Route.Evidence})";
			yield return $"shader-heuristic: {rule.Name} ({rule.DisplayName}) x{hits.Count} -> {rule.ReplacementShader}; {spread}; samples: {samples}{(hits.Count > 3 ? ", ..." : "")}";
		}

		if ( unmatched.Count > 0 )
		{
			var terrain = unmatched.Count( u => u.Material != null && u.Material.IsTerrainLayer );
			var samples = string.Join( ", ", unmatched.Select( u => u.Path ).OrderBy( p => p, StringComparer.Ordinal ).Take( 3 ) );
			yield return $"shader-heuristic: no replacement signature for {unmatched.Count} material asset(s) ({unmatched.Count - terrain} .mat + {terrain} terrain layer(s)); they keep the generated or plain shader route. Samples: {samples}{(unmatched.Count > 3 ? ", ..." : "")}";
		}
	}

	/// <summary>Rule name -> material count, plus <c>unmatched</c>, for the JSON report.</summary>
	public static Dictionary<string, int> Counts( IEnumerable<(string Path, UnityMaterial Material)> materials )
	{
		var counts = new Dictionary<string, int>( StringComparer.Ordinal );
		foreach ( var (_, material) in materials ?? Enumerable.Empty<(string, UnityMaterial)>() )
		{
			var name = Route( material ).Name ?? "unmatched";
			counts[name] = counts.GetValueOrDefault( name ) + 1;
		}

		return counts;
	}
}
