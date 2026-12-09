using UnityEngine;

/// <summary>
/// Getting wet in the rain. While it rains and nothing is above you (a shelter roof, a building, a big rock, a tree),
/// "Wetness" goes up; under cover or in dry weather it goes down again. When you are soaked (above Cold Above) you get
/// cold: no health is lost, but stamina is held lower (SurvivalStats Cold Stamina Cap) and the HUD shows the cold icon.
/// Sleeping in a shelter dries you.
/// Added to the player automatically at Play. "Sheltered from the rain" shows on screen while a roof keeps you dry.
/// </summary>
[DisallowMultipleComponent]
public class RainExposure : MonoBehaviour
{
    [Range(0f, 100f)] public float wetness = 0f;
    [Tooltip("Seconds of heavy rain to get from dry to soaked.")]
    [Min(1f)] public float secondsToSoak = 90f;
    [Tooltip("Seconds to dry completely (under cover or when it stops raining).")]
    [Min(1f)] public float secondsToDry = 120f;
    [Range(0f, 100f)] public float coldAbove = 80f;
    [Tooltip("Rain lighter than this does not make you wet.")]
    [Range(0f, 1f)] public float minRain = 0.15f;
    [Tooltip("Anything solid this high above you counts as a roof.")]
    public float roofCheckHeight = 25f;

    public bool IsSheltered { get; private set; }
    /// <summary>Soaked: cold (stamina held lower, cold icon).</summary>
    public bool IsCold => wetness > coldAbove;
    public bool IsInRain { get; private set; }
    GUIStyle style;
    float nextCheck;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AddToPlayer()
    {
        SceneBoot.Every(AddToPlayer);   // also for the map loaded from the main menu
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
        // soaked = the HUD's cold icon; this line only says when a roof is keeping the rain off you
        if (MenuHud.CinematicHidden || !(IsSheltered && ShelterObject.RainNow() >= minRain)) return;
        if (style == null) style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        float k = Screen.height / 1080f;
        style.fontSize = Mathf.RoundToInt(18 * k);
        const string text = "Sheltered from the rain";
        Rect r = new Rect(24f * k, Screen.height - 320f * k, 600f * k, 30f * k);   // above the HUD's status icons
        GUI.color = new Color(0f, 0f, 0f, 0.8f); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
        GUI.color = new Color(0.6f, 0.8f, 1f); GUI.Label(r, text, style);
        GUI.color = Color.white;
    }
}
