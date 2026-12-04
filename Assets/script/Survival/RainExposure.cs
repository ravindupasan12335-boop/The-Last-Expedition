using UnityEngine;

/// <summary>
/// Getting wet in the rain. While it rains and nothing is above you (a shelter roof, a building, a big rock, a tree),
/// "Wetness" goes up; under cover or in dry weather it goes down again. When you are soaked you get cold:
/// a little health is lost every second. Sleeping in a shelter dries you.
/// Added to the player automatically at Play. Shown as a small "Wet" line on the screen while it matters.
/// </summary>
[DisallowMultipleComponent]
public class RainExposure : MonoBehaviour
{
    [Range(0f, 100f)] public float wetness = 0f;
    [Tooltip("Seconds of heavy rain to get from dry to soaked.")]
    [Min(1f)] public float secondsToSoak = 90f;
    [Tooltip("Seconds to dry completely (under cover or when it stops raining).")]
    [Min(1f)] public float secondsToDry = 120f;
    [Tooltip("Health lost per second while soaked (above 'Cold Above').")]
    [Min(0f)] public float coldDamagePerSecond = 0.15f;
    [Range(0f, 100f)] public float coldAbove = 80f;
    [Tooltip("Rain lighter than this does not make you wet.")]
    [Range(0f, 1f)] public float minRain = 0.15f;
    [Tooltip("Anything solid this high above you counts as a roof.")]
    public float roofCheckHeight = 25f;

    public bool IsSheltered { get; private set; }
    public bool IsInRain { get; private set; }
    GUIStyle style;
    float nextCheck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AddToPlayer()
    {
        var p = FindAnyObjectByType<Cube_Player_Movement>();
        if (p != null && p.GetComponent<RainExposure>() == null) p.gameObject.AddComponent<RainExposure>();
    }

    void Update()
    {
        float rain = ShelterObject.RainNow();
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.25f;
            IsSheltered = ShelterObject.IsSheltered(transform.position + Vector3.up) || HasRoof();
        }
        IsInRain = rain >= minRain && !IsSheltered;
        if (IsInRain) wetness = Mathf.Min(100f, wetness + 100f / secondsToSoak * rain * Time.deltaTime);
        else wetness = Mathf.Max(0f, wetness - 100f / secondsToDry * Time.deltaTime);

        var s = SurvivalStats.Instance;
        if (wetness > coldAbove && s != null && !s.IsDead && coldDamagePerSecond > 0f)
            s.Damage(coldDamagePerSecond * Time.deltaTime);
    }

    bool HasRoof()
    {
        Vector3 from = transform.position + Vector3.up * 2.2f;
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.up, roofCheckHeight, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // loose items
            return true;
        }
        return false;
    }

    void OnGUI()
    {
        if (wetness < 1f && !(IsSheltered && ShelterObject.RainNow() >= minRain)) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        float k = Screen.height / 1080f;
        style.fontSize = Mathf.RoundToInt(18 * k);
        string text = wetness >= 1f ? $"Wet {Mathf.RoundToInt(wetness)}%{(wetness > coldAbove ? "  (cold!)" : "")}" : "";
        if (IsSheltered && ShelterObject.RainNow() >= minRain) text += (text.Length > 0 ? "   " : "") + "Sheltered from the rain";
        Rect r = new Rect(24f * k, Screen.height - 150f * k, 600f * k, 30f * k);
        GUI.color = new Color(0f, 0f, 0f, 0.8f); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
        GUI.color = wetness > coldAbove ? new Color(0.6f, 0.8f, 1f) : Color.white; GUI.Label(r, text, style);
        GUI.color = Color.white;
    }
}
