// Copyright (c) KiteLion Games, LLC. All rights reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ImportUnityPackage;

/// <summary>A Unity GameObject fileID resolved to the emitted node's __guid; null when the object is not in the output.</summary>
public delegate string ObjectGuidFor( long unityGameObjectId );

/// <summary>The properties one attach site contributes, plus anything it could not map (for the report).</summary>
public sealed record UnityScriptValues( JsonObject Properties, IReadOnlyList<string> Unmapped );

/// <summary>
/// The registry of hand-authored ports. A GUID keys the port; the class name is the fallback for a
/// moved or duplicated script. There is deliberately no source translation: a Unity script is either
/// covered by a template here or it is reported and not imported.
/// </summary>
public sealed class UnityScriptPort
{
	/// <summary>Unity's GUID for the script file (from its .meta sidecar).</summary>
	public string Guid { get; init; }
	/// <summary>The class as the declaration names it, cross-checked against the parsed UnityCode.</summary>
	public string ClassName { get; init; }
	/// <summary>The generated namespace; the __type a scene/prefab serializes is <see cref="EmittedType"/>.</summary>
	public string Namespace { get; init; }
	/// <summary>Output path below the code root, lowercase like every generated resource.</summary>
	public string OutputPath { get; init; }
	/// <summary>Unity serialized member names this template replaces, for the manifest.</summary>
	public string[] MappedFields { get; init; } = Array.Empty<string>();
	/// <summary>Reads the attach site's overrides from the Unity YAML body. Null when the port has no properties.</summary>
	public Func<string, ObjectGuidFor, UnityScriptValues> Read { get; init; }
	/// <summary>The generated file's exact text: header, body, LF endings and exactly one trailing newline.</summary>
	public string Template { get; init; }

	public string EmittedType => Namespace + "." + ClassName;
	public string FileName => OutputPath[(OutputPath.LastIndexOf( '/' ) + 1)..];

	public static readonly UnityScriptPort CameraHotkeySwitch = new()
	{
		Guid = "c92cd68df5eee47419e7a4a9a399166e",
		ClassName = "CameraHotkeySwitch",
		Namespace = "Imported.Scripts",
		OutputPath = "imported/scripts/CameraHotkeySwitch.cs",
		MappedFields = new[] { "m_Hotkey->Hotkey", "m_Cameras->Cameras" },
		Read = CameraHotkeySwitchValues,
		Template = FileText(
			"""
			using System;

			namespace Imported.Scripts;

			/// <summary>
			/// Hotkey camera switcher, ported from Unity's CameraHotkeySwitch. One instance lives on
			/// every camera so whichever camera is active keeps listening for its own digit key;
			/// pressing it enables that camera and disables the rest.
			/// </summary>
			public sealed class CameraHotkeySwitch : Component
			{
				/// <summary>Cameras in hotkey order: index 0 is key 1, index 1 is key 2, and so on.</summary>
				[Property] public GameObject[] Cameras { get; set; } = Array.Empty<GameObject>();

				/// <summary>Digit that activates this camera (1-9).</summary>
				[Property, Range( 1, 9 )] public int Hotkey { get; set; } = 1;

				protected override void OnUpdate()
				{
					// Slot1..Slot9 are the engine's default digit actions, so no control scheme is needed.
					if ( Cameras is null ) return;

					var index = Hotkey - 1;
					if ( index < 0 || index >= Cameras.Length ) return;
					if ( !Input.Pressed( "Slot" + Hotkey ) ) return;

					for ( var i = 0; i < Cameras.Length; i++ )
					{
						var target = Cameras[i];
						if ( target is null ) continue;

						// s&box has no separate AudioListener: the active camera's listener is implied.
						target.Enabled = i == index;
					}
				}
			}

			""" ),

	};

