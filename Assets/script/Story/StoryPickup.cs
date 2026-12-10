using UnityEngine;

/// <summary>
/// Lets the player pick up a story item with F when the object has no pick-up of its own.
/// Added by its Story Item Zone; picking it up hides the object and tells the zone.
/// </summary>
[DisallowMultipleComponent]
public class StoryPickup : MonoBehaviour, IInteractable
{
    [HideInInspector] public StoryItemZone zone;

    public void Interact(Cube_Player_Movement player)
    {
        if (!enabled) return;
        if (zone != null) zone.GiveTo(player);
        else
        {
            if (TryGetComponent(out StoryItem s)) s.MarkCollected();
            gameObject.SetActive(false);
        }
    }
}
