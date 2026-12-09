using System;
using System.Collections;
using System.Collections.Generic;
using LastExpedition.UI.Inventory;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastExpedition.UI.Crafting
{
    /// <summary>
    /// Opens an illustrated open journal. In its default mode every page shows one recipe:
    /// name, short description, required materials with amounts and a craft button.
    ///
    /// The same component can turn the journal into a guidebook: objects named "GuideBook"
    /// (or with <see cref="useGuidebookPages"/> ticked) show the 8 handwritten pages from
    /// <see cref="guidePages"/> instead of recipes, laid out two pages per spread.
    ///
    /// Because the book only has one left and one right page view, the content for all
    /// 8 pages lives here; each spread simply binds the matching pair of entries.
    ///
    /// Controls:
    ///   C            open / close the crafting journal
    ///   G            open / close the guidebook
    ///   Left/Right   turn to the previous / next spread
    ///   ESC          close
    /// </summary>
    public class CraftingJournalUIController : MonoBehaviour
    {
        public const int GuidePageCount = 8;

        [Header("Root")]
        [SerializeField] private GameObject journalRoot;
        [SerializeField] private CanvasGroup journalCanvasGroup;

        [Header("Data")]
        [SerializeField] private CraftingRecipeDatabase recipeDatabase;

        [Header("Guidebook")]
        [Tooltip("Show the 8 guide pages below instead of recipes. Auto-enabled when this object is named GuideBook.")]
        [SerializeField] private bool useGuidebookPages;
        [Tooltip("Key that opens/closes the guidebook. The crafting journal always uses C.")]
        [SerializeField] private Key guidebookToggleKey = Key.G;
        [Tooltip("The 8 pages of the guidebook. Each entry is written individually.")]
        [SerializeField] private GuidePageContent[] guidePages = new GuidePageContent[GuidePageCount];

        [Header("Pages")]
        [SerializeField] private CraftingPageUI leftPage;
        [SerializeField] private CraftingPageUI rightPage;

        [Header("Navigation")]
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button backdropButton;
        [SerializeField] private TMP_Text pageRangeText;
        [SerializeField] private TMP_Text feedbackText;

        [Header("Background Blur")]
        [SerializeField] private RawImage blurLayer;
        [SerializeField] private Material blurMaterial;
        [SerializeField, Range(1, 6)] private int blurIterations = 4;
        [SerializeField, Range(0.5f, 3f)] private float blurSpread = 1.4f;

        [Header("Behavior")]
        [SerializeField] private bool startOpen;
        [SerializeField] private float fadeDuration = 0.2f;
        [SerializeField] private float pageTurnDuration = 0.18f;
        [SerializeField] private float feedbackDuration = 2.4f;

        private int _spreadIndex;
        private bool _isOpen;
        private bool _isTurning;

        private Coroutine _fadeCoroutine;
        private Coroutine _turnCoroutine;
        private Coroutine _feedbackCoroutine;

        private CursorLockMode _previousCursorLockMode;
        private bool _previousCursorVisible;

        private InventoryUIController _inventoryController;

        private RenderTexture _blurredTexture;
        private Material _runtimeBlurMaterial;

        public bool IsOpen => _isOpen;

        /// <summary>True when this controller shows guidebook pages instead of recipes.</summary>
        public bool IsGuidebook => UsesGuidebook;

        /// <summary>Number of pages in the guidebook (two pages are visible per spread).</summary>
        public int GuidebookPageCount => GuidePageCount;

        /// <summary>Returns the content authored for one guide page (0-based).</summary>
        public GuidePageContent GetGuidePage(int pageIndex)
        {
            EnsureGuidePageArray();
            return pageIndex >= 0 && pageIndex < guidePages.Length ? guidePages[pageIndex] : default;
        }

        /// <summary>Replaces the content of one guide page (0-based) at runtime.</summary>
        public void SetGuidePage(int pageIndex, GuidePageContent content)
        {
            EnsureGuidePageArray();
            if (pageIndex < 0 || pageIndex >= guidePages.Length) return;

            guidePages[pageIndex] = content;
            if (_isOpen && UsesGuidebook)
            {
                RefreshSpread(animate: false);
            }
        }

        /// <summary>Replaces the content of one guide page (0-based) at runtime.</summary>
        public void SetGuidePage(int pageIndex, string title, string body)
        {
            SetGuidePage(pageIndex, new GuidePageContent(title, body));
        }

        private bool UsesGuidebook =>
            useGuidebookPages ||
            (!string.IsNullOrEmpty(gameObject.name) &&
             gameObject.name.IndexOf("guide", StringComparison.OrdinalIgnoreCase) >= 0);

        private int RecipeCount =>
            recipeDatabase != null && recipeDatabase.Recipes != null ? recipeDatabase.Recipes.Count : 0;

        private int PageCount => UsesGuidebook ? GuidePageCount : RecipeCount;

        private int SpreadCount => Mathf.Max(1, Mathf.CeilToInt(PageCount / 2f));

        private void OnValidate()
        {
            EnsureGuidePageArray();
        }

        private void Awake()
        {
            EnsureGuidePageArray();

            _inventoryController = FindAnyObjectByType<InventoryUIController>();

            if (journalCanvasGroup == null && journalRoot != null)
            {
                journalCanvasGroup = journalRoot.GetComponent<CanvasGroup>();
            }

            if (UsesGuidebook && journalRoot != null)
            {
                if (leftPage == null)
                {
                    var left = journalRoot.transform.Find("Book/LeftPage");
                    if (left != null) leftPage = left.GetComponent<CraftingPageUI>();
                }

                if (rightPage == null)
                {
                    var right = journalRoot.transform.Find("Book/RightPage");
                    if (right != null) rightPage = right.GetComponent<CraftingPageUI>();
                }
            }

            WireButton(previousButton, () => TurnPage(-1));
            WireButton(nextButton, () => TurnPage(1));
            WireButton(backdropButton, CloseJournal);

            EnsureBlurLayerSetup();
            UpdateGuidebookHint();
        }

        private void EnsureGuidePageArray()
        {
            if (guidePages == null)
            {
                guidePages = new GuidePageContent[GuidePageCount];
                return;
            }

            if (guidePages.Length != GuidePageCount)
            {
                Array.Resize(ref guidePages, GuidePageCount);
            }
        }

        private void UpdateGuidebookHint()
        {
            if (!UsesGuidebook || journalRoot == null) return;

            var hint = journalRoot.transform.Find("ControlHint");
            if (hint != null && hint.TryGetComponent<TMP_Text>(out var label))
            {
                string key = guidebookToggleKey.ToString().ToUpperInvariant();
                label.text = $"<color=#D79A4E>[{key}]</color> CLOSE      <color=#D79A4E>[Q] [E]</color> TURN PAGE";
            }
        }

        private void EnsureBlurLayerSetup()
        {
            if (blurLayer == null && journalRoot != null)
            {
                var existing = journalRoot.transform.Find("BlurLayer");
                if (existing != null)
                {
                    blurLayer = existing.GetComponent<RawImage>();
                }
            }

            if (blurLayer != null)
            {
                blurLayer.color = Color.white;
                blurLayer.raycastTarget = false;
                blurLayer.enabled = false;
            }

            if (blurMaterial != null)
            {
                _runtimeBlurMaterial = blurMaterial;
            }
            else
            {
                var shader = Shader.Find("Hidden/LastExpedition/InventoryBlur");
                if (shader != null)
                {
                    _runtimeBlurMaterial = new Material(shader);
                }
            }
        }

        private void Start()
        {
            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OnInventoryChanged += HandleInventoryChanged;
            }

            _spreadIndex = 0;
            RefreshSpread(animate: false);

            if (startOpen)
            {
                OpenJournalImmediate();
            }
            else
            {
                HideImmediate();
            }
        }

        private void OnDestroy()
        {
            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OnInventoryChanged -= HandleInventoryChanged;
            }

            ReleaseBlurredTexture();

            if (blurMaterial == null && _runtimeBlurMaterial != null)
            {
                Destroy(_runtimeBlurMaterial);
                _runtimeBlurMaterial = null;
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            var toggleKey = UsesGuidebook ? keyboard[guidebookToggleKey] : keyboard.cKey;
            if (toggleKey != null && toggleKey.wasPressedThisFrame)
            {
                if (_isOpen) CloseJournal();
                else OpenJournal();
                return;
            }

            if (!_isOpen) return;

            if (keyboard.escapeKey.wasPressedThisFrame || keyboard.tabKey.wasPressedThisFrame)
            {
                CloseJournal();
                return;
            }

            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.qKey.wasPressedThisFrame)
            {
                TurnPage(-1);
            }
            else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)
            {
                TurnPage(1);
            }
        }

        public void OpenJournal()
        {
            if (_isOpen) return;
            _isOpen = true;

            if (_inventoryController == null)
            {
                _inventoryController = FindAnyObjectByType<InventoryUIController>();
            }

            bool inventoryWasOpen = _inventoryController != null && _inventoryController.IsOpen;
            if (inventoryWasOpen)
            {
                _inventoryController.CloseInventory();
            }

            _previousCursorLockMode = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (journalRoot != null)
            {
                journalRoot.SetActive(true);
            }

            if (journalCanvasGroup != null)
            {
                journalCanvasGroup.alpha = 0f;
                journalCanvasGroup.interactable = true;
                journalCanvasGroup.blocksRaycasts = true;
            }

            RefreshSpread(animate: false);

            if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);
            // Snapshot the gameplay first (the journal is still invisible), so the
            // blurred backdrop never contains the journal itself. When the backpack
            // is closing, wait for its fade so it does not leak into the snapshot.
            float captureDelay = inventoryWasOpen ? Mathf.Max(fadeDuration, 0.22f) : 0f;
            _fadeCoroutine = StartCoroutine(OpenJournalRoutine(captureDelay));
        }

        private IEnumerator OpenJournalRoutine(float captureDelay)
        {
            if (captureDelay > 0f)
            {
                yield return new WaitForSecondsRealtime(captureDelay);
            }

            yield return new WaitForEndOfFrame();
            if (!_isOpen) yield break;

            CaptureAndBlurBackground();
            yield return FadeJournal(1f, () => _fadeCoroutine = null);
        }

        public void CloseJournal()
        {
            if (!_isOpen) return;
            _isOpen = false;

            Cursor.lockState = _previousCursorLockMode;
            Cursor.visible = _previousCursorVisible;

            if (journalCanvasGroup != null)
            {
                journalCanvasGroup.interactable = false;
                journalCanvasGroup.blocksRaycasts = false;
            }

            if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = StartCoroutine(FadeJournal(0f, () =>
            {
                if (journalRoot != null) journalRoot.SetActive(false);
                _fadeCoroutine = null;
            }));
        }

        public void TurnPage(int direction)
        {
            if (!_isOpen || _isTurning || direction == 0) return;

            int nextSpread = Mathf.Clamp(_spreadIndex + direction, 0, SpreadCount - 1);
            if (nextSpread == _spreadIndex) return;

            if (_turnCoroutine != null) StopCoroutine(_turnCoroutine);
            _turnCoroutine = StartCoroutine(TurnPageRoutine(direction, nextSpread));
        }

        private IEnumerator TurnPageRoutine(int direction, int nextSpread)
        {
            _isTurning = true;
            SetPageInteractable(false);

            float duration = Mathf.Max(0.01f, pageTurnDuration);
            float elapsed = 0f;
            float startOffset = direction > 0 ? -36f : 36f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t);

                SetPageVisuals(leftPage, 1f - eased, startOffset * eased);
                SetPageVisuals(rightPage, 1f - eased, startOffset * eased);
                yield return null;
            }

            _spreadIndex = nextSpread;
            RefreshSpread(animate: false);

            elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t);

                SetPageVisuals(leftPage, eased, -startOffset * (1f - eased));
                SetPageVisuals(rightPage, eased, -startOffset * (1f - eased));
                yield return null;
            }

            SetPageVisuals(leftPage, 1f, 0f);
            SetPageVisuals(rightPage, 1f, 0f);
            SetPageInteractable(true);
            _isTurning = false;
            _turnCoroutine = null;
        }

        private void RefreshSpread(bool animate)
        {
            if (UsesGuidebook)
            {
                RefreshGuideSpread();
                if (!animate)
                {
                    SetPageInteractable(true);
                }
                return;
            }

            int recipeCount = RecipeCount;
            int leftIndex = _spreadIndex * 2;
            int rightIndex = leftIndex + 1;

            var leftRecipe = recipeDatabase != null ? recipeDatabase.GetRecipe(leftIndex) : null;
            var rightRecipe = recipeDatabase != null ? recipeDatabase.GetRecipe(rightIndex) : null;

            if (leftPage != null)
            {
                leftPage.Bind(leftRecipe, GetOwned, HandleCraftRequested, leftIndex + 1);
                leftPage.SetAlpha(1f);
                SetPageVisuals(leftPage, 1f, 0f);
            }

            if (rightPage != null)
            {
                rightPage.Bind(rightRecipe, GetOwned, HandleCraftRequested, rightIndex + 1);
                rightPage.SetAlpha(1f);
                SetPageVisuals(rightPage, 1f, 0f);
            }

            if (pageRangeText != null)
            {
                if (recipeCount <= 0)
                {
                    pageRangeText.text = "NO RECIPES RECORDED";
                }
                else
                {
                    int first = leftIndex + 1;
                    int last = Mathf.Min(rightIndex + 1, recipeCount);
                    pageRangeText.text = first == last
                        ? $"PAGE {first} OF {recipeCount}"
                        : $"PAGES {first}-{last} OF {recipeCount}";
                }
            }

            if (previousButton != null) previousButton.interactable = _spreadIndex > 0;
            if (nextButton != null) nextButton.interactable = _spreadIndex < SpreadCount - 1;

            if (!animate)
            {
                SetPageInteractable(true);
            }
        }

        private void RefreshGuideSpread()
        {
            int leftIndex = _spreadIndex * 2;
            int rightIndex = leftIndex + 1;

            BindGuidePage(leftPage, leftIndex);
            BindGuidePage(rightPage, rightIndex);

            if (pageRangeText != null)
            {
                int first = leftIndex + 1;
                int last = Mathf.Min(rightIndex + 1, GuidePageCount);
                pageRangeText.text = first == last
                    ? $"PAGE {first} OF {GuidePageCount}"
                    : $"PAGES {first}-{last} OF {GuidePageCount}";
            }

            if (previousButton != null) previousButton.interactable = _spreadIndex > 0;
            if (nextButton != null) nextButton.interactable = _spreadIndex < SpreadCount - 1;
        }

        private void BindGuidePage(CraftingPageUI page, int index)
        {
            if (page == null) return;

            GuidePageContent content = guidePages != null && index >= 0 && index < guidePages.Length
                ? guidePages[index]
                : default;

            page.BindGuide(content, index + 1);
            page.SetAlpha(1f);
            SetPageVisuals(page, 1f, 0f);
        }

        private void HandleCraftRequested(CraftingRecipeData recipe)
        {
            if (recipe == null || recipe.ResultItem == null) return;

            if (InventoryManager.Instance == null)
            {
                ShowFeedback("No backpack available.", isError: true);
                return;
            }

            if (!HasAllIngredients(recipe))
            {
                ShowFeedback("Not enough materials.", isError: true);
                RefreshSpread(animate: false);
                return;
            }

            // Check space first so materials are not consumed for a failed craft.
            if (!InventoryManager.Instance.CanAddItem(recipe.ResultItem, recipe.ResultAmount))
            {
                ShowFeedback("Backpack is full.", isError: true);
                RefreshSpread(animate: false);
                return;
            }

            if (!InventoryManager.Instance.AddItem(recipe.ResultItem, recipe.ResultAmount))
            {
                ShowFeedback("Backpack is full.", isError: true);
                RefreshSpread(animate: false);
                return;
            }

            foreach (var ingredient in recipe.Ingredients)
            {
                if (ingredient.Item == null) continue;
                InventoryManager.Instance.RemoveItem(ingredient.Item, ingredient.Amount);
            }

            int amount = recipe.ResultAmount;
            string itemName = recipe.ResultItem.ItemName;
            ShowFeedback(amount > 1 ? $"Crafted {itemName} x{amount}." : $"Crafted {itemName}.", isError: false);
            RefreshSpread(animate: false);
        }

        private bool HasAllIngredients(CraftingRecipeData recipe)
        {
            if (recipe.Ingredients == null) return true;

            foreach (var ingredient in recipe.Ingredients)
            {
                if (ingredient.Item == null) continue;
                if (InventoryManager.Instance.GetItemCount(ingredient.Item) < ingredient.Amount)
                {
                    return false;
                }
            }
            return true;
        }

        private int GetOwned(InventoryItemData item)
        {
            return InventoryManager.Instance != null ? InventoryManager.Instance.GetItemCount(item) : 0;
        }

        private void HandleInventoryChanged()
        {
            if (_isOpen)
            {
                RefreshSpread(animate: false);
            }
        }

        private void ShowFeedback(string message, bool isError)
        {
            if (feedbackText == null) return;

            feedbackText.text = message.ToUpperInvariant();
            feedbackText.color = isError
                ? new Color(0.72f, 0.24f, 0.14f, 1f)
                : new Color(0.24f, 0.38f, 0.19f, 1f);

            if (_feedbackCoroutine != null) StopCoroutine(_feedbackCoroutine);
            _feedbackCoroutine = StartCoroutine(ClearFeedbackAfterDelay());
        }

        private IEnumerator ClearFeedbackAfterDelay()
        {
            yield return new WaitForSecondsRealtime(feedbackDuration);
            if (feedbackText != null) feedbackText.text = string.Empty;
            _feedbackCoroutine = null;
        }

        private void CaptureAndBlurBackground()
        {
            if (blurLayer == null || Screen.width <= 0 || Screen.height <= 0) return;

            var fullRt = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.Default);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(fullRt);

            int downWidth = Mathf.Max(64, Screen.width / 4);
            int downHeight = Mathf.Max(64, Screen.height / 4);

            EnsureBlurredTexture(downWidth, downHeight);

            if (_runtimeBlurMaterial != null)
            {
                var tempRt = RenderTexture.GetTemporary(downWidth, downHeight, 0, RenderTextureFormat.Default);
                Graphics.Blit(fullRt, _blurredTexture);

                for (int i = 0; i < blurIterations; i++)
                {
                    _runtimeBlurMaterial.SetFloat("_BlurOffset", blurSpread + i * 0.65f);
                    Graphics.Blit(_blurredTexture, tempRt, _runtimeBlurMaterial);
                    Graphics.Blit(tempRt, _blurredTexture, _runtimeBlurMaterial);
                }

                RenderTexture.ReleaseTemporary(tempRt);
            }
            else
            {
                Graphics.Blit(fullRt, _blurredTexture);
            }

            RenderTexture.ReleaseTemporary(fullRt);

            blurLayer.texture = _blurredTexture;
            blurLayer.uvRect = SystemInfo.graphicsUVStartsAtTop
                ? new Rect(0f, 1f, 1f, -1f)
                : new Rect(0f, 0f, 1f, 1f);
            blurLayer.enabled = true;
        }

        private void EnsureBlurredTexture(int width, int height)
        {
            if (_blurredTexture != null && (_blurredTexture.width != width || _blurredTexture.height != height))
            {
                ReleaseBlurredTexture();
            }

            if (_blurredTexture == null)
            {
                _blurredTexture = new RenderTexture(width, height, 0, RenderTextureFormat.Default)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                _blurredTexture.Create();
            }
        }

        private void ReleaseBlurredTexture()
        {
            if (_blurredTexture != null)
            {
                if (blurLayer != null && blurLayer.texture == _blurredTexture)
                {
                    blurLayer.texture = null;
                    blurLayer.enabled = false;
                }
                _blurredTexture.Release();
                Destroy(_blurredTexture);
                _blurredTexture = null;
            }
        }

        private IEnumerator FadeJournal(float targetAlpha, System.Action onComplete)
        {
            float startAlpha = journalCanvasGroup != null ? journalCanvasGroup.alpha : 0f;
            float duration = Mathf.Max(0.01f, fadeDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                if (journalCanvasGroup != null)
                {
                    journalCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, eased);
                }
                yield return null;
            }

            if (journalCanvasGroup != null) journalCanvasGroup.alpha = targetAlpha;
            onComplete?.Invoke();
        }

        private void OpenJournalImmediate()
        {
            _isOpen = true;
            _previousCursorLockMode = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (journalRoot != null) journalRoot.SetActive(true);
            if (journalCanvasGroup != null)
            {
                journalCanvasGroup.alpha = 0f;
                journalCanvasGroup.interactable = true;
                journalCanvasGroup.blocksRaycasts = true;
            }

            RefreshSpread(animate: false);

            if (_fadeCoroutine != null) StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = StartCoroutine(OpenJournalRoutine(0f));
        }

        private void HideImmediate()
        {
            _isOpen = false;
            if (journalCanvasGroup != null)
            {
                journalCanvasGroup.alpha = 0f;
                journalCanvasGroup.interactable = false;
                journalCanvasGroup.blocksRaycasts = false;
            }
            if (journalRoot != null) journalRoot.SetActive(false);
        }

        private void SetPageInteractable(bool interactable)
        {
            if (leftPage != null) leftPage.SetInteractable(interactable);
            if (rightPage != null) rightPage.SetInteractable(interactable);
        }

        private static void SetPageVisuals(CraftingPageUI page, float alpha, float horizontalOffset)
        {
            if (page == null) return;
            page.SetAlpha(alpha);
            if (page.ContentRect != null)
            {
                var pos = page.ContentRect.anchoredPosition;
                pos.x = horizontalOffset;
                page.ContentRect.anchoredPosition = pos;
            }
        }

        private static void WireButton(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null) return;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(action);
        }
    }
}
