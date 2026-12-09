using UnityEngine;

/// <summary>
/// Stage 7: the frequency dial. Each F turns the needle one notch (30 degrees); the static fades as it nears the
/// red band. Needs the radio script read first and stages 1-6 done. On the band: RadioQuest "radio_tuned".
/// </summary>
public class RadioTuningDial : MonoBehaviour, IInteractable
{
    public Transform needle;
    [Tooltip("The needle's own axis it turns around (its forward, out of the dial face).")]
    public Vector3 needleAxis = Vector3.forward;
    public float stepDegrees = 30f;
    [Tooltip("Notch of the red band (0 = where the needle starts). 6 x 30 = half a turn, the band at 6 o'clock.")]
    public int targetNotch = 6;
    public AudioClip clickSound, signalSound;

    int notch;

    public string Blocker()
    {
        if (RadioQuest.CurrentStage < 6) return $"No power to the radio yet - first: {RadioQuest.Stages[RadioQuest.CurrentStage].title}";
        if (!RadioQuest.IsDone(RadioQuest.ScriptRead)) return "Which frequency? Read the radio script first";
        return "";
    }

    public void Interact(Cube_Player_Movement player)
    {
        if (RadioQuest.IsDone(RadioQuest.RadioTuned)) { BuildingPlacer.ShowMessage("The signal holds steady", 2f); return; }
        string why = Blocker();
        if (why.Length > 0) { BuildingPlacer.ShowMessage(why, 2.5f); return; }

        int notches = Mathf.Max(2, Mathf.RoundToInt(360f / stepDegrees));
        notch = (notch + 1) % notches;
        if (needle != null) needle.Rotate(needleAxis, stepDegrees, Space.Self);
        if (clickSound != null) AudioSource.PlayClipAtPoint(clickSound, transform.position);

        int d = Mathf.Abs(notch - targetNotch); d = Mathf.Min(d, notches - d);
        if (d == 0)
        {
            if (signalSound != null) AudioSource.PlayClipAtPoint(signalSound, transform.position);
            RadioQuest.Complete(RadioQuest.RadioTuned);
            if (!StoryVoice.HasRadioCall)   // otherwise the recorded radio conversation plays (StoryVoice)
            BuildingPlacer.ShowMessage("\"...this is Base Camp... do you read, Expedition? ...we can't hold this channel.\n" +
                                       "Take a field radio and get to open ground - we'll call you there.\"", 7f);
        }
        else if (d == 1) BuildingPlacer.ShowMessage("Static... a voice, under the noise!", 2f);
        else if (d <= 3) BuildingPlacer.ShowMessage("Static... a faint hum", 2f);
        else BuildingPlacer.ShowMessage("Only static", 1.5f);
    }
}
