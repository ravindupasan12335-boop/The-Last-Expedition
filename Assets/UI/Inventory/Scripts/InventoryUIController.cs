using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastExpedition.UI.Inventory
{
    /// <summary>
    /// Controls the backpack inventory overlay:
    /// - TAB opens (and closes) the inventory tab with a fade-in/fade-out animation and background blur.
    /// - ESC closes the inventory tab.
    /// - Selecting one of the 5 major pockets opens the 4-slot grid window with a zoom-in/out animation.
    /// - Selecting an item in the 4-slot grid opens the right-side description box with a zoom-in/out animation.
    /// </summary>
    public class InventoryUIController : MonoBehaviour
    {
        [Header("Root Panel")]
        [SerializeField] private GameObject inventoryRoot;

        [Header("Major Pockets (5)")]
        [SerializeField] private List<InventoryPocketButtonUI> pocketButtons = new List<InventoryPocketButtonUI>();

        [Header("4-Slot Pocket Window")]
        [SerializeField] private GameObject pocketGridPanel;
        [SerializeField] private TMP_Text pocketGridTitleText;
        [SerializeField] private TMP_Text pocketGridCountText;
        [SerializeField] private List<InventorySlotUI> slotUIs = new List<InventorySlotUI>();

        [Header("Item Description Box (Right Side)")]
        [SerializeField] private GameObject descriptionPanel;
        [SerializeField] private TMP_Text descriptionItemNameText;
        [SerializeField] private Image descriptionItemImage;
        [SerializeField] private TMP_Text descriptionBodyText;

        [Header("Background Blur")]
        [SerializeField] private RawImage blurLayer;
        [SerializeField] private Material blurMaterial;
        [SerializeField, Range(1, 6)] private int blurIterations = 4;
        [SerializeField, Range(0.5f, 3f)] private float blurSpread = 1.4f;

        [Header("Animations")]
        [SerializeField] private float tabFadeDuration = 0.22f;
        [SerializeField] private float windowZoomDuration = 0.18f;
        [SerializeField, Range(0.5f, 0.98f)] private float windowZoomStartScale = 0.82f;

        [Header("Behavior")]
        [SerializeField] private bool startOpen = false;

        private bool _isOpen;
        private bool _hasPocketSelected;
        private InventoryPocketType _selectedPocket = InventoryPocketType.FrontPocket;
        private int _selectedSlotIndex = -1;

        private CursorLockMode _previousCursorLockMode;
        private bool _previousCursorVisible;

        private CanvasGroup _rootCanvasGroup;
        private CanvasGroup _pocketGridCanvasGroup;
        private CanvasGroup _descriptionCanvasGroup;

        private Coroutine _tabFadeCoroutine;
        private Coroutine _pocketGridZoomCoroutine;
        private Coroutine _descriptionZoomCoroutine;

        private bool _pocketGridTargetVisible;
        private bool _descriptionTargetVisible;

        private RenderTexture _blurredTexture;
        private Material _runtimeBlurMaterial;

        public bool IsOpen => _isOpen;

        // ---- Hooks for another inventory driving this UI (see BackpackInventoryBridge) ----

        /// <summary>Return false to stop TAB from opening the inventory right now.</summary>
        public Func<bool> canOpen;
        /// <summary>Return true to ignore TAB / ESC this frame (e.g. another window uses ESC).</summary>
        public Func<bool> keysBlocked;
        /// <summary>Raised after the inventory opened (true) or started closing (false).</summary>
        public event Action<bool> OpenStateChanged;
        /// <summary>Raised whenever the selected pocket / slot or the shown item changes.</summary>
        public event Action SelectionChanged;

        public GameObject InventoryRoot => inventoryRoot;
        public GameObject PocketGridPanel => pocketGridPanel;
        /// <summary>The pocket whose slots are shown (only meaningful while HasPocketSelected).</summary>
        public InventoryPocketType SelectedPocket => _selectedPocket;
        public bool HasPocketSelected => _hasPocketSelected;
        public GameObject DescriptionPanel => descriptionPanel;
        public TMP_Text DescriptionBodyText => descriptionBodyText;

        /// <summary>The selected pocket slot, if it holds an item.</summary>
        public bool TryGetSelectedSlot(out InventoryPocketType pocket, out int slotIndex)
        {
            pocket = _selectedPocket;
            slotIndex = _selectedSlotIndex;
            if (!_hasPocketSelected || _selectedSlotIndex < 0 || InventoryManager.Instance == null) return false;
            var slots = InventoryManager.Instance.GetPocketSlots(_selectedPocket);
            return _selectedSlotIndex < slots.Length && !slots[_selectedSlotIndex].IsEmpty;
        }

        /// <summary>Opens a pocket and selects one of its slots (e.g. after an item moved there).</summary>
        public void SelectPocketSlot(InventoryPocketType pocket, int slotIndex)
        {
            if (!_hasPocketSelected || pocket != _selectedPocket) SelectPocket(pocket);
            SelectSlot(slotIndex);
        }

        public void InitializeReferences(
            GameObject root,
            List<InventoryPocketButtonUI> pockets,
            GameObject gridPanel,
            TMP_Text gridTitle,
            TMP_Text gridCount,
            List<InventorySlotUI> slots,
            GameObject descPanel,
            TMP_Text descName,
            Image descImage,
            TMP_Text descBody)
        {
            inventoryRoot = root;
            pocketButtons = pockets;
            pocketGridPanel = gridPanel;
            pocketGridTitleText = gridTitle;
            pocketGridCountText = gridCount;
            slotUIs = slots;
            descriptionPanel = descPanel;
            descriptionItemNameText = descName;
            descriptionItemImage = descImage;
            descriptionBodyText = descBody;

            CacheAnimationComponents();
        }

        private void Awake()
        {
            CacheAnimationComponents();
            EnsureBlurLayerSetup();
        }

        private void CacheAnimationComponents()
        {
            if (inventoryRoot != null)
            {
                _rootCanvasGroup = GetOrAddCanvasGroup(inventoryRoot);
            }
            if (pocketGridPanel != null)
            {
                _pocketGridCanvasGroup = GetOrAddCanvasGroup(pocketGridPanel);
            }
            if (descriptionPanel != null)
            {
                _descriptionCanvasGroup = GetOrAddCanvasGroup(descriptionPanel);
            }
        }

        private static CanvasGroup GetOrAddCanvasGroup(GameObject target)
        {
            var cg = target.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = target.AddComponent<CanvasGroup>();
            }
            return cg;
        }

        private void EnsureBlurLayerSetup()
        {
            if (blurLayer == null && inventoryRoot != null)
            {
                var existing = inventoryRoot.transform.Find("BlurLayer");
                if (existing != null)
                {
                    blurLayer = existing.GetComponent<RawImage>();
                }
                else
                {
                    var blurGo = new GameObject("BlurLayer", typeof(RectTransform), typeof(RawImage));
                    blurGo.transform.SetParent(inventoryRoot.transform, false);
                    blurGo.transform.SetAsFirstSibling();

                    var rt = blurGo.GetComponent<RectTransform>();
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;

                    blurLayer = blurGo.GetComponent<RawImage>();
                    blurLayer.raycastTarget = false;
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
                InventoryManager.Instance.OnInventoryChanged += RefreshAll;
            }

            foreach (var pocketBtn in pocketButtons)
            {
                if (pocketBtn != null)
                {
                    pocketBtn.Bind(SelectPocket);
                }
            }

            _hasPocketSelected = false;
            _selectedSlotIndex = -1;

            if (startOpen)
            {
                OpenInventoryImmediate();
            }
            else
            {
                HideInventoryImmediate();
            }
        }

        private void OnDestroy()
        {
            if (InventoryManager.Instance != null)
            {
                InventoryManager.Instance.OnInventoryChanged -= RefreshAll;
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

            if (keysBlocked != null && keysBlocked()) return;

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                if (_isOpen)
                {
                    CloseInventory();
                }
                else if (canOpen == null || canOpen())
                {
                    OpenInventory();
                }
            }
            else if (_isOpen && keyboard.escapeKey.wasPressedThisFrame)
            {
                CloseInventory();
            }
        }

        public void OpenInventory()
        {
            if (_isOpen) return;

            _isOpen = true;
            MenuHud.Opened(this);
            _previousCursorLockMode = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            bool needsCapture = inventoryRoot != null && (!inventoryRoot.activeSelf || (_rootCanvasGroup != null && _rootCanvasGroup.alpha <= 0.01f));

            if (inventoryRoot != null)
            {
                inventoryRoot.SetActive(true);
                if (_rootCanvasGroup != null)
                {
                    if (needsCapture)
                    {
                        _rootCanvasGroup.alpha = 0f;
                    }
                    _rootCanvasGroup.interactable = true;
                    _rootCanvasGroup.blocksRaycasts = true;
                }
            }

            if (pocketGridPanel != null)
            {
                _pocketGridTargetVisible = _hasPocketSelected;
                pocketGridPanel.SetActive(_hasPocketSelected);
                if (_hasPocketSelected)
                {
                    pocketGridPanel.transform.localScale = Vector3.one;
                    if (_pocketGridCanvasGroup != null) _pocketGridCanvasGroup.alpha = 1f;
                }
            }

            if (descriptionPanel != null)
            {
                bool showDesc = _hasPocketSelected && _selectedSlotIndex >= 0;
                _descriptionTargetVisible = showDesc;
                descriptionPanel.SetActive(showDesc);
                if (showDesc)
                {
                    descriptionPanel.transform.localScale = Vector3.one;
                    if (_descriptionCanvasGroup != null) _descriptionCanvasGroup.alpha = 1f;
                }
            }

            RefreshAll(animateWindows: false);

            if (_tabFadeCoroutine != null)
            {
                StopCoroutine(_tabFadeCoroutine);
            }
            _tabFadeCoroutine = StartCoroutine(OpenInventoryRoutine(captureBackground: needsCapture));
            OpenStateChanged?.Invoke(true);
        }

        public void CloseInventory()
        {
            if (!_isOpen) return;

            _isOpen = false;
            MenuHud.Closed(this);
            Cursor.lockState = _previousCursorLockMode;
            Cursor.visible = _previousCursorVisible;

            if (_rootCanvasGroup != null)
            {
                _rootCanvasGroup.interactable = false;
                _rootCanvasGroup.blocksRaycasts = false;
            }

            if (_tabFadeCoroutine != null)
            {
                StopCoroutine(_tabFadeCoroutine);
            }
            _tabFadeCoroutine = StartCoroutine(AnimateTabFade(targetAlpha: 0f, disableRootOnFinish: true));
            OpenStateChanged?.Invoke(false);
        }

        private IEnumerator OpenInventoryRoutine(bool captureBackground)
        {
            if (captureBackground)
            {
                yield return new WaitForEndOfFrame();
                if (!_isOpen) yield break;
                CaptureAndBlurBackground();
                MenuHud.Covered(this);
            }

            yield return AnimateTabFade(targetAlpha: 1f, disableRootOnFinish: false);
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

        private void OpenInventoryImmediate()
        {
            _isOpen = true;
            MenuHud.Opened(this);
            _previousCursorLockMode = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (inventoryRoot != null)
            {
                inventoryRoot.SetActive(true);
                if (_rootCanvasGroup != null)
                {
                    _rootCanvasGroup.alpha = 1f;
                    _rootCanvasGroup.interactable = true;
                    _rootCanvasGroup.blocksRaycasts = true;
                }
            }

            _pocketGridTargetVisible = _hasPocketSelected;
            if (pocketGridPanel != null)
            {
                pocketGridPanel.SetActive(_hasPocketSelected);
                pocketGridPanel.transform.localScale = Vector3.one;
                if (_pocketGridCanvasGroup != null) _pocketGridCanvasGroup.alpha = _hasPocketSelected ? 1f : 0f;
            }

            _descriptionTargetVisible = false;
            if (descriptionPanel != null)
            {
                descriptionPanel.SetActive(false);
                descriptionPanel.transform.localScale = Vector3.one * windowZoomStartScale;
                if (_descriptionCanvasGroup != null) _descriptionCanvasGroup.alpha = 0f;
            }

            RefreshAll(animateWindows: false);
        }

        private void HideInventoryImmediate()
        {
            _isOpen = false;
            MenuHud.Closed(this);
            if (_rootCanvasGroup != null)
            {
                _rootCanvasGroup.alpha = 0f;
                _rootCanvasGroup.interactable = false;
                _rootCanvasGroup.blocksRaycasts = false;
            }
            if (inventoryRoot != null)
            {
                inventoryRoot.SetActive(false);
            }

            _pocketGridTargetVisible = false;
            if (pocketGridPanel != null)
            {
                pocketGridPanel.SetActive(false);
                pocketGridPanel.transform.localScale = Vector3.one * windowZoomStartScale;
                if (_pocketGridCanvasGroup != null) _pocketGridCanvasGroup.alpha = 0f;
            }

            _descriptionTargetVisible = false;
            if (descriptionPanel != null)
            {
                descriptionPanel.SetActive(false);
                descriptionPanel.transform.localScale = Vector3.one * windowZoomStartScale;
                if (_descriptionCanvasGroup != null) _descriptionCanvasGroup.alpha = 0f;
            }
        }

        public void SelectPocket(InventoryPocketType pocket)
        {
            _hasPocketSelected = true;
            _selectedPocket = pocket;
            _selectedSlotIndex = -1;

            RefreshPocketButtons();
            RefreshSlots(animateWindow: true, replayIfOpen: true);
            RefreshDescriptionBox(animateWindow: true);
        }

        public void SelectSlot(int slotIndex)
        {
            if (!_hasPocketSelected || InventoryManager.Instance == null) return;

            var slots = InventoryManager.Instance.GetPocketSlots(_selectedPocket);
            if (slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex].IsEmpty)
            {
                _selectedSlotIndex = -1;
            }
            else
            {
                _selectedSlotIndex = slotIndex;
            }

            RefreshSlots(animateWindow: false, replayIfOpen: false);
            RefreshDescriptionBox(animateWindow: true);
        }

        public void RefreshAll()
        {
            RefreshAll(animateWindows: _isOpen);
        }

        private void RefreshAll(bool animateWindows)
        {
            RefreshPocketButtons();
            RefreshSlots(animateWindow: animateWindows, replayIfOpen: false);
            RefreshDescriptionBox(animateWindow: animateWindows);
        }

        private void RefreshPocketButtons()
        {
            var manager = InventoryManager.Instance;
            foreach (var pocketBtn in pocketButtons)
            {
                if (pocketBtn == null) continue;
                bool isSelected = _hasPocketSelected && pocketBtn.PocketType == _selectedPocket;
                pocketBtn.SetSelected(isSelected);

                pocketBtn.SetLabel(InventoryManager.GetPocketDisplayName(pocketBtn.PocketType));

                if (manager != null)
                {
                    int used = manager.GetPocketUsedSlots(pocketBtn.PocketType);
                    int length = manager.GetPocketSlots(pocketBtn.PocketType).Length;
                    int total = length > 0 ? length : InventoryManager.SlotsPerPocket;   // each pocket's own size (Bag 12, Food 6...)
                    pocketBtn.SetItemCount(used, total);
                }
            }
        }

        private void RefreshSlots(bool animateWindow, bool replayIfOpen)
        {
            if (pocketGridPanel != null)
            {
                if (animateWindow)
                {
                    SetPocketGridVisible(_hasPocketSelected, replayIfOpen);
                }
                else
                {
                    _pocketGridTargetVisible = _hasPocketSelected;
                    pocketGridPanel.SetActive(_hasPocketSelected);
                }
            }

            if (!_hasPocketSelected || InventoryManager.Instance == null) return;

            int used = InventoryManager.Instance.GetPocketUsedSlots(_selectedPocket);
            var slots = InventoryManager.Instance.GetPocketSlots(_selectedPocket);
            int slotCount = slots.Length > 0 ? slots.Length : InventoryManager.SlotsPerPocket;
            if (pocketGridTitleText != null)
            {
                pocketGridTitleText.text = InventoryManager.GetPocketDisplayName(_selectedPocket);
            }
            if (pocketGridCountText != null)
            {
                pocketGridCountText.text = $"({used} / {slotCount} slots)";
            }

            EnsureSlotUICount(slotCount, InventoryManager.GetPocketColumns(_selectedPocket));
            for (int i = 0; i < slotUIs.Count; i++)
            {
                if (slotUIs[i] == null) continue;

                bool withinLimit = i < slotCount;
                slotUIs[i].gameObject.SetActive(withinLimit);
                if (!withinLimit) continue;

                var data = i < slots.Length ? slots[i] : null;
                bool isSelected = i == _selectedSlotIndex;
                slotUIs[i].Bind(data, i, isSelected, SelectSlot);
            }
        }

        // Pockets can hold more than 4 slots (e.g. many notes): extra slot cells are cloned and the grid
        // cells shrink so they all fit in the same window.
        private GridLayoutGroup _slotsGrid;
        private Vector2 _gridCellSize;
        private int _gridColumns;
        private bool _gridCached;

        private void EnsureSlotUICount(int count, int columnsOverride = 0)
        {
            InventorySlotUI template = slotUIs.Count > 0 ? slotUIs[0] : null;
            if (template == null) return;

            while (slotUIs.Count < count)
            {
                var clone = Instantiate(template, template.transform.parent);
                clone.name = $"Slot_{slotUIs.Count}";
                slotUIs.Add(clone);
            }

            if (!_gridCached)
            {
                _gridCached = true;
                _slotsGrid = template.transform.parent != null ? template.transform.parent.GetComponent<GridLayoutGroup>() : null;
                if (_slotsGrid != null)
                {
                    _gridCellSize = _slotsGrid.cellSize;
                    _gridColumns = Mathf.Max(1, _slotsGrid.constraintCount);
                }
            }
            if (_slotsGrid == null) return;

            // Each pocket can set its own shape (InventoryManager.SetPocketColumns): Hand 4 x 1, Food 3 x 2, Bag 4 x 3...
            int columns = columnsOverride > 0 ? Mathf.Min(columnsOverride, count)
                : count <= InventoryManager.SlotsPerPocket ? _gridColumns : Mathf.CeilToInt(Mathf.Sqrt(count));
            int rows = Mathf.CeilToInt(count / (float)columns);
            // the prefab's full grid area (cached once): the grid itself is resized per pocket below, so reading
            // its current size here made every pocket switch shrink the slots further until they vanished
            CachePanel();
            Vector2 area = _gridRect != null ? _gridSize0 : ((RectTransform)_slotsGrid.transform).rect.size;
            Vector2 spacing = _slotsGrid.spacing;
            RectOffset pad = _slotsGrid.padding;
            // Same slot size as the prefab's Cell Size, smaller only when that many don't fit the grid area
            float cell = Mathf.Min(_gridCellSize.x,
                (area.x - pad.horizontal - (columns - 1) * spacing.x) / columns,
                (area.y - pad.vertical - (rows - 1) * spacing.y) / rows);
            _slotsGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _slotsGrid.constraintCount = columns;
            _slotsGrid.cellSize = new Vector2(cell, cell);

            FitPocketPanel(columns, rows, cell);
            ApplyPocketLook(_selectedPocket);
        }

        // ---- The grid window's border + background fit each pocket (Bag 4 x 3, Food 3 x 2, Story 2 x 2, Hand 4 x 1)
        [Header("Pocket window shape")]
        [Tooltip("The pocket window is never narrower than this (so the title fits).")]
        [SerializeField] private float pocketPanelMinWidth = 360f;
        [Tooltip("Border / background tint of each pocket's window: Hand, Bag, Food & Medicine, Story Items, Notes.")]
        [SerializeField] private Color topFlapTint = new Color(0.85f, 0.65f, 0.35f);
        [SerializeField] private Color mainCompartmentTint = new Color(0.62f, 0.72f, 0.42f);
        [SerializeField] private Color leftSidePouchTint = new Color(0.85f, 0.42f, 0.38f);
        [SerializeField] private Color rightSidePouchTint = new Color(0.45f, 0.62f, 0.85f);
        [SerializeField] private Color frontPocketTint = new Color(0.8f, 0.8f, 0.8f);
        [Tooltip("How strongly the tint colours the border (0 = original look).")]
        [Range(0f, 1f)] [SerializeField] private float pocketTintStrength = 0.55f;

        private RectTransform _panelRect, _gridRect;
        private Vector2 _panelSize0, _panelPos0, _gridSize0;
        private Image _panelBorder, _panelBackground;
        private Color _borderColor0, _backgroundColor0;
        private bool _panelCached;

        private void CachePanel()
        {
            if (_panelCached || pocketGridPanel == null || _slotsGrid == null) return;
            _panelCached = true;
            _panelRect = pocketGridPanel.transform as RectTransform;
            _gridRect = _slotsGrid.transform as RectTransform;
            _panelSize0 = _panelRect.sizeDelta;
            _panelPos0 = _panelRect.anchoredPosition;
            _gridSize0 = _gridRect.sizeDelta;
            _panelBackground = pocketGridPanel.GetComponent<Image>();
            if (_panelBackground != null) _backgroundColor0 = _panelBackground.color;
            Transform border = pocketGridPanel.transform.Find("PanelBorder");
            _panelBorder = border != null ? border.GetComponent<Image>() : null;
            if (_panelBorder != null) _borderColor0 = _panelBorder.color;
        }

        private void FitPocketPanel(int columns, int rows, float cell)
        {
            CachePanel();
            if (_panelRect == null || _gridRect == null) return;
            Vector2 spacing = _slotsGrid.spacing;
            RectOffset pad = _slotsGrid.padding;
            Vector2 grid = new Vector2(
                columns * cell + (columns - 1) * spacing.x + pad.horizontal,
                rows * cell + (rows - 1) * spacing.y + pad.vertical);
            _gridRect.sizeDelta = grid;

            // same margins around the grid as the prefab's window (title + count above, border all around)
            Vector2 panel = grid + (_panelSize0 - _gridSize0);
            panel.x = Mathf.Max(panel.x, pocketPanelMinWidth);
            _panelRect.sizeDelta = panel;
            // keep the window's top edge where it was, so it grows / shrinks downwards
            float pivotY = _panelRect.pivot.y;
            _panelRect.anchoredPosition = _panelPos0 + new Vector2(0f, (1f - pivotY) * (_panelSize0.y - panel.y));
        }

        private void ApplyPocketLook(InventoryPocketType pocket)
        {
            CachePanel();
            Color tint;
            switch (pocket)
            {
                case InventoryPocketType.TopFlap: tint = topFlapTint; break;
                case InventoryPocketType.MainCompartment: tint = mainCompartmentTint; break;
                case InventoryPocketType.LeftSidePouch: tint = leftSidePouchTint; break;
                case InventoryPocketType.RightSidePouch: tint = rightSidePouchTint; break;
                default: tint = frontPocketTint; break;
            }
            if (_panelBorder != null)
            {
                // the prefab's border is a faint white line (22% opacity): make it a clear coloured frame
                Color c = Color.Lerp(_borderColor0, tint, pocketTintStrength);
                c.a = Mathf.Lerp(_borderColor0.a, 0.95f, pocketTintStrength);
                _panelBorder.color = c;
            }
            if (_panelBackground != null)
            {
                Color c = Color.Lerp(_backgroundColor0, tint * 0.35f, pocketTintStrength * 0.35f);
                c.a = _backgroundColor0.a;
                _panelBackground.color = c;
            }
            if (pocketGridTitleText != null) pocketGridTitleText.color = Color.Lerp(Color.white, tint, 0.6f);
        }

        private void RefreshDescriptionBox(bool animateWindow)
        {
            RefreshDescriptionBoxInternal(animateWindow);
            SelectionChanged?.Invoke();
        }

        private void RefreshDescriptionBoxInternal(bool animateWindow)
        {
            if (descriptionPanel == null) return;

            if (!_hasPocketSelected || _selectedSlotIndex < 0 || InventoryManager.Instance == null)
            {
                SetDescriptionVisible(false, animateWindow);
                return;
            }

            var slots = InventoryManager.Instance.GetPocketSlots(_selectedPocket);
            if (_selectedSlotIndex >= slots.Length || slots[_selectedSlotIndex].IsEmpty)
            {
                SetDescriptionVisible(false, animateWindow);
                return;
            }

            var item = slots[_selectedSlotIndex].item;
            if (descriptionItemNameText != null)
            {
                descriptionItemNameText.text = item.ItemName.ToUpperInvariant();
            }

            if (descriptionItemImage != null)
            {
                descriptionItemImage.sprite = item.ItemIcon;
                descriptionItemImage.enabled = item.ItemIcon != null;
                descriptionItemImage.preserveAspect = true;
            }

            if (descriptionBodyText != null)
            {
                descriptionBodyText.text = item.Description;
            }

            SetDescriptionVisible(true, animateWindow, replayIfOpen: true);
        }

        private void OnDisable()
        {
        }

        private void SetPocketGridVisible(bool visible, bool replayIfOpen)
        {
            if (pocketGridPanel == null) return;

            if (!visible && !pocketGridPanel.activeSelf)
            {
                _pocketGridTargetVisible = false;
                return;
            }

            if (visible && _pocketGridTargetVisible && pocketGridPanel.activeSelf && !replayIfOpen)
            {
                return;
            }

            _pocketGridTargetVisible = visible;
            if (_pocketGridZoomCoroutine != null)
            {
                StopCoroutine(_pocketGridZoomCoroutine);
            }

            _pocketGridZoomCoroutine = StartCoroutine(AnimateWindowZoom(
                pocketGridPanel,
                _pocketGridCanvasGroup,
                visible,
                windowZoomStartScale,
                resetBeforeAnimate: visible && replayIfOpen,
                onComplete: () => _pocketGridZoomCoroutine = null));
        }

        private void SetDescriptionVisible(bool visible, bool animateWindow, bool replayIfOpen = false)
        {
            if (descriptionPanel == null) return;

            if (!animateWindow)
            {
                _descriptionTargetVisible = visible;
                descriptionPanel.SetActive(visible);
                descriptionPanel.transform.localScale = visible ? Vector3.one : Vector3.one * windowZoomStartScale;
                if (_descriptionCanvasGroup != null)
                {
                    _descriptionCanvasGroup.alpha = visible ? 1f : 0f;
                    _descriptionCanvasGroup.interactable = visible;
                    _descriptionCanvasGroup.blocksRaycasts = visible;
                }
                return;
            }

            if (!visible && !descriptionPanel.activeSelf)
            {
                _descriptionTargetVisible = false;
                return;
            }

            if (visible && _descriptionTargetVisible && descriptionPanel.activeSelf && !replayIfOpen)
            {
                return;
            }

            _descriptionTargetVisible = visible;
            if (_descriptionZoomCoroutine != null)
            {
                StopCoroutine(_descriptionZoomCoroutine);
            }

            _descriptionZoomCoroutine = StartCoroutine(AnimateWindowZoom(
                descriptionPanel,
                _descriptionCanvasGroup,
                visible,
                windowZoomStartScale,
                resetBeforeAnimate: visible && replayIfOpen,
                onComplete: () => _descriptionZoomCoroutine = null));
        }

        private IEnumerator AnimateTabFade(float targetAlpha, bool disableRootOnFinish)
        {
            float startAlpha = _rootCanvasGroup != null ? _rootCanvasGroup.alpha : (disableRootOnFinish ? 1f : 0f);
            float duration = Mathf.Max(0.01f, tabFadeDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = EaseOutCubic(t);

                if (_rootCanvasGroup != null)
                {
                    _rootCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, eased);
                }

                yield return null;
            }

            if (_rootCanvasGroup != null)
            {
                _rootCanvasGroup.alpha = targetAlpha;
            }

            if (disableRootOnFinish && inventoryRoot != null)
            {
                inventoryRoot.SetActive(false);
                if (blurLayer != null)
                {
                    blurLayer.enabled = false;
                }
            }

            _tabFadeCoroutine = null;
        }

        private IEnumerator AnimateWindowZoom(
            GameObject panel,
            CanvasGroup cg,
            bool show,
            float initialScale,
            bool resetBeforeAnimate,
            Action onComplete)
        {
            if (show)
            {
                bool wasInactive = !panel.activeSelf;
                panel.SetActive(true);
                if (wasInactive || resetBeforeAnimate)
                {
                    panel.transform.localScale = Vector3.one * initialScale;
                    if (cg != null) cg.alpha = 0f;
                }
                if (cg != null)
                {
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }
            }
            else if (cg != null)
            {
                cg.interactable = false;
                cg.blocksRaycasts = false;
            }

            float fromScale = panel.transform.localScale.x;
            float toScale = show ? 1f : windowZoomStartScale;
            float fromAlpha = cg != null ? cg.alpha : (show ? 0f : 1f);
            float toAlpha = show ? 1f : 0f;

            float duration = show ? Mathf.Max(0.01f, windowZoomDuration) : Mathf.Max(0.01f, windowZoomDuration * 0.8f);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float scaleEased = show ? EaseOutBackSubtle(t) : EaseInCubic(t);
                float alphaEased = show ? EaseOutCubic(t) : EaseInCubic(t);

                float currentScale = Mathf.LerpUnclamped(fromScale, toScale, scaleEased);
                panel.transform.localScale = new Vector3(currentScale, currentScale, 1f);

                if (cg != null)
                {
                    cg.alpha = Mathf.Lerp(fromAlpha, toAlpha, alphaEased);
                }

                yield return null;
            }

            panel.transform.localScale = new Vector3(toScale, toScale, 1f);
            if (cg != null)
            {
                cg.alpha = toAlpha;
            }

            if (!show)
            {
                panel.SetActive(false);
            }

            onComplete?.Invoke();
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        private static float EaseInCubic(float t)
        {
            return t * t * t;
        }

        private static float EaseOutBackSubtle(float t)
        {
            const float c1 = 1.15f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }
    }
}
