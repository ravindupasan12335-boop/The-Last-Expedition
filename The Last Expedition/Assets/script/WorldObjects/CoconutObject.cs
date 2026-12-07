using UnityEngine;

/// <summary>
/// A coconut that has fallen off a palm tree (added automatically when it falls: knocked down by a rock or the tree is chopped).
///   F             = pick it up into your hand (it is a Liftable Object, like a rock).
///   Right click   = 1st time: drink it (Fresh Coconut -> Empty Coconut, water +25%)
///                   2nd time: eat the inside (hunger +35%), then it is gone.
///   F while held  = put it in the bag ("Fresh Coconut" / "Empty Coconut"). To drink / eat it again, drag it
///                   back onto one of the 4 hand slots in the inventory window and hold it (1-4).
/// Sounds and amounts are set on the palm tree (Harvestable Palm Tree > Coconuts), so every coconut shares them.
/// </summary>
[RequireComponent(typeof(LiftableObject))]
public class CoconutObject : MonoBehaviour
{
    public enum Stage { Fresh, Empty }

    [Header("State")]
    public Stage stage = Stage.Fresh;
    public string freshName = "Fresh Coconut";
    public string emptyName = "Empty Coconut";

    [Header("Drink / Eat")]
    [Tooltip("Drinking a fresh coconut gives back this % of the water bar.")]
    [Range(0f, 100f)] public float drinkWaterPercent = 25f;
    [Tooltip("Eating the inside of an empty coconut gives back this % of the hunger bar.")]
    [Range(0f, 100f)] public float eatHungerPercent = 35f;

    [Header("Sounds (drag your audio files here)")]
    public AudioClip drinkSound;
    public AudioClip eatSound;
    [Range(0f, 1f)] public float soundVolume = 1f;

    LiftableObject liftable;

    public string CurrentName => stage == Stage.Fresh ? freshName : emptyName;

    void Awake()
    {
        liftable = GetComponent<LiftableObject>();
        ApplyName();
    }

    /// <summary>Copies the shared coconut settings (from the palm tree).</summary>
    public void Setup(AudioClip drink, AudioClip eat, float waterPercent, float hungerPercent, float volume)
    {
        drinkSound = drink;
        eatSound = eat;
        drinkWaterPercent = waterPercent;
        eatHungerPercent = hungerPercent;
        soundVolume = volume;
    }

    void ApplyName()
    {
        if (liftable == null) liftable = GetComponent<LiftableObject>();
        if (liftable != null) liftable.objectName = CurrentName;
    }

    /// <summary>
    /// Drink (fresh) or eat (empty) once: stats + sound + message. Returns true when the coconut is finished
    /// (eaten) and should disappear; false when it just became an Empty Coconut.
    /// Doesn't touch the inventory: callers do that.
    /// </summary>
    public bool ConsumeOnce()
    {
        SurvivalStats stats = SurvivalStats.Instance;
        if (stage == Stage.Fresh)
        {
            if (stats != null) stats.Restore(0f, stats.maxWater * drinkWaterPercent / 100f, 0f, 0f);
            PlaySound(drinkSound);
            ConsumeFX.Drink("Coconut"); // drops spilling from the mouth
            BuildingPlacer.ShowMessage($"Drank the coconut   Water +{drinkWaterPercent:0}%", 2f);
            stage = Stage.Empty;
            ApplyName();
            return false;
        }

        if (stats != null) stats.Restore(stats.maxHunger * eatHungerPercent / 100f, 0f, 0f, 0f);
        PlaySound(eatSound);
        ConsumeFX.Eat("Coconut"); // crumbs
        BuildingPlacer.ShowMessage($"Ate the coconut   Hunger +{eatHungerPercent:0}%", 2f);
        return true;
    }

    /// <summary>Right click while it is in hand (or used from the inventory window while it is in the hotbar).</summary>
    public void UseCarried()
    {
        bool finished = ConsumeOnce();
        PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
        if (finished)
        {
            // Eaten: the shell is gone (frees its hotbar slot / hand).
            if (inv == null || !inv.TryConsume(o => o == liftable)) Destroy(gameObject);
        }
        else if (inv != null)
        {
            inv.NotifyItemsChanged(); // its name changed to Empty Coconut
        }
    }

    void PlaySound(AudioClip clip)
    {
        if (clip == null) return;
        Vector3 at = Camera.main != null ? Camera.main.transform.position : transform.position;
        AudioSource.PlayClipAtPoint(clip, at, soundVolume);
    }
}
