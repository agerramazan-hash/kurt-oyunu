// Koyma yeri: Assets/Editor/WolfDiagnostic.cs
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class WolfDiagnostic
{
    [MenuItem("Tools/Wolf/Dump Diagnostics")]
    public static void Dump()
    {
        DumpController();
        DumpScript();
    }

    static void DumpController()
    {
        var guids = AssetDatabase.FindAssets("WolfPlayer_Animator t:AnimatorController");
        if (guids.Length == 0)
        {
            Debug.LogError("WOLFDIAG WolfPlayer_Animator bulunamadi");
            return;
        }

        string path = AssetDatabase.GUIDToAssetPath(guids[0]);
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        var sb = new StringBuilder();
        sb.AppendLine("WOLFDIAG CONTROLLER " + path);

        foreach (var p in ctrl.parameters)
            sb.AppendLine($"PARAM {p.name} type={p.type} defF={p.defaultFloat} defB={p.defaultBool} defI={p.defaultInt}");

        foreach (var layer in ctrl.layers)
        {
            var sm = layer.stateMachine;
            sb.AppendLine($"LAYER {layer.name} weight={layer.defaultWeight}");
            foreach (var cs in sm.states)
            {
                var s = cs.state;
                string sp = s.speedParameterActive ? s.speedParameter : "-";
                sb.AppendLine($"STATE {s.name} speed={s.speed} speedParam={sp} motion={Describe(s.motion)}");
                foreach (var t in s.transitions) AppendTransition(sb, s.name, t);
            }
            foreach (var t in sm.anyStateTransitions) AppendTransition(sb, "ANY", t);
        }

        Debug.Log(sb.ToString());
    }

    static string Describe(Motion m)
    {
        if (m == null) return "null";
        if (m is AnimationClip c)
            return $"Clip({c.name}, loop={c.isLooping}, len={c.length:F2})";
        if (m is BlendTree bt)
        {
            var sb = new StringBuilder(
                $"BlendTree({bt.name}, type={bt.blendType}, param={bt.blendParameter}, autoThresh={bt.useAutomaticThresholds}) [");
            foreach (var ch in bt.children)
                sb.Append($" {{thr={ch.threshold:F2} pos=({ch.position.x:F2},{ch.position.y:F2}) timeScale={ch.timeScale} {Describe(ch.motion)}}}");
            sb.Append(" ]");
            return sb.ToString();
        }
        return m.name;
    }

    static void AppendTransition(StringBuilder sb, string from, AnimatorStateTransition t)
    {
        string dest = t.isExit ? "EXIT"
            : t.destinationState != null ? t.destinationState.name
            : t.destinationStateMachine != null ? t.destinationStateMachine.name : "?";

        sb.Append($"  TRANS {from} -> {dest} exitTime={t.hasExitTime}({t.exitTime:F2}) " +
                  $"fixedDur={t.hasFixedDuration} dur={t.duration:F2} offset={t.offset:F2} " +
                  $"interrupt={t.interruptionSource} canSelf={t.canTransitionToSelf} conds=[");
        foreach (var c in t.conditions)
            sb.Append($" {c.parameter} {c.mode} {c.threshold:F2};");
        sb.AppendLine(" ]");
    }

    static void DumpScript()
    {
        foreach (var guid in AssetDatabase.FindAssets("WolfPlayerController t:MonoScript"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith("WolfPlayerController.cs")) continue;

            string[] lines = File.ReadAllLines(path);
            const int chunk = 120;
            for (int i = 0; i < lines.Length; i += chunk)
            {
                int count = Mathf.Min(chunk, lines.Length - i);
                var part = new string[count];
                for (int k = 0; k < count; k++) part[k] = (i + k + 1) + ": " + lines[i + k];
                Debug.Log("WOLFDIAG SCRIPT " + path + " part " + (i / chunk + 1) + "\n" + string.Join("\n", part));
            }
            return;
        }
        Debug.LogError("WOLFDIAG WolfPlayerController.cs bulunamadi");
    }
}
