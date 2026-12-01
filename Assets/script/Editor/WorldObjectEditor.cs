using UnityEditor;

/// <summary>
/// Inspector for every object script (Rock, Tree, Torch... any WorldObject branch):
/// Object Name + Object Script picker at the top, then the script's own settings.
/// </summary>
[CustomEditor(typeof(WorldObject), true)]
[CanEditMultipleObjects]
public class WorldObjectEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        if (targets.Length == 1 && ObjectScriptGUI.Draw(((WorldObject)target).gameObject)) return;

        SerializedProperty p = serializedObject.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "displayName" && targets.Length == 1) continue; // shown as Object Name above
            using (new EditorGUI.DisabledScope(p.name == "m_Script"))
            {
                EditorGUILayout.PropertyField(p, true);
            }
        }
        serializedObject.ApplyModifiedProperties();
    }
}
