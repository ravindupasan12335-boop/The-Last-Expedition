using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(CanvasGroup))]
public class DeathScreenController : MonoBehaviour
{
    [Header("Animation Settings")]
    public float fadeDuration = 1.5f;

    [Header("Scene Names")]
    public string mainMenuSceneName = "MainMenu";

    private CanvasGroup canvasGroup;

    void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
    }

    // Automatically triggers the fade-in whenever this panel is set active
    void OnEnable()
    {
        StartCoroutine(FadeIn());
    }

    private IEnumerator FadeIn()
    {
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = true;

        float elapsedTime = 0f;

        while (elapsedTime < fadeDuration)
        {
            // Uses unscaledDeltaTime so the fade works even if Time.timeScale = 0 (game paused)
            elapsedTime += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Clamp01(elapsedTime / fadeDuration);
            yield return null;
        }

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true; // Enables button clicks once visible
    }

    public void OnLoadGameClicked()
    {
        Time.timeScale = 1f; // Unpause game if paused
        // Last save of this map if there is one, else start the map again.
        string scene = SceneManager.GetActiveScene().name;
        if (SaveSystem.HasSave(scene)) SaveSystem.LoadScene(scene);
        else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void OnMainMenuClicked()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneName);
    }
}