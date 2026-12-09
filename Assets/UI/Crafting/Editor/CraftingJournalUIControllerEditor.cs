using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Crafting.EditorTools
{
    /// <summary>
    /// Draws the guidebook page authoring section as eight clearly labelled pages
    /// instead of a raw array of structs.
    /// </summary>
    [CustomEditor(typeof(CraftingJournalUIController))]
    public class CraftingJournalUIControllerEditor : Editor
    {
        private const string GuidePagesProperty = "guidePages";

        private readonly bool[] _pageFoldouts = new bool[CraftingJournalUIController.GuidePageCount];

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            DrawPropertiesExcluding(serializedObject, "m_Script", GuidePagesProperty);

            EditorGUILayout.Space(10f);
            DrawGuidePages();

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawGuidePages()
        {
            var pages = serializedObject.FindProperty(GuidePagesProperty);
            if (pages == null) return;

            if (pages.arraySize != CraftingJournalUIController.GuidePageCount)
            {
                pages.arraySize = CraftingJournalUIController.GuidePageCount;
            }

            var useGuidebook = serializedObject.FindProperty("useGuidebookPages");
            bool namedGuidebook = serializedObject.targetObject != null &&
                serializedObject.targetObject.name.IndexOf("guide", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool isGuidebook = (useGuidebook != null && useGuidebook.boolValue) || namedGuidebook;

            EditorGUILayout.LabelField("Guidebook Pages", EditorStyles.boldLabel);

            if (isGuidebook)
            {
                EditorGUILayout.HelpBox(
                    "Write each of the 8 pages here. Two pages are shown per spread; use the arrow buttons, " +
                    "Q/E or the arrow keys while playing to turn the page.",
                    MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "These 8 pages are only shown in guidebook mode. Rename this object to \"GuideBook\" " +
                    "or tick \"Use Guidebook Pages\" above to enable them.",
                    MessageType.Info);
            }

            for (int i = 0; i < pages.arraySize; i++)
            {
                var page = pages.GetArrayElementAtIndex(i);
                var title = page.FindPropertyRelative("title");
                var body = page.FindPropertyRelative("body");

                string side = i % 2 == 0 ? "Left" : "Right";
                string titlePreview = title != null && !string.IsNullOrWhiteSpace(title.stringValue)
                    ? title.stringValue.Trim()
                    : "Untitled";

                _pageFoldouts[i] = EditorGUILayout.Foldout(
                    _pageFoldouts[i],
                    $"Page {i + 1}  ({side})  —  {titlePreview}",
                    true);

                if (!_pageFoldouts[i]) continue;

                EditorGUI.indentLevel++;
                if (title != null)
                {
                    EditorGUILayout.PropertyField(title, new GUIContent("Title"));
                }

                if (body != null)
                {
                    EditorGUILayout.PropertyField(body, new GUIContent("Body"), true);
                }
                EditorGUI.indentLevel--;
                EditorGUILayout.Space(2f);
            }

            EditorGUILayout.Space(4f);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Expand All"))
                {
                    for (int i = 0; i < _pageFoldouts.Length; i++) _pageFoldouts[i] = true;
                }

                if (GUILayout.Button("Collapse All"))
                {
                    for (int i = 0; i < _pageFoldouts.Length; i++) _pageFoldouts[i] = false;
                }

                if (GUILayout.Button("Clear All Pages"))
                {
                    if (!EditorUtility.DisplayDialog(
                            "Clear guide pages",
                            "Clear the title and body of all 8 guide pages?",
                            "Clear",
                            "Cancel"))
                    {
                        return;
                    }

                    for (int i = 0; i < pages.arraySize; i++)
                    {
                        var page = pages.GetArrayElementAtIndex(i);
                        page.FindPropertyRelative("title").stringValue = string.Empty;
                        page.FindPropertyRelative("body").stringValue = string.Empty;
                    }
                }
            }
        }
    }
}
