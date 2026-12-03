# 02-plan-defect-gameobject-refs

PLAN DEFECT (found during implementation, 2026-12-03) — serialized GameObject references are not { "__guid": ... }.

WHAT THE PLAN SAID. 01-plan.md section 2.5 told the prefab exporter to emit m_Cameras as [ { "__guid": "<node guid>" }, ... ] and gate G6 was worded to assert every { __guid } entry resolves to a node in the same file. Both the plan text and the gate wording encode a shape the engine never reads.

WHY IT IS WRONG. A { __guid } object is how a scene node declares its OWN identity (UnityPrefabExport.cs:269/291/316/444 and UnitySceneExport.cs:1083 all write __guid as the object's id). A PROPERTY whose value is a GameObject reference is a different type and serializes as a two-key reference object: { "_type": "gameobject", "go": "<guid>" }. Emitting { __guid } into a GameObject property would either fail to resolve or be discarded, so all 7 CameraHotkeySwitch components would attach with a null Cameras array — the exact failure mode the plan says G6 exists to catch, hidden behind a gate that would have passed because it tested the wrong key.

EVIDENCE, on disk, two independent sources:
1. Engine type: engine/Sandbox.Engine/Scene/GameObject/GameObject.Reference.cs:15 private const string ExpectedReferenceType = "gameobject"; :47 [JsonPropertyName( "_type" )] ReferenceType; :53 [JsonPropertyName( "go" )] GameObjectId (a Guid, omitted when default). So the wire shape is exactly { "_type": "gameobject", "go": "<guid>" } and nothing else.
2. Shipped content: game/templates/game.playercontroller/Assets/scenes/basic_example.scene:250-253 — "ColliderObject": { "_type": "gameobject", "go": "071a47d4-6532-43d5-bfe5-d8dfb531c2cc" }. Same shape in game/addons/menu reward-unbox.scene, core/templates/gameobject/Player Controller.prefab, and two more shipped scenes.

CORRECTION APPLIED. Editor/Core/UnityScriptPort.cs already emits GameObjectRef (line ~321-335) as { "_type": "gameobject", "go": id }. UnityPrefabExport's ScriptComponents branch must use that helper and never a bare { __guid }. G6 must assert, per component, that Cameras has 7 entries and that EACH entry is { _type: gameobject, go: <guid> } whose go matches the __guid of a node in the same file — not that a __guid key resolves.

FOR THE CRITIC / NEXT WORKER. Do not 'repair' this back to { __guid } on the grounds that __guid appears elsewhere in the exporter: __guid = identity of the object, { _type: gameobject, go } = reference to a GameObject. Both keys exist in the same JSON and mean different things. The plan file 01-plan.md section 2.5 and section 3 G6 have been corrected in place with a pointer to this note.
