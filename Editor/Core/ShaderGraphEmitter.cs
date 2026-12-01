using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ImportUnityPackage;

/// <summary>Rendered S2a shader text plus the material block statements that produced it.</summary>
public sealed record EmittedShader( string Text, IReadOnlyList<string> Assignments );

/// <summary>Common HLSL helper bodies, emitted into COMMON only when a node asks for them.</summary>
public static class ShaderGraphCommonFunctions
{
	public const string SimpleNoise2D = """
		float SgHash21( float2 v )
		{
			return frac( sin( dot( v, float2( 12.9898, 78.233 ) ) ) * 43758.5453 );
		}

		float SgValueNoise( float2 p )
		{
			float2 i = floor( p );
			float2 f = frac( p );
			f = f * f * ( 3.0 - 2.0 * f );
			float r0 = SgHash21( i + float2( 0.0, 0.0 ) );
			float r1 = SgHash21( i + float2( 1.0, 0.0 ) );
			float r2 = SgHash21( i + float2( 0.0, 1.0 ) );
			float r3 = SgHash21( i + float2( 1.0, 1.0 ) );
			return lerp( lerp( r0, r1, f.x ), lerp( r2, r3, f.x ), f.y );
		}

		float SimpleNoise2D( float2 uv, float scale )
		{
			float flOut = 0.0;
			flOut += SgValueNoise( uv * ( scale / 1.0 ) ) * 0.125;
			flOut += SgValueNoise( uv * ( scale / 2.0 ) ) * 0.250;
			flOut += SgValueNoise( uv * ( scale / 4.0 ) ) * 0.500;
			return flOut;
		}
		""";

	public static string Body( string name ) =>
		string.Equals( name, "SimpleNoise2D", StringComparison.Ordinal ) ? SimpleNoise2D : string.Empty;
}

