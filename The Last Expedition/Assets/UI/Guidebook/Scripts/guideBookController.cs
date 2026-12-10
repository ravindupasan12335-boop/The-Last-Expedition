using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Nandun's guide book. T opens / closes it, Q / E (or the arrow keys, or the buttons) turn the spreads, Esc closes it.
/// While it is open it counts as a menu like the backpack and the crafting journal: player controls stop
/// (InventoryUI.OtherMenuOpen), the crosshair hides (MenuHud) and the mouse is free; closing puts the mouse back.
/// </summary>
public class GuideBookController : MonoBehaviour
{
    [Header("Page Prefabs (Order = Page 1, Page 2, etc.)")]
    public List<GameObject> pagePrefabs = new List<GameObject>();

    [Header("UI Containers")]
    public GameObject bookRootPanel;
    public Transform leftPageContainer;
    public Transform rightPageContainer;
    public Button prevButton;
    public Button nextButton;
    public TextMeshProUGUI pageCounterText;

    [Header("Keys")]
    [Tooltip("Opens / closes the guide book. G is taken (put down / throw), so it is T.")]
    public KeyCode toggleKey = KeyCode.T;

    private int currentSpreadIndex = 0;
    private GameObject activeLeftPage;
    private GameObject activeRightPage;

    private bool isOpen;
    private CursorLockMode cursorBefore;
    private bool cursorVisibleBefore;

    private void Start()
    {
        prevButton.onClick.AddListener(PreviousSpread);
        nextButton.onClick.AddListener(NextSpread);
        bookRootPanel.SetActive(false);   // closed when the game starts
        RefreshBookUI();
    }

    private void Update()
    {
        if (GameInput.GetKeyDown(toggleKey))
        {
            if (isOpen) Close();
            else if (!InventoryUI.AnyOpen && !MenuHud.AnyOpen && Time.timeScale > 0f) Open();   // not over another menu or the pause menu
            return;
        }

        if (!isOpen) return;

        if (GameInput.GetKeyDown(KeyCode.Escape)) { Close(); return; }

        if (GameInput.GetKeyDown(KeyCode.Q) || GameInput.GetKeyDown(KeyCode.LeftArrow))
        {
            PreviousSpread();
        }
        else if (GameInput.GetKeyDown(KeyCode.E) || GameInput.GetKeyDown(KeyCode.RightArrow))
        {
            NextSpread();
        }
    }

    public void ToggleBook()
    {
        if (isOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (isOpen) return;
        isOpen = true;
        bookRootPanel.SetActive(true);
        InventoryUI.OtherMenuOpen = true;   // player controls stop
        MenuHud.Opened(this);               // no crosshair
        cursorBefore = Cursor.lockState;
        cursorVisibleBefore = Cursor.visible;
        RefreshBookUI();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        bookRootPanel.SetActive(false);
        InventoryUI.OtherMenuOpen = false;
        MenuHud.Closed(this);
        Cursor.lockState = cursorBefore == CursorLockMode.None ? CursorLockMode.Locked : cursorBefore;
        Cursor.visible = cursorBefore == CursorLockMode.None ? false : cursorVisibleBefore;
    }

    private void OnDisable()
    {
        if (isOpen) Close();
    }

    public void NextSpread()
    {
        int maxSpread = Mathf.CeilToInt(pagePrefabs.Count / 2f) - 1;
        if (currentSpreadIndex < maxSpread)
        {
            currentSpreadIndex++;
            RefreshBookUI();
        }
    }

    public void PreviousSpread()
    {
        if (currentSpreadIndex > 0)
        {
            currentSpreadIndex--;
            RefreshBookUI();
        }
    }

    private void RefreshBookUI()
    {
        // 1. Destroy previously displayed pages
        if (activeLeftPage != null) Destroy(activeLeftPage);
        if (activeRightPage != null) Destroy(activeRightPage);

        int leftIndex = currentSpreadIndex * 2;
        int rightIndex = leftIndex + 1;

        // 2. Instantiate new Left Page prefab
        if (leftIndex < pagePrefabs.Count && pagePrefabs[leftIndex] != null)
        {
            activeLeftPage = Instantiate(pagePrefabs[leftIndex], leftPageContainer);
        }

        // 3. Instantiate new Right Page prefab
        if (rightIndex < pagePrefabs.Count && pagePrefabs[rightIndex] != null)
        {
            activeRightPage = Instantiate(pagePrefabs[rightIndex], rightPageContainer);
        }

        // 4. Update Counter & Buttons
        int displayLeft = leftIndex + 1;
        int displayRight = Mathf.Min(rightIndex + 1, pagePrefabs.Count);
        pageCounterText.text = $"PAGES {displayLeft}-{displayRight} OF {pagePrefabs.Count}";

        int maxSpread = Mathf.CeilToInt(pagePrefabs.Count / 2f) - 1;
        prevButton.interactable = currentSpreadIndex > 0;
        nextButton.interactable = currentSpreadIndex < maxSpread;
    }
}
