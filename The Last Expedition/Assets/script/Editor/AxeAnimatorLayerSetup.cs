using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Adds an "Axe" layer to PlayerAnimator.controller (right arm + fingers only), with
/// Empty -> Axe Idle -> Axe Swing states. FirstPersonArmIK fades this layer in while the axe is held,
/// so the normal locomotion and the axe animation blend smoothly.
///
/// Safe to run again: it rebuilds only the Axe layer and keeps any clips you dragged into its states.
/// </summary>
public static class AxeAnimatorLayerSetup
{
    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";
    const string AnimDir = "Assets/3d-mesh/animations";
    const string MaskPath = AnimDir + "/AxeArm.mask";
    public const string LayerName = "Axe";
    public const string HasAxeParam = "HasAxe";
    public const string SwingParam = "AxeSwing";
    public const string IdleSpeedParam = "AxeIdleSpeed";
    public const string SwingSpeedParam = "AxeSwingSpeed";

    [MenuItem("Tools/The Last Expedition/Add Axe Animator Layer")]
    public static void Setup()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            Debug.LogWarning("AxeAnimatorLayerSetup: " + ControllerPath + " not found.");
            return;
        }

        // Keep clips the user already assigned on a previous run.
        Motion idleClip = null, swingClip = null;
        int old = System.Array.FindIndex(controller.layers, l => l.name == LayerName);
        if (old >= 0)
        {
            var states = controller.layers[old].stateMachine.states.Select(s => s.state).ToArray();
            idleClip = states.FirstOrDefault(s => s.name == "Axe Idle")?.motion;
            swingClip = states.FirstOrDefault(s => s.name == "Axe Swing")?.motion;
            controller.RemoveLayer(old);
        }
        int grip = System.Array.FindIndex(controller.layers, l => l.name == "RightHandGrip"); // old, unused
        if (grip >= 0) controller.RemoveLayer(grip);

        if (idleClip == null) idleClip = FindClip("axe", "idle") ?? FindClip("axe", "hold");
        if (swingClip == null) swingClip = FindClip("axe", "swing") ?? FindClip("axe", "chop") ?? FindClip("axe", "attack")
                                           ?? FindClip("throw", null); // overhand motion, close to a chop

        AddParam(controller, HasAxeParam, AnimatorControllerParameterType.Bool);
        AddParam(controller, SwingParam, AnimatorControllerParameterType.Trigger);
        AddParam(controller, IdleSpeedParam, AnimatorControllerParameterType.Float, 1f);
        AddParam(controller, SwingSpeedParam, AnimatorControllerParameterType.Float, 1f);

        // Mask: right arm and right fingers only, so the body/head (and the first-person camera) are untouched.
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
        if (mask == null)
        {
            mask = new AvatarMask { name = "AxeArm" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.RightArm || part == AvatarMaskBodyPart.RightFingers);
            }
            AssetDatabase.CreateAsset(mask, MaskPath);
        }

        controller.AddLayer(LayerName);
        var layers = controller.layers;
        int idx = layers.Length - 1;
        var layer = layers[idx];
        layer.avatarMask = mask;
        layer.blendingMode = AnimatorLayerBlendingMode.Override;
        layer.defaultWeight = 0f; // FirstPersonArmIK fades it in while the axe is held
        layer.iKPass = false;

        AnimatorStateMachine sm = layer.stateMachine;
        AnimatorState empty = sm.AddState("Empty", new Vector3(250, 0, 0));
        empty.writeDefaultValues = false;
        AnimatorState idle = sm.AddState("Axe Idle", new Vector3(250, 100, 0));
        idle.motion = idleClip;
        idle.writeDefaultValues = false;
        idle.speedParameterActive = true; // FirstPersonArmIK > Axe Idle Speed
        idle.speedParameter = IdleSpeedParam;
        AnimatorState swing = sm.AddState("Axe Swing", new Vector3(520, 100, 0));
        swing.motion = swingClip;
        swing.writeDefaultValues = false;
        swing.speedParameterActive = true; // FirstPersonArmIK > Axe Swing Speed
        swing.speedParameter = SwingSpeedParam;
        sm.defaultState = empty;

        var toIdle = empty.AddTransition(idle);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.25f;
        toIdle.AddCondition(AnimatorConditionMode.If, 0, HasAxeParam);

        var toEmpty = idle.AddTransition(empty);
        toEmpty.hasExitTime = false;
        toEmpty.duration = 0.25f;
        toEmpty.AddCondition(AnimatorConditionMode.IfNot, 0, HasAxeParam);

        var toSwing = sm.AddAnyStateTransition(swing);
        toSwing.hasExitTime = false;
        toSwing.duration = 0.1f;
        toSwing.canTransitionToSelf = true; // restart on every swing (holding the button = back-to-back swings)
        toSwing.AddCondition(AnimatorConditionMode.If, 0, SwingParam);

        var swingBack = swing.AddTransition(idle);
        swingBack.hasExitTime = true;
        swingBack.exitTime = 0.85f;
        swingBack.duration = 0.2f;

        layers[idx] = layer;
        controller.layers = layers;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();

        Debug.Log($"AxeAnimatorLayerSetup: '{LayerName}' layer ready. Axe Idle = {(idleClip ? idleClip.name : "(empty, drag a clip in)")}, " +
                  $"Axe Swing = {(swingClip ? swingClip.name : "(empty, drag a clip in)")}.");
    }

    static void AddParam(AnimatorController c, string name, AnimatorControllerParameterType type, float defaultFloat = 0f)
    {
        if (c.parameters.Any(p => p.name == name)) return;
        c.AddParameter(new AnimatorControllerParameter { name = name, type = type, defaultFloat = defaultFloat });
    }

    /// <summary>First animation clip in the animations folder whose file name contains both words.</summary>
    static AnimationClip FindClip(string word, string word2)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { AnimDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string file = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (!file.Contains(word) || (word2 != null && !file.Contains(word2))) continue;
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(a => !a.name.StartsWith("__preview__"));
            if (clip != null) return clip;
        }
        return null;
    }
}