	public static readonly UnityScriptPort WeatherControl = new()
	{
		Guid = "4b71dd5fcc6358f439205acf154ba17d",
		ClassName = "WeatherControl",
		Namespace = "Imported.Synty.PnbCore",
		OutputPath = "imported/synty/pnb_core/WeatherControl.cs",
		MappedFields = new[] { "windIntensity->WindIntensity", "weatherIntensity->WeatherIntensity" },
		Read = WeatherControlValues,
		Template = FileText(
			"""
			namespace Imported.Synty.PnbCore;

			/// <summary>
			/// Weather / wind driver, ported from Unity's WeatherControl. The two authored intensities are
			/// attached and tweakable; the Unity shader globals they drove are owned by task 48, so
			/// <see cref="ApplyWind"/> is the single seam that will write them.
			/// </summary>
			public sealed class WeatherControl : Component
			{
				[Property, Range( 0, 1 )] public float WindIntensity { get; set; }

				[Property, Range( 0, 1 )] public float WeatherIntensity { get; set; }

				protected override void OnUpdate() => ApplyWind();

				/// <summary>
				/// TASK 48 SEAM — writes nothing until the generated foliage/water shaders expose wind uniforms.
				/// The Unity globals this replaces are <c>_WindDirection</c> (WorldRotation.Forward),
				/// <c>_GaleStrength</c> (WeatherIntensity) and <c>_WindIntensity</c> (WindIntensity).
				/// Task 48 fills this one method; nothing else in this file needs to change.
				/// </summary>
				void ApplyWind()
				{
					// TODO(task 48): write _WindDirection / _GaleStrength / _WindIntensity here.
				}
			}

			""" ),
	};

	public static readonly UnityScriptPort SimpleRotate = new()
	{
		Guid = "e44ec31bdb8f41c4c95c829379ce3b6a",
		ClassName = "Generic_SimpleRotate",
		Namespace = "Imported.Synty.PolygonGeneric",
		OutputPath = "imported/synty/polygongeneric/Generic_SimpleRotate.cs",
		MappedFields = new[] { "rotX->RotX", "rotXSpeed->RotXSpeed", "rotY->RotY", "rotYSpeed->RotYSpeed", "rotZ->RotZ", "rotZSpeed->RotZSpeed" },
		Read = SimpleRotateValues,
		Template = FileText(
			"""
			namespace Imported.Synty.PolygonGeneric;

			/// <summary>
			/// Rotates this object about its own axes, ported from Unity's Generic_SimpleRotate.
			/// Unity rotates by a negative-length vector for X and Z, so the sign is kept here.
			/// </summary>
			public sealed class Generic_SimpleRotate : Component
			{
				[Property] public bool RotX { get; set; }
				[Property] public float RotXSpeed { get; set; } = 50f;
				[Property] public bool RotY { get; set; }
				[Property] public float RotYSpeed { get; set; } = 50f;
				[Property] public bool RotZ { get; set; }
				[Property] public float RotZSpeed { get; set; } = 50f;

				protected override void OnUpdate()
				{
					var delta = Time.Delta;
					var rotation = LocalRotation;

					if ( RotX ) rotation *= Rotation.FromAxis( Vector3.Right, -RotXSpeed * delta );
					if ( RotY ) rotation *= Rotation.FromAxis( Vector3.Up, RotYSpeed * delta );
					if ( RotZ ) rotation *= Rotation.FromAxis( Vector3.Forward, -RotZSpeed * delta );

					LocalRotation = rotation;
				}
			}

			""" ),
	};

