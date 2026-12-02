using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > The Last Expedition > Setup Player Animations
///
/// Makes the character and the Mixamo clips in Assets/3d-mesh/animations Humanoid (so clips retarget onto
/// the character by bone, and left/right turns can be mirrored), then builds PlayerAnimator.controller:
///
///   Locomotion (2D blend: Turn x Speed)  idle / walk / sprint / walk + sprint turning left & right
///   Crouch                               crouched walking, frozen pose when standing still (CrouchSpeed)
///   Jump                                 Any State on the Jump trigger, back when grounded
///
/// Parameters are driven by Cube_Player_Movement: Speed, Turn, IsGrounded, IsCrouching, Jump, CrouchSpeed.
/// </summary>
public static class PlayerAnimationSetup
{
    const string AnimDir = "Assets/3d-mesh/animations";
    const string ControllerPath = "Assets/3d-mesh/PlayerAnimator.controller";

    // file name (without .fbx) -> loop?, bake Y into pose?
    static readonly Dictionary<string, (bool loop, bool bakeY)> Clips = new Dictionary<string, (bool, bool)>
    {
        { "Breathing Idle", (true, true) },
        { "Walking", (true, true) },
        { "Running", (true, true) },
        { "Walking Left Turn", (true, true) },
        { "Running Right Turn", (true, true) },
        { "Crouched Walking", (true, true) },
        { "Jumping", (false, false) }, // vertical motion comes from the Rigidbody, not the clip
    };

    [MenuItem("Tools/The Last Expedition/Setup Player Animations")]
    public static void Setup()
    {
        string characterPath = PlayerCharacterSetup.ModelPath;
        if (!MakeHumanoid(characterPath, null))
        {
            EditorUtility.DisplayDialog("Setup Player Animations", $"Character model not found ({characterPath}).", "OK");
            return;
        }

        var clips = new Dictionary<string, AnimationClip>();
        foreach (var kv in Clips)
        {
            string path = $"{AnimDir}/{kv.Key}.fbx";
            if (!File.Exists(path)) { Debug.LogWarning($"PlayerAnimationSetup: missing {path}"); continue; }
            MakeHumanoid(path, kv.Value);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip != null) clips[kv.Key] = clip;
        }

        var controller = BuildController(clips);
        HookUpScene(controller, characterPath);

