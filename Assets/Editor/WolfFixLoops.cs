// Koyma yeri: Assets/Editor/WolfFixLoops.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class WolfFixLoops
{
    [MenuItem("Tools/Wolf/Fix Loops And Params")]
    public static void Fix()
    {
        string[] guids = AssetDatabase.FindAssets("WolfPlayer_Animator t:AnimatorController");
        if (guids.Length == 0)
        {
            Debug.LogError("WOLFFIX WolfPlayer_Animator bulunamadi");
            return;
        }

        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(
            AssetDatabase.GUIDToAssetPath(guids[0]));

        // 1) Eksik IsSprinting parametresi
        bool hasSprint = false;
        foreach (var p in ctrl.parameters)
            if (p.name == "IsSprinting") hasSprint = true;

        if (!hasSprint)
        {
            ctrl.AddParameter("IsSprinting", AnimatorControllerParameterType.Bool);
            Debug.Log("WOLFFIX IsSprinting parametresi eklendi");
        }

        // 2) Dongu olmasi gereken clip'ler: Idle ve Walk and Run blend tree
        var clips = new HashSet<AnimationClip>();
        foreach (var layer in ctrl.layers)
            foreach (var cs in layer.stateMachine.states)
                if (cs.state.name == "Idle" || cs.state.name == "Walk and Run")
                    CollectClips(cs.state.motion, clips);

        var modelClips = new Dictionary<string, HashSet<string>>();
        foreach (var clip in clips)
        {
            string path = AssetDatabase.GetAssetPath(clip);

            if (AssetImporter.GetAtPath(path) is ModelImporter)
            {
                if (!modelClips.ContainsKey(path))
                    modelClips[path] = new HashSet<string>();
                modelClips[path].Add(clip.name);
            }
            else
            {
                // Ayri .anim dosyasi
                var s = AnimationUtility.GetAnimationClipSettings(clip);
                if (!s.loopTime)
                {
                    s.loopTime = true;
                    AnimationUtility.SetAnimationClipSettings(clip, s);
                    EditorUtility.SetDirty(clip);
                    Debug.Log("WOLFFIX loop acildi (clip): " + clip.name);
                }
            }
        }

        // FBX icindeki clip'ler: importer ayarindan Loop Time acilir
        foreach (var kv in modelClips)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(kv.Key);
            var anims = importer.clipAnimations;
            if (anims == null || anims.Length == 0)
                anims = importer.defaultClipAnimations;

            bool changed = false;
            foreach (var a in anims)
            {
                if (kv.Value.Contains(a.name) && !a.loopTime)
                {
                    a.loopTime = true;
                    changed = true;
                    Debug.Log("WOLFFIX loop acildi (model): " + a.name + " @ " + kv.Key);
                }
            }

            if (changed)
            {
                importer.clipAnimations = anims;
                importer.SaveAndReimport();
            }
        }

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("WOLFFIX bitti");
    }

    static void CollectClips(Motion m, HashSet<AnimationClip> set)
    {
        if (m is AnimationClip c) set.Add(c);
        else if (m is BlendTree bt)
            foreach (var ch in bt.children) CollectClips(ch.motion, set);
    }
}
