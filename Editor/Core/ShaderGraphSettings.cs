using System;

namespace ImportUnityPackage;

/// <summary>Policy for a node the converter table does not implement.</summary>
public enum ShaderGraphUnsupportedPolicy
{
	WarnAndStub,
	WarnAndSkip,
	Fail
}

/// <summary>
/// Developer-tweakable knobs for the deterministic ShaderGraph converter. Every value is a named
/// property (task stylistic notes); no conversion constant is written inline.
/// </summary>
public static class ShaderGraphSettings
{
	// Opt-in (task 47): shader conversion is OFF by default. A run imports graph materials through the
	// hand-written material routes unless something explicitly calls Enable() (harness:
	// --import-shaders; editor: the Advanced "Import shaders" checkbox). Disable() is the explicit
	// opt-out and also the default state, so a bare run writes no generated .shader at all.
	static bool conversionEnabled = false;
	static bool replaceHandPorts = false;
	static string generatedShaderSuffix = "_sg.shader";
	static string generatedShaderFolder = "Imported/shadergraph";
	static string uniformPrefix = "g_";
	static double metresToInches = 39.3701;
	static bool flipHandedness = true;
	static string timeUniform = "g_flTime";
	static string vertexColorInput = "vMeshColor";
	static string numericFormat = "F6";
	static long maxGraphBytes = 16L * 1024 * 1024;
	static int maxNodesPerGraph = 5000;
	static int maxSubgraphDepth = 4;
	static ShaderGraphUnsupportedPolicy unsupportedPolicy = ShaderGraphUnsupportedPolicy.WarnAndStub;
	static bool groupUnsupportedLines = true;
	static bool emitCompileGate = false;
	static string defaultPrecision = "float";

	public static bool ConversionEnabled { get => conversionEnabled; set => conversionEnabled = value; }
	public static bool ReplaceHandPorts { get => replaceHandPorts; set => replaceHandPorts = value; }

	/// <summary>Opt out (also the default state): no generated shader is written and every graph
	/// material keeps its hand-written shader/vmat route. Safe to call before or between imports.</summary>
	public static void Disable()
	{
		conversionEnabled = false;
		replaceHandPorts = false;
	}

	/// <summary>Opt in to shader conversion: generate a shader per graph and bind its .vmat to it.
	/// Only an explicit user choice (harness --import-shaders, editor checkbox) should call this.</summary>
	public static void Enable()
	{
		conversionEnabled = true;
		replaceHandPorts = true;
	}
	public static string GeneratedShaderSuffix
	{
		get => generatedShaderSuffix;
		set => generatedShaderSuffix = string.IsNullOrWhiteSpace( value ) ? "_sg.shader" : value.Trim();
	}
	public static string GeneratedShaderFolder
	{
		get => generatedShaderFolder;
		set => generatedShaderFolder = string.IsNullOrWhiteSpace( value ) ? "Imported/shadergraph" : value.Trim().TrimEnd( '/' );
	}
	public static string UniformPrefix
	{
		get => uniformPrefix;
		set => uniformPrefix = string.IsNullOrWhiteSpace( value ) ? "g_" : value.Trim();
	}
	public static double MetresToInches
	{
		get => metresToInches;
		set => metresToInches = double.IsFinite( value ) && value > 0 ? value : 39.3701;
	}
	public static bool FlipHandedness { get => flipHandedness; set => flipHandedness = value; }
	public static string TimeUniform
	{
		get => timeUniform;
		set => timeUniform = string.IsNullOrWhiteSpace( value ) ? "g_flTime" : value.Trim();
	}
	public static string VertexColorInput
	{
		get => vertexColorInput;
		set => vertexColorInput = string.IsNullOrWhiteSpace( value ) ? "vMeshColor" : value.Trim();
	}
	public static string NumericFormat
	{
		get => numericFormat;
		set => numericFormat = string.IsNullOrWhiteSpace( value ) ? "F6" : value.Trim();
	}
	public static long MaxGraphBytes
	{
		get => maxGraphBytes;
		set => maxGraphBytes = value > 0 ? value : 16L * 1024 * 1024;
	}
	public static int MaxNodesPerGraph
	{
		get => maxNodesPerGraph;
		set => maxNodesPerGraph = value > 0 ? value : 5000;
	}
	public static int MaxSubgraphDepth
	{
		get => maxSubgraphDepth;
		set => maxSubgraphDepth = value > 0 ? value : 4;
	}
	public static ShaderGraphUnsupportedPolicy UnsupportedPolicy
	{
		get => unsupportedPolicy;
		set => unsupportedPolicy = value;
	}
	public static bool GroupUnsupportedLines { get => groupUnsupportedLines; set => groupUnsupportedLines = value; }
	public static bool EmitCompileGate { get => emitCompileGate; set => emitCompileGate = value; }
	public static string DefaultPrecision
	{
		get => defaultPrecision;
		set => defaultPrecision = string.IsNullOrWhiteSpace( value ) ? "float" : value.Trim();
	}
}
