using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Add Swim Animation
///
/// The project has no swimming clips, so this builds two humanoid clips from muscle curves (they work on any
/// Humanoid character, like the Mixamo ones), starting from the "Breathing Idle" pose:
///   Swim Tread        treading water: hands sculling in front, legs cycling (Speed 0)
///   Swim Breaststroke arms reach forward, sweep out and back, frog kick (Speed 0.6+, faster when sprinting)
/// and adds them to PlayerAnimator.controller as a "Swim" state (1D blend on Speed) entered from any state while
/// the IsSwimming bool is on (Cube_Player_Movement sets it from PlayerSwimming). Run it again after changing the
/// numbers below (it replaces its own clips and state; the rest of the controller is left alone).
/// </summary>
public static class PlayerSwimAnimationSetup
{
    const string AnimDir = "Assets/3d-mesh/animations";
    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";
    const string IdlePath = AnimDir + "/Breathing Idle.fbx";
    const string TreadPath = AnimDir + "/Swim Tread.anim";
    const string StrokePath = AnimDir + "/Swim Breaststroke.anim";
    const string Param = "IsSwimming";
    const string StateName = "Swim";

    // one swim cycle (seconds)
    const float TreadCycle = 2.0f, StrokeCycle = 1.5f;
    const int SamplesPerCycle = 30;

    [MenuItem("Tools/The Last Expedition/Add Swim Animation")]
    public static void Run()
    {
        var log = new StringBuilder();
        var idle = AssetDatabase.LoadAllAssetsAtPath(IdlePath).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        if (idle == null) { EditorUtility.DisplayDialog("Add Swim Animation", "Missing " + IdlePath + " (run Setup Player Animations first).", "OK"); return; }

        // the idle pose (first frame) = the base every swim curve is added onto
        var base0 = new Dictionary<string, float>();
        foreach (var b in AnimationUtility.GetCurveBindings(idle))
        {
            if (b.type != typeof(Animator)) continue;
            var c = AnimationUtility.GetEditorCurve(idle, b);
            if (c != null && c.length > 0) base0[b.propertyName] = c.Evaluate(0f);
        }
        log.AppendLine("Idle pose values:");
        foreach (var kv in base0.OrderBy(k => k.Key)) log.AppendLine($"  {kv.Key} = {kv.Value:0.000}");

        var muscles = new HashSet<string>(HumanTrait.MuscleName);
        foreach (string m in Tread.Keys.Concat(Stroke.Keys)) if (!muscles.Contains(m)) log.AppendLine("UNKNOWN MUSCLE: " + m);

        AnimationClip tread = Build(TreadPath, "Swim Tread", TreadCycle, base0, Tread);
        AnimationClip stroke = Build(StrokePath, "Swim Breaststroke", StrokeCycle, base0, Stroke);
        AddToController(tread, stroke, log);

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Temp");
        File.WriteAllText("Temp/SwimAnimSetup.txt", log.ToString());
        Debug.Log("[Swim Animation] Swim Tread + Swim Breaststroke added to PlayerAnimator (state 'Swim', bool IsSwimming).");
    }

    // ------------------------------------------------------------------ the motions (changes from the idle pose, muscle units)

    delegate float Wave(float phase);   // phase 0..1 over one cycle

    static float S(float p, float offset = 0f) => Mathf.Sin((p + offset) * Mathf.PI * 2f);

    /// <summary>Smooth piecewise curve through (phase, value) points, looping.</summary>
    static Wave Keys(params float[] pv)
    {
        return p =>
        {
            int n = pv.Length / 2;
            for (int i = 0; i < n; i++)
            {
                float p0 = pv[i * 2], v0 = pv[i * 2 + 1];
                float p1 = i + 1 < n ? pv[i * 2 + 2] : pv[0] + 1f, v1 = i + 1 < n ? pv[i * 2 + 3] : pv[1];
                float q = p < pv[0] ? p + 1f : p;
                if (q >= p0 && q <= p1) return Mathf.Lerp(v0, v1, Mathf.SmoothStep(0f, 1f, (q - p0) / Mathf.Max(0.0001f, p1 - p0)));
            }
            return pv[1];
        };
    }