	public static readonly UnityScriptPort SimpleTranslate = new()
	{
		Guid = "0c4c6015e0d876947938b75428e3cad6",
		ClassName = "Generic_SimpleTranslate",
		Namespace = "Imported.Synty.PolygonGeneric",
		OutputPath = "imported/synty/polygongeneric/Generic_SimpleTranslate.cs",
		MappedFields = new[] { "moveX->MoveX", "moveXSpeed->MoveXSpeed", "moveY->MoveY", "moveYSpeed->MoveYSpeed", "moveZ->MoveZ", "moveZSpeed->MoveZSpeed" },
		Read = SimpleTranslateValues,
		Template = FileText(
			"""
			namespace Imported.Synty.PolygonGeneric;

			/// <summary>
			/// Moves this object along its own axes, ported from Unity's Generic_SimpleTranslate.
			/// Unity translates by a negative-length vector for X and Z, so the sign is kept here.
			/// </summary>
			public sealed class Generic_SimpleTranslate : Component
			{
				[Property] public bool MoveX { get; set; }
				[Property] public float MoveXSpeed { get; set; } = 2f;
				[Property] public bool MoveY { get; set; }
				[Property] public float MoveYSpeed { get; set; } = 2f;
				[Property] public bool MoveZ { get; set; }
				[Property] public float MoveZSpeed { get; set; } = 2f;

				protected override void OnUpdate()
				{
					var delta = Time.Delta;
					var position = WorldPosition;

					if ( MoveX ) position -= WorldRotation.Right * ( MoveXSpeed * delta );
					if ( MoveY ) position += WorldRotation.Up * ( MoveYSpeed * delta );
					if ( MoveZ ) position -= WorldRotation.Forward * ( MoveZSpeed * delta );

					WorldPosition = position;
				}
			}

			""" ),
	};

	public static readonly UnityScriptPort WaterBob = new()
	{
		Guid = "3ca21135911583c46856103ad4a8ee18",
		ClassName = "Generic_WaterBob",
		Namespace = "Imported.Synty.PolygonGeneric",
		OutputPath = "imported/synty/polygongeneric/Generic_WaterBob.cs",
		MappedFields = new[] { "bobbingHeight->BobbingHeight", "bobbingSpeed->BobbingSpeed", "rotationAmount->RotationAmount", "randomOffset->RandomOffset", "randomRange->RandomRange" },
		Read = WaterBobValues,
		Template = FileText(
			"""
			using System;

			namespace Imported.Synty.PolygonGeneric;

			/// <summary>
			/// Gentle vertical bob plus wobble, ported from Unity's Generic_WaterBob. The start pose is
			/// captured on start and every frame is computed from it, so the motion never accumulates.
			/// </summary>
			public sealed class Generic_WaterBob : Component
			{
				[Property] public float BobbingHeight { get; set; } = 0.08f;
				[Property] public float BobbingSpeed { get; set; } = 1.5f;
				[Property] public float RotationAmount { get; set; } = 0.8f;
				[Property] public bool RandomOffset { get; set; } = true;
				[Property] public Vector2 RandomRange { get; set; } = new( 0.1f, 1f );

				Vector3 _startPosition;
				Rotation _startRotation;
				float _bobbingSpeed;
				float _rotationAmount;

				protected override void OnStart()
				{
					_startPosition = WorldPosition;
					_startRotation = WorldRotation;
					_bobbingSpeed = BobbingSpeed;
					_rotationAmount = RotationAmount;

					if ( !RandomOffset ) return;

					// Unity used UnityEngine.Random.Range; per-instance runtime randomness is the same behaviour.
					_bobbingSpeed += Between( RandomRange.x, RandomRange.y );
					_rotationAmount += Between( RandomRange.x, RandomRange.y );
				}

				protected override void OnUpdate()
				{
					var time = Time.Now;

					// s&box world up is +Z; the source bobs on Unity's +Y, which maps to it.
					var position = WorldPosition;
					position.z = _startPosition.z + MathF.Sin( time * _bobbingSpeed ) * BobbingHeight;
					WorldPosition = position;

					var rotationX = MathF.Sin( time * _bobbingSpeed * 0.5f ) * _rotationAmount;
					var rotationY = MathF.Sin( time * _bobbingSpeed * 0.7f ) * _rotationAmount;
					var rotationZ = MathF.Sin( time * _bobbingSpeed * 0.9f ) * _rotationAmount;

					WorldRotation = _startRotation * Rotation.From( rotationX, rotationY, rotationZ );
				}

				static float Between( float min, float max ) => min + (float)Game.Random.NextDouble() * ( max - min );
			}

			""" ),
	};

	/// <summary>Every port, in report order.</summary>
	public static readonly UnityScriptPort[] All = { CameraHotkeySwitch, WeatherControl, SimpleRotate, SimpleTranslate, WaterBob };

