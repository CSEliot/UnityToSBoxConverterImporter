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
	/// NEW MAPPING: metres added per LOD level (converted to s&box world units below).
	/// 50 is the engine's own default in CModelDoc::AddRenderMeshFile
	/// (engine/Definitions/modeldoc/ModelDocApp.def, SetSwitchThreshold( nLod * 50.0f )).
	/// </summary>
	public static double SwitchDistanceStep { get; set; } = 50.0;

	/// <summary>
	/// UNIT CONVERSION, not a look choice: s&box world units are inches (1 unit = 1 inch) while
	/// Unity LODGroup m_Size and the screen-coverage distance derived from it are in METRES.
	/// Emitting the metre value straight into switch_threshold made every LOD switch 39.37x too
	/// close, which is the reported "LODs are too close together / popping without walking far"
	/// symptom. Both the LODGroup-derived and the legacy step distances are converted here.
	/// </summary>
	public static double WorldUnitsPerMetre { get; set; } = 39.3701;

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

	/// <summary>The switch_threshold serialized into the LODGroup for a level, in world units.</summary>
	public static double SwitchDistance( int level ) => (FirstSwitchDistance + level * SwitchDistanceStep) * WorldUnitsPerMetre;

	/// <summary>
	/// NEW MAPPING: switch distance from Unity's LODGroup screenRelativeHeight and m_Size.
	/// Convention: coverage c = h / H = S / (2 d tan(fov/2)), so d = S / (2 c tan(fov/2)).
	/// H (viewport pixel height) cancels out of h/H, so no viewport knob is needed; multiplying by it
	/// inflated every distance by the pixel height. The global multiplier is applied afterwards.
	/// Coverage and size ARE recovered Unity data; FOV and multiplier are developer defaults, so the
	/// distance is a labelled NEW MAPPING, not a faithful recovery of Unity's switching behaviour.
	/// The result is in METRES and is converted to s&box world units via WorldUnitsPerMetre.
	/// Level 0 always switches at 0.
	/// Returns null when no LODGroup data exists, so callers keep the 0/50-step behaviour.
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
		var distance = size / (2.0 * coverage * Math.Tan( radians / 2.0 )) * ScreenCoverageMultiplier * WorldUnitsPerMetre;
		return double.IsFinite( distance ) && distance > 0 ? distance : null;
	}
}