    static readonly Dictionary<string, Wave> Tread = Both(new Dictionary<string, Wave>
    {
        // body: a slight lean forward, head up to keep the face out of the water
        { "Spine Front-Back", p => 0.15f },
        { "Head Nod Down-Up", p => -0.15f },
        // hands sculling in front of the chest
        { "#Arm Front-Back", p => 0.55f + 0.15f * S(p) },
        { "#Arm Down-Up", p => 0.35f + 0.08f * S(p, 0.25f) },
        { "#Arm Twist In-Out", p => 0.3f * S(p) },
        { "#Forearm Stretch", p => -0.55f + 0.15f * S(p, 0.25f) },
        { "#Hand Down-Up", p => 0.25f * S(p) },
        // legs cycling (left and right half a cycle apart)
        { "Left Upper Leg Front-Back", p => 0.3f + 0.25f * S(p) },
        { "Right Upper Leg Front-Back", p => 0.3f + 0.25f * S(p, 0.5f) },
        { "Left Lower Leg Stretch", p => -0.55f + 0.35f * S(p, 0.25f) },
        { "Right Lower Leg Stretch", p => -0.55f + 0.35f * S(p, 0.75f) },
        { "#Upper Leg In-Out", p => 0.12f },
        { "#Foot Up-Down", p => -0.3f },
    });

    static readonly Dictionary<string, Wave> Stroke = Both(new Dictionary<string, Wave>
    {
        { "Spine Front-Back", p => 0.3f },
        { "Head Nod Down-Up", p => -0.3f + 0.1f * S(p) },
        // arms: 0.0 hands together forward (glide) -> 0.35 sweep out and back -> 0.65 hands in under the chin -> shoot forward
        { "#Arm Front-Back", Keys(0f, 1.0f, 0.3f, 1.0f, 0.55f, 0.45f, 0.7f, 0.35f, 0.9f, 0.85f) },
        { "#Arm Down-Up", Keys(0f, 0.55f, 0.3f, 0.55f, 0.55f, 0.95f, 0.7f, 0.45f, 0.9f, 0.5f) },
        { "#Arm Twist In-Out", Keys(0f, 0f, 0.3f, 0.2f, 0.55f, -0.3f, 0.75f, 0f) },
        { "#Forearm Stretch", Keys(0f, 0.25f, 0.3f, 0.2f, 0.55f, -0.45f, 0.7f, -1.0f, 0.9f, 0.1f) },
        { "#Shoulder Front-Back", Keys(0f, 0.4f, 0.5f, 0f, 0.9f, 0.4f) },
        // legs: glide straight -> 0.55 knees up and out -> 0.8 kick back together
        { "#Upper Leg Front-Back", Keys(0f, 0f, 0.45f, 0f, 0.7f, 0.55f, 0.85f, -0.05f) },
        { "#Upper Leg In-Out", Keys(0f, 0f, 0.5f, 0.1f, 0.75f, 0.5f, 0.9f, 0f) },
        { "#Lower Leg Stretch", Keys(0f, 0f, 0.45f, -0.1f, 0.72f, -1.3f, 0.88f, 0f) },
        { "#Foot Up-Down", Keys(0f, -0.5f, 0.6f, 0.4f, 0.85f, -0.5f) },
    });

    /// <summary>"#Arm Front-Back" -> the same wave for "Left Arm Front-Back" and "Right Arm Front-Back".</summary>
    static Dictionary<string, Wave> Both(Dictionary<string, Wave> d)
    {
        var o = new Dictionary<string, Wave>();
        foreach (var kv in d)
        {
            if (kv.Key.StartsWith("#")) { o["Left " + kv.Key.Substring(1)] = kv.Value; o["Right " + kv.Key.Substring(1)] = kv.Value; }
            else o[kv.Key] = kv.Value;
        }
        return o;
    }

    // ------------------------------------------------------------------ clip