	public static UnityScriptPort ForGuid( string guid ) =>
		string.IsNullOrEmpty( guid ) ? null : All.FirstOrDefault( p => p.Guid.Equals( guid, StringComparison.OrdinalIgnoreCase ) );

	/// <summary>Fallback for a script that moved or was duplicated: match on the declared class name.</summary>
	public static UnityScriptPort ForClass( string className ) =>
		string.IsNullOrEmpty( className ) ? null : All.FirstOrDefault( p => p.ClassName.Equals( className, StringComparison.Ordinal ) );

	/// <summary>The port an attach site's m_Script GUID names, or null when it is not ours to import.</summary>
	public static UnityScriptPort Resolve( string guid ) => ForGuid( guid );

	/// <summary>
	/// Cross-check the YAML identity witness against the port. Unity writes
	/// <c>Assembly-CSharp::ClassName</c>; <c>WeatherControl</c> ships an empty value, which is not a
	/// disagreement. A named mismatch means the GUID was reused by a different class.
	/// </summary>
	public static bool IdentityMatches( string body, UnityScriptPort port )
	{
		var identity = UnityPrefabExport.Scalar( body, "m_EditorClassIdentifier" );
		if ( string.IsNullOrEmpty( identity ) ) return true;
		return identity.Equals( port.ClassName, StringComparison.Ordinal )
			|| identity.EndsWith( "::" + port.ClassName, StringComparison.Ordinal );
	}

	/// <summary>
	/// The generated component for one attach site. Values come from the YAML body (the authored
	/// overrides), never from the C# defaults, and keys are written sorted.
	/// </summary>
	public static JsonObject Component( Guid id, string body, UnityScriptPort port, bool enabled, ObjectGuidFor objectGuid, out IReadOnlyList<string> unmapped )
	{
		var values = port.Read?.Invoke( body ?? "", objectGuid ) ?? new UnityScriptValues( new JsonObject(), Array.Empty<string>() );
		unmapped = values.Unmapped ?? Array.Empty<string>();
		var component = new JsonObject
		{
			["__type"] = port.EmittedType,
			["__guid"] = id.ToString(),
			["__enabled"] = enabled,
		};
		foreach ( var (name, value) in (values.Properties ?? new JsonObject())
			.Select( p => (p.Key, p.Value) ).OrderBy( p => p.Key, StringComparer.Ordinal ) )
		{
			component[name] = value?.DeepClone();
		}
		return component;
	}

	/// <summary>A serialized GameObject reference, in the shape the engine's GameObject converter reads.</summary>
	internal static JsonObject Reference( string guid ) => new()
	{
		["_type"] = "gameobject",
		["go"] = guid,
	};

	static int Int( string body, string name, int fallback )
	{
		var value = UnityPrefabExport.Number( body, name );
		return value == 0 ? fallback : (int)Math.Round( value );
	}