        AssetDatabase.SaveAssets();
        Debug.Log($"PlayerAnimationSetup: {clips.Count} clips set up in {ControllerPath}. Save the scene (Ctrl+S) and press Play.");
    }

    // ------------------------------------------------------------------ import settings

    static bool MakeHumanoid(string path, (bool loop, bool bakeY)? clipSettings)
    {
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) return false;

        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = true;

        if (clipSettings.HasValue)
        {
            var (loop, bakeY) = clipSettings.Value;
            var src = mi.defaultClipAnimations;
            if (src.Length > 0)
            {
                var c = src[0];
                c.name = Path.GetFileNameWithoutExtension(path);
                c.loopTime = loop;
                c.loopPose = loop;
                // In place: the Rigidbody moves and the mouse turns the player, so root motion is dropped.
                c.lockRootRotation = false;      // turning in the clip is discarded, not baked into the body
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = bakeY;       // keep crouch/walk body height from the clip
                c.keepOriginalPositionY = true;
                c.heightFromFeet = false;
                c.lockRootPositionXZ = false;    // forward travel discarded (Rigidbody does it)
                c.keepOriginalPositionXZ = true;
                c.mirror = false;
                mi.clipAnimations = new[] { c };
            }
        }

        mi.SaveAndReimport();
        return true;
    }

    // ------------------------------------------------------------------ controller

    static AnimationClip Get(Dictionary<string, AnimationClip> clips, string name)
    {
        clips.TryGetValue(name, out var c);
        return c;
    }

    static AnimatorController BuildController(Dictionary<string, AnimationClip> clips)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("Turn", AnimatorControllerParameterType.Float);
        ac.AddParameter(new AnimatorControllerParameter { name = "IsGrounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
        ac.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
        ac.AddParameter(new AnimatorControllerParameter { name = "CrouchSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        var sm = ac.layers[0].stateMachine;

        // Locomotion: x = Turn (-1 left .. 1 right), y = Speed (0 idle, 1 walk, 2 sprint)
        var loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.FreeformCartesian2D;
        tree.blendParameter = "Turn";
        tree.blendParameterY = "Speed";
        tree.useAutomaticThresholds = false;

        var idle = Get(clips, "Breathing Idle");
        var walk = Get(clips, "Walking");
        var run = Get(clips, "Running");
        var walkLeft = Get(clips, "Walking Left Turn");
        var runRight = Get(clips, "Running Right Turn");

        var children = new List<ChildMotion>();
        void Add(Motion m, float x, float y, bool mirror = false)
        {
            if (m == null) return;
            children.Add(new ChildMotion { motion = m, position = new Vector2(x, y), timeScale = 1f, mirror = mirror, cycleOffset = 0f });
        }
        Add(idle, 0f, 0f);
        Add(walk, 0f, 1f);
        Add(walkLeft, -1f, 1f);
        Add(walkLeft, 1f, 1f, mirror: true);   // no right-turn walk clip: mirror the left one
        Add(run, 0f, 2f);
        Add(runRight, 1f, 2f);
        Add(runRight, -1f, 2f, mirror: true);  // no left-turn run clip: mirror the right one
        tree.children = children.ToArray();
        sm.defaultState = loco;

        // Crouch
        var crouch = sm.AddState("Crouch");
        crouch.motion = Get(clips, "Crouched Walking");
        crouch.speedParameter = "CrouchSpeed";
        crouch.speedParameterActive = true;

        // Jump
        var jump = sm.AddState("Jump");
        jump.motion = Get(clips, "Jumping");

        var toCrouch = loco.AddTransition(crouch);
        toCrouch.hasExitTime = false; toCrouch.duration = 0.2f;
        toCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

        var fromCrouch = crouch.AddTransition(loco);
        fromCrouch.hasExitTime = false; fromCrouch.duration = 0.2f;
        fromCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");

        var toJump = sm.AddAnyStateTransition(jump);
        toJump.hasExitTime = false; toJump.duration = 0.1f;
        toJump.offset = 0.15f;             // skip most of the clip's wind-up; physics leaves the ground at once
        toJump.canTransitionToSelf = false;
        toJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");

        var land = jump.AddTransition(loco);
        // Leave the jump the moment the feet touch down (the script keeps IsGrounded false while airborne).
        land.hasExitTime = false; land.duration = 0.15f;
        land.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

        EditorUtility.SetDirty(ac);
        return ac;
    }

    // ------------------------------------------------------------------ scene

    static void HookUpScene(AnimatorController controller, string characterPath)
    {
        var avatar = AssetDatabase.LoadAllAssetsAtPath(characterPath).OfType<Avatar>().FirstOrDefault();
        if (avatar != null && !avatar.isHuman)
            Debug.LogWarning("PlayerAnimationSetup: the character avatar is not Humanoid. Check the Rig tab of " + characterPath);

        int n = 0;
        foreach (var player in Object.FindObjectsByType<Cube_Player_Movement>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var anim = player.roboAnimator != null ? player.roboAnimator : player.GetComponentInChildren<Animator>();
            if (anim == null) anim = Undo.AddComponent<Animator>(player.gameObject);

            Undo.RecordObject(anim, "Player Animator");
            anim.runtimeAnimatorController = controller;
            if (avatar != null) anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.updateMode = AnimatorUpdateMode.Normal;
            EditorUtility.SetDirty(anim);
            PrefabUtility.RecordPrefabInstancePropertyModifications(anim);

            Undo.RecordObject(player, "Player Animator");
            player.roboAnimator = anim;
            EditorUtility.SetDirty(player);

            // The placeholder procedural poses would fight the real clips.
            var proc = player.GetComponent<ProceduralLocomotion>();
            if (proc != null) { Undo.RecordObject(proc, "Disable procedural poses"); proc.enabled = false; EditorUtility.SetDirty(proc); }

            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            n++;
        }
        if (n == 0) Debug.LogWarning("PlayerAnimationSetup: no Cube_Player_Movement found in the open scene; the controller is built but not assigned.");
    }
}
