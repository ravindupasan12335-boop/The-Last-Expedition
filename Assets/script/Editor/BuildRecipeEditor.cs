using UnityEditor;
using UnityEngine;

/// <summary>
/// Build Recipe Inspector: shows only the fields for its Kind (Item = crafted in hand, Structure = placed),
/// and rebuilds the campfire blueprint when you change the campfire's Stick / Stone amounts.
/// </summary>
[CustomEditor(typeof(BuildRecipe))]
public class BuildRecipeEditor : Editor
{
    static readonly string[] ItemOnly = { "resultPrefab", "resultAmount", "craftTime" };
    static readonly string[] StructureOnly = { "previewPrefab", "ghostPrefab", "finalPrefab", "snapType", "clearanceHalfSize", "maxSlope", "maxPlaceDistance" };

    public override void OnInspectorGUI()
    {
        var recipe = (BuildRecipe)target;
        serializedObject.Update();

        EditorGUILayout.HelpBox(recipe.kind == BuildRecipe.Kind.Item
            ? "ITEM: Craft uses the Needs, waits Craft Time seconds, then gives you the Result Prefab (hand / hotbar / inventory). No placing."
            : "STRUCTURE: placed as a blueprint (Ghost) you fill piece by piece with F; then the Final prefab appears.",
            MessageType.Info);
        if (!AssetDatabase.GetAssetPath(recipe).Contains("/Resources/Building/Recipes/"))
            EditorGUILayout.HelpBox("Move this recipe into Assets/Resources/Building/Recipes so it shows in the crafting menu.", MessageType.Warning);

        bool isCampfire = recipe.ghostPrefab != null && recipe.ghostPrefab.name == "Campfire_Ghost";
        string needsBefore = NeedsKey(recipe);

        SerializedProperty p = serializedObject.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "m_Script") continue;
            if (recipe.kind == BuildRecipe.Kind.Item && System.Array.IndexOf(StructureOnly, p.name) >= 0) continue;
            if (recipe.kind == BuildRecipe.Kind.Structure && System.Array.IndexOf(ItemOnly, p.name) >= 0) continue;
            EditorGUILayout.PropertyField(p, true);
        }
        serializedObject.ApplyModifiedProperties();

        if (isCampfire)
        {
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("The campfire blueprint has one piece per Stick / Stone above; it is rebuilt when you change them.", MessageType.None);
            if (NeedsKey(recipe) != needsBefore || GUILayout.Button("Rebuild Campfire Blueprint"))
                EditorApplication.delayCall += () => BuildingSetup.RebuildCampfireGhost(recipe);
        }
    }

    static string NeedsKey(BuildRecipe r)
    {
        if (r.requirements == null) return "";
        var sb = new System.Text.StringBuilder();
        foreach (BuildRecipe.Requirement q in r.requirements) if (q != null) sb.Append(q.itemName).Append(':').Append(q.amount).Append(';');
        return sb.ToString();
    }
}
