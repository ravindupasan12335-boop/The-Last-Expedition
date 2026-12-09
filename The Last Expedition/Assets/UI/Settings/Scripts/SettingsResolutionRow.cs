using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    /// <summary>
    /// Resolution dropdown populated from the display's supported modes at runtime.
    /// </summary>
    public sealed class SettingsResolutionRow : SettingsRow
    {
        [SerializeField] private TMP_Dropdown dropdown;

        private readonly List<Vector2Int> modes = new List<Vector2Int>();

        protected override void OnBind()
        {
            if (dropdown == null) return;
            BuildOptions();
            dropdown.onValueChanged.AddListener(OnValueChanged);
        }

        private void BuildOptions()
        {
            modes.Clear();
            var unique = new HashSet<Vector2Int>();

            var available = Screen.resolutions;
            if (available != null)
            {
                foreach (var resolution in available)
                {
                    var mode = new Vector2Int(resolution.width, resolution.height);
                    if (mode.x <= 0 || mode.y <= 0) continue;
                    if (unique.Add(mode)) modes.Add(mode);
                }
            }

            if (modes.Count == 0)
            {
                modes.Add(new Vector2Int(1280, 720));
                modes.Add(new Vector2Int(1600, 900));
                modes.Add(new Vector2Int(1920, 1080));
                modes.Add(new Vector2Int(2560, 1440));
                modes.Add(new Vector2Int(3840, 2160));
            }

            var current = new Vector2Int(Screen.width, Screen.height);
            if (current.x > 0 && current.y > 0 && unique.Add(current))
            {
                modes.Add(current);
            }

            modes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));

            var labels = new List<string>(modes.Count);
            foreach (var mode in modes)
            {
                labels.Add($"{mode.x} x {mode.y}");
            }

            dropdown.ClearOptions();
            dropdown.AddOptions(labels);
        }

        private void OnValueChanged(int value)
        {
            if (value < 0 || value >= modes.Count) return;
            Save(KeyFor(modes[value]));
            Notify();
        }

        public override void Refresh()
        {
            if (dropdown == null) return;

            var current = new Vector2Int(Screen.width, Screen.height);
            if (current.x <= 0 || current.y <= 0)
                current = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);

            string saved = LoadString(KeyFor(current));
            int index = modes.FindIndex(m => KeyFor(m) == saved);
            if (index < 0) index = modes.FindIndex(m => m == current);

            dropdown.SetValueWithoutNotify(Mathf.Clamp(index < 0 ? modes.Count - 1 : index, 0, Mathf.Max(0, modes.Count - 1)));
        }

        public override void ResetToDefault()
        {
            Save(KeyFor(new Vector2Int(Screen.width, Screen.height)));
            Refresh();
        }

        private static string KeyFor(Vector2Int mode) => $"{mode.x}x{mode.y}";
    }
}
