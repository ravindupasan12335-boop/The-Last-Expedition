using UnityEngine;

/// <summary>
/// A tool/weapon lying in the world (e.g. the axe). Look at it and press the interact key (F) to pick it up:
/// it disappears from the world and shows in first-person view (FirstPersonViewModel). G puts it down again.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HandHeldItem : MonoBehaviour, IInteractable
{
    public void Interact(Cube_Player_Movement player)
    {
        if (player != null) player.EquipRightHand(this);
    }
}
