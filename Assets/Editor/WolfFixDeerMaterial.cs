// Koyma yeri: Assets/Editor/WolfFixDeerMaterial.cs
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class WolfFixDeerMaterial
{
    const string PrefabPath = "Assets/ithappy/Animals_FREE/Prefabs/Deer_001.prefab";
    const string NewMatPath = "Assets/Deer_Mobile.mat";

    [MenuItem("Tools/Wolf/Fix Deer Material")]
    public static void Fix()
    {
        bool urp = GraphicsSettings.currentRenderPipeline != null;
        Debug.Log("WOLFMAT pipeline = " +
                  (urp ? GraphicsSettings.currentRenderPipeline.name : "Built-in"));

        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr == null)
            {
                Debug.LogError("WOLFMAT SkinnedMeshRenderer bulunamadi");
                return;
            }

            var oldMats = smr.sharedMaterials;
            foreach (var m in oldMats)
            {
                if (m == null) { Debug.Log("WOLFMAT eski materyal: null"); continue; }
                string texPath = m.mainTexture != null
                    ? AssetDatabase.GetAssetPath(m.mainTexture) : "yok";
                Debug.Log("WOLFMAT eski materyal: " + AssetDatabase.GetAssetPath(m) +
                          " | shader=" + m.shader.name + " | texture=" + texPath);
            }

            string targetShader = urp ? "Universal Render Pipeline/Lit" : "Standard";
            Shader shader = Shader.Find(targetShader);
            if (shader == null)
            {
                Debug.LogError("WOLFMAT shader bulunamadi: " + targetShader);
                return;
            }

            var old = oldMats.Length > 0 ? oldMats[0] : null;
            Texture tex = old != null ? old.mainTexture : null;
            Color col = Color.white;
            if (old != null)
            {
                if (old.HasProperty("_BaseColor")) col = old.GetColor("_BaseColor");
                else if (old.HasProperty("_Color")) col = old.GetColor("_Color");
            }

            // Texture bulunamazsa paket klasorunde ara
            if (tex == null)
            {
                foreach (var g in AssetDatabase.FindAssets("t:Texture2D",
                             new[] { "Assets/ithappy/Animals_FREE" }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    string lower = p.ToLowerInvariant();
                    if (lower.Contains("animal") || lower.Contains("deer") || lower.Contains("texture"))
                    {
                        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                        Debug.Log("WOLFMAT texture yedek olarak secildi: " + p);
                        break;
                    }
                }
            }

            var mat = new Material(shader) { name = "Deer_Mobile" };
            if (tex != null) mat.SetTexture(urp ? "_BaseMap" : "_MainTex", tex);
            mat.SetColor(urp ? "_BaseColor" : "_Color", col);

            // Mobil icin ucuz ayarlar: parlaklik yok, GPU instancing acik
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

            // Icinin bos gorunmesini onlemek icin cift tarafli ciz
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.enableInstancing = true;

            AssetDatabase.DeleteAsset(NewMatPath);
            AssetDatabase.CreateAsset(mat, NewMatPath);

            var newMats = new Material[Mathf.Max(1, oldMats.Length)];
            for (int i = 0; i < newMats.Length; i++) newMats[i] = mat;
            smr.sharedMaterials = newMats;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("WOLFMAT bitti: yeni materyal " + NewMatPath +
                      " | shader=" + targetShader + " | texture=" + (tex != null ? tex.name : "YOK"));
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