	static float Float( string body, string name, float fallback )
	{
		var text = UnityPrefabExport.Scalar( body, name );
		return double.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value ) ? (float)value : fallback;
	}

	static bool Bool( string body, string name, bool fallback )
	{
		var text = UnityPrefabExport.Scalar( body, name );
		return text.Length == 0 ? fallback : text is "1" or "true";
	}

	/// <summary>Every <c>{fileID: n}</c> item of a YAML list field, in authored order (null slots kept).</summary>
	static long[] IdList( string body, string name ) =>
		Regex.Matches( UnityPrefabExport.Section( body, name ), @"\{[^}]*\}" )
			.Select( m => UnityPrefabExport.IdOf( m.Value ) ).ToArray();

	static UnityScriptValues CameraHotkeySwitchValues( string body, ObjectGuidFor objectGuid )
	{
		var properties = new JsonObject
		{
			["Hotkey"] = Int( body, "m_Hotkey", 1 ),
		};
		var unmapped = new List<string>();
		var cameras = new JsonArray();
		var ids = IdList( body, "m_Cameras" );
		for ( var i = 0; i < ids.Length; i++ )
		{
			if ( ids[i] == 0 ) { cameras.Add( null ); continue; }
			var guid = objectGuid?.Invoke( ids[i] );
			if ( guid == null )
			{
				// Keep the slot so index still means the hotkey digit; only the reference is lost.
				cameras.Add( null );
				unmapped.Add( $"m_Cameras[{i}] (GameObject {ids[i].ToString( CultureInfo.InvariantCulture )} is not in the converted output)" );
				continue;
			}
			cameras.Add( Reference( guid ) );
		}
		if ( cameras.Count > 0 ) properties["Cameras"] = cameras;
		return new( properties, unmapped );
	}

	static UnityScriptValues WeatherControlValues( string body, ObjectGuidFor objectGuid )
	{
		var properties = new JsonObject
		{
			["WindIntensity"] = Float( body, "windIntensity", 0f ),
			["WeatherIntensity"] = Float( body, "weatherIntensity", 0f ),
		};
		return new( properties, Array.Empty<string>() );
	}

	static UnityScriptValues SimpleRotateValues( string body, ObjectGuidFor objectGuid )
	{
		var properties = new JsonObject
		{
			["RotX"] = Bool( body, "rotX", false ),
			["RotXSpeed"] = Float( body, "rotXSpeed", 50f ),
			["RotY"] = Bool( body, "rotY", false ),
			["RotYSpeed"] = Float( body, "rotYSpeed", 50f ),
			["RotZ"] = Bool( body, "rotZ", false ),
			["RotZSpeed"] = Float( body, "rotZSpeed", 50f ),
		};
		return new( properties, Array.Empty<string>() );
	}

	static UnityScriptValues SimpleTranslateValues( string body, ObjectGuidFor objectGuid )
	{
		var properties = new JsonObject
		{
			["MoveX"] = Bool( body, "moveX", false ),
			["MoveXSpeed"] = Float( body, "moveXSpeed", 2f ),
			["MoveY"] = Bool( body, "moveY", false ),
			["MoveYSpeed"] = Float( body, "moveYSpeed", 2f ),
			["MoveZ"] = Bool( body, "moveZ", false ),
			["MoveZSpeed"] = Float( body, "moveZSpeed", 2f ),
		};
		return new( properties, Array.Empty<string>() );
	}

	static UnityScriptValues WaterBobValues( string body, ObjectGuidFor objectGuid )
	{
		var range = UnityPrefabExport.Field( body, "randomRange" );
		var x = Regex.Match( range, @"\bx:\s*([-+0-9.eE]+)" );
		var y = Regex.Match( range, @"\by:\s*([-+0-9.eE]+)" );
		float Parse( Match m, float fallback ) =>
			m.Success && double.TryParse( m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v ) ? (float)v : fallback;
		var properties = new JsonObject
		{
			["BobbingHeight"] = Float( body, "bobbingHeight", 0.08f ),
			["BobbingSpeed"] = Float( body, "bobbingSpeed", 1.5f ),
			["RotationAmount"] = Float( body, "rotationAmount", 0.8f ),
			["RandomOffset"] = Bool( body, "randomOffset", true ),
			["RandomRange"] = $"{Parse( x, 0.1f ).ToString( "0.############", CultureInfo.InvariantCulture )},{Parse( y, 1f ).ToString( "0.############", CultureInfo.InvariantCulture )}",
		};
		return new( properties, Array.Empty<string>() );
	}

	/// <summary>The repo's header line plus a blank line, LF endings, exactly one trailing newline.</summary>
	public static string Header => "// Copyright (c) KiteLion Games, LLC. All rights reserved.";

	static string FileText( string body )
	{
		var text = ( body ?? "" ).Replace( "\r\n", "\n" ).TrimEnd( '\n' );
		return Header + "\n\n" + text + "\n";
	}

	/// <summary>
	/// The whole generated file. <see cref="Template"/> is already <see cref="FileText"/> of the raw body, so
	/// it carries the header, LF endings and one trailing newline; rendering it again would repeat the header.
	/// </summary>
	public static string Render( UnityScriptPort port ) => port.Template;
}
