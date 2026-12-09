using UnityEngine;
using UnityEngine.UI;

namespace LastExpedition.UI.Settings
{
    /// <summary>
    /// Animates the knob and tint of a settings toggle.
    /// </summary>
    public sealed class SettingsToggleView : MonoBehaviour
    {
        [SerializeField] private Toggle toggle;
        [SerializeField] private RectTransform knob;
        [SerializeField] private Image track;
        [SerializeField] private Color onColor = new Color(0.788f, 0.62f, 0.361f, 1f);
        [SerializeField] private Color offColor = new Color(0.2f, 0.204f, 0.204f, 1f);
        [SerializeField] private float onX = 17f;
        [SerializeField] private float offX = -17f;
        [SerializeField] private float speed = 900f;

        private bool targetOn;
        private bool subscribed;

        private void Awake()
        {
            Subscribe();
        }

        private void OnEnable()
        {
            Subscribe();
            if (toggle != null) Snap(toggle.isOn);
        }

        private void Subscribe()
        {
            if (subscribed || toggle == null) return;
            toggle.onValueChanged.AddListener(OnValueChanged);
            subscribed = true;
        }

        public void Refresh(bool value)
        {
            Subscribe();
            Snap(value);
        }

        private void OnValueChanged(bool value)
        {
            targetOn = value;
            if (track != null) track.color = value ? onColor : offColor;
        }

        private void Snap(bool value)
        {
            targetOn = value;
            if (track != null) track.color = value ? onColor : offColor;
            if (knob != null)
            {
                var pos = knob.anchoredPosition;
                pos.x = value ? onX : offX;
                knob.anchoredPosition = pos;
            }
        }

        private void Update()
        {
            if (knob == null) return;
            float target = targetOn ? onX : offX;
            var pos = knob.anchoredPosition;
            pos.x = Mathf.MoveTowards(pos.x, target, speed * Time.unscaledDeltaTime);
            knob.anchoredPosition = pos;
        }
    }
}
