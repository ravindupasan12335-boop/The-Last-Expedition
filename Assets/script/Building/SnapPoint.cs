using UnityEngine;

public enum SnapType { None, Wall, Roof, Floor }

/// <summary>
/// Put on an empty child of a FINAL structure (e.g. a shelter frame) where a wall / roof / floor can attach.
/// It gets a small trigger sphere; while placing a recipe whose Snap Type matches, aiming at it locks the
/// preview to this point's position and rotation.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public class SnapPoint : MonoBehaviour
{
    [Tooltip("What can attach here.")]
    public SnapType accepts = SnapType.Wall;
    [Tooltip("Size of the aim target (metres).")]
    public float radius = 0.35f;

    /// <summary>Something is already built here.</summary>
    public bool Occupied { get; set; }

    void Reset() => Setup();
    void Awake() => Setup();

    void Setup()
    {
        var sc = GetComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = radius;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = accepts == SnapType.Roof ? Color.cyan : accepts == SnapType.Floor ? Color.yellow : Color.magenta;
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawRay(transform.position, transform.forward * radius * 2f);
    }
}
