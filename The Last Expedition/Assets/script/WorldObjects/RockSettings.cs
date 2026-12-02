using System;
using UnityEngine;

/// <summary>
/// ONE set of values for every grab-able rock (RockObject with "Use Shared Rock Settings" on):
/// how it sits in the hand (position, angle, grip, sway...) and which rock sizes can be held.
/// Change a rock's hand values on its Liftable Object and every rock changes with it (they are saved here),
/// or edit this asset directly: Assets/Resources/RockSettings.
///
/// Size rules (F on a rock), measured by the rock's biggest side compared with Reference Size:
///   smaller than Reference x Small Below -> goes straight into the inventory as "Stone"
///   between                              -> picked up into your hand (like now)
///   bigger than Reference x Big Above    -> too big to carry
/// </summary>
[CreateAssetMenu(menuName = "The Last Expedition/Rock Settings", fileName = "RockSettings")]
public class RockSettings : ScriptableObject
{
    [Serializable]
    public class HandSettings
    {
        public bool holdInHand = true;
        public Vector3 handPosition = new Vector3(0.22f, -0.21f, 0.36f);
        public Vector3 handPositionWithAxe = new Vector3(-0.24f, -0.73f, 0.41f);
        public Vector3 handEuler = new Vector3(0.24f, -18.49f, 2.23f);
        public float maxSizeInHand = 0.3f;
        public float handScale = 0.67f;
        public bool useOwnGrip = true;
        public Vector3 gripPositionOffset = new Vector3(-0.06f, -0.07f, -0.08f);
        public Vector3 gripRotationOffset = new Vector3(-41.7f, 10.6f, -197.2f);
        public bool useOwnArmPose = false;
        public Vector3 ownElbowHint = new Vector3(0.45f, -0.5f, 0.05f);
        public Vector3 ownFingerCurl = new Vector3(35f, 45f, 30f);
        public Vector3 ownThumbCurl = new Vector3(10f, 20f, 20f);
        public float ownArmIKWeight = 1f;
        public Vector3 chargePullBack = new Vector3(0.06f, 0.08f, -0.18f);
        public Vector3 chargePullBackEuler = new Vector3(-25f, 0f, 0f);
        public float swayRotation = 0.03f;
        public float swayPosition = 0.0002f;
        public float swayRoll = 0.6f;
        public float maxSwayAngle = 15f;
        public float maxSwayDistance = 0.06f;
        public float swaySpring = 120f;
        public float swayDamping = 9f;
        public float pickUpDuration = 0.25f;

        public void ApplyTo(LiftableObject l)
        {
            if (l == null) return;
            l.holdInHand = holdInHand;
            l.handPosition = handPosition;
            l.handPositionWithAxe = handPositionWithAxe;
            l.handEuler = handEuler;
            l.maxSizeInHand = maxSizeInHand;
            l.handScale = handScale;
            l.useOwnGrip = useOwnGrip;
            l.gripPositionOffset = gripPositionOffset;
            l.gripRotationOffset = gripRotationOffset;
            l.useOwnArmPose = useOwnArmPose;
            l.ownElbowHint = ownElbowHint;
            l.ownFingerCurl = ownFingerCurl;
            l.ownThumbCurl = ownThumbCurl;
            l.ownArmIKWeight = ownArmIKWeight;
            l.chargePullBack = chargePullBack;
            l.chargePullBackEuler = chargePullBackEuler;
            l.swayRotation = swayRotation;
            l.swayPosition = swayPosition;
            l.swayRoll = swayRoll;
            l.maxSwayAngle = maxSwayAngle;
            l.maxSwayDistance = maxSwayDistance;
            l.swaySpring = swaySpring;
            l.swayDamping = swayDamping;
            l.pickUpDuration = pickUpDuration;
        }

        public void CopyFrom(LiftableObject l)
        {
            if (l == null) return;
            holdInHand = l.holdInHand;
            handPosition = l.handPosition;
            handPositionWithAxe = l.handPositionWithAxe;
            handEuler = l.handEuler;
            maxSizeInHand = l.maxSizeInHand;
            handScale = l.handScale;
            useOwnGrip = l.useOwnGrip;
            gripPositionOffset = l.gripPositionOffset;
            gripRotationOffset = l.gripRotationOffset;
            useOwnArmPose = l.useOwnArmPose;
            ownElbowHint = l.ownElbowHint;
            ownFingerCurl = l.ownFingerCurl;
            ownThumbCurl = l.ownThumbCurl;
            ownArmIKWeight = l.ownArmIKWeight;
            chargePullBack = l.chargePullBack;
            chargePullBackEuler = l.chargePullBackEuler;
            swayRotation = l.swayRotation;
            swayPosition = l.swayPosition;
            swayRoll = l.swayRoll;
            maxSwayAngle = l.maxSwayAngle;
            maxSwayDistance = l.maxSwayDistance;
            swaySpring = l.swaySpring;
            swayDamping = l.swayDamping;
            pickUpDuration = l.pickUpDuration;
        }
    }

    [Header("In hand (shared by every rock)")]
    public HandSettings hand = new HandSettings();

    [Header("Which rocks can be held")]
    [Tooltip("Biggest side (metres) of the rock size you grab into your hand. Default = Stone_10 at scale 0.24.")]
    [Min(0.01f)] public float referenceSize = 0.3f;
    [Tooltip("Rocks smaller than Reference Size x this go straight into the inventory.")]
    [Range(0.1f, 1f)] public float smallBelow = 0.7f;
    [Tooltip("Rocks bigger than Reference Size x this are too big to carry.")]
    [Range(1f, 5f)] public float bigAbove = 1.5f;
    [Tooltip("Inventory item a small rock becomes (also fills campfire stone pieces).")]
    public string smallRockItem = "Stone";

    static RockSettings instance;

    /// <summary>The shared settings (Resources/RockSettings), or defaults if that asset doesn't exist.</summary>
    public static RockSettings Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<RockSettings>("RockSettings");
            if (instance == null) { instance = CreateInstance<RockSettings>(); instance.name = "RockSettings (defaults)"; }
            return instance;
        }
    }

    void OnValidate()
    {
        // Edits here update every rock right away (also in Play mode).
        foreach (RockObject r in FindObjectsByType<RockObject>(FindObjectsInactive.Include))
            if (r.useSharedRockSettings) r.ApplySharedSettings();
    }
}
