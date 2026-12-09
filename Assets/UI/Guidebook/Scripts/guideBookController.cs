using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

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

    private int currentSpreadIndex = 0;
    private GameObject activeLeftPage;
    private GameObject activeRightPage;

    private void Start()
    {
        prevButton.onClick.AddListener(PreviousSpread);
        nextButton.onClick.AddListener(NextSpread);
        RefreshBookUI();
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.G))
        {
            ToggleBook();
        }

        if (!bookRootPanel.activeSelf) return;

        if (Input.GetKeyDown(KeyCode.Q))
        {
            PreviousSpread();
        }
        else if (Input.GetKeyDown(KeyCode.E))
        {
            NextSpread();
        }
    }

    public void ToggleBook()
    {
        bool isOpening = !bookRootPanel.activeSelf;
        bookRootPanel.SetActive(isOpening);

        if (isOpening)
        {
            RefreshBookUI();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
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