/// <summary>
/// Deterministic PS-plus-VS VFX shader emitter. S1 text is byte-compatible; S2b adds typed block
/// targets, on-demand COMMON helpers and the optional vertex-colour interpolant pair.
/// </summary>
public static class ShaderGraphEmitter
{
	public static EmittedShader Emit( string sourceName, int objectCount, int propertyCount,
		GraphModel model, ShaderGraphEmitContext context, ShaderGraphManifest manifest,
		ICollection<ShaderGraphDiagnostic> diagnostics, bool unlit = false )
	{
		// Canonical order: opacity must exist before the alpha-test clip reads it, and the clip is last.
		var ordered = new List<(int Order, string Text)>();
		var hasBaseColor = false;
		foreach ( var block in model.ActiveBlocks )
		{
			var descriptor = block.Descriptor ?? string.Empty;
			if ( descriptor.StartsWith( "VertexDescription.", StringComparison.Ordinal ) )
			{
				diagnostics.Add( new( "sg-unsupported-block", block.Id, block.Type,
					$"Vertex descriptor '{descriptor}' is not supported at S2a; MainVs is a passthrough." ) );
				continue;
			}
			if ( string.Equals( descriptor, "SurfaceDescription.Specular", StringComparison.Ordinal ) )
			{
				diagnostics.Add( new( "sg-unsupported-block", block.Id, block.Type,
					$"Block '{descriptor}' is not supported at S2a." ) );
				continue;
			}
			var value = context.Input( block, 0 ); // one input slot on every active block
			switch ( descriptor )
			{
				case "SurfaceDescription.BaseColor":
					ordered.Add( ( 0, $"m.Albedo = {context.AsFloat3( value )};" ) );
					hasBaseColor = true;
					break;
				case "SurfaceDescription.NormalTS":
					// Material::Init(i) already carries the geometric tangent-space normal; a zero normal would
					// flatten lighting on every block whose normal input is unconnected.
					if ( !context.HasInputEdge( block, 0 ) || IsZeroFloat3( value ) )
					{
						diagnostics.Add( new( "sg-unsupported-block", block.Id, block.Type,
							"Normal block has no connected normal input; Material::Init's geometric normal is kept instead of a zero normal." ) );
						break;
					}
					ordered.Add( ( 1, $"m.Normal = {context.AsFloat3( value )};" ) );
					break;
				case "SurfaceDescription.Metallic":
					ordered.Add( ( 2, $"m.Metalness = {context.AsScalar( value )};" ) );
					break;
				case "SurfaceDescription.Smoothness":
					ordered.Add( ( 3, $"m.Roughness = 1.0 - {context.AsScalar( value )};" ) );
					break;
				case "SurfaceDescription.Occlusion":
					ordered.Add( ( 4, $"m.AmbientOcclusion = {context.AsScalar( value )};" ) );
					break;
				case "SurfaceDescription.Emission":
					ordered.Add( ( 5, $"m.Emission = {context.AsFloat3( value )};" ) );
					break;
				case "SurfaceDescription.Alpha":
					ordered.Add( ( 6, $"m.Opacity = {context.AsScalar( value )};" ) );
					break;
				case "SurfaceDescription.AlphaClipThreshold":
					// A clip is a per-material feature, not a constant: a decal without alpha clipping must keep
					// its full alpha instead of being cut at the block's 0.5 default.
					ordered.Add( ( 7, $"#if S_ALPHA_TEST\n		clip( m.Opacity - {context.AsScalar( value )} );\n		#endif" ) );
					break;
				default:
					diagnostics.Add( new( "sg-unsupported-block", block.Id, block.Type,
						$"Block '{descriptor}' is not supported at S2a." ) );
					break;
			}
		}
		if ( !hasBaseColor )
		{
			diagnostics.Add( new( "sg-unsupported-block", string.Empty, "BlockNode",
				"No active SurfaceDescription.BaseColor block was found." ) );
			ordered.Add( ( 0, "m.Albedo = float3( 0.000000, 0.000000, 0.000000 );" ) );
		}
		// A clip with nothing driving opacity would compare against Material::Init's 1.0 and always pass.
		if ( !ordered.Any( entry => entry.Order == 6 ) && ordered.Any( entry => entry.Order == 7 ) )
		{
			diagnostics.Add( new( "sg-unsupported-block", string.Empty, "BlockNode",
				"AlphaClipThreshold has no connected Alpha block; the clip statement was not emitted." ) );
			ordered.RemoveAll( entry => entry.Order == 7 );
		}
		var assignments = ordered.OrderBy( entry => entry.Order ).Select( entry => entry.Text ).ToArray();

		var shader = new StringBuilder();
		shader.Append( "// THIS FILE IS AUTO-GENERATED by unityimporterplus ShaderGraph converter (S2a).\n" );
		shader.Append( "// Source: " ).Append( sourceName ).Append( "; objects: " ).Append( objectCount )
			.Append( "; nodes emitted: " ).Append( context.TempCount )
			.Append( "; properties: " ).Append( propertyCount ).Append( ".\n\n" );
		shader.Append( "HEADER\n{\n	Description = \"Generated from " ).Append( sourceName ).Append( "\";\n}\n\n" );
		shader.Append( "FEATURES\n{\n	#include \"common/features.hlsl\"\n" );
		// vr_common_features.fxc already declares F_RENDER_BACKFACES; these two are the surface features
		// sbox_pixel.fxc consumes (S_TRANSLUCENT -> blend + no depth write, S_ALPHA_TEST -> A2C + clip).
		shader.Append( "	Feature( F_ALPHA_TEST, 0..1, \"Rendering\" );\n" );
		shader.Append( "	Feature( F_TRANSLUCENT, 0..1, \"Rendering\" );\n" );
		shader.Append( "}\n\n" );
		shader.Append( "MODES\n{\n\tForward();\n\tDepth();\n}\n\n" );
		shader.Append( "COMMON\n{\n	#include \"common/shared.hlsl\"\n" );
		foreach ( var function in context.UsedCommonFunctions.OrderBy( name => name, StringComparer.Ordinal ) )
		{
			var body = ShaderGraphCommonFunctions.Body( function );
			if ( body.Length == 0 ) continue;
			foreach ( var line in body.Replace( "\r\n", "\n" ).Split( '\n' ) )
				shader.Append( line.Length == 0 ? "\n" : "	" + line + "\n" );
		}
		shader.Append( "}\n\n" );
		shader.Append( "struct VertexInput\n{\n	#include \"common/vertexinput.hlsl\"\n" );
		if ( context.UsesVertexColor ) shader.Append( "	float4 vColor : COLOR0 < Semantic( Color ); >;\n" );
		shader.Append( "};\n\n" );
		shader.Append( "struct PixelInput\n{\n	#include \"common/pixelinput.hlsl\"\n" );
		if ( context.UsesVertexColor ) shader.Append( "	float4 " ).Append( ShaderGraphSettings.VertexColorInput ).Append( " : TEXCOORD8;\n" );
		shader.Append( "};\n\n" );
		shader.Append( "VS\n{\n	#include \"common/vertex.hlsl\"\n\n" );
		shader.Append( "	PixelInput MainVs( VertexInput i )\n	{\n" );
		shader.Append( "		PixelInput o = ProcessVertex( i );\n" );
		if ( context.UsesVertexColor )
			shader.Append( "		o." ).Append( ShaderGraphSettings.VertexColorInput )
				.Append( " = float4( SrgbGammaToLinear( i.vColor.rgb ), i.vColor.a );\n" );
		shader.Append( "		return FinalizeVertex( o );\n	}\n}\n\n" );
		shader.Append( "PS\n{\n" );
		// Declared before the include so sbox_pixel.fxc resolves S_TRANSLUCENT / S_ALPHA_TEST.
		shader.Append( "	StaticCombo( S_ALPHA_TEST, F_ALPHA_TEST, Sys( ALL ) );\n" );
		shader.Append( "	StaticCombo( S_TRANSLUCENT, F_TRANSLUCENT, Sys( ALL ) );\n" );
		shader.Append( "	StaticCombo( S_ADDITIVE_BLEND, F_ADDITIVE_BLEND, Sys( ALL ) );\n\n" );
		shader.Append( "	#include \"common/pixel.hlsl\"\n\n" );
		shader.Append( "	RenderState( CullMode, F_RENDER_BACKFACES ? NONE : DEFAULT );\n\n" );
		foreach ( var declaration in manifest.Declarations ) shader.Append( '\t' ).Append( declaration ).Append( '\n' );
		shader.Append( "\n\tfloat4 MainPs( PixelInput i ) : SV_Target0\n\t{\n" );
		shader.Append( "\t\tMaterial m = Material::Init( i );\n\n" );
		foreach ( var line in context.Lines ) shader.Append( "\t\t" ).Append( line ).Append( '\n' );
		shader.Append( '\n' );
		foreach ( var assignment in assignments ) shader.Append( "		" ).Append( assignment ).Append( '\n' );
		// Unlit graphs (particle/sky/cloud) own their colour: running them through the lit shading model is
		// what produced degenerate lighting on those surfaces.
		shader.Append( unlit
			? "\n		return float4( m.Albedo + m.Emission, m.Opacity );\n	}\n}\n"
			: "\n		return ShadingModelStandard::Shade( m );\n	}\n}\n" );

		return new( shader.ToString(), assignments );
	}

	static bool IsZeroFloat3( string value ) => ( value ?? string.Empty ).Replace( " ", string.Empty ) == "float3(0.000000,0.000000,0.000000)";
}
