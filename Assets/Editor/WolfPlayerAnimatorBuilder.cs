using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WolfPlayerAnimatorBuilder
{
    private const string AnimationFolder = "Assets/Hatogame_new/BossMonsterPack1/Wolfboss/Animation";
    private const string ControllerPath = "Assets/Hatogame_new/BossMonsterPack1/Wolfboss/Controller/WolfPlayer_Animator.controller";

    [MenuItem("Tools/Kurt Animasyonlarını Bağla")]
    private static void BuildAndAssign()
    {
        GameObject wolf = Selection.activeGameObject;
        if (wolf == null || wolf.GetComponentInChildren<Animator>() == null)
            wolf = GameObject.Find("Wolfboss_A");
        if (wolf == null)
        {
            Debug.LogError("Sahnede Wolfboss_A bulunamadı. Hiyerarşiden kurdu seçip tekrar deneyin.");
            return;
        }

        Animator animator = wolf.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogError("Kurt prefabında Animator bileşeni bulunamadı.");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
        {
            Debug.LogError("WolfPlayer_Animator.controller zaten var; üzerine yazmadım.");
            return;
        }

        AnimationClip idleClip = FindClip("idle");
        AnimationClip walkClip = FindClip("walk");
        AnimationClip runClip = FindClip("run");
        AnimationClip attack1Clip = FindClip("attack1");
        AnimationClip attack2Clip = FindClip("attack2");
        AnimationClip attack3Clip = FindClip("attack3");
        AnimationClip hitClip = FindClip("hit");
        AnimationClip dieClip = FindClip("die");
        if (idleClip == null || walkClip == null || runClip == null || attack1Clip == null || attack2Clip == null || attack3Clip == null || hitClip == null || dieClip == null)
        {
            Debug.LogError("Kurt animasyon kliplerinden biri bulunamadı. Eski Animator Controller korunuyor.");
            return;
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
        controller.AddParameter("IsSprinting", AnimatorControllerParameterType.Bool);  // Hızlı koşu bayrağı
        controller.AddParameter("SprintBlend", AnimatorControllerParameterType.Float); // Smooth geçiş değeri
        controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Attack1", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Attack2", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Attack3", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idle = machine.AddState("Idle");
        idle.motion = idleClip;
        machine.defaultState = idle;

        AnimatorState locomotion = controller.CreateBlendTreeInController("Walk and Run", out BlendTree blendTree, 0);
        blendTree.blendType = BlendTreeType.Simple1D;
        blendTree.blendParameter = "MoveSpeed";
        blendTree.useAutomaticThresholds = false;
        blendTree.AddChild(walkClip, 2.1f);   // Yürüme: walkSpeed = 2.1
        blendTree.AddChild(runClip, 4.2f);    // Koşu:   runSpeed  = 4.2
        // Sprint (hızlı koşu) için run animasyonu hızlandırılmış şekilde tekrar kullanılır
        // Eğer ayrı sprint animasyonu varsa aşağıya ekle: blendTree.AddChild(sprintClip, 8.5f);
        blendTree.AddChild(runClip, 8.5f);    // Sprint:  sprintSpeed = 8.5 (run klibini hızlı oynatır)

        AnimatorState airborne = machine.AddState("Airborne (no jump clip in asset)");
        airborne.motion = idleClip;
        AnimatorState attack1 = machine.AddState("Attack 1");
        attack1.motion = attack1Clip;
        AnimatorState attack2 = machine.AddState("Attack 2");
        attack2.motion = attack2Clip;
        AnimatorState attack3 = machine.AddState("Attack 3");
        attack3.motion = attack3Clip;
        AnimatorState hit = machine.AddState("Hit");
        hit.motion = hitClip;
        AnimatorState die = machine.AddState("Die");
        die.motion = dieClip;

        AnimatorStateTransition idleToMove = idle.AddTransition(locomotion);
        idleToMove.hasExitTime = false;
        idleToMove.AddCondition(AnimatorConditionMode.Greater, 0.1f, "MoveSpeed"); // Daha hızlı geçiş

        AnimatorStateTransition moveToIdle = locomotion.AddTransition(idle);
        moveToIdle.hasExitTime = false;
        moveToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "MoveSpeed"); // Daha hızlı durma

        AnimatorStateTransition anyJump = machine.AddAnyStateTransition(airborne);
        anyJump.hasExitTime = false;
        anyJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");

        AnimatorStateTransition airToIdle = airborne.AddTransition(idle);
        airToIdle.hasExitTime = false;
        airToIdle.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        airToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "MoveSpeed");

        AnimatorStateTransition airToMove = airborne.AddTransition(locomotion);
        airToMove.hasExitTime = false;
        airToMove.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        airToMove.AddCondition(AnimatorConditionMode.Greater, 0.15f, "MoveSpeed");

        AddAction(machine, attack1, "Attack1", idle, locomotion);
        AddAction(machine, attack2, "Attack2", idle, locomotion);
        AddAction(machine, attack3, "Attack3", idle, locomotion);
        AddAction(machine, hit, "Hit", idle, locomotion);
        AnimatorStateTransition anyDie = machine.AddAnyStateTransition(die);
        anyDie.hasExitTime = false;
        anyDie.AddCondition(AnimatorConditionMode.If, 0f, "Die");

        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        EditorUtility.SetDirty(animator);
        EditorSceneManager.MarkSceneDirty(wolf.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Kurt için Idle, Walk/Run/Sprint blend tree (2.1→4.2→8.5), Jump fizik geçişi ve Attack/Hit/Die animasyonları bağlandı.\n" +
                  "Sprint: Sol Shift + hareket tuşu (hız: 8.5 u/s)\nKoşu: Sadece WASD (hız: 4.2 u/s)\nYürüme: Küçük joystick girdisi (hız: 2.1 u/s)");
    }

    private static void AddAction(AnimatorStateMachine machine, AnimatorState action, string triggerName, AnimatorState idle, AnimatorState locomotion)
    {
        AnimatorStateTransition anyAction = machine.AddAnyStateTransition(action);
        anyAction.hasExitTime = false;
        anyAction.duration = 0.08f;
        anyAction.AddCondition(AnimatorConditionMode.If, 0f, triggerName);

        AnimatorStateTransition actionToIdle = action.AddTransition(idle);
        actionToIdle.hasExitTime = true;
        actionToIdle.exitTime = 0.9f;
        actionToIdle.AddCondition(AnimatorConditionMode.Less, 0.15f, "MoveSpeed");

        AnimatorStateTransition actionToMove = action.AddTransition(locomotion);
        actionToMove.hasExitTime = true;
        actionToMove.exitTime = 0.9f;
        actionToMove.AddCondition(AnimatorConditionMode.Greater, 0.15f, "MoveSpeed");
    }

    private static AnimationClip FindClip(string clipName)
    {
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { AnimationFolder });
        foreach (string guid in modelGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!System.IO.Path.GetFileNameWithoutExtension(path).EndsWith("@" + clipName, StringComparison.OrdinalIgnoreCase))
                continue;
            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().ToArray();
            AnimationClip match = clips.FirstOrDefault(clip => clip.name.EndsWith("@" + clipName, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
            if (clips.Length > 0) return clips[0];
        }
        return null;
    }
}
