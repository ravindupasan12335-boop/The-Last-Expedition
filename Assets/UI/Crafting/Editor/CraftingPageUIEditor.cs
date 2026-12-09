using UnityEditor;
using UnityEngine;

namespace LastExpedition.UI.Crafting.EditorTools
{
    /// <summary>
    /// Shows the guidebook pages that belong to this side of the book (left pages
    /// 1/3/5/7 or right pages 2/4/6/8) so content can be written from either the
    /// page object or the GuideBook object.
    /// </summary>
    [CustomEditor(typeof(CraftingPageUI))]
    public class CraftingPageUIEditor : Editor
    {
        private const string GuidePagesProperty = "guidePages";

        private readonly bool[] _pageFoldouts = new bool[CraftingJournalUIController.GuidePageCount];

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var page = (CraftingPageUI)target;
            var controller = page.GetComponentInParent<CraftingJournalUIController>();
            if (controller == null || !controller.IsGuidebook) return;

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("Guidebook Pages For This Side", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "This single page view is reused for every spread. Write the pages below, or edit all 8 " +
                "on the GuideBook object. Page 1 is the left page of the first spread, page 2 the right page, " +
                "and so on.",
                MessageType.Info);

            int side = GetSide(page);
            DrawPages(controller, side);

            EditorGUILayout.Space(4f);
            if (GUILayout.Button("Select GuideBook (edit all 8 pages)"))
            {
                Selection.activeGameObject = controller.gameObject;
                EditorGUIUtility.PingObject(controller.gameObject);
            }
        }

        private static int GetSide(CraftingPageUI page)
        {
            string name = page.gameObject.name;
            if (name.IndexOf("left", System.StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (name.IndexOf("right", System.StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return -1; // Unknown: show all pages.
        }

        private void DrawPages(CraftingJournalUIController controller, int side)
        {
            var controllerObject = new SerializedObject(controller);
            controllerObject.Update();

            var pages = controllerObject.FindProperty(GuidePagesProperty);
            if (pages == null) return;

            if (pages.arraySize != CraftingJournalUIController.GuidePageCount)
            {
                pages.arraySize = CraftingJournalUIController.GuidePageCount;
            }

            for (int i = 0; i < pages.arraySize; i++)
            {
                if (side >= 0 && i % 2 != side) continue;

                var page = pages.GetArrayElementAtIndex(i);
                var title = page.FindPropertyRelative("title");
                var body = page.FindPropertyRelative("body");

                string pageSide = i % 2 == 0 ? "Left" : "Right";
                string titlePreview = title != null && !string.IsNullOrWhiteSpace(title.stringValue)
                    ? title.stringValue.Trim()
                    : "Untitled";

                _pageFoldouts[i] = EditorGUILayout.Foldout(
                    _pageFoldouts[i],
                    $"Page {i + 1}  ({pageSide})  —  {titlePreview}",
                    true);

                if (!_pageFoldouts[i]) continue;

                EditorGUI.indentLevel++;
                if (title != null) EditorGUILayout.PropertyField(title, new GUIContent("Title"));
                if (body != null) EditorGUILayout.PropertyField(body, new GUIContent("Body"), true);
                EditorGUI.indentLevel--;
                EditorGUILayout.Space(2f);
            }

            controllerObject.ApplyModifiedProperties();
        }
    }
}
