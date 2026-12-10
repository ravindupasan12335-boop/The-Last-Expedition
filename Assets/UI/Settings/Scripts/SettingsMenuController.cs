using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    /// <summary>
    /// Drives the in-game settings panel: tabs, persistence, and applying the values to the
    /// renderer, quality settings and audio listener.
    /// </summary>
    public sealed class SettingsMenuController : MonoBehaviour
    {
        private const string Prefix = "settings.";

        [Header("Panel")]
        [SerializeField] private CanvasGroup panelGroup;
        [SerializeField] private float fadeDuration = 0.12f;

        [Header("Tabs")]
        [SerializeField] private Button[] tabButtons;
        [SerializeField] private TMP_Text[] tabLabels;
        [SerializeField] private Image[] tabBackdrops;
        [SerializeField] private Image[] tabUnderlines;
        [SerializeField] private GameObject[] tabPages;
        [SerializeField] private Color tabIdleColor = new Color(1f, 0.972f, 0.835f, 0.62f);
        [SerializeField] private Color tabActiveColor = new Color(1f, 0.972f, 0.835f, 1f);

        [Header("Footer")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button defaultButton;
        [SerializeField] private Button applyButton;
        [SerializeField] private TMP_Text statusText;

        [Header("Post Processing")]
        [Tooltip("Optional volume used for settings-driven effects. A dedicated global volume is created when empty.")]
        [SerializeField] private Volume postVolume;

        [Header("Behaviour")]
        [SerializeField] private bool closeOnEscape;

        private SettingsRow[] rows;
        private SettingsKeybindRow activeCapture;
        private Volume settingsVolume;
        private Coroutine fadeRoutine;
        private Coroutine statusRoutine;
        private bool initialized;
        private int activeTab;

        public bool IsOpen { get; private set; }
        public bool IsCapturingKey => activeCapture != null;

        public event Action Closed;

        /// <summary>
        /// True in The Last Expedition: rows edit GameSettings through SettingsRow.Store, and GameSettings
        /// applies everything (quality, URP asset, audio...). This controller then only runs the panel.
        /// </summary>
        private static bool Linked => SettingsRow.Store != null;

        /// <summary>Reads every row's value again (e.g. after a preset changed several values).</summary>
        public void RefreshRows()
        {
            if (rows == null) return;
            foreach (var row in rows)
            {
                if (row != null) row.Refresh();
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (!closeOnEscape || !IsOpen || IsCapturingKey) return;
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            rows = GetComponentsInChildren<SettingsRow>(true);
            foreach (var row in rows)
            {
                if (row != null) row.Bind(this);
            }

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int index = i;
                    if (tabButtons[i] == null) continue;
                    tabButtons[i].onClick.AddListener(() => SelectTab(index));
                }
            }

            if (backButton != null) backButton.onClick.AddListener(Close);
            if (applyButton != null) applyButton.onClick.AddListener(ApplySettings);
            if (defaultButton != null) defaultButton.onClick.AddListener(ResetSettings);

            SelectTab(activeTab);
            ApplyLiveSettings();
        }

        // ------------------------------------------------------------------ opening

        public void Open()
        {
            if (IsOpen) return;

            gameObject.SetActive(true);
            EnsureInitialized();

            IsOpen = true;
            if (panelGroup != null)
            {
                panelGroup.alpha = 0f;
                panelGroup.interactable = true;
                panelGroup.blocksRaycasts = true;
            }

            foreach (var row in rows)
            {
                if (row != null) row.Refresh();
            }

            SelectTab(activeTab);
            ApplyLiveSettings();
            StartFade(1f, false);
        }

        public void Close()
        {
            if (!IsOpen) return;

            CancelKeyCapture();
            IsOpen = false;

            if (panelGroup != null)
            {
                panelGroup.interactable = false;
                panelGroup.blocksRaycasts = false;
            }

            Closed?.Invoke();
            StartFade(0f, true);
        }

        private void StartFade(float target, bool deactivateAfter)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeRoutine(target, deactivateAfter));
        }

        private IEnumerator FadeRoutine(float target, bool deactivateAfter)
        {
            if (panelGroup == null)
            {
                if (deactivateAfter) gameObject.SetActive(false);
                fadeRoutine = null;
                yield break;
            }

            float start = panelGroup.alpha;
            float time = 0f;
            float duration = Mathf.Max(0.01f, fadeDuration);

            while (time < duration)
            {
                time += Time.unscaledDeltaTime;
                panelGroup.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(time / duration));
                yield return null;
            }

            panelGroup.alpha = target;
            fadeRoutine = null;

            if (deactivateAfter) gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ tabs

        private void SelectTab(int index)
        {
            if (tabPages == null || tabPages.Length == 0) return;

            activeTab = Mathf.Clamp(index, 0, tabPages.Length - 1);

            for (int i = 0; i < tabPages.Length; i++)
            {
                if (tabPages[i] != null) tabPages[i].SetActive(i == activeTab);
            }

            if (tabButtons == null) return;
            for (int i = 0; i < tabButtons.Length; i++)
            {
                if (tabLabels != null && i < tabLabels.Length && tabLabels[i] != null)
                    tabLabels[i].color = i == activeTab ? tabActiveColor : tabIdleColor;

                if (tabBackdrops != null && i < tabBackdrops.Length && tabBackdrops[i] != null)
                    tabBackdrops[i].enabled = i == activeTab;

                if (tabUnderlines != null && i < tabUnderlines.Length && tabUnderlines[i] != null)
                    tabUnderlines[i].enabled = i == activeTab;
            }
        }

        public void SetKeyCapturing(bool capturing)
        {
            // Kept for compatibility; capture state is tracked by the row that owns it.
            if (!capturing) CancelKeyCapture();
        }

        // ------------------------------------------------------------------ key capture

        public void BeginKeyCapture(SettingsKeybindRow row)
        {
            if (activeCapture != null && activeCapture != row) activeCapture.CancelCapture();
            activeCapture = row;
        }

        public void EndKeyCapture(SettingsKeybindRow row)
        {
            if (activeCapture == row) activeCapture = null;
        }

        public void CancelKeyCapture()
        {
            if (activeCapture != null) activeCapture.CancelCapture();
            activeCapture = null;
        }

        // ------------------------------------------------------------------ actions

        public void NotifyChanged(SettingsCategory category)
        {
            if (Linked)
            {
                // The store already applied it; a preset or "Custom" may have changed other rows.
                RefreshRows();
                return;
            }

            switch (category)
            {
                case SettingsCategory.Audio:
                    ApplyAudio();
                    break;
                case SettingsCategory.Effects:
                    ApplyAntiAliasing();
                    ApplyPostProcessing();
                    break;
                case SettingsCategory.Gameplay:
                    ApplyGameplayPrefs();
                    break;
            }
        }

        public void ApplySettings()
        {
            if (Linked)
            {
                SettingsRow.Store.ApplyAll();
                PlayerPrefs.Save();
                ShowStatus("SETTINGS APPLIED");
                return;
            }

            ApplyDisplay();
            ApplyLiveSettings();
            PlayerPrefs.Save();
            ShowStatus("SETTINGS APPLIED");
        }

        public void ResetSettings()
        {
            EnsureInitialized();

            if (Linked)
            {
                SettingsRow.Store.ResetAll();
                RefreshRows();
                PlayerPrefs.Save();
                ShowStatus("DEFAULTS RESTORED");
                return;
            }

            foreach (var row in rows)
            {
                if (row != null) row.ResetToDefault();
            }

            ApplySettings();
            ShowStatus("DEFAULTS RESTORED");
        }

        private void ApplyLiveSettings()
        {
            if (Linked) return;   // GameSettings applies the game's settings itself
            ApplyQuality();
            ApplyAntiAliasing();
            ApplyPostProcessing();
            ApplyAudio();
            ApplyGameplayPrefs();
        }

        // ------------------------------------------------------------------ gameplay / HUD

        private void ApplyGameplayPrefs()
        {
            float opacity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "gameplay.hudOpacity", 100f), 0f, 100f) / 100f;
            bool crosshair = PlayerPrefs.GetInt(Prefix + "gameplay.crosshair", 1) != 0;

            var scene = gameObject.scene;
            if (!scene.IsValid()) return;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == null || root.name != "HUD") continue;

                var group = root.GetComponent<CanvasGroup>();
                if (group == null) group = root.AddComponent<CanvasGroup>();
                group.alpha = opacity;

                var reticle = FindChild(root.transform, "Crosshair") ?? FindChild(root.transform, "Reticle");
                if (reticle != null) reticle.gameObject.SetActive(crosshair);
                break;
            }
        }

        private static Transform FindChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ display

        private void ApplyDisplay()
        {
            int mode = PlayerPrefs.GetInt(Prefix + "graphics.displayMode", 0);
            string resolution = PlayerPrefs.GetString(
                Prefix + "graphics.resolution",
                $"{Screen.width}x{Screen.height}");

            if (TryParseResolution(resolution, out int width, out int height))
            {
                FullScreenMode fullScreenMode = mode switch
                {
                    1 => FullScreenMode.FullScreenWindow,
                    2 => FullScreenMode.Windowed,
                    _ => FullScreenMode.ExclusiveFullScreen,
                };

                Screen.SetResolution(width, height, fullScreenMode);
            }

            QualitySettings.vSyncCount = PlayerPrefs.GetInt(Prefix + "graphics.vsync", 1) != 0 ? 1 : 0;
        }

        private static bool TryParseResolution(string value, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (string.IsNullOrEmpty(value)) return false;

            var parts = value.Split('x');
            return parts.Length == 2
                   && int.TryParse(parts[0], out width)
                   && int.TryParse(parts[1], out height)
                   && width > 0 && height > 0;
        }

        // ------------------------------------------------------------------ quality

        private void ApplyQuality()
        {
            int presets = QualitySettings.names.Length;
            if (presets > 0)
            {
                int preset = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "graphics.preset", 2), 0, 3);
                int level = preset >= 3 ? presets - 1 : Mathf.RoundToInt((presets - 1) * (preset / 3f));
                QualitySettings.SetQualityLevel(Mathf.Clamp(level, 0, presets - 1), true);
            }

            int textures = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "graphics.textures", 2), 0, 2);
            QualitySettings.globalTextureMipmapLimit = 2 - textures;

            int shadows = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "graphics.shadows", 2), 0, 3);
            if (shadows <= 0)
            {
                QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
            }
            else
            {
                QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                QualitySettings.shadowResolution = shadows switch
                {
                    1 => UnityEngine.ShadowResolution.Low,
                    2 => UnityEngine.ShadowResolution.Medium,
                    _ => UnityEngine.ShadowResolution.High,
                };
                QualitySettings.shadowDistance = shadows switch
                {
                    1 => 40f,
                    2 => 70f,
                    _ => 110f,
                };
            }
        }

        private void ApplyAntiAliasing()
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            try
            {
                var data = camera.GetUniversalAdditionalCameraData();
                if (data == null) return;

                int mode = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "graphics.aa", 1), 0, 3);
                data.antialiasing = mode switch
                {
                    1 => AntialiasingMode.FastApproximateAntialiasing,
                    2 => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                    3 => AntialiasingMode.TemporalAntiAliasing,
                    _ => AntialiasingMode.None,
                };
                data.antialiasingQuality = AntialiasingQuality.High;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Settings] Could not apply anti-aliasing: {exception.Message}");
            }
        }

        // ------------------------------------------------------------------ post processing

        private void ApplyPostProcessing()
        {
            var volume = EnsureSettingsVolume();
            if (volume == null) return;

            var profile = volume.profile;
            if (profile == null) return;

            bool motionBlur = PlayerPrefs.GetInt(Prefix + "graphics.motionBlur", 0) != 0;
            if (!profile.TryGet(out MotionBlur blur))
                blur = profile.Add<MotionBlur>(true);
            blur.active = motionBlur;
            blur.intensity.Override(0.35f);

            ApplyAmbientOcclusion(PlayerPrefs.GetInt(Prefix + "graphics.ao", 1) != 0);
        }

        /// <summary>
        /// Screen space ambient occlusion is a URP renderer feature in this project, so toggle
        /// the feature instead of a volume override.
        /// </summary>
        private static void ApplyAmbientOcclusion(bool enabled)
        {
            foreach (var rendererData in Resources.FindObjectsOfTypeAll<ScriptableRendererData>())
            {
                if (rendererData == null) continue;

                foreach (var feature in rendererData.rendererFeatures)
                {
                    if (feature is ScreenSpaceAmbientOcclusion)
                        feature.SetActive(enabled);
                }
            }
        }

        private Volume EnsureSettingsVolume()
        {
            if (postVolume != null) return postVolume;
            if (settingsVolume != null) return settingsVolume;

            var host = new GameObject("SettingsEffectsVolume");
            settingsVolume = host.AddComponent<Volume>();
            settingsVolume.isGlobal = true;
            settingsVolume.priority = 0f;
            settingsVolume.weight = 1f;
            settingsVolume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            return settingsVolume;
        }

        // ------------------------------------------------------------------ audio

        private void ApplyAudio()
        {
            bool muted = PlayerPrefs.GetInt(Prefix + "audio.mute", 0) != 0;
            float master = PlayerPrefs.GetFloat(Prefix + "audio.master", 80f);
            AudioListener.volume = muted ? 0f : Mathf.Clamp01(master / 100f);
        }

        // ------------------------------------------------------------------ helpers

        private void ShowStatus(string message)
        {
            if (statusText == null) return;

            if (statusRoutine != null) StopCoroutine(statusRoutine);
            statusRoutine = StartCoroutine(StatusRoutine(message));
        }

        private IEnumerator StatusRoutine(string message)
        {
            statusText.text = message;
            statusText.color = new Color(0.788f, 0.62f, 0.361f, 1f);

            float hold = 1.6f;
            while (hold > 0f)
            {
                hold -= Time.unscaledDeltaTime;
                yield return null;
            }

            float fade = 0.45f;
            while (fade > 0f)
            {
                fade -= Time.unscaledDeltaTime;
                var color = statusText.color;
                color.a = Mathf.Clamp01(fade / 0.45f);
                statusText.color = color;
                yield return null;
            }

            statusText.text = string.Empty;
            statusRoutine = null;
        }

        // ------------------------------------------------------------------ public getters

        public static float GetFloat(string key, float fallback) => PlayerPrefs.GetFloat(Prefix + key, fallback);
        public static int GetInt(string key, int fallback) => PlayerPrefs.GetInt(Prefix + key, fallback);
        public static bool GetBool(string key, bool fallback) => PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) != 0;

        public static KeyCode GetKeybind(string action, KeyCode fallback)
        {
            string value = PlayerPrefs.GetString(Prefix + "controls.key." + action, fallback.ToString());
            return Enum.TryParse(value, out KeyCode key) ? key : fallback;
        }
    }
}
