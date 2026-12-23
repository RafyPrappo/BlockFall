using System.IO;
using BlockFall.Character;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace BlockFall.Editor
{
    /// <summary>
    /// BlockFall/Build Sorter Animator Controller — generates
    /// Assets/_Project/Animations/Sorter.controller, the standard
    /// Unity 2.5D pipeline SorterAnimator drives:
    ///   Parameters: Speed (float 0..1), IsGrounded (bool),
    ///   VelocityY (float), IsCarrying (bool), triggers
    ///   Headbutt/Hurt/Dash/Deliver.
    ///   Base Layer: Locomotion 1D Blend Tree (Idle/Walk/Run on
    ///   Speed) + Jump/Fall, Has Exit Time = false, 0.08s
    ///   transitions, plus AnyState one-shot states per trigger.
    ///   Layer 1 "UpperBodyCarry": Override layer with an
    ///   upper-body Avatar Mask; SorterAnimator damps its weight
    ///   0..1 from IsCarrying so running legs never desync.
    /// States ship with empty motions: drop the .fbx clips onto
    /// Idle/Walk/Run/Jump/Fall/Carry/Headbutt/Hurt/Dash/Deliver.
    /// Until then SorterAnimator's procedural rig is the fallback.
    /// If the selected object has a SorterAnimator, the generated
    /// controller is assigned to its Animator (added if missing).
    /// </summary>
    [InitializeOnLoad]
    public static class SorterAnimatorControllerBuilder
    {
        static SorterAnimatorControllerBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (AssetDatabase.LoadAssetAtPath<AnimatorController>(Path) == null
                    && AssetDatabase.LoadAssetAtPath<GameObject>(
                        "Assets/_Project/Models/Sorter/Sorter.fbx") != null)
                    Build();
            };
        }

        static AnimationClip Clip(string name)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(
                "Assets/_Project/Models/Sorter/Sorter.fbx"))
                if (o is AnimationClip c && c.name == name) return c;
            return null;
        }

        const string Folder = "Assets/_Project/Animations";
        const string Path = Folder + "/Sorter.controller";

        [MenuItem("BlockFall/Build Sorter Animator Controller")]
        public static void Build()
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(Path) != null)
                AssetDatabase.DeleteAsset(Path);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(Path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("VelocityY", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsCarrying", AnimatorControllerParameterType.Bool);
            foreach (string t in new[] { "Headbutt", "Hurt", "Dash", "Deliver" })
                controller.AddParameter(t, AnimatorControllerParameterType.Trigger);

            // ---- Base Layer ----
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            var blendTree = new BlendTree
            {
                name = "LocomotionBlendTree",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false,
            };
            AssetDatabase.AddObjectToAsset(blendTree, controller);
            blendTree.AddChild(Clip("idle"), 0f);
            blendTree.AddChild(Clip("walk"), 0.55f);
            blendTree.AddChild(Clip("sprint"), 1f);

            AnimatorState locomotion = sm.AddState("Locomotion");
            locomotion.motion = blendTree;
            AnimatorState jump = sm.AddState("Jump"); jump.motion = Clip("jump");
            AnimatorState fall = sm.AddState("Fall"); fall.motion = Clip("jump");
            sm.defaultState = locomotion;

            AnimatorStateTransition toJump = Transition(locomotion, jump);
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            toJump.AddCondition(AnimatorConditionMode.Greater, 0.1f, "VelocityY");
            Transition(locomotion, fall)
                .AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            Transition(jump, fall)
                .AddCondition(AnimatorConditionMode.Less, -0.1f, "VelocityY");
            Transition(fall, locomotion)
                .AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            Transition(jump, locomotion)
                .AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            foreach (string t in new[] { "Headbutt", "Hurt", "Dash", "Deliver" })
            {
                AnimatorState state = sm.AddState(t);
                AnimatorStateTransition any = sm.AddAnyStateTransition(state);
                any.hasExitTime = false;
                any.duration = 0.08f;
                any.canTransitionToSelf = false;
                any.AddCondition(AnimatorConditionMode.If, 0f, t);
                AnimatorStateTransition back = state.AddTransition(locomotion);
                back.hasExitTime = true;
                back.exitTime = 0.9f;
                back.duration = 0.08f;
            }

            // ---- Layer 1: Upper-Body Carry ----
            var mask = new AvatarMask { name = "UpperBodyMask" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            AssetDatabase.AddObjectToAsset(mask, controller);

            controller.AddLayer("UpperBodyCarry");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].avatarMask = mask;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].defaultWeight = 0f; // SorterAnimator damps 0..1
            controller.layers = layers;
            AnimatorState carry = controller.layers[1].stateMachine.AddState("Carry"); carry.motion = Clip("holding-both");
            controller.layers[1].stateMachine.defaultState = carry;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Assets/Resources/Animations");
            AssetDatabase.DeleteAsset("Assets/Resources/Animations/Sorter.controller");
            AssetDatabase.CopyAsset(Path, "Assets/Resources/Animations/Sorter.controller");
            AssetDatabase.Refresh();

            // Assign to the selected Sorter, if any.
            var sorter = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponent<SorterAnimator>()
                : null;
            if (sorter != null)
            {
                Animator animator = sorter.GetComponent<Animator>();
                if (animator == null) animator = sorter.gameObject.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                sorter.animator = animator;
                EditorUtility.SetDirty(sorter);
                Debug.Log("[BlockFall] Sorter.controller built and assigned to "
                    + sorter.name + ". Drop .fbx clips onto its states.");
            }
            else
            {
                Debug.Log("[BlockFall] Sorter.controller built at " + Path
                    + ". Select the Sorter and re-run to auto-assign, "
                    + "then drop .fbx clips onto its states.");
            }
            Selection.activeObject = controller;
        }

        static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to)
        {
            AnimatorStateTransition tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = 0.08f;
            return tr;
        }
    }
}
