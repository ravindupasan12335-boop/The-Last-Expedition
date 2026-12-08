using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    public sealed class SettingsToggleRow : SettingsRow
    {
        [SerializeField] private Toggle toggle;
        [SerializeField] private SettingsToggleView view;
        [SerializeField] private bool defaultValue;

        protected override void OnBind()
        {
            if (toggle == null) return;
            toggle.SetIsOnWithoutNotify(LoadInt(defaultValue ? 1 : 0) != 0);
            toggle.onValueChanged.AddListener(OnValueChanged);
            if (view != null) view.Refresh(toggle.isOn);
        }

        private void OnValueChanged(bool value)
        {
            Save(value ? 1 : 0);
            if (view != null) view.Refresh(value);
            Notify();
        }

        public override void Refresh()
        {
            if (toggle == null) return;
            bool value = LoadInt(defaultValue ? 1 : 0) != 0;
            toggle.SetIsOnWithoutNotify(value);
            if (view != null) view.Refresh(value);
        }

        public override void ResetToDefault()
        {
            Save(defaultValue ? 1 : 0);
            Refresh();
        }
    }
}
