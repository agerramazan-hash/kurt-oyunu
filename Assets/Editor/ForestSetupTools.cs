using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ForestTools
{
    public static class ForestSetupTools
    {
        private const string BackupScenePath = "Assets/Scenes/SampleScene_backup.unity";
        private const string ForestTerrainDataPath = "Assets/ForestTerrainData.asset";
        private const string AuditOutputPath = "Logs/forest_asset_audit.txt";

        [MenuItem("Tools/Forest/1. Bind ForestTerrainData And Audit Assets")]
        public static void BindTerrainAndAuditAssets()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != BackupScenePath)
            {
                Debug.LogError($"[ForestSetupTools] Active scene is '{activeScene.path}', expected '{BackupScenePath}'. Aborting.");
                return;
            }

            TerrainData forestData = AssetDatabase.LoadAssetAtPath<TerrainData>(ForestTerrainDataPath);
            if (forestData == null)
            {
                Debug.LogError($"[ForestSetupTools] Could not load TerrainData at '{ForestTerrainDataPath}'.");
                return;
            }

            Terrain terrain = UnityEngine.Object.FindObjectOfType<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[ForestSetupTools] No Terrain found in active scene.");
                return;
            }

            TerrainCollider terrainCollider = terrain.GetComponent<TerrainCollider>();
            Undo.RecordObject(terrain, "Bind ForestTerrainData to Terrain");
            terrain.terrainData = forestData;
            EditorUtility.SetDirty(terrain);

            if (terrainCollider != null)
            {
                Undo.RecordObject(terrainCollider, "Bind ForestTerrainData to TerrainCollider");
                terrainCollider.terrainData = forestData;
                EditorUtility.SetDirty(terrainCollider);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);

            var sb = new StringBuilder();
            sb.AppendLine("=== SCENE & TERRAIN AUDIT ===");
            sb.AppendLine($"Active Scene: {activeScene.path} (isDirty={activeScene.isDirty})");
            sb.AppendLine($"Terrain GameObject: {terrain.gameObject.name}, pos={terrain.transform.position}");
            sb.AppendLine($"Bound Terrain.terrainData: {(terrain.terrainData != null ? AssetDatabase.GetAssetPath(terrain.terrainData) : "null")}");
            sb.AppendLine($"Bound TerrainCollider.terrainData: {(terrainCollider != null && terrainCollider.terrainData != null ? AssetDatabase.GetAssetPath(terrainCollider.terrainData) : "null")}");
            sb.AppendLine($"Terrain.drawInstanced={terrain.drawInstanced}, pixelError={terrain.heightmapPixelError}, treeDistance={terrain.treeDistance}, treeBillboardDist={terrain.treeBillboardDistance}, treeMaxFullLOD={terrain.treeMaximumFullLODCount}, detailDist={terrain.detailObjectDistance}, detailDensity={terrain.detailObjectDensity}");
            AppendTerrainDataInfo(sb, forestData);

            sb.AppendLine("\n=== ASSETS AUDIT (Assets/) ===");
            string[] allPaths = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                         && !p.StartsWith("Assets/Editor/", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p)
                .ToArray();

            sb.AppendLine($"Total asset paths under Assets/ (excluding Assets/Editor/): {allPaths.Length}");
            foreach (string path in allPaths)
            {
                if (AssetDatabase.IsValidFolder(path))
                {
                    sb.AppendLine($"[DIR] {path}");
                }
            }

            sb.AppendLine("\n--- PREFABS ---");
            foreach (string path in allPaths.Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)))
            {
                AppendPrefabAudit(sb, path);
            }

            sb.AppendLine("\n--- MODELS (.fbx/.obj/.blend) ---");
            foreach (string path in allPaths.Where(p =>
                p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".blend", StringComparison.OrdinalIgnoreCase)))
            {
                AppendModelAudit(sb, path);
            }

            sb.AppendLine("\n--- MATERIALS (.mat) ---");
            foreach (string path in allPaths.Where(p => p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)))
            {
                AppendMaterialAudit(sb, path);
            }

            sb.AppendLine("\n--- TERRAIN LAYERS (.terrainlayer) & TERRAIN DATA (.asset) ---");
            foreach (string path in allPaths.Where(p =>
                p.EndsWith(".terrainlayer", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)))
            {
                TerrainLayer tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (tl != null)
                {
                    sb.AppendLine($"[TerrainLayer] {path} | diffuse={(tl.diffuseTexture != null ? tl.diffuseTexture.name : "null")} ({(tl.diffuseTexture != null ? tl.diffuseTexture.width + "x" + tl.diffuseTexture.height : "-")}) | normal={(tl.normalMapTexture != null ? tl.normalMapTexture.name : "null")} | tileSize={tl.tileSize} | metallic={tl.metallic} smoothness={tl.smoothness}");
                }
                else
                {
                    UnityEngine.Object obj = AssetDatabase.LoadMainAssetAtPath(path);
                    sb.AppendLine($"[Asset] {path} | type={(obj != null ? obj.GetType().Name : "null")}");
                }
            }

            sb.AppendLine("\n--- TEXTURES ---");
            foreach (string path in allPaths.Where(p =>
                p.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".tif", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".exr", StringComparison.OrdinalIgnoreCase)))
            {
                AppendTextureAudit(sb, path);
            }

            sb.AppendLine("\n--- OTHER FILES (scenes, shaders, scripts, etc.) ---");
            foreach (string path in allPaths.Where(p =>
                !AssetDatabase.IsValidFolder(p) &&
                !p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".blend", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".terrainlayer", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".psd", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".tif", StringComparison.OrdinalIgnoreCase) &&
                !p.EndsWith(".exr", StringComparison.OrdinalIgnoreCase)))
            {
                sb.AppendLine($"[File] {path}");
            }

            string fullOutPath = Path.GetFullPath(AuditOutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutPath));
            File.WriteAllText(fullOutPath, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[ForestSetupTools] Bound ForestTerrainData and wrote asset audit to '{AuditOutputPath}' ({allPaths.Length} entries).");
        }

        [MenuItem("Tools/Forest/2. Detailed Mobile Asset Evaluation")]
        public static void DetailedMobileEval()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== DETAILED MOBILE ASSET EVALUATION ===");
            sb.AppendLine($"BuildTarget={EditorUserBuildSettings.activeBuildTarget}, ColorSpace={PlayerSettings.colorSpace}");

            // Check Standard tree materials (Rendering Mode, alpha cutoff, double-sided, instancing)
            sb.AppendLine("\n--- STANDARD TREE MATERIALS ---");
            string[] treeMats = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.StartsWith("Assets/Realistic Tree/Source/Materials/Standard/", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p)
                .ToArray();
            foreach (string p in treeMats)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) continue;
                float mode = m.HasProperty("_Mode") ? m.GetFloat("_Mode") : -1f;
                float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : -1f;
                bool hasNormal = m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null;
                sb.AppendLine($"[Mat] {p} | shader={m.shader.name} | mode={mode} (0=Opaque,1=Cutout,2=Fade,3=Transp) | cutoff={cutoff:F2} | hasNormal={hasNormal} | instancing={m.enableInstancing} | queue={m.renderQueue}");
            }

            // Check Particle Systems on Standard Tree Prefabs
            sb.AppendLine("\n--- PARTICLE SYSTEMS ON STANDARD TREE PREFABS ---");
            string[] samplePrefabs = new[]
            {
                "Assets/Realistic Tree/Prefabs/Standard/Ash/Ash 1.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Birch/Birch 1.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Birch/Birch 8.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Chestnut/Chestnut 1.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Spruce/Spruce 1.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Spruce/Spruce 10.prefab",
                "Assets/Realistic Tree/Prefabs/Standard/Weeping Willow/Weeping_Willow 2.prefab",
            };
            foreach (string p in samplePrefabs)
            {
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                Bounds b = CalculateBounds(go);
                sb.AppendLine($"[SamplePrefab] {p} | boundsSize={b.size} | boundsMinY={b.min.y:F2}");
                foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    var em = ps.emission;
                    var shape = ps.shape;
                    var psr = ps.GetComponent<ParticleSystemRenderer>();
                    sb.AppendLine($"  PS: maxP={main.maxParticles}, lifetime={main.startLifetime.constantMin:F1}-{main.startLifetime.constantMax:F1}, size={main.startSize.constantMin:F2}-{main.startSize.constantMax:F2}, simSpace={main.simulationSpace}, rate={em.rateOverTime.constant}, shape={shape.shapeType}, radius={shape.radius:F2}, renderMode={(psr != null ? psr.renderMode.ToString() : "-")}, mat={(psr != null && psr.sharedMaterial != null ? AssetDatabase.GetAssetPath(psr.sharedMaterial) : "null")}");
                }
            }

            // Sample ground textures colors/dimensions and TerrainData heights
            sb.AppendLine("\n--- GROUND & GRASS ASSETS ---");
            for (int i = 1; i <= 14; i++)
            {
                string matPath = $"Assets/ADG_Textures/ground_vol1/ground{i}/ground{i}.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (m == null) continue;
                Texture mainTex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Texture normTex = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                sb.AppendLine($"[GroundMat] ground{i}: main={(mainTex != null ? mainTex.width + "x" + mainTex.height : "null")}, normal={(normTex != null ? normTex.name : "null")}, metallic={(m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f):F2}, gloss={(m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0f):F2}");
            }

            // Sample ForestTerrainData height at key points
            Terrain terrain = UnityEngine.Object.FindObjectOfType<Terrain>();
            if (terrain != null && terrain.terrainData != null)
            {
                sb.AppendLine("\n--- TERRAIN HEIGHT SAMPLES ---");
                float[] coords = new[] { -80f, -40f, 0f, 40f, 80f };
                foreach (float z in coords)
                {
                    var row = new List<string>();
                    foreach (float x in coords)
                    {
                        float h = terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y;
                        row.Add($"({x},{z})={h:F2}");
                    }
                    sb.AppendLine("  " + string.Join(" | ", row));
                }

                // Check existing scene objects vs terrain height
                foreach (string name in new[] { "Main Camera", "Directional Light", "Cube", "rock1_LOD0", "rock1_LOD0 (1)", "rock1_LOD0 (2)" })
                {
                    GameObject obj = GameObject.Find(name);
                    if (obj != null)
                    {
                        float th = terrain.SampleHeight(obj.transform.position) + terrain.transform.position.y;
                        sb.AppendLine($"  SceneObj '{name}': pos={obj.transform.position}, terrainH={th:F2}");
                    }
                }
            }

            string outPath = Path.GetFullPath("Logs/forest_mobile_eval.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log("[ForestSetupTools] Detailed mobile asset evaluation written to 'Logs/forest_mobile_eval.txt'.");
        }

        private static Bounds CalculateBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        [MenuItem("Tools/Forest/3. Inspect Heightmap And Textures")]
        public static void InspectHeightmapAndTextures()
        {
            var sb = new StringBuilder();
            Terrain terrain = UnityEngine.Object.FindObjectOfType<Terrain>();
            if (terrain != null && terrain.terrainData != null)
            {
                sb.AppendLine("=== TERRAIN HEIGHTMAP 11x11 GRID (z from -90 to +90, x from -90 to +90) ===");
                for (int zi = -90; zi <= 90; zi += 18)
                {
                    var row = new List<string>();
                    for (int xi = -90; xi <= 90; xi += 18)
                    {
                        float h = terrain.SampleHeight(new Vector3(xi, 0, zi));
                        row.Add($"{h,5:F2}");
                    }
                    sb.AppendLine($"z={zi,3}: " + string.Join(" ", row));
                }
            }

            sb.AppendLine("\n=== GROUND TEXTURE AVERAGE COLORS ===");
            var texPaths = new List<string>();
            for (int i = 1; i <= 14; i++)
                texPaths.Add($"Assets/ADG_Textures/ground_vol1/ground{i}/ground{i}_Diffuse.tga");
            texPaths.Add("Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Grass_Diffuse.psd");
            texPaths.Add("Assets/RockFREE/Textures/Terrain_Textures/Terr_Dirt_Diffuse.psd");
            texPaths.Add("Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Cliff_Rock_Diffuse.psd");
            texPaths.Add("Assets/RockFREE/Textures/Terrain_Textures/Grass_Textures/grass.tga");
            texPaths.Add("Assets/RockFREE/Textures/Terrain_Textures/Grass_Textures/flower_red.tga");

            foreach (string tp in texPaths)
            {
                Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                if (t == null) { sb.AppendLine($"[Missing] {tp}"); continue; }
                Color avg = SampleAverageColor(t);
                sb.AppendLine($"[Tex] {Path.GetFileName(tp)} ({t.width}x{t.height}) | avgRGB=({avg.r:F2}, {avg.g:F2}, {avg.b:F2}) | {tp}");
            }

            sb.AppendLine("\n=== QUALITY & RENDER SETTINGS ===");
            sb.AppendLine($"QualityLevel={QualitySettings.names[QualitySettings.GetQualityLevel()]}, shadowDistance={QualitySettings.shadowDistance}, shadowCascades={QualitySettings.shadowCascades}, shadows={QualitySettings.shadows}, pixelLightCount={QualitySettings.pixelLightCount}, lodBias={QualitySettings.lodBias}");
            sb.AppendLine($"Fog={RenderSettings.fog}, fogMode={RenderSettings.fogMode}, skybox={(RenderSettings.skybox != null ? RenderSettings.skybox.name : "null")}");

            string outPath = Path.GetFullPath("Logs/forest_height_tex.txt");
            File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
            Debug.Log("[ForestSetupTools] Wrote heightmap and texture color report to 'Logs/forest_height_tex.txt'.");
        }

        private static Color SampleAverageColor(Texture2D source)
        {
            RenderTexture rt = RenderTexture.GetTemporary(16, 16, 0, RenderTextureFormat.Default, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Color[] pixels = tex.GetPixels();
            UnityEngine.Object.DestroyImmediate(tex);
            float r = 0, g = 0, b = 0;
            foreach (var c in pixels) { r += c.r; g += c.g; b += c.b; }
            return new Color(r / pixels.Length, g / pixels.Length, b / pixels.Length, 1f);
        }

        private static void AppendTerrainDataInfo(StringBuilder sb, TerrainData td)
        {
            int res = td.heightmapResolution;
            float[,] heights = td.GetHeights(0, 0, res, res);
            float minH = float.MaxValue, maxH = float.MinValue;
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float h = heights[y, x] * td.size.y;
                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;
                }
            }
            sb.AppendLine($"ForestTerrainData: size={td.size}, heightmapRes={td.heightmapResolution}, alphamapRes={td.alphamapResolution}, detailRes={td.detailResolution}, layers={td.terrainLayers.Length}, treePrototypes={td.treePrototypes.Length}, treeInstances={td.treeInstanceCount}, detailPrototypes={td.detailPrototypes.Length}, heightRange=[{minH:F2}, {maxH:F2}]");
            for (int i = 0; i < td.terrainLayers.Length; i++)
            {
                var l = td.terrainLayers[i];
                sb.AppendLine($"  TerrainLayer[{i}]: {(l != null ? AssetDatabase.GetAssetPath(l) : "null")}");
            }
        }

        private static void AppendPrefabAudit(StringBuilder sb, string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                sb.AppendLine($"[Prefab] {path} -> FAILED TO LOAD");
                return;
            }

            LODGroup lodGroup = prefab.GetComponent<LODGroup>();
            MeshFilter[] mfs = prefab.GetComponentsInChildren<MeshFilter>(true);
            MeshRenderer[] mrs = prefab.GetComponentsInChildren<MeshRenderer>(true);
            ParticleSystem[] pss = prefab.GetComponentsInChildren<ParticleSystem>(true);
            Collider[] cols = prefab.GetComponentsInChildren<Collider>(true);
            MonoBehaviour[] scripts = prefab.GetComponentsInChildren<MonoBehaviour>(true);

            int totalTris = 0;
            int totalVerts = 0;
            foreach (var mf in mfs)
            {
                if (mf.sharedMesh != null)
                {
                    totalVerts += mf.sharedMesh.vertexCount;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                        totalTris += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
                }
            }

            sb.AppendLine($"[Prefab] {path} | MeshFilters={mfs.Length} (sumVerts={totalVerts}, sumTris={totalTris}) | LODGroup={(lodGroup != null ? lodGroup.lodCount + " LODs" : "none")} | Colliders={cols.Length} | ParticleSystems={pss.Length} | Scripts={scripts.Length}");

            if (lodGroup != null)
            {
                LOD[] lods = lodGroup.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                {
                    int lodTris = 0;
                    int lodVerts = 0;
                    foreach (Renderer r in lods[i].renderers)
                    {
                        if (r == null) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            lodVerts += mf.sharedMesh.vertexCount;
                            for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                                lodTris += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
                        }
                    }
                    sb.AppendLine($"  LOD{i} (screenRel={lods[i].screenRelativeTransitionHeight:F2}): renderers={lods[i].renderers.Length}, verts={lodVerts}, tris={lodTris}");
                }
            }
            else
            {
                foreach (var mf in mfs)
                {
                    if (mf.sharedMesh == null) continue;
                    int t = 0;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                        t += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
                    sb.AppendLine($"  Mesh '{mf.gameObject.name}': mesh={mf.sharedMesh.name}, verts={mf.sharedMesh.vertexCount}, tris={t}, subMeshes={mf.sharedMesh.subMeshCount}");
                }
            }

            foreach (var mr in mrs)
            {
                string mats = string.Join(", ", mr.sharedMaterials.Select(m => m != null ? $"{m.name}({m.shader.name}, instancing={m.enableInstancing})" : "null"));
                sb.AppendLine($"  Renderer '{mr.gameObject.name}': shadowCast={mr.shadowCastingMode}, recvShadow={mr.receiveShadows}, mats=[{mats}]");
            }

            foreach (var ps in pss)
            {
                var main = ps.main;
                var emission = ps.emission;
                var psr = ps.GetComponent<ParticleSystemRenderer>();
                string matInfo = psr != null && psr.sharedMaterial != null ? $"{psr.sharedMaterial.name}({psr.sharedMaterial.shader.name}, inst={psr.sharedMaterial.enableInstancing})" : "null";
                sb.AppendLine($"  ParticleSystem '{ps.gameObject.name}': maxParticles={main.maxParticles}, loop={main.loop}, rateOverTime={emission.rateOverTime.constant}, renderMode={(psr != null ? psr.renderMode.ToString() : "none")}, shadows={(psr != null ? psr.shadowCastingMode.ToString() : "none")}, mat={matInfo}");
            }

            foreach (var sc in scripts)
            {
                sb.AppendLine($"  Script '{(sc != null ? sc.gameObject.name : "null")}': {(sc != null ? sc.GetType().FullName : "MissingScript")}");
            }
        }

        private static void AppendModelAudit(StringBuilder sb, string path)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (go == null)
            {
                sb.AppendLine($"[Model] {path} -> null");
                return;
            }
            MeshFilter[] mfs = go.GetComponentsInChildren<MeshFilter>(true);
            int tris = 0, verts = 0;
            foreach (var mf in mfs)
            {
                if (mf.sharedMesh == null) continue;
                verts += mf.sharedMesh.vertexCount;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                    tris += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
            }
            sb.AppendLine($"[Model] {path} | meshes={mfs.Length}, sumVerts={verts}, sumTris={tris}, compression={(importer != null ? importer.meshCompression.ToString() : "-")}, isReadable={(importer != null ? importer.isReadable.ToString() : "-")}");
        }

        private static void AppendMaterialAudit(StringBuilder sb, string path)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;
            string mainTex = mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null ? mat.GetTexture("_MainTex").name : "none";
            sb.AppendLine($"[Material] {path} | shader={mat.shader.name} | enableInstancing={mat.enableInstancing} | renderQueue={mat.renderQueue} | mainTex={mainTex}");
        }

        private static void AppendTextureAudit(StringBuilder sb, string path)
        {
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (tex == null)
            {
                sb.AppendLine($"[Texture] {path} | non-2D or null");
                return;
            }
            sb.AppendLine($"[Texture] {path} | {tex.width}x{tex.height} | fmt={tex.format} | mipmaps={tex.mipmapCount} | maxTexSize={(ti != null ? ti.maxTextureSize.ToString() : "-")} | crunched={(ti != null ? ti.crunchedCompression.ToString() : "-")}");
        }
    }
}
