using UnityEngine;

/// <summary>
/// The field walkie-talkie ("Walkie Talkie" item, quest 2 "Answer the call").
/// A normal hand item (LiftableObject, Hold In Hand): F picks it into a hotbar slot, 1-4 takes it in hand.
/// While it is in hand during a signal stage it hisses with static - louder and cleaner the closer the
/// active WalkieSignalPoint is - and the quest tracker shows signal bars. At the spot the call is answered
/// by the WalkieSignalPoint. Sounds are made in code (no audio files needed); drop your own clips in to replace them.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class WalkieTalkieItem : MonoBehaviour, IInteractable
{
    [Tooltip("It can't be picked up until the radio is tuned to the right frequency (Base Camp's voice).")]
    public bool lockedUntilRadioTuned = true;
    [Tooltip("Shown when F is pressed on it while it is still locked.")]
    public string lockedMessage = "A field radio. Nobody to talk to on it yet - get the big radio working first.";

    /// <summary>True while it lies in the world and the radio isn't tuned yet: F only shows the message.</summary>
    public bool Locked => lockedUntilRadioTuned && !RadioQuest.IsDone(RadioQuest.RadioTuned) && (lift == null || !lift.IsHeld);

    /// <summary>F while locked (the player asks for this instead of the Liftable Object). Unlocked: normal pick up.</summary>
    public void Interact(Cube_Player_Movement player)
    {
        if (Locked) { BuildingPlacer.ShowMessage(lockedMessage, 3f); return; }
        if (lift != null) lift.Interact(player);
    }

    [Tooltip("Static hiss while searching (empty = made in code).")]
    public AudioClip staticClip;
    [Tooltip("Incoming call beeps (empty = made in code).")]
    public AudioClip callClip;
    [Range(0f, 1f)] public float volume = 0.35f;

    AudioSource source;
    LiftableObject lift;
    static AudioClip madeStatic, madeCall;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.playOnAwake = false; source.loop = true; source.spatialBlend = 0f;
        lift = GetComponent<LiftableObject>();
        if (staticClip == null) staticClip = madeStatic != null ? madeStatic : (madeStatic = MakeStatic());
        if (callClip == null) callClip = madeCall != null ? madeCall : (madeCall = MakeCall());
    }

    /// <summary>The walkie-talkie the player holds in hand right now, or null.</summary>
    public static WalkieTalkieItem InHand()
    {
        var inv = FindAnyObjectByType<PlayerInventory>();
        if (inv == null || !inv.IsSlotInHand(inv.ActiveSlot)) return null;
        LiftableObject item = inv.GetSlotItem(inv.ActiveSlot);
        return item != null && item.TryGetComponent(out WalkieTalkieItem w) && item.IsInHand ? w : null;
    }

    public bool IsInHand => lift != null && lift.IsInHand && gameObject.activeInHierarchy;

    /// <summary>Plays the incoming-call beeps once.</summary>
    public void Ring() { if (source != null && callClip != null) source.PlayOneShot(callClip, Mathf.Clamp01(volume * 2f)); }

    void Update()
    {
        WalkieSignalPoint point = IsInHand ? WalkieSignalPoint.Active() : null;
        bool hiss = point != null && !point.InCall;
        if (hiss)
        {
            float k = point.Strength(transform.position);           // 0 far .. 1 at the spot
            if (!source.isPlaying || source.clip != staticClip) { source.clip = staticClip; source.loop = true; source.Play(); }
            source.volume = volume * Mathf.Lerp(0.25f, 1f, k);
            source.pitch = Mathf.Lerp(0.85f, 1.15f, k);
        }
        else if (source.isPlaying && source.clip == staticClip) source.Stop();
    }

    void OnDisable() { if (source != null && source.clip == staticClip) source.Stop(); }

    // ---------------------------------------------------------------- sounds made in code
    static AudioClip MakeStatic()
    {
        const int rate = 22050; int n = rate * 2;
        var d = new float[n]; var r = new System.Random(3); float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float w = (float)(r.NextDouble() * 2 - 1);
            lp += (w - lp) * 0.35f;                                         // soft hiss
            float crackle = r.NextDouble() < 0.0015 ? (float)(r.NextDouble() * 2 - 1) : 0f;
            float wobble = 0.6f + 0.4f * Mathf.Sin(i * 2f * Mathf.PI * 0.7f / rate);
            d[i] = (lp * 0.5f * wobble + crackle) * 0.6f;
        }
        var c = AudioClip.Create("Walkie Static", n, 1, rate, false); c.SetData(d, 0); return c;
    }

    static AudioClip MakeCall()
    {
        const int rate = 22050; int n = (int)(rate * 0.9f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            bool on = (t < 0.18f) || (t > 0.3f && t < 0.48f);              // two chirps
            float f = t < 0.25f ? 1400f : 1750f;
            d[i] = on ? Mathf.Sin(2f * Mathf.PI * f * t) * 0.35f * Mathf.Clamp01(Mathf.Min(t % 0.3f, 0.18f - t % 0.3f + 0.001f) * 60f) : 0f;
        }
        var c = AudioClip.Create("Walkie Call", n, 1, rate, false); c.SetData(d, 0); return c;
    }
}
