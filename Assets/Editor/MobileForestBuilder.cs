using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ForestTools
{
    public static class MobileForestBuilder
    {
        private const string BackupScenePath = "Assets/Scenes/SampleScene_backup.unity";
        private const string ForestTerrainDataPath = "Assets/ForestTerrainData.asset";
        private const string GeneratedRootName = "Forest_Environment";
        private const string OutputRoot = "Assets/Forest_Mobile";

        [MenuItem("Tools/Forest/4. Build Mobile Optimized Forest")]
        public static void BuildMobileForest()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != BackupScenePath)
            {
                Debug.LogError($"[MobileForestBuilder] Active scene must be '{BackupScenePath}', got '{activeScene.path}'.");
                return;
            }

            Terrain terrain = UnityEngine.Object.FindObjectOfType<Terrain>();
            TerrainData forestData = AssetDatabase.LoadAssetAtPath<TerrainData>(ForestTerrainDataPath);
            if (terrain == null || forestData == null)
            {
                Debug.LogError("[MobileForestBuilder] Terrain or ForestTerrainData not found.");
                return;
            }

            // Ensure Terrain and TerrainCollider both point strictly to ForestTerrainData (never New Terrain.asset)
            terrain.terrainData = forestData;
            TerrainCollider tCol = terrain.GetComponent<TerrainCollider>();
            if (tCol != null) tCol.terrainData = forestData;

            EnsureDirectories();

            // 1. Sculpt gentle rolling hills & clearing on ForestTerrainData
            SculptRollingTerrain(forestData);

            // 2. Create 4 mobile 1024x1024 TerrainLayers and paint slope/trail/moss splatmaps
            TerrainLayer[] layers = CreateAndAssignTerrainLayers(forestData);
            PaintTerrainSplatmap(forestData, layers.Length);

            // 3. Configure mobile terrain rendering + batched grass/flower details
            ConfigureTerrainMobileSettings(terrain, forestData);
            PaintTerrainDetails(forestData);

            // 4. Prepare mobile-optimized Tree & Rock prefabs (LODGroup + GPU Instancing + shadow & texture & PS tuning)
            List<GameObject> treePrefabs = BuildMobileTreePrefabs();
            List<GameObject> rockPrefabs = BuildMobileRockPrefabs();

            // 5. Populate Forest_Environment cleanly (idempotent)
            GameObject existingRoot = GameObject.Find(GeneratedRootName);
            if (existingRoot != null)
            {
                Undo.DestroyObjectImmediate(existingRoot);
            }

            GameObject forestRoot = new GameObject(GeneratedRootName);
            Undo.RegisterCreatedObjectUndo(forestRoot, "Create Forest_Environment");

            GameObject treesGroup = new GameObject("Trees");
            treesGroup.transform.SetParent(forestRoot.transform, false);
            GameObject rocksGroup = new GameObject("Rocks");
            rocksGroup.transform.SetParent(forestRoot.transform, false);

            int treeCount = PlaceForestTrees(terrain, treesGroup.transform, treePrefabs);
            int rockCount = PlaceForestRocks(terrain, rocksGroup.transform, rockPrefabs);

            // 6. Snap existing sample rocks onto terrain and keep Main Camera, Directional Light, Cube valid
            SnapExistingSceneObjects(terrain);

            // 7. Atmospheric depth fog for mobile visual polish & culling blend
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.66f, 0.76f, 0.79f, 1f);
            RenderSettings.fogDensity = 0.0055f;

            EditorUtility.SetDirty(forestData);
            EditorUtility.SetDirty(terrain);
            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();

            Debug.Log($"[MobileForestBuilder] Forest built in '{BackupScenePath}': {treePrefabs.Count} tree prefabs, {rockPrefabs.Count} rock prefabs, placed {treeCount} trees and {rockCount} rocks.");
        }

        private static void EnsureDirectories()
        {
            string[] dirs =
            {
                OutputRoot,
                $"{OutputRoot}/TerrainLayers",
                $"{OutputRoot}/Prefabs",
                $"{OutputRoot}/Prefabs/Trees",
                $"{OutputRoot}/Prefabs/Rocks",
            };
            foreach (string d in dirs)
            {
                if (!AssetDatabase.IsValidFolder(d))
                {
                    string parent = Path.GetDirectoryName(d).Replace("\\", "/");
                    string name = Path.GetFileName(d);
                    AssetDatabase.CreateFolder(parent, name);
                }
            }
        }

        private static float GetTrailDistance(float wx, float wz)
        {
            // Winding trail passing gently near the clearing edge (x ≈ 5 at z = 0)
            float trailCenterX = 6.5f + 16f * Mathf.Sin(wz * 0.032f) + 6f * Mathf.Cos(wz * 0.075f);
            return Mathf.Abs(wx - trailCenterX);
        }

        private static float EvaluateTargetWorldHeight(float wx, float wz)
        {
            // Terrain is 200x200 centered at (0,0) -> wx,wz in [-100, 100]
            float distCenter = Mathf.Sqrt(wx * wx + wz * wz);

            // Multi-octave smooth Perlin hills
            float n1 = Mathf.PerlinNoise((wx + 312.5f) * 0.016f, (wz + 184.2f) * 0.016f);
            float n2 = Mathf.PerlinNoise((wx + 741.1f) * 0.042f, (wz + 523.9f) * 0.042f);
            float hills = n1 * 6.2f + n2 * 1.8f;

            // Gentle outer bowl rise so horizon feels naturally framed
            float edgeFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 96f, distCenter));
            float outerRise = edgeFactor * 5.5f;

            // Keep central clearing (around camera at (0,-12) and cube at (0,0)) gentle and level ~1.0m
            float clearingFlatten = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 28f, distCenter));
            float baseH = Mathf.Lerp(1.1f, hills + outerRise, clearingFlatten);

            // Slightly depress trail bed
            float trailDist = GetTrailDistance(wx, wz);
            float trailBlend = 1f - Mathf.SmoothStep(1.8f, 5.0f, trailDist);
            baseH -= trailBlend * 0.25f * clearingFlatten;

            return Mathf.Clamp(baseH, 0.2f, 16f);
        }

        private static void SculptRollingTerrain(TerrainData td)
        {
            int res = td.heightmapResolution;
            float[,] heights = new float[res, res];
            float sizeX = td.size.x;
            float sizeY = td.size.y;
            float sizeZ = td.size.z;

            for (int y = 0; y < res; y++)
            {
                float wz = ((float)y / (res - 1)) * sizeZ - 100f;
                for (int x = 0; x < res; x++)
                {
                    float wx = ((float)x / (res - 1)) * sizeX - 100f;
                    heights[y, x] = EvaluateTargetWorldHeight(wx, wz) / sizeY;
                }
            }

            td.SetHeights(0, 0, heights);
        }

        private static TerrainLayer[] CreateAndAssignTerrainLayers(TerrainData td)
        {
            TerrainLayer grass = CreateOrUpdateLayer(
                $"{OutputRoot}/TerrainLayers/Layer_ForestGrass.terrainlayer",
                "Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Grass_Diffuse.psd",
                "Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Grass_Normal.psd",
                new Vector2(10f, 10f), 0f, 0.05f);

            TerrainLayer moss = CreateOrUpdateLayer(
                $"{OutputRoot}/TerrainLayers/Layer_MossFloor.terrainlayer",
                "Assets/ADG_Textures/ground_vol1/ground6/ground6_Diffuse.tga",
                "Assets/ADG_Textures/ground_vol1/ground6/ground6_Normal.tga",
                new Vector2(8f, 8f), 0f, 0.08f);

            TerrainLayer dirt = CreateOrUpdateLayer(
                $"{OutputRoot}/TerrainLayers/Layer_ForestDirt.terrainlayer",
                "Assets/RockFREE/Textures/Terrain_Textures/Terr_Dirt_Diffuse.psd",
                "Assets/RockFREE/Textures/Terrain_Textures/Terr_Dirt_Normal.psd",
                new Vector2(6f, 6f), 0f, 0.05f);

            TerrainLayer cliff = CreateOrUpdateLayer(
                $"{OutputRoot}/TerrainLayers/Layer_CliffRock.terrainlayer",
                "Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Cliff_Rock_Diffuse.psd",
                "Assets/RockFREE/Textures/Terrain_Textures/Ground_Textures/Terr_Cliff_Rock_Normal.psd",
                new Vector2(12f, 12f), 0f, 0.1f);

            TerrainLayer[] layers = { grass, moss, dirt, cliff };
            td.terrainLayers = layers;
            return layers;
        }

        private static TerrainLayer CreateOrUpdateLayer(string assetPath, string diffusePath, string normalPath, Vector2 tileSize, float metallic, float smoothness)
        {
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, assetPath);
            }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
            layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            layer.tileSize = tileSize;
            layer.metallic = metallic;
            layer.smoothness = smoothness;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static void PaintTerrainSplatmap(TerrainData td, int layerCount)
        {
            int aw = td.alphamapWidth;
            int ah = td.alphamapHeight;
            float[,,] map = new float[ah, aw, layerCount];

            for (int y = 0; y < ah; y++)
            {
                float ny = (float)y / (ah - 1);
                float wz = ny * td.size.z - 100f;
                for (int x = 0; x < aw; x++)
                {
                    float nx = (float)x / (aw - 1);
                    float wx = nx * td.size.x - 100f;

                    float steepness = td.GetSteepness(nx, ny);
                    float trailDist = GetTrailDistance(wx, wz);
                    float mossNoise = Mathf.PerlinNoise((wx + 91f) * 0.055f, (wz + 213f) * 0.055f);

                    float rockW = Mathf.SmoothStep(14f, 26f, steepness);
                    float trailNoise = (Mathf.PerlinNoise(wx * 0.15f, wz * 0.15f) - 0.5f) * 1.1f;
                    float dirtW = (1f - Mathf.SmoothStep(1.4f, 3.8f, trailDist + trailNoise)) * (1f - rockW);

                    float remain = Mathf.Max(0f, 1f - rockW - dirtW);
                    float mossW = Mathf.SmoothStep(0.38f, 0.72f, mossNoise) * remain;
                    float grassW = Mathf.Max(0f, remain - mossW);

                    float total = grassW + mossW + dirtW + rockW;
                    if (total < 0.0001f) { grassW = 1f; total = 1f; }

                    map[y, x, 0] = grassW / total;
                    map[y, x, 1] = mossW / total;
                    map[y, x, 2] = dirtW / total;
                    map[y, x, 3] = rockW / total;
                }
            }

            td.SetAlphamaps(0, 0, map);
        }

        private static void ConfigureTerrainMobileSettings(Terrain terrain, TerrainData td)
        {
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 8f;
            terrain.basemapDistance = 120f;
            terrain.detailObjectDistance = 55f;
            terrain.detailObjectDensity = 0.65f;
            terrain.collectDetailPatches = true;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.treeDistance = 160f;
            terrain.treeBillboardDistance = 50f;
            terrain.treeMaximumFullLODCount = 30;
        }

        private static void PaintTerrainDetails(TerrainData td)
        {
            Texture2D grassTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RockFREE/Textures/Terrain_Textures/Grass_Textures/grass.tga");
            Texture2D flowerTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RockFREE/Textures/Terrain_Textures/Grass_Textures/flower_red.tga");

            var prototypes = new List<DetailPrototype>();
            if (grassTex != null)
            {
                prototypes.Add(new DetailPrototype
                {
                    prototypeTexture = grassTex,
                    renderMode = DetailRenderMode.Grass,
                    usePrototypeMesh = false,
                    minWidth = 0.7f,
                    maxWidth = 1.25f,
                    minHeight = 0.45f,
                    maxHeight = 0.95f,
                    noiseSpread = 0.25f,
                    healthyColor = new Color(0.55f, 0.78f, 0.36f, 1f),
                    dryColor = new Color(0.62f, 0.65f, 0.28f, 1f),
                });
            }
            if (flowerTex != null)
            {
                prototypes.Add(new DetailPrototype
                {
                    prototypeTexture = flowerTex,
                    renderMode = DetailRenderMode.Grass,
                    usePrototypeMesh = false,
                    minWidth = 0.45f,
                    maxWidth = 0.75f,
                    minHeight = 0.35f,
                    maxHeight = 0.60f,
                    noiseSpread = 0.35f,
                    healthyColor = new Color(0.92f, 0.90f, 0.85f, 1f),
                    dryColor = new Color(0.80f, 0.72f, 0.55f, 1f),
                });
            }

            td.detailPrototypes = prototypes.ToArray();
            if (prototypes.Count == 0) return;

            int dw = td.detailWidth;
            int dh = td.detailHeight;
            // Use lower resolution scatter logic mapped onto detailResolution (1024)
            int[,] grassLayer = new int[dh, dw];
            int[,] flowerLayer = prototypes.Count > 1 ? new int[dh, dw] : null;
            var rng = new System.Random(1337);

            for (int y = 0; y < dh; y += 2)
            {
                float ny = (float)y / (dh - 1);
                float wz = ny * td.size.z - 100f;
                for (int x = 0; x < dw; x += 2)
                {
                    float nx = (float)x / (dw - 1);
                    float wx = nx * td.size.x - 100f;

                    float steep = td.GetSteepness(nx, ny);
                    if (steep > 16f) continue;

                    float trailDist = GetTrailDistance(wx, wz);
                    if (trailDist < 2.8f) continue;

                    float patch = Mathf.PerlinNoise((wx + 412f) * 0.08f, (wz + 195f) * 0.08f);
                    if (patch > 0.36f && rng.NextDouble() < 0.45)
                    {
                        grassLayer[y, x] = patch > 0.65f ? 2 : 1;
                        if (flowerLayer != null && patch > 0.62f && rng.NextDouble() < 0.09)
                        {
                            flowerLayer[y, x] = 1;
                        }
                    }
                }
            }

            td.SetDetailLayer(0, 0, 0, grassLayer);
            if (flowerLayer != null)
            {
                td.SetDetailLayer(0, 0, 1, flowerLayer);
            }
        }

        private static List<GameObject> BuildMobileTreePrefabs()
        {
            var sources = new (string srcPath, string destName)[]
            {
                ("Assets/Realistic Tree/Prefabs/Standard/Birch/Birch 8.prefab", "Forest_Birch_A"),
                ("Assets/Realistic Tree/Prefabs/Standard/Birch/Birch 1.prefab", "Forest_Birch_B"),
                ("Assets/Realistic Tree/Prefabs/Standard/Spruce/Spruce 10.prefab", "Forest_Spruce_A"),
                ("Assets/Realistic Tree/Prefabs/Standard/Spruce/Spruce 1.prefab", "Forest_Spruce_B"),
                ("Assets/Realistic Tree/Prefabs/Standard/Ash/Ash 1.prefab", "Forest_Ash_A"),
                ("Assets/Realistic Tree/Prefabs/Standard/Ash/Ash 2.prefab", "Forest_Ash_B"),
                ("Assets/Realistic Tree/Prefabs/Standard/Chestnut/Chestnut 3.prefab", "Forest_Chestnut_A"),
                ("Assets/Realistic Tree/Prefabs/Standard/Weeping Willow/Weeping_Willow 2.prefab", "Forest_Willow_A"),
            };

            var built = new List<GameObject>();
            var optimizedMats = new HashSet<Material>();
            var optimizedTexs = new HashSet<Texture>();

            foreach (var (srcPath, destName) in sources)
            {
                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(srcPath);
                if (src == null)
                {
                    Debug.LogWarning($"[MobileForestBuilder] Missing tree prefab: {srcPath}");
                    continue;
                }

                string destPath = $"{OutputRoot}/Prefabs/Trees/{destName}.prefab";
                GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(src);
                PrefabUtility.UnpackPrefabInstance(temp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                temp.name = destName;

                // Remove any existing collider to replace with clean trunk CapsuleCollider
                foreach (var oldCol in temp.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(oldCol);
                }

                // Group children by _LOD0, _LOD1, _LOD2, _LOD3
                var lodRenderers = new List<Renderer>[4]
                {
                    new List<Renderer>(), new List<Renderer>(), new List<Renderer>(), new List<Renderer>()
                };

                foreach (MeshRenderer mr in temp.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string n = mr.gameObject.name;
                    int lodIdx = n.EndsWith("_LOD0") ? 0 : n.EndsWith("_LOD1") ? 1 : n.EndsWith("_LOD2") ? 2 : n.EndsWith("_LOD3") ? 3 : -1;
                    if (lodIdx >= 0)
                    {
                        lodRenderers[lodIdx].Add(mr);
                    }

                    // Mobile shadow policy: LOD2 & LOD3 skip shadow casting; LOD1 leaves skip shadow casting
                    bool isLeaves = n.IndexOf("Leaves", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (lodIdx >= 2 || (lodIdx == 1 && isLeaves))
                    {
                        mr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    else
                    {
                        mr.shadowCastingMode = ShadowCastingMode.On;
                    }

                    // Enable GPU Instancing on all used Standard materials & clamp used textures to 1024 for mobile
                    foreach (Material mat in mr.sharedMaterials)
                    {
                        if (mat != null && optimizedMats.Add(mat))
                        {
                            EnableInstancingAndOptimizeTextures(mat, optimizedTexs);
                        }
                    }
                }

                // Configure LODGroup (crucial fix: source Standard prefabs had NO LODGroup!)
                LODGroup lodGroup = temp.GetComponent<LODGroup>();
                if (lodGroup == null) lodGroup = temp.AddComponent<LODGroup>();
                lodGroup.fadeMode = LODFadeMode.None;
                lodGroup.animateCrossFading = false;

                LOD[] lods = new LOD[4];
                float[] thresholds = { 0.42f, 0.20f, 0.08f, 0.015f };
                for (int i = 0; i < 4; i++)
                {
                    lods[i] = new LOD(thresholds[i], lodRenderers[i].ToArray());
                }
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();

                // Lightweight trunk CapsuleCollider
                CapsuleCollider trunkCol = temp.AddComponent<CapsuleCollider>();
                trunkCol.center = new Vector3(0f, 2.2f, 0f);
                trunkCol.radius = 0.35f;
                trunkCol.height = 4.4f;

                // Evaluate & tune ParticleSystem if present (do not reject; optimize for mobile)
                foreach (ParticleSystem ps in temp.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.maxParticles = 16;
                    main.cullingMode = ParticleSystemCullingMode.Pause;
                    main.playOnAwake = true;
                    var em = ps.emission;
                    em.rateOverTime = 1.8f;

                    var psr = ps.GetComponent<ParticleSystemRenderer>();
                    if (psr != null)
                    {
                        psr.shadowCastingMode = ShadowCastingMode.Off;
                        psr.receiveShadows = false;
                        if (psr.sharedMaterial != null && optimizedMats.Add(psr.sharedMaterial))
                        {
                            EnableInstancingAndOptimizeTextures(psr.sharedMaterial, optimizedTexs);
                        }
                    }
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, destPath);
                UnityEngine.Object.DestroyImmediate(temp);
                if (saved != null) built.Add(saved);
            }

            return built;
        }

        private static List<GameObject> BuildMobileRockPrefabs()
        {
            var sources = new (string srcPath, string destName)[]
            {
                ("Assets/RockFREE/LODGroups/rock1_LOD0.prefab", "Forest_Rock_1"),
                ("Assets/RockFREE/LODGroups/rock2_LOD0.prefab", "Forest_Rock_2"),
                ("Assets/RockFREE/LODGroups/rock3_LOD0.prefab", "Forest_Rock_3"),
                ("Assets/RockFREE/LODGroups/rock5_LOD0.prefab", "Forest_Rock_5"),
                ("Assets/RockFREE/LODGroups/rock6_LOD0.prefab", "Forest_Rock_6"),
            };

            var built = new List<GameObject>();
            var optimizedMats = new HashSet<Material>();
            var optimizedTexs = new HashSet<Texture>();

            foreach (var (srcPath, destName) in sources)
            {
                GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(srcPath);
                if (src == null) continue;

                string destPath = $"{OutputRoot}/Prefabs/Rocks/{destName}.prefab";
                GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(src);
                PrefabUtility.UnpackPrefabInstance(temp, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                temp.name = destName;

                foreach (MeshRenderer mr in temp.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string n = mr.gameObject.name;
                    bool isDistant = n.EndsWith("_LOD2") || n.EndsWith("_LOD3");
                    mr.shadowCastingMode = isDistant ? ShadowCastingMode.Off : ShadowCastingMode.On;

                    foreach (Material mat in mr.sharedMaterials)
                    {
                        if (mat != null && optimizedMats.Add(mat))
                        {
                            EnableInstancingAndOptimizeTextures(mat, optimizedTexs);
                        }
                    }
                }

                // Tune LODGroup thresholds for mobile
                LODGroup lg = temp.GetComponent<LODGroup>();
                if (lg != null)
                {
                    LOD[] lods = lg.GetLODs();
                    float[] thresholds = { 0.55f, 0.25f, 0.08f, 0.015f };
                    for (int i = 0; i < lods.Length && i < thresholds.Length; i++)
                    {
                        lods[i].screenRelativeTransitionHeight = thresholds[i];
                    }
                    lg.SetLODs(lods);
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, destPath);
                UnityEngine.Object.DestroyImmediate(temp);
                if (saved != null) built.Add(saved);
            }

            return built;
        }

        private static void EnableInstancingAndOptimizeTextures(Material mat, HashSet<Texture> optimizedTexs)
        {
            if (mat.shader == null || mat.shader.name == "Hidden/InternalErrorShader") return;
            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }

            string[] texProps = { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" };
            foreach (string prop in texProps)
            {
                if (!mat.HasProperty(prop)) continue;
                Texture tex = mat.GetTexture(prop);
                if (tex == null || !optimizedTexs.Add(tex)) continue;

                string tPath = AssetDatabase.GetAssetPath(tex);
                if (string.IsNullOrEmpty(tPath)) continue;
                TextureImporter ti = AssetImporter.GetAtPath(tPath) as TextureImporter;
                if (ti != null && ti.maxTextureSize > 1024)
                {
                    ti.maxTextureSize = 1024;
                    ti.SaveAndReimport();
                }
            }
        }

        private static int PlaceForestTrees(Terrain terrain, Transform parent, List<GameObject> treePrefabs)
        {
            if (treePrefabs.Count == 0) return 0;

            var rng = new System.Random(2026);
            var placedPositions = new List<Vector2>();
            int activeParticleTrees = 0;
            const int maxActiveParticleTrees = 10;

            int attempts = 0;
            int targetCount = 72;

            while (placedPositions.Count < targetCount && attempts < 1800)
            {
                attempts++;
                float wx = Mathf.Lerp(-92f, 92f, (float)rng.NextDouble());
                float wz = Mathf.Lerp(-92f, 92f, (float)rng.NextDouble());

                float distCenter = Mathf.Sqrt(wx * wx + wz * wz);
                // Keep central clearing & camera sightline open
                if (distCenter < 13.5f) continue;
                if (Mathf.Abs(wx) < 5.5f && wz >= -15f && wz <= 14f) continue;
                // Keep off winding dirt trail
                if (GetTrailDistance(wx, wz) < 4.5f) continue;

                // Keep off steep cliffs
                float nx = (wx + 100f) / 200f;
                float nz = (wz + 100f) / 200f;
                if (terrain.terrainData.GetSteepness(nx, nz) > 22f) continue;

                // Minimum spacing between trees
                float minSpacing = distCenter < 45f ? 9.5f : 8.2f;
                bool tooClose = false;
                foreach (var p in placedPositions)
                {
                    if (Vector2.SqrMagnitude(p - new Vector2(wx, wz)) < minSpacing * minSpacing)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                // Species selection by distance zone for natural forest zoning
                GameObject chosen;
                if (distCenter > 58f)
                {
                    // Outer woodland: mostly Spruce & Ash
                    string[] outerNames = { "Forest_Spruce_A", "Forest_Spruce_B", "Forest_Ash_A", "Forest_Ash_B" };
                    string pick = outerNames[rng.Next(outerNames.Length)];
                    chosen = treePrefabs.FirstOrDefault(g => g.name == pick) ?? treePrefabs[0];
                }
                else if (distCenter < 28f)
                {
                    // Inner clearing rim: Birch, Ash, Chestnut, plus occasional Willow
                    string[] innerNames = { "Forest_Birch_A", "Forest_Birch_B", "Forest_Ash_A", "Forest_Chestnut_A", "Forest_Willow_A" };
                    string pick = innerNames[rng.Next(innerNames.Length)];
                    chosen = treePrefabs.FirstOrDefault(g => g.name == pick) ?? treePrefabs[0];
                }
                else
                {
                    chosen = treePrefabs[rng.Next(treePrefabs.Count)];
                }

                float h = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(chosen, parent);
                instance.name = $"{chosen.name}_{placedPositions.Count + 1:00}";

                // Embed slightly (-0.15m) so trunk base sits firmly on sloped ground
                float yOffset = chosen.name.Contains("Spruce_A") ? 0.65f : -0.15f;
                instance.transform.position = new Vector3(wx, h + yOffset, wz);
                float yaw = (float)(rng.NextDouble() * 360.0);
                float tiltX = (float)(rng.NextDouble() * 4.0 - 2.0);
                float tiltZ = (float)(rng.NextDouble() * 4.0 - 2.0);
                instance.transform.rotation = Quaternion.Euler(tiltX, yaw, tiltZ);
                float scale = Mathf.Lerp(0.88f, 1.22f, (float)rng.NextDouble());
                instance.transform.localScale = Vector3.one * scale;

                // ParticleSystem mobile budget: active only on hero trees near clearing/midground
                foreach (var ps in instance.GetComponentsInChildren<ParticleSystem>(true))
                {
                    bool keepActive = distCenter < 42f && activeParticleTrees < maxActiveParticleTrees;
                    var main = ps.main;
                    var em = ps.emission;
                    if (keepActive)
                    {
                        main.playOnAwake = true;
                        em.enabled = true;
                        activeParticleTrees++;
                    }
                    else
                    {
                        main.playOnAwake = false;
                        em.enabled = false;
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                }

                placedPositions.Add(new Vector2(wx, wz));
            }

            return placedPositions.Count;
        }

        private static int PlaceForestRocks(Terrain terrain, Transform parent, List<GameObject> rockPrefabs)
        {
            if (rockPrefabs.Count == 0) return 0;

            var rng = new System.Random(4042);
            int placed = 0;
            int attempts = 0;

            while (placed < 26 && attempts < 800)
            {
                attempts++;
                float wx = Mathf.Lerp(-86f, 86f, (float)rng.NextDouble());
                float wz = Mathf.Lerp(-86f, 86f, (float)rng.NextDouble());
                float distCenter = Mathf.Sqrt(wx * wx + wz * wz);

                if (distCenter < 9f) continue;
                if (GetTrailDistance(wx, wz) < 3.0f) continue;

                GameObject chosen = rockPrefabs[rng.Next(rockPrefabs.Count)];
                float h = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + terrain.transform.position.y;

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(chosen, parent);
                instance.name = $"{chosen.name}_{placed + 1:00}";
                float scale = Mathf.Lerp(0.75f, 1.85f, (float)rng.NextDouble());
                instance.transform.position = new Vector3(wx, h - 0.12f * scale, wz);
                instance.transform.rotation = Quaternion.Euler(
                    (float)(rng.NextDouble() * 14.0 - 7.0),
                    (float)(rng.NextDouble() * 360.0),
                    (float)(rng.NextDouble() * 14.0 - 7.0));
                instance.transform.localScale = Vector3.one * scale;
                GameObjectUtility.SetStaticEditorFlags(instance, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                placed++;
            }

            return placed;
        }

        private static void SnapExistingSceneObjects(Terrain terrain)
        {
            // Keep Cube intact and resting cleanly on terrain
            GameObject cube = GameObject.Find("Cube");
            if (cube != null)
            {
                Vector3 p = cube.transform.position;
                float h = terrain.SampleHeight(p) + terrain.transform.position.y;
                Undo.RecordObject(cube.transform, "Snap Cube to Terrain");
                cube.transform.position = new Vector3(p.x, h + 0.5f, p.z);
            }

            // Keep Main Camera intact and unobstructed above clearing
            GameObject cam = GameObject.Find("Main Camera");
            if (cam != null)
            {
                Vector3 p = new Vector3(0f, 0f, -12f);
                float h = terrain.SampleHeight(p) + terrain.transform.position.y;
                Undo.RecordObject(cam.transform, "Position Main Camera above Terrain");
                cam.transform.position = new Vector3(p.x, h + 2.4f, p.z);
                cam.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
            }

            // Snap existing rock1_LOD0 instances in SampleScene_backup onto terrain & enable instancing
            string[] existingRocks = { "rock1_LOD0", "rock1_LOD0 (1)", "rock1_LOD0 (2)" };
            foreach (string rName in existingRocks)
            {
                GameObject r = GameObject.Find(rName);
                if (r == null) continue;
                Vector3 p = r.transform.position;
                float h = terrain.SampleHeight(p) + terrain.transform.position.y;
                Undo.RecordObject(r.transform, "Snap existing rock to Terrain");
                r.transform.position = new Vector3(p.x, h - 0.1f, p.z);
            }
        }
    }
}
