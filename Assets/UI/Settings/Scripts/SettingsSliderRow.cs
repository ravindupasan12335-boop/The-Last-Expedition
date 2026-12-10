using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    public sealed class SettingsSliderRow : SettingsRow
    {
        [SerializeField] private Slider slider;
        [SerializeField] private TMP_Text valueText;
        [SerializeField] private float minValue;
        [SerializeField] private float maxValue = 100f;
        [SerializeField] private float defaultValue = 80f;
        [SerializeField] private bool wholeNumbers = true;
        [SerializeField] private string format = "{0:0}";
        [SerializeField] private string suffix = "";

        protected override void OnBind()
        {
            if (slider == null) return;
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.wholeNumbers = wholeNumbers;
            slider.SetValueWithoutNotify(LoadFloat(defaultValue));
            UpdateLabel(slider.value);
            slider.onValueChanged.AddListener(OnValueChanged);
        }

        /// <summary>Sets the range and text format (for rows set up at runtime). Call before the row is bound.</summary>
        public void Configure(float min, float max, float fallback, bool whole, string valueFormat, string valueSuffix)
        {
            minValue = min;
            maxValue = max;
            defaultValue = fallback;
            wholeNumbers = whole;
            format = valueFormat;
            suffix = valueSuffix;
        }

        private void OnValueChanged(float value)
        {
            Save(value);
            UpdateLabel(value);
            Notify();
        }

        public override void Refresh()
        {
            if (slider == null) return;
            float value = LoadFloat(defaultValue);
            slider.SetValueWithoutNotify(value);
            UpdateLabel(value);
        }

        public override void ResetToDefault()
        {
            Save(defaultValue);
            Refresh();
        }

        private void UpdateLabel(float value)
        {
            if (valueText == null) return;
            valueText.text = string.Format(CultureInfo.InvariantCulture, format, value) + suffix;
        }
    }
}
