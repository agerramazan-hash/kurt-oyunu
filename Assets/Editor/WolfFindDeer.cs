// Koyma yeri: Assets/Editor/WolfFindDeer.cs
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class WolfFindDeer
{
    static readonly string[] keys =
        { "deer", "stag", "elk", "doe", "fawn", "antelope", "gazelle", "moose", "reindeer" };

    [MenuItem("Tools/Wolf/Find Deer Assets")]
    public static void Find()
    {
        var seen = new HashSet<string>();
        var sb = new StringBuilder("WOLFDEER sonuclar\n");
        int count = 0;

        foreach (var key in keys)
        {
            foreach (var filter in new[] { "t:Prefab ", "t:Model " })
            {
                foreach (var guid in AssetDatabase.FindAssets(filter + key))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (count >= 40 || !seen.Add(path)) continue;
                    count++;
                    sb.AppendLine(Describe(path));
                }
            }
        }

        if (count == 0) sb.AppendLine("Hicbir sey bulunamadi");
        Debug.Log(sb.ToString());
    }

    static string Describe(string path)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) return path + " | yuklenemedi";

        long tris = 0;
        int mats = 0, bones = 0, maxTex = 0;

        foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            tris += Tris(smr.sharedMesh);
            bones += smr.bones.Length;
            mats += smr.sharedMaterials.Length;
            maxTex = Mathf.Max(maxTex, MaxTex(smr.sharedMaterials));
        }

        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            tris += Tris(mf.sharedMesh);

        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            mats += mr.sharedMaterials.Length;
            maxTex = Mathf.Max(maxTex, MaxTex(mr.sharedMaterials));
        }

        bool hasAnimator = go.GetComponentInChildren<Animator>(true) != null;
        return $"{path} | tris={tris} mats={mats} bones={bones} maxTex={maxTex} animator={hasAnimator}";
    }

    static long Tris(Mesh mesh)
    {
        if (mesh == null) return 0;
        long total = 0;
        for (int i = 0; i < mesh.subMeshCount; i++)
            total += (long)mesh.GetIndexCount(i) / 3;
        return total;
    }

    static int MaxTex(Material[] materials)
    {
        int max = 0;
        foreach (var m in materials)
        {
            if (m == null || m.mainTexture == null) continue;
            max = Mathf.Max(max, Mathf.Max(m.mainTexture.width, m.mainTexture.height));
        }
        return max;
    }
}
