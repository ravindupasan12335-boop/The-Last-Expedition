using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    public sealed class SettingsDropdownRow : SettingsRow
    {
        [SerializeField] private TMP_Dropdown dropdown;
        [SerializeField] private int defaultValue;

        /// <summary>Replaces the choices (for rows set up at runtime).</summary>
        public void SetOptions(string[] options)
        {
            if (dropdown == null) return;
            dropdown.ClearOptions();
            dropdown.AddOptions(new System.Collections.Generic.List<string>(options));
        }

        protected override void OnBind()
        {
            if (dropdown == null) return;
            dropdown.SetValueWithoutNotify(Mathf.Clamp(LoadInt(defaultValue), 0, Mathf.Max(0, dropdown.options.Count - 1)));
            dropdown.onValueChanged.AddListener(OnValueChanged);
        }

        private void OnValueChanged(int value)
        {
            Save(value);
            Notify();
        }

        public override void Refresh()
        {
            if (dropdown == null) return;
            dropdown.SetValueWithoutNotify(Mathf.Clamp(LoadInt(defaultValue), 0, Mathf.Max(0, dropdown.options.Count - 1)));
        }

        public override void ResetToDefault()
        {
            Save(defaultValue);
            Refresh();
        }
    }
}
