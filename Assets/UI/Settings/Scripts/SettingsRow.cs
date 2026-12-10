using UnityEngine;

namespace LastExpedition.UI.Settings
{
    public enum SettingsCategory
    {
        Stored = 0,
        Audio = 1,
        Effects = 2,
        Graphics = 3,
        Gameplay = 4,
    }

    /// <summary>
    /// Where rows keep their values instead of PlayerPrefs. In The Last Expedition this is
    /// GameSettingsStore (Assets/script/Menus), so the panel edits the game's own GameSettings.
    /// </summary>
    public interface ISettingsStore
    {
        bool Handles(string key);
        float Get(string key, float fallback);
        string GetString(string key, string fallback);
        void Set(string key, float value);
        void SetString(string key, string value);
        void ApplyAll();
        void ResetAll();
    }

    /// <summary>
    /// Base class for one row of the settings panel. Rows persist their value to PlayerPrefs and
    /// ask the menu controller to apply live settings when the category needs it.
    /// </summary>
    public abstract class SettingsRow : MonoBehaviour
    {
        private const string PrefPrefix = "settings.";

        [SerializeField] protected string settingKey;
        [SerializeField] protected SettingsCategory category = SettingsCategory.Stored;

        /// <summary>When set, rows whose key it handles read and write through it instead of PlayerPrefs.</summary>
        public static ISettingsStore Store;

        protected SettingsMenuController Owner { get; private set; }
        public string SettingKey => settingKey;
        public SettingsCategory Category => category;

        public void Bind(SettingsMenuController owner)
        {
            if (Owner != null) return;
            Owner = owner;
            OnBind();
            Refresh();
        }

        protected abstract void OnBind();
        public abstract void Refresh();
        public abstract void ResetToDefault();

        /// <summary>Changes the key (for rows added at runtime). Call before the row is bound.</summary>
        public void SetKey(string key, SettingsCategory newCategory = SettingsCategory.Stored)
        {
            settingKey = key;
            category = newCategory;
        }

        private bool Stored => Store != null && Store.Handles(settingKey);

        protected int LoadInt(int fallback) => Stored ? Mathf.RoundToInt(Store.Get(settingKey, fallback)) : PlayerPrefs.GetInt(PrefPrefix + settingKey, fallback);
        protected float LoadFloat(float fallback) => Stored ? Store.Get(settingKey, fallback) : PlayerPrefs.GetFloat(PrefPrefix + settingKey, fallback);
        protected string LoadString(string fallback) => Stored ? Store.GetString(settingKey, fallback) : PlayerPrefs.GetString(PrefPrefix + settingKey, fallback);

        protected void Save(int value) { if (Stored) Store.Set(settingKey, value); else PlayerPrefs.SetInt(PrefPrefix + settingKey, value); }
        protected void Save(float value) { if (Stored) Store.Set(settingKey, value); else PlayerPrefs.SetFloat(PrefPrefix + settingKey, value); }
        protected void Save(string value) { if (Stored) Store.SetString(settingKey, value); else PlayerPrefs.SetString(PrefPrefix + settingKey, value); }

        protected void Notify()
        {
            if (Owner != null) Owner.NotifyChanged(category);
        }
    }
}