    static AnimationClip Build(string path, string name, float cycle, Dictionary<string, float> base0, Dictionary<string, Wave> waves)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = name };
            AssetDatabase.CreateAsset(clip, path);
        }
        clip.ClearCurves();
        clip.frameRate = 30f;

        // the idle pose everywhere (root position / rotation, fingers...), held still
        foreach (var kv in base0)
        {
            if (waves.ContainsKey(kv.Key)) continue;
            Set(clip, kv.Key, AnimationCurve.Constant(0f, cycle, kv.Value));
        }
        // the swim motion on top
        foreach (var kv in waves)
        {
            base0.TryGetValue(kv.Key, out float b);
            var keys = new Keyframe[SamplesPerCycle + 1];
            for (int i = 0; i <= SamplesPerCycle; i++)
            {
                float p = (float)i / SamplesPerCycle;
                float v = Mathf.Clamp(b + kv.Value(p % 1f), -1f, 1f);
                keys[i] = new Keyframe(p * cycle, v);
            }
            keys[SamplesPerCycle].value = keys[0].value;   // seamless loop
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            for (int i = 0; i < curve.length; i++) AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            Set(clip, kv.Key, curve);
        }

        var st = AnimationUtility.GetAnimationClipSettings(clip);
        st.loopTime = true;
        st.loopBlend = true;
        st.loopBlendOrientation = true; st.keepOriginalOrientation = true;
        st.loopBlendPositionY = true; st.keepOriginalPositionY = true;
        st.loopBlendPositionXZ = true; st.keepOriginalPositionXZ = true;
        AnimationUtility.SetAnimationClipSettings(clip, st);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    static void Set(AnimationClip clip, string property, AnimationCurve curve) =>
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), curve);

    // ------------------------------------------------------------------ controller

    static void AddToController(AnimationClip tread, AnimationClip stroke, StringBuilder log)
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ac == null) { log.AppendLine("No controller at " + ControllerPath); return; }

        if (!ac.parameters.Any(p => p.name == Param)) ac.AddParameter(Param, AnimatorControllerParameterType.Bool);
        var sm = ac.layers[0].stateMachine;

        // replace our old state (and its blend tree) if it is there
        foreach (var cs in sm.states.Where(s => s.state.name == StateName).ToArray())
        {
            if (cs.state.motion is BlendTree oldTree && AssetDatabase.IsSubAsset(oldTree)) Object.DestroyImmediate(oldTree, true);
            sm.RemoveState(cs.state);
        }
        foreach (var t in sm.anyStateTransitions.Where(t => t.destinationState == null).ToArray()) sm.RemoveAnyStateTransition(t);

        var state = ac.CreateBlendTreeInController(StateName, out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.children = new[]
        {
            new ChildMotion { motion = tread, threshold = 0f, timeScale = 1f },
            new ChildMotion { motion = stroke, threshold = 0.6f, timeScale = 1f },
            new ChildMotion { motion = stroke, threshold = 1.6f, timeScale = 1.45f },   // Shift: faster strokes
        };
        // under the other states in the graph
        var pos = sm.states.Where(s => s.state != state).Select(s => s.position).DefaultIfEmpty(Vector3.zero).Aggregate((a, b) => a.y > b.y ? a : b);
        var arr = sm.states;
        for (int i = 0; i < arr.Length; i++) if (arr[i].state == state) arr[i].position = pos + new Vector3(0f, 80f, 0f);
        sm.states = arr;

        var enter = sm.AddAnyStateTransition(state);
        enter.hasExitTime = false; enter.duration = 0.3f; enter.canTransitionToSelf = false;
        enter.AddCondition(AnimatorConditionMode.If, 0f, Param);

        var loco = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Locomotion") ?? sm.defaultState;
        if (loco != null)
        {
            var exit = state.AddTransition(loco);
            exit.hasExitTime = false; exit.duration = 0.3f;
            exit.AddCondition(AnimatorConditionMode.IfNot, 0f, Param);
        }
        // don't jump / crouch out of the water: those transitions need IsSwimming off
        foreach (var cs in sm.states)
            foreach (var t in cs.state.transitions)
                if (t.destinationState != null && t.destinationState.name == "Crouch" && !t.conditions.Any(c => c.parameter == Param))
                    t.AddCondition(AnimatorConditionMode.IfNot, 0f, Param);

        EditorUtility.SetDirty(ac);
        log.AppendLine($"Controller: state '{StateName}' + any-state transition on {Param}; exit to {(loco != null ? loco.name : "none")}.");
    }
}
