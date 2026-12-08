using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    /// <summary>
    /// A key binding field. Click it, then press any key to rebind.
    /// </summary>
    public sealed class SettingsKeybindRow : SettingsRow
    {
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text keyText;
        [SerializeField] private KeyCode defaultKey = KeyCode.E;
        [SerializeField] private Color idleColor = new Color(0.93f, 0.91f, 0.86f, 1f);
        [SerializeField] private Color waitingColor = new Color(0.788f, 0.62f, 0.361f, 1f);

        private KeyCode current;
        private bool waiting;

        protected override void OnBind()
        {
            if (button != null) button.onClick.AddListener(BeginCapture);
        }

        public override void Refresh()
        {
            current = Parse(LoadString(defaultKey.ToString()), defaultKey);
            waiting = false;
            UpdateLabel();
        }

        public override void ResetToDefault()
        {
            Save(defaultKey.ToString());
            Refresh();
        }

        private void BeginCapture()
        {
            if (waiting) return;
            waiting = true;
            if (keyText != null)
            {
                keyText.text = "PRESS A KEY...";
                keyText.color = waitingColor;
            }
            if (Owner != null) Owner.BeginKeyCapture(this);
        }

        public void CancelCapture()
        {
            if (!waiting) return;
            waiting = false;
            if (Owner != null) Owner.EndKeyCapture(this);
            UpdateLabel();
        }

        private void Update()
        {
            if (!waiting) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelCapture();
                return;
            }

            if (!Input.anyKeyDown) return;

            foreach (KeyCode key in Enum.GetValues(typeof(KeyCode)))
            {
                if (key == KeyCode.None) continue;
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6) continue;
                if (!Input.GetKeyDown(key)) continue;

                current = key;
                waiting = false;
                Save(current.ToString());
                if (Owner != null) Owner.EndKeyCapture(this);
                UpdateLabel();
                Notify();
                return;
            }
        }

        private void UpdateLabel()
        {
            if (keyText == null) return;
            keyText.color = idleColor;
            keyText.text = PrettyName(current);
        }

        private static KeyCode Parse(string value, KeyCode fallback)
        {
            return Enum.TryParse(value, out KeyCode parsed) ? parsed : fallback;
        }

        private static string PrettyName(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.LeftShift: return "L SHIFT";
                case KeyCode.RightShift: return "R SHIFT";
                case KeyCode.LeftControl: return "L CTRL";
                case KeyCode.RightControl: return "R CTRL";
                case KeyCode.LeftAlt: return "L ALT";
                case KeyCode.RightAlt: return "R ALT";
                case KeyCode.UpArrow: return "UP";
                case KeyCode.DownArrow: return "DOWN";
                case KeyCode.LeftArrow: return "LEFT";
                case KeyCode.RightArrow: return "RIGHT";
                case KeyCode.Space: return "SPACE";
                case KeyCode.Return: return "ENTER";
                default: return key.ToString().ToUpperInvariant();
            }
        }
    }
}
