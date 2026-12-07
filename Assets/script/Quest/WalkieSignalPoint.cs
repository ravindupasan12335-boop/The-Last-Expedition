using System.Collections;
using UnityEngine;

/// <summary>
/// A spot out in the world where the walkie-talkie picks up Base Camp (quest 2 "Answer the call").
/// Active only during its own stage (Quest Key = RadioQuest.SignalOne / SignalTwo). Inside Radius the
/// walkie-talkie beeps; with it IN HAND the call is answered: the Lines play one after another as
/// on-screen messages, then the key is ticked and the next stage starts.
/// Move the object to change the place; edit Place Name (the tracker's "Go to:") and Lines freely.
/// Placed by Tools > The Last Expedition > Walkie Talkie > Add Signal Point At Scene View.
/// </summary>
public class WalkieSignalPoint : MonoBehaviour
{
    [Tooltip("RadioQuest key this call ticks: walkie_signal_1 or walkie_signal_2.")]
    public string questKey = RadioQuest.SignalOne;
    [Tooltip("Shown in the quest tracker as 'Go to: ...'. Empty = the stage's own text.")]
    public string placeName = "";
    [Tooltip("The call can be answered inside this many metres.")]
    [Min(1f)] public float radius = 15f;
    [Tooltip("Signal bars reach zero this far away (metres).")]
    [Min(10f)] public float signalRange = 600f;
    [Tooltip("What Base Camp says, one message per line.")]
    [TextArea(1, 3)] public string[] lines = new string[0];
    [Min(0.5f)] public float secondsPerLine = 4f;
    [Tooltip("Seconds between incoming-call beeps while you haven't answered.")]
    public float ringEvery = 2.5f;

    public bool InCall { get; private set; }
    float nextRing, nextCheck;
    Transform player;

    /// <summary>The signal point of the current quest stage, or null.</summary>
    public static WalkieSignalPoint Active()
    {
        int stage = RadioQuest.CurrentStage;
        if (stage >= RadioQuest.Stages.Length) return null;
        foreach (WalkieSignalPoint p in FindObjectsByType<WalkieSignalPoint>(FindObjectsSortMode.None))
            if (RadioQuest.StageOf(p.questKey) == stage && !RadioQuest.IsDone(p.questKey)) return p;
        return null;
    }

    /// <summary>0 (out of range) .. 1 (inside the radius).</summary>
    public float Strength(Vector3 from)
    {
        float d = Vector3.Distance(from, transform.position);
        return d <= radius ? 1f : Mathf.Clamp01(1f - (d - radius) / Mathf.Max(1f, signalRange - radius));
    }

    /// <summary>0-5 signal bars.</summary>
    public int Bars(Vector3 from)
    {
        float d = Vector3.Distance(from, transform.position);
        if (d <= radius) return 5;
        return Mathf.Clamp(Mathf.CeilToInt(Strength(from) * 4f), 0, 4);
    }

    bool IsActiveStage => !RadioQuest.IsDone(questKey) && RadioQuest.StageOf(questKey) == RadioQuest.CurrentStage;

    void Update()
    {
        if (InCall || Time.time < nextCheck) return;
        nextCheck = Time.time + 0.2f;
        if (!IsActiveStage) return;
        if (player == null) { var p = FindAnyObjectByType<Cube_Player_Movement>(); if (p == null) return; player = p.transform; }
        if ((player.position - transform.position).sqrMagnitude > radius * radius) return;

        WalkieTalkieItem walkie = WalkieTalkieItem.InHand();
        if (walkie != null) { StartCoroutine(Call(walkie)); return; }
        if (Time.time >= nextRing)
        {
            nextRing = Time.time + ringEvery;
            foreach (WalkieTalkieItem w in FindObjectsByType<WalkieTalkieItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (w.isActiveAndEnabled) w.Ring();
            BuildingPlacer.ShowMessage(OwnsWalkie() ? "Your walkie-talkie is beeping - take it in hand to answer"
                                                    : "A strong signal here... you need the walkie-talkie", 2.4f);
        }
    }

    static bool OwnsWalkie() => RadioQuest.OwnedName(RadioQuest.Counter(), "walkietalkie") != null;

    IEnumerator Call(WalkieTalkieItem walkie)
    {
        InCall = true;
        walkie.Ring();
        yield return new WaitForSeconds(0.8f);
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            BuildingPlacer.ShowMessage(line, secondsPerLine);
            yield return new WaitForSeconds(secondsPerLine);
        }
        InCall = false;
        RadioQuest.Complete(questKey);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.15f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 30f);
    }
}
