using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastExpedition.UI.Crafting.EditorTools
{
    // Inside the namespace so these types win over the older global inventory classes of the same name
    // (InventoryItemData, InventorySlotUI, InventoryUIController in Assets/UI/HUD Scripts).
    using LastExpedition.UI.Inventory;

    /// <summary>
    /// Builds the crafting journal prefab (art, data, layout and wiring) and drops it into
    /// the currently open scene.
    /// </summary>
    internal static class CraftingJournalBuilder
    {
        private const string PrefabFolder = "Assets/UI/Crafting/Prefabs";
        private const string PrefabPath = PrefabFolder + "/Crafting_Journal.prefab";
        private const string CanvasName = "Crafting_Journal_Canvas";

        private static readonly Color Ink = new Color(0.19f, 0.135f, 0.09f, 1f);
        private static readonly Color InkSoft = new Color(0.34f, 0.25f, 0.16f, 1f);
        private static readonly Color Amber = new Color(0.69f, 0.44f, 0.19f, 1f);
        private static readonly Color ParchmentLabel = new Color(0.93f, 0.86f, 0.72f, 1f);
        private static readonly Color FooterColor = new Color(0.84f, 0.77f, 0.64f, 1f);
        private static readonly Color FooterSoft = new Color(0.70f, 0.62f, 0.50f, 0.9f);

        [MenuItem("Tools/The Last Expedition/Crafting/Build Crafting Journal")]
        public static void BuildFromMenu()
        {
            BuildInternal(addToScene: true);
        }

        [MenuItem("Tools/The Last Expedition/Crafting/Rebuild Crafting Journal (Prefab Only)")]
        public static void BuildPrefabOnlyFromMenu()
        {
            BuildInternal(addToScene: false);
        }

        private static void BuildInternal(bool addToScene)
        {
            CraftingJournalArt.EnsureArt();
            EnsureJournalBookSprite();
            CraftingJournalIconArt.EnsureIcons();
            CraftingJournalFonts.EnsureFonts();
            var database = CraftingJournalDataBuilder.Build();

            EnsureFolder(PrefabFolder);
            var prefab = BuildPrefab(database);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (addToScene)
            {
                AddPrefabToActiveScene(prefab);
            }

            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"[CraftingJournal] Built {PrefabPath} with {database.Recipes.Count} recipe pages.");
        }

        /// <summary>
        /// Imports the hand-painted open-journal PNG as a full-rect sprite. The PNG already
        /// contains the leather cover, both parchment pages and the spine, so the procedural
        /// cover/parchment art is skipped and the recipe content is laid over the painted pages.
        /// </summary>
        private static void EnsureJournalBookSprite()
        {
            string path = $"{CraftingJournalArt.ArtFolder}/Journal_Book.png";
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[CraftingJournal] {path} is missing; keeping the procedural journal art.");
                return;
            }

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(path) as TextureImporter;
            }

            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.spritePixelsPerUnit = 100f;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        private static GameObject BuildPrefab(CraftingRecipeDatabase database)
        {
            var root = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = LayerMask.NameToLayer("UI");

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var journalRoot = (RectTransform)CreateUI("JournalRoot", root.transform).transform;
            Stretch(journalRoot);
            var journalGroup = journalRoot.gameObject.AddComponent<CanvasGroup>();

            // Backdrop ------------------------------------------------------
            // A blurred snapshot of the live gameplay, matching the inventory tab.
            // The controller fills it in when the journal opens.
            var blurLayer = CreateRawImage("BlurLayer", journalRoot);
            Stretch(blurLayer.rectTransform);
            blurLayer.color = Color.white;
            blurLayer.raycastTarget = false;
            blurLayer.enabled = false;

            var tint = CreateImage("Tint", journalRoot, null, new Color(0.035f, 0.022f, 0.014f, 0.42f), Image.Type.Simple, raycast: true);
            Stretch(tint.rectTransform);
            var backdropButton = AddButton(tint, new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = Color.white,
                pressedColor = Color.white,
                selectedColor = Color.white,
                disabledColor = Color.white,
                colorMultiplier = 1f,
                fadeDuration = 0f,
            }, transition: Selectable.Transition.None);

            // Book ----------------------------------------------------------
            var shadowSprite = CraftingJournalArt.Load("Book_Shadow");
            const float bookScale = 0.88f;

            // The hand-painted PNG includes a leather strap on its right side, so the whole
            // image is nudged right until the painted page spread is centred on screen.
            // 28.3 = 32.2 (page-spread offset in book-local units) * 0.88 (book scale), so the
            // painted page spread lands exactly on the screen centre once scaled.
            const float bookCenterX = 28.3f;

            var shadow = CreateImage("BookShadow", journalRoot, shadowSprite, new Color(1f, 1f, 1f, 0.85f), Image.Type.Sliced);
            Place(shadow.rectTransform, Center, Center, new Vector2(bookCenterX, -12f), new Vector2(1420f, 930f));
            shadow.rectTransform.localScale = Vector3.one * bookScale;

            var book = (RectTransform)CreateUI("Book", journalRoot).transform;
            // 1369x890 matches the PNG's 2133x1387 aspect (1.538) so the art is not stretched.
            Place(book, Center, Center, new Vector2(bookCenterX, 10f), new Vector2(1369f, 890f));
            book.localScale = Vector3.one * bookScale;

            // Hand-painted open journal: the leather cover, both parchment pages and the
            // spine are baked into the PNG, so no procedural cover/page art is layered here.
            var bookSprite = CraftingJournalArt.Load("Journal_Book");
            // Raycast target so clicks on the open book do not fall through to the
            // full-screen backdrop button and close the journal.
            var cover = CreateImage("Cover", book, bookSprite, Color.white, Image.Type.Simple, raycast: true);
            Stretch(cover.rectTransform);

            // Pages ---------------------------------------------------------
            // Page centres and scale are derived from the PNG's painted parchment areas
            // (2133x1387 image mapped onto the 1369x890 book rect).
            var leftParts = BuildPage(book, "LeftPage", -357f, -1f, 0.71f);
            var rightParts = BuildPage(book, "RightPage", 293f, -1f, 0.71f);

            // Header --------------------------------------------------------
            var title = CreateText("JournalTitle", journalRoot, "Journal",
                CraftingJournalFonts.Display, 36f, ParchmentLabel, TextAlignmentOptions.Center);
            Place(title.rectTransform, TopCenter, TopCenter, new Vector2(0f, -16f), new Vector2(900f, 46f));
            title.characterSpacing = 8f;

            // Footer --------------------------------------------------------
            var pageRange = CreateText("PageRange", journalRoot, string.Empty,
                CraftingJournalFonts.Body, 18f, FooterColor, TextAlignmentOptions.Center);
            Place(pageRange.rectTransform, BottomCenter, BottomCenter, new Vector2(0f, 54f), new Vector2(700f, 26f));

            var hint = CreateText("ControlHint", journalRoot,
                "<color=#D79A4E>[C]</color> CLOSE      <color=#D79A4E>[Q] [E]</color> TURN PAGE",
                CraftingJournalFonts.Display, 15f, FooterSoft, TextAlignmentOptions.Center);
            Place(hint.rectTransform, BottomCenter, BottomCenter, new Vector2(0f, 24f), new Vector2(900f, 24f));
            hint.characterSpacing = 5f;
            hint.richText = true;

            var feedback = CreateText("Feedback", journalRoot, string.Empty,
                CraftingJournalFonts.BodyItalic, 19f, FooterColor, TextAlignmentOptions.Center);
            Place(feedback.rectTransform, Center, Center, new Vector2(0f, -418f), new Vector2(900f, 28f));

            // Navigation ----------------------------------------------------
            var navSprite = CraftingJournalArt.Load("Button_Leather");
            var previous = BuildNavButton(journalRoot, "PreviousButton", navSprite, -680f, "<");
            var next = BuildNavButton(journalRoot, "NextButton", navSprite, 680f, ">");

            // Controller ----------------------------------------------------
            var controller = root.AddComponent<CraftingJournalUIController>();
            var so = new SerializedObject(controller);
            so.FindProperty("journalRoot").objectReferenceValue = journalRoot.gameObject;
            so.FindProperty("journalCanvasGroup").objectReferenceValue = journalGroup;
            so.FindProperty("recipeDatabase").objectReferenceValue = database;
            so.FindProperty("leftPage").objectReferenceValue = leftParts.Page;
            so.FindProperty("rightPage").objectReferenceValue = rightParts.Page;
            so.FindProperty("previousButton").objectReferenceValue = previous;
            so.FindProperty("nextButton").objectReferenceValue = next;
            so.FindProperty("backdropButton").objectReferenceValue = backdropButton;
            so.FindProperty("pageRangeText").objectReferenceValue = pageRange;
            so.FindProperty("feedbackText").objectReferenceValue = feedback;
            so.FindProperty("blurLayer").objectReferenceValue = blurLayer;

            var blurMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/UI/Inventory/Materials/InventoryBlur.mat");
            if (blurMaterial != null)
            {
                so.FindProperty("blurMaterial").objectReferenceValue = blurMaterial;
            }

            so.FindProperty("startOpen").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            // The journal starts hidden; the controller fades it in.
            journalGroup.alpha = 0f;
            journalGroup.interactable = false;
            journalGroup.blocksRaycasts = false;
            journalRoot.gameObject.SetActive(false);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------ page

        private sealed class PageParts
        {
            public CraftingPageUI Page;
        }

        private static PageParts BuildPage(RectTransform book, string name, float x, float y, float scale)
        {
            var pageRoot = (RectTransform)CreateUI(name, book).transform;
            Place(pageRoot, Center, Center, new Vector2(x, y), new Vector2(724f, 806f));
            // The parchment is painted into the journal PNG, so only the recipe content is
            // laid on top. Scaling the whole page keeps every element's proportions intact.
            pageRoot.localScale = Vector3.one * scale;

            // Content.
            var content = (RectTransform)CreateUI("Content", pageRoot).transform;
            Stretch(content, 44f, 36f, 44f, 40f);
            var contentGroup = content.gameObject.AddComponent<CanvasGroup>();

            var iconFrameSprite = CraftingJournalArt.Load("Frame_Icon");
            var iconFrame = CreateImage("IconFrame", content, iconFrameSprite, Color.white, Image.Type.Simple);
            Place(iconFrame.rectTransform, TopLeft, TopLeft, new Vector2(0f, 0f), new Vector2(118f, 118f));

            var icon = CreateImage("ItemIcon", iconFrame.transform, null, Color.white, Image.Type.Simple);
            Place(icon.rectTransform, Center, Center, Vector2.zero, new Vector2(94f, 94f));

            var itemName = CreateText("ItemName", content, "ITEM NAME",
                CraftingJournalFonts.Display, 33f, Ink, TextAlignmentOptions.Left);
            Place(itemName.rectTransform, TopLeft, TopLeft, new Vector2(136f, -4f), new Vector2(500f, 48f));
            itemName.characterSpacing = 1f;
            // Long names (e.g. TACTICAL WATER CANTEEN) must stay on one line.
            itemName.enableAutoSizing = true;
            itemName.fontSizeMin = 24f;
            itemName.fontSizeMax = 33f;

            var resultAmount = CreateText("ResultAmount", content, string.Empty,
                CraftingJournalFonts.Display, 14f, Amber, TextAlignmentOptions.Left);
            Place(resultAmount.rectTransform, TopLeft, TopLeft, new Vector2(136f, -54f), new Vector2(500f, 22f));
            resultAmount.characterSpacing = 4f;

            var description = CreateText("Description", content, string.Empty,
                CraftingJournalFonts.BodyItalic, 19f, InkSoft, TextAlignmentOptions.TopLeft);
            Place(description.rectTransform, TopLeft, TopLeft, new Vector2(136f, -82f), new Vector2(500f, 102f));
            description.lineSpacing = 3f;

            var divider = CreateImage("Divider", content, null, new Color(Ink.r, Ink.g, Ink.b, 0.24f), Image.Type.Simple);
            Place(divider.rectTransform, TopLeft, TopLeft, new Vector2(0f, -204f), new Vector2(636f, 2f));

            var diamond = CreateImage("DividerDiamond", content, CraftingJournalArt.Load("Divider_Diamond"), Color.white, Image.Type.Simple);
            Place(diamond.rectTransform, TopLeft, TopLeft, new Vector2(311f, -197f), new Vector2(14f, 14f));

            var materialsLabel = CreateText("MaterialsLabel", content, "REQUIRED MATERIALS",
                CraftingJournalFonts.Display, 16f, InkSoft, TextAlignmentOptions.Left);
            Place(materialsLabel.rectTransform, TopLeft, TopLeft, new Vector2(0f, -226f), new Vector2(636f, 26f));
            materialsLabel.characterSpacing = 7f;

            var rowsRoot = (RectTransform)CreateUI("IngredientRows", content).transform;
            Place(rowsRoot, TopLeft, TopLeft, new Vector2(0f, -260f), new Vector2(636f, 232f));

            var rows = new List<CraftingIngredientRowUI>();
            for (int i = 0; i < 4; i++)
            {
                var row = BuildIngredientRow(rowsRoot, i);
                rows.Add(row);
            }

            // Craft button.
            var buttonSprite = CraftingJournalArt.Load("Button_Leather");
            var craftBackground = CreateImage("CraftButton", content, buttonSprite, Color.white, Image.Type.Sliced, raycast: true);
            craftBackground.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            craftBackground.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            craftBackground.rectTransform.pivot = new Vector2(0.5f, 0f);
            craftBackground.rectTransform.anchoredPosition = new Vector2(0f, 26f);
            craftBackground.rectTransform.sizeDelta = new Vector2(360f, 64f);
            var craftButton = AddButton(craftBackground, ButtonColors());
            var craftLabel = CreateText("CraftLabel", craftBackground.transform, "CRAFT",
                CraftingJournalFonts.Display, 24f, ParchmentLabel, TextAlignmentOptions.Center);
            Stretch(craftLabel.rectTransform);
            craftLabel.characterSpacing = 6f;

            var pageNumber = CreateText("PageNumber", content, string.Empty,
                CraftingJournalFonts.BodyItalic, 18f, new Color(Ink.r, Ink.g, Ink.b, 0.55f), TextAlignmentOptions.Right);
            pageNumber.rectTransform.anchorMin = new Vector2(1f, 0f);
            pageNumber.rectTransform.anchorMax = new Vector2(1f, 0f);
            pageNumber.rectTransform.pivot = new Vector2(1f, 0f);
            pageNumber.rectTransform.anchoredPosition = new Vector2(-4f, 18f);
            pageNumber.rectTransform.sizeDelta = new Vector2(90f, 26f);

            // Empty page state.
            var emptyRoot = (RectTransform)CreateUI("EmptyState", pageRoot).transform;
            Stretch(emptyRoot);
            var emptyLine = CreateImage("EmptyRule", emptyRoot, null, new Color(Ink.r, Ink.g, Ink.b, 0.18f), Image.Type.Simple);
            Place(emptyLine.rectTransform, Center, Center, new Vector2(0f, 46f), new Vector2(260f, 2f));
            var emptyText = CreateText("EmptyText", emptyRoot,
                "This page is blank.\nNew recipes are discovered on future expeditions.",
                CraftingJournalFonts.BodyItalic, 24f, InkSoft, TextAlignmentOptions.Center);
            Place(emptyText.rectTransform, Center, Center, new Vector2(0f, -24f), new Vector2(470f, 150f));
            emptyText.lineSpacing = 8f;
            emptyRoot.gameObject.SetActive(false);

            var page = pageRoot.gameObject.AddComponent<CraftingPageUI>();
            var so = new SerializedObject(page);
            so.FindProperty("contentGroup").objectReferenceValue = contentGroup;
            so.FindProperty("contentRect").objectReferenceValue = content;
            so.FindProperty("contentRoot").objectReferenceValue = content.gameObject;
            so.FindProperty("emptyStateRoot").objectReferenceValue = emptyRoot.gameObject;
            so.FindProperty("emptyStateText").objectReferenceValue = emptyText;
            so.FindProperty("itemIcon").objectReferenceValue = icon;
            so.FindProperty("itemNameText").objectReferenceValue = itemName;
            so.FindProperty("descriptionText").objectReferenceValue = description;
            so.FindProperty("resultAmountText").objectReferenceValue = resultAmount;
            so.FindProperty("craftButton").objectReferenceValue = craftButton;
            so.FindProperty("craftButtonLabel").objectReferenceValue = craftLabel;
            so.FindProperty("pageNumberText").objectReferenceValue = pageNumber;

            var rowsProperty = so.FindProperty("ingredientRows");
            rowsProperty.arraySize = rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                rowsProperty.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            return new PageParts { Page = page };
        }

        private static CraftingIngredientRowUI BuildIngredientRow(RectTransform parent, int index)
        {
            var rowRoot = (RectTransform)CreateUI("Row_" + index, parent).transform;
            Place(rowRoot, TopLeft, TopLeft, new Vector2(0f, -index * 58f), new Vector2(636f, 54f));

            if (index < 3)
            {
                var separator = CreateImage("Separator", rowRoot, null, new Color(Ink.r, Ink.g, Ink.b, 0.10f), Image.Type.Simple);
                separator.rectTransform.anchorMin = new Vector2(0f, 0f);
                separator.rectTransform.anchorMax = new Vector2(1f, 0f);
                separator.rectTransform.pivot = new Vector2(0.5f, 0f);
                separator.rectTransform.anchoredPosition = Vector2.zero;
                separator.rectTransform.sizeDelta = new Vector2(0f, 1f);
            }

            var icon = CreateImage("Icon", rowRoot, null, Color.white, Image.Type.Simple);
            Place(icon.rectTransform, TopLeft, TopLeft, new Vector2(4f, -5f), new Vector2(44f, 44f));

            var nameText = CreateText("Name", rowRoot, "MATERIAL",
                CraftingJournalFonts.Display, 19f, Ink, TextAlignmentOptions.Left);
            Place(nameText.rectTransform, TopLeft, TopLeft, new Vector2(60f, -8f), new Vector2(306f, 36f));
            nameText.characterSpacing = 1f;

            var amountText = CreateText("Required", rowRoot, "x1",
                CraftingJournalFonts.Body, 20f, Ink, TextAlignmentOptions.Right);
            Place(amountText.rectTransform, TopLeft, TopLeft, new Vector2(372f, -8f), new Vector2(74f, 36f));

            var ownedText = CreateText("Owned", rowRoot, "0 owned",
                CraftingJournalFonts.BodyItalic, 15f, InkSoft, TextAlignmentOptions.Right);
            Place(ownedText.rectTransform, TopLeft, TopLeft, new Vector2(448f, -11f), new Vector2(184f, 30f));

            var row = rowRoot.gameObject.AddComponent<CraftingIngredientRowUI>();
            var so = new SerializedObject(row);
            so.FindProperty("iconImage").objectReferenceValue = icon;
            so.FindProperty("nameText").objectReferenceValue = nameText;
            so.FindProperty("amountText").objectReferenceValue = amountText;
            so.FindProperty("ownedText").objectReferenceValue = ownedText;
            so.ApplyModifiedPropertiesWithoutUndo();
            return row;
        }

        // ------------------------------------------------------------------ helpers

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
        private static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);

        private static GameObject CreateUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color, Image.Type type, bool raycast = false)
        {
            var go = CreateUI(name, parent);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = type;
            image.raycastTarget = raycast;
            if (sprite != null)
            {
                image.preserveAspect = false;
            }
            return image;
        }

        private static RawImage CreateRawImage(string name, Transform parent)
        {
            var go = CreateUI(name, parent);
            return go.AddComponent<RawImage>();
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, TMP_FontAsset font,
            float size, Color color, TextAlignmentOptions alignment)
        {
            var go = CreateUI(name, parent);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.font = font != null ? font : TMP_Settings.defaultFontAsset;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private static Button AddButton(Graphic target, ColorBlock colors, Selectable.Transition transition = Selectable.Transition.ColorTint)
        {
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = transition;
            button.colors = colors;
            return button;
        }

        private static Button BuildNavButton(Transform parent, string name, Sprite sprite, float x, string labelText)
        {
            var image = CreateImage(name, parent, sprite, Color.white, Image.Type.Sliced, raycast: true);
            Place(image.rectTransform, Center, Center, new Vector2(x, 16f), new Vector2(64f, 122f));
            var button = AddButton(image, ButtonColors());

            var label = CreateText("Label", image.transform, labelText,
                CraftingJournalFonts.Display, 46f, ParchmentLabel, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.margin = new Vector4(0f, 8f, 0f, 0f);
            return button;
        }

        private static ColorBlock ButtonColors()
        {
            return new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1f, 0.92f, 0.78f, 1f),
                pressedColor = new Color(0.78f, 0.70f, 0.60f, 1f),
                selectedColor = Color.white,
                disabledColor = new Color(0.55f, 0.50f, 0.44f, 0.45f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f,
            };
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Center;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static void StretchVertical(RectTransform rect, float anchorX, float width, float top, float bottom)
        {
            rect.anchorMin = new Vector2(anchorX, 0f);
            rect.anchorMax = new Vector2(anchorX, 1f);
            rect.pivot = new Vector2(anchorX, 0.5f);
            rect.offsetMin = new Vector2(anchorX > 0.5f ? -width : 0f, bottom);
            rect.offsetMax = new Vector2(anchorX > 0.5f ? 0f : width, -top);
        }

        private static void AddPrefabToActiveScene(GameObject prefab)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid())
            {
                Debug.LogWarning("[CraftingJournal] No valid active scene to add the journal to.");
                return;
            }

            var existing = GameObject.Find(CanvasName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = CanvasName;
            instance.transform.SetAsLastSibling();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            var leaf = Path.GetFileName(folder);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
