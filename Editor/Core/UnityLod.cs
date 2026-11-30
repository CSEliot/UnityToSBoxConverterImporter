using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>
/// Reads Unity's numeric LOD suffixes and writes s&amp;box ModelDoc LOD switch distances.
/// The source corpus has no Unity LODGroup thresholds: every distance here is a NEW mapping,
/// not a value recovered from Unity. Both knobs are exposed so a developer can tune them.
/// </summary>
public static class UnityLod
{
	static readonly Regex LevelPattern = new( @"(?i)(?:^|[_ .-])LOD(?<level>\d+)(?:$|[_ .-])", RegexOptions.Compiled );
	static readonly Regex BasePattern = new( @"(?i)_lod\d+$", RegexOptions.Compiled );

	/// <summary>NEW MAPPING: switch distance for LOD level 0 (the engine writes 0.0 for level 0).</summary>
	public static double FirstSwitchDistance { get; set; } = 0.0;

	/// <summary>
	/// NEW MAPPING: metres added per LOD level.
	/// ModelDoc's own helper uses SetSwitchThreshold( nLod * 50.0f ) (engine/Definitions/modeldoc/ModelDocApp.def),
	/// so this reproduces the engine's 0/50 step without any unit conversion.
	/// </summary>
	public static double SwitchDistanceStep { get; set; } = 50.0;

	/// <summary>
	/// NEW MAPPING: vertical camera field of view in degrees used to turn Unity's
	/// screenRelativeHeight into a distance. Unity's Camera.fieldOfView is vertical; 60 is a
	/// common authoring default, NOT recovered from the prefab.
	/// </summary>
	public static double FieldOfViewDegrees { get; set; } = 60.0;

	/// <summary>
	/// NEW MAPPING: global multiplier applied to every derived switch distance.
	/// 1.0 leaves the documented convention unchanged; tune it for scene scale.
	/// </summary>
	public static double ScreenCoverageMultiplier { get; set; } = 1.0;

	/// <summary>The numeric LOD level in a mesh name, or null when the name has no LOD suffix.</summary>
	public static int? Level( string mesh )
	{
		var match = LevelPattern.Match( mesh ?? "" );
		return match.Success && int.TryParse( match.Groups["level"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var level )
			? level : null;
	}

	/// <summary>The mesh stem before a numeric LOD suffix, shared by every level of one logical object.</summary>
	public static string Base( string mesh ) => BasePattern.Replace( mesh ?? "", "" );

	/// <summary>
	/// The switch_threshold serialized into the LODGroup for a level.
	/// This is NOT a world distance in inches or metres: ModelDoc's LOD selector treats it as
	/// the numerator of a screen-size metric - LOD k is active while
	/// switch_threshold[k] * instanceScale &lt; 50 / pixel width of a radius-0.5 sphere at the
	/// object's centre. Stock assets use 5/20/40/70, which behave like metres at 1080p and 50 deg
	/// vertical FOV, so a Unity-derived metre distance is emitted unchanged.
	/// </summary>
	public static double SwitchDistance( int level )
	{
		var safeLevel = Math.Max( 0, level );
		var first = double.IsFinite( FirstSwitchDistance ) && FirstSwitchDistance >= 0 ? FirstSwitchDistance : 0.0;
		var step = double.IsFinite( SwitchDistanceStep ) && SwitchDistanceStep > 0 ? SwitchDistanceStep : 50.0;
		var distance = first + safeLevel * step;
		return double.IsFinite( distance ) && distance >= 0 ? distance : safeLevel * 50.0;
	}

	/// <summary>
	/// NEW MAPPING: switch distance from Unity's LODGroup screenRelativeHeight and m_Size.
	/// Convention: coverage c = h / H = S / (2 d tan(fov/2)), so d = S / (2 c tan(fov/2)).
	/// H (viewport pixel height) cancels out of h/H, so no viewport knob is needed; multiplying by it
	/// inflated every distance by the pixel height. The global multiplier is applied afterwards.
	/// Coverage and size ARE recovered Unity data; FOV and multiplier are developer defaults, so the
	/// distance is a labelled NEW MAPPING, not a faithful recovery of Unity's switching behaviour.
	/// The result stays in ModelDoc threshold units (not inches): at 1080p and 50 deg FOV one unit
	/// behaves like about one metre, which is how the stock authored values are calibrated.
	/// Level 0 always switches at 0.
	/// Returns null when no LODGroup data exists, so callers fall back to SwitchDistance(level).
	/// </summary>
	public static double? SwitchDistance( int level, IReadOnlyList<double> heights, double size )
	{
		if ( heights == null || heights.Count == 0 || level <= 0 || level > heights.Count ||
			 !double.IsFinite( size ) || size <= 0 ) return null;
		var coverage = heights[level - 1];
		if ( !double.IsFinite( coverage ) || coverage <= 0 || !double.IsFinite( FieldOfViewDegrees ) ||
			 FieldOfViewDegrees <= 0 || FieldOfViewDegrees >= 180 ||
			 !double.IsFinite( ScreenCoverageMultiplier ) || ScreenCoverageMultiplier <= 0 ) return null;
		var radians = FieldOfViewDegrees * Math.PI / 180.0;
		var distance = size / (2.0 * coverage * Math.Tan( radians / 2.0 )) * ScreenCoverageMultiplier;
		return double.IsFinite( distance ) && distance > 0 ? distance : null;
	}
}
