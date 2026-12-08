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
    /// Base class for one row of the settings panel. Rows persist their value to PlayerPrefs and
    /// ask the menu controller to apply live settings when the category needs it.
    /// </summary>
    public abstract class SettingsRow : MonoBehaviour
    {
        private const string PrefPrefix = "settings.";

        [SerializeField] protected string settingKey;
        [SerializeField] protected SettingsCategory category = SettingsCategory.Stored;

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

        protected int LoadInt(int fallback) => PlayerPrefs.GetInt(PrefPrefix + settingKey, fallback);
        protected float LoadFloat(float fallback) => PlayerPrefs.GetFloat(PrefPrefix + settingKey, fallback);
        protected string LoadString(string fallback) => PlayerPrefs.GetString(PrefPrefix + settingKey, fallback);

        protected void Save(int value) => PlayerPrefs.SetInt(PrefPrefix + settingKey, value);
        protected void Save(float value) => PlayerPrefs.SetFloat(PrefPrefix + settingKey, value);
        protected void Save(string value) => PlayerPrefs.SetString(PrefPrefix + settingKey, value);

        protected void Notify()
        {
            if (Owner != null) Owner.NotifyChanged(category);
        }
    }
}
