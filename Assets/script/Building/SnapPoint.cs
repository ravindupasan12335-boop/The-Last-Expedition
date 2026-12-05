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

    [System.Serializable]
    public class Option
    {
        [Tooltip("This recipe (e.g. Palm Leaf Roof)...")]
        public BuildRecipe recipe;
        [Tooltip("...shows this preview and places this blueprint here (made to fit this structure).")]
        public GameObject previewPrefab, ghostPrefab;
    }
    [Tooltip("Optional: recipes that fit here with their own preview / blueprint (a shelter frame offers a palm and a banana " +
             "leaf roof made for its shape). When this list isn't empty only these recipes snap here.")]
    public Option[] options = new Option[0];

    /// <summary>The option for this recipe, or null (no options = any recipe of the right Snap Type, with its own prefabs).</summary>
    public Option For(BuildRecipe r)
    {
        if (options != null) foreach (Option o in options) if (o != null && o.recipe == r) return o;
        return null;
    }

    public bool Fits(BuildRecipe r) => r != null && accepts == r.snapType && (options == null || options.Length == 0 || For(r) != null);

    /// <summary>The snap point a collider belongs to: its own, or the one on the structure it is part of (aim anywhere at a frame).</summary>
    public static SnapPoint Of(Collider c)
    {
        if (c.TryGetComponent(out SnapPoint sp)) return sp;
        return c.transform.parent != null ? c.transform.parent.GetComponentInChildren<SnapPoint>() : null;
    }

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
