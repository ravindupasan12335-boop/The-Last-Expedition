using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Liftable Object Inspector: when a Rock Object (or another WorldObject branch) on the same GameObject
/// drives some of these values, they are greyed out here with a note, because the Rock Object copies its own
/// values over them on every change. Edit them on the Rock Object instead.
/// </summary>
[CustomEditor(typeof(LiftableObject))]
[CanEditMultipleObjects]
public class LiftableObjectEditor : Editor
{
    // Fields RockObject.ApplySettings() writes.
    static readonly HashSet<string> DrivenByRock = new HashSet<string> { "weight", "baseFollowSpeed" };
    // Fields FireaxeObject.ApplyPose() writes (the fire axe has its own pose on its script).
    static readonly HashSet<string> DrivenByFireaxe = new HashSet<string>
    {
        "holdInHand", "handPosition", "handEuler", "handScale", "maxSizeInHand", "chargePullBack", "chargePullBackEuler", "useOwnGrip", "gripPositionOffset", "gripRotationOffset",
        "useOwnArmPose", "ownElbowHint", "ownFingerCurl", "ownThumbCurl", "ownArmIKWeight",
    };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        if (targets.Length == 1) PlayModeValueKeeper.DrawButtons((LiftableObject)target);
        if (targets.Length == 1 && ObjectScriptGUI.Draw(((LiftableObject)target).gameObject)) return;
        bool driven = ((LiftableObject)target).GetComponent<RockObject>() != null;
        bool fireaxe = ((LiftableObject)target).GetComponent<FireaxeObject>() != null;
        if (fireaxe)
        {
            EditorGUILayout.HelpBox("The greyed-out hand / grip / arm values are set by the Fireaxe script below " +
                                    "(Fire Axe: Pose, at the top of the Fireaxe script). Change them there: they only affect the fire axe.", MessageType.Info);
        }
        RockObject sharedRock = targets.Length == 1 ? ((LiftableObject)target).GetComponent<RockObject>() : null;
        if (sharedRock != null && !sharedRock.useSharedRockSettings) sharedRock = null;
        if (sharedRock != null)
        {
            EditorGUILayout.HelpBox("Shared rock settings: the hand / grip / sway values below are the same for EVERY rock. " +
                                    "Change them here (also in Play mode) and all rocks change. They are saved in Assets/Resources/RockSettings, " +
                                    "which also has the size rules (small rocks -> inventory, big rocks -> can't carry).", MessageType.Info);
            if (GUILayout.Button("Open Rock Settings")) Selection.activeObject = RockSettings.Instance;
        }
        if (driven)
        {
            EditorGUILayout.HelpBox("Weight and Base Follow Speed are set by the Rock Object script below (Rock: Grab & Throw).\n" +
                                    "Everything else here (Hold In Hand, hand position, grip, sway) is yours to change.",
                                    MessageType.Info);
        }

        SerializedProperty p = serializedObject.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "objectName" && targets.Length == 1) continue; // shown as Object Name above
            using (new EditorGUI.DisabledScope(p.name == "m_Script" || (driven && DrivenByRock.Contains(p.name)) || (fireaxe && DrivenByFireaxe.Contains(p.name))))
            {
                EditorGUILayout.PropertyField(p, true);
            }
        }
        if (serializedObject.ApplyModifiedProperties() && sharedRock != null)
        {
            // Save this rock's hand values as the shared ones and give them to every other rock.
            RockSettings settings = RockSettings.Instance;
            settings.hand.CopyFrom((LiftableObject)target);
            if (AssetDatabase.Contains(settings)) EditorUtility.SetDirty(settings);
            foreach (RockObject r in Object.FindObjectsByType<RockObject>(FindObjectsInactive.Include))
                if (r != sharedRock && r.useSharedRockSettings) { r.ApplySharedSettings(); EditorUtility.SetDirty(r.GetComponent<LiftableObject>()); }
        }
    }
}
