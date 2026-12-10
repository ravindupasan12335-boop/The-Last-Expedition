using UnityEngine;

/// <summary>Small bits (screws, bolts, the needle) pass F on to the part they belong to.</summary>
public class RadioRepairProxy : MonoBehaviour, IInteractable
{
    public GameObject target;

    public void Interact(Cube_Player_Movement player)
    {
        if (target == null) return;
        foreach (MonoBehaviour mb in target.GetComponents<MonoBehaviour>())
            if (mb is IInteractable i && !(mb is RadioRepairProxy)) { i.Interact(player); return; }
    }
}
