using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    /// <summary>
    /// A segmented button control (used for quality presets and display mode).
    /// </summary>
    public sealed class SettingsSegmentRow : SettingsRow
    {
        [SerializeField] private Button[] buttons;
        [SerializeField] private Image[] highlights;
        [SerializeField] private TMP_Text[] labels;
        [SerializeField] private int defaultValue;
        [SerializeField] private Color activeLabelColor = new Color(0.08f, 0.075f, 0.06f, 1f);
        [SerializeField] private Color idleLabelColor = new Color(0.82f, 0.79f, 0.72f, 1f);

        private int current;

        protected override void OnBind()
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                if (buttons[i] == null) continue;
                buttons[i].onClick.AddListener(() => Select(index));
            }
        }

        private void Select(int index)
        {
            current = index;
            Save(current);
            UpdateVisuals();
            Notify();
        }

        public override void Refresh()
        {
            current = LoadInt(defaultValue);
            UpdateVisuals();
        }

        public override void ResetToDefault()
        {
            Save(defaultValue);
            Refresh();
        }

        private void UpdateVisuals()
        {
            if (buttons == null) return;
            // A value outside the buttons (e.g. the "Custom" quality preset) highlights none of them.

            for (int i = 0; i < buttons.Length; i++)
            {
                if (highlights != null && i < highlights.Length && highlights[i] != null)
                    highlights[i].enabled = i == current;

                if (labels != null && i < labels.Length && labels[i] != null)
                    labels[i].color = i == current ? activeLabelColor : idleLabelColor;
            }
        }
    }
}
