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
	// v1.0 default (Task 46): generated graph shaders are produced for every graph the import uses and
	// their .vmat is pointed at them. Both knobs are independently settable, and ShaderGraphSettings
	// .Disable() is the one-call way back to the pre-v1.0 hand-port route (harness: --no-shadergraph).
	static bool conversionEnabled = true;
	static bool replaceHandPorts = true;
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

	/// <summary>Restore the pre-v1.0 route in one call: no generated shader is written and every graph
	/// material keeps its hand-written shader/vmat route. Safe to call before or between imports.</summary>
	public static void Disable()
	{
		conversionEnabled = false;
		replaceHandPorts = false;
	}

	/// <summary>Re-enable the v1.0 default: generate a shader per graph and bind generated .vmat files to it.</summary>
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
