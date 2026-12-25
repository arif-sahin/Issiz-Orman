#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using IssizOrman.AI;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.Player;
using IssizOrman.UI;
using IssizOrman.Visuals;
using IssizOrman.World;

namespace IssizOrman.Editor
{
    /// <summary>
    /// Non-destructive Phase 1 Scene-First builder for Scenes/BeautyCorner_IssizOrman.unity (v2.0 D04 & D14).
    /// Creates a handcrafted 60m x 60m Unity Terrain with 2-layer moss/dirt painting, warm/cool moonlight URP
    /// lighting + fog + ACES Volume, Unarmed Alp awakening -> Relic 1H Sword plinth (MEM_SWORD_01),
    /// Göktürk Monoliths (YAZIT_01 & YAZIT_02), Wolf Glade + Left-Hand Kalkan Shield relic, and baked NavMesh.
    /// NEVER touches or modifies ForestPath_Main.unity.
    /// </summary>
    public static class BeautyCornerSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/BeautyCorner_IssizOrman.unity";
        public const string TerrainDataPath = "Assets/_Project/Scenes/BeautyCorner_TerrainData.asset";
        public const string VolumeProfilePath = "Assets/_Project/Scenes/BeautyCorner_VolumeProfile.asset";
        public const string TerrainDir = "Assets/_Project/Art/Terrain";
        public const string BeautyMatsDir = "Assets/_Project/Art/Materials/BeautyCorner";

        private const float TerrainSize = 60f;
        private const float TerrainMaxHeight = 8f;
        private const int HeightmapRes = 129;
        private const int AlphamapRes = 128;
        private const int OccluderLayer = 9;

        [MenuItem("Issiz Orman/4. Build BeautyCorner_IssizOrman (60x60m Terrain)")]
        public static void BuildBeautyCornerScene()
        {
            EnsureFolder("Assets/_Project/Scenes");
            EnsureFolder(TerrainDir);
            EnsureFolder(BeautyMatsDir);

            // Ensure required Phase 1 assets exist
            if (AssetDatabase.LoadAssetAtPath<WeaponDefinition>(CharacterAnimationAssetBuilder.WeaponUnarmedAssetPath) == null)
            {
                CharacterAnimationAssetBuilder.BuildModularWeaponsAndFullBodyAnimator();
            }
            if (Resources.Load<TMPro.TMP_FontAsset>("Fonts/NotoSansOldTurkic_SDF") == null)
            {
                StoryAndFontAssetBuilder.BuildFontsAndStoryAssets();
            }

            // Create brand new empty scene without saving over any other open scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "BeautyCorner_IssizOrman";

            // 1. Build 60x60m Unity Terrain with sculpted basin & 2-layer moss/dirt splatmap
            Terrain terrain = CreateBeautyTerrain();
            float SampleY(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;

            // 2. URP Lighting, Fog, Global Volume & Ambient Mist Motes
            SetupLightingAndAtmosphere(SampleY);

            // 3. Hand-placed LowPolyNature Forest Frame, Ruins, Rocks, Ferns & Campfire Pocket
            Transform envRoot = new GameObject("--- ENVIRONMENT ---").transform;
            BuildEnvironmentComposition(envRoot, SampleY);

            // 4. Invisible Perimeter Containment (keeps player & wolves cleanly inside playable hollow)
            BuildPlayablePerimeterColliders(envRoot);

            // 5. Core Managers (GameManager, AudioManager, AmbientHowlEmitter, HitStopManager)
            Transform sysRoot = new GameObject("--- SYSTEMS ---").transform;
            GameManager gm = CreateCoreSystems(sysRoot);

            // 6. Player (Unarmed Alp awakening in South-Center Awakening Clearing, facing the embedded Relic 1H Sword)
            GameObject playerObj = SpawnUnarmedHero(SampleY, gm);

            // 7. Focal Landmarks: Embedded 1H Sword Plinth (MEM_SWORD_01), Göktürk Monoliths (YAZIT_01 & 02), Kalkan Shield Relic
            Transform worldRoot = new GameObject("--- INTERACTABLES ---").transform;
            BuildEmbeddedSwordPlinth(worldRoot, SampleY(30.4f, 20.0f), new Vector3(30.4f, SampleY(30.4f, 20.0f), 20.0f));
            BuildGokturkMonolith(worldRoot, "Monolith_YAZIT_01", new Vector3(30.5f, SampleY(30.5f, 31.0f), 31.0f), 174f,
                "Assets/_Project/Data/Story/Story_YAZIT_01.asset", new Color(0.24f, 0.60f, 0.64f, 1f));
            BuildGokturkMonolith(worldRoot, "Monolith_YAZIT_02", new Vector3(23.5f, SampleY(23.5f, 45.0f), 45.0f), 132f,
                "Assets/_Project/Data/Story/Story_YAZIT_02.asset", new Color(0.62f, 0.46f, 0.22f, 1f));
            BuildShieldRelicPickup(worldRoot, new Vector3(37.2f, SampleY(37.2f, 37.6f), 37.6f));

            // 8. Wolf Glade (2 patrolling Wolf_LowPoly jackals in northern ruined glade)
            Transform enemyRoot = new GameObject("--- ENEMIES ---").transform;
            SpawnBeautyWolf(enemyRoot, "Wolf_Glade_West", new Vector3(27.8f, SampleY(27.8f, 43.2f), 43.2f), SampleY);
            SpawnBeautyWolf(enemyRoot, "Wolf_Glade_East", new Vector3(35.2f, SampleY(35.2f, 45.2f), 45.2f), SampleY);

            // 9. Camera (URP Post-Processing ON, CameraFollow3D + CameraOcclusionFader)
            CreateGameplayCamera(playerObj.transform);

            // 10. Styled Orhun UI Canvas (ForestUIManager + RuneDecodeOverlay + InputSystemUIInputModule)
            CreateOrhunUICanvas(gm, playerObj);

            // 11. Bake NavMeshSurface (Guardrail #9: ignoreNavMeshObstacle = true)
            BakeTerrainNavMesh(terrain.gameObject);

            // Save Scene & Register in Build Settings (without removing ForestPath_Main!)
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[BeautyCornerSceneBuilder] Built {ScenePath} (60x60m Unity Terrain + URP Lighting/Fog + Unarmed->1H Sword + Göktürk Monoliths + Wolf Glade + NavMesh).");
        }

        // =====================================================================
        // 1. 60x60m Unity Terrain Sculpt & 2-Layer Moss/Dirt Splatmap
        // =====================================================================

        private static Terrain CreateBeautyTerrain()
        {
            TerrainLayer mossLayer = CreateOrUpdateTerrainLayer(
                TerrainDir + "/TL_ForestMoss.terrainlayer",
                "Assets/_Project/Art/Materials/Tex_ForestMoss.png",
                new Vector2(7.5f, 7.5f),
                new Color(0.76f, 0.84f, 0.80f, 1f));

            TerrainLayer dirtLayer = CreateOrUpdateTerrainLayer(
                TerrainDir + "/TL_ForestDirt.terrainlayer",
                "Assets/_Project/Art/Materials/Tex_ForestDirt.png",
                new Vector2(6.5f, 6.5f),
                new Color(0.84f, 0.78f, 0.70f, 1f));

            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            if (td == null)
            {
                td = new TerrainData();
                AssetDatabase.CreateAsset(td, TerrainDataPath);
            }

            td.heightmapResolution = HeightmapRes;
            td.alphamapResolution = AlphamapRes;
            td.baseMapResolution = 128;
            td.size = new Vector3(TerrainSize, TerrainMaxHeight, TerrainSize);
            td.terrainLayers = new[] { mossLayer, dirtLayer };

            // Sculpt organic forest basin:
            // - Awakening Clearing (30, 16) flat ~1.05m
            // - Monolith Overlook (30.5, 31) gentle rise ~1.45m
            // - Wolf Glade (31.5, 44.5) bowl ~1.25m
            // - West/North/East outer rim rises naturally +2.0..4.0m
            // - South (-Z < 13) stays gently low (<= 1.0m) so 51-deg south camera never clips!
            float[,] heights = new float[HeightmapRes, HeightmapRes];
            for (int hz = 0; hz < HeightmapRes; hz++)
            {
                float z = (hz / (float)(HeightmapRes - 1)) * TerrainSize;
                for (int hx = 0; hx < HeightmapRes; hx++)
                {
                    float x = (hx / (float)(HeightmapRes - 1)) * TerrainSize;

                    // Base organic noise
                    float n1 = Mathf.PerlinNoise(x * 0.08f + 11.3f, z * 0.08f + 4.7f);
                    float n2 = Mathf.PerlinNoise(x * 0.20f + 3.1f, z * 0.20f + 19.2f);
                    float h = 1.05f + (n1 - 0.5f) * 0.38f + (n2 - 0.5f) * 0.14f;

                    // Gentle mound rise under the Göktürk Monolith Overlook (30.5, 31.0)
                    float dMono = Vector2.Distance(new Vector2(x, z), new Vector2(30.5f, 31.0f));
                    h += 0.42f * Mathf.Exp(-(dMono * dMono) / (7.5f * 7.5f));

                    // Level Awakening Clearing around (30, 17)
                    float dAwake = Vector2.Distance(new Vector2(x, z), new Vector2(30.0f, 17.0f));
                    float awakeFlat = Mathf.Exp(-(dAwake * dAwake) / (8.5f * 8.5f));
                    h = Mathf.Lerp(h, 1.02f, awakeFlat * 0.85f);

                    // Level Wolf Glade around (31.5, 44.5)
                    float dGlade = Vector2.Distance(new Vector2(x, z), new Vector2(31.5f, 44.5f));
                    float gladeFlat = Mathf.Exp(-(dGlade * dGlade) / (9.5f * 9.5f));
                    h = Mathf.Lerp(h, 1.22f, gladeFlat * 0.78f);

                    // Outer wooded ridge on West (x < 17), East (x > 43), and North (z > 50)
                    float westRim = Mathf.Clamp01((17.5f - x) / 14f);
                    float eastRim = Mathf.Clamp01((x - 42.5f) / 14f);
                    float northRim = Mathf.Clamp01((z - 49.5f) / 10f);
                    float rim = Mathf.Max(westRim * westRim, Mathf.Max(eastRim * eastRim, northRim * northRim));

                    // Dampen rim along the South camera corridor (z < 14, x in [18..42]) per Guardrail #8
                    float southClear = 1f - Mathf.Clamp01((z - 8f) / 10f);
                    float centerBand = Mathf.Exp(-((x - 30f) * (x - 30f)) / (14f * 14f));
                    rim *= (1f - southClear * centerBand * 0.85f);

                    h += rim * (2.6f + n1 * 1.35f);
                    heights[hz, hx] = Mathf.Clamp01(h / TerrainMaxHeight);
                }
            }
            td.SetHeights(0, 0, heights);

            // Paint 2-layer splatmap: Forest Moss (layer 0) + Winding Dirt Trail & Clearing Soil (layer 1)
            float[,,] alpha = new float[AlphamapRes, AlphamapRes, 2];
            Vector2[] pathNodes =
            {
                new Vector2(30.0f, 13.5f),
                new Vector2(30.0f, 17.5f),
                new Vector2(30.2f, 21.5f),
                new Vector2(29.0f, 26.0f),
                new Vector2(30.5f, 31.0f),
                new Vector2(32.5f, 36.0f),
                new Vector2(31.5f, 42.5f),
                new Vector2(31.0f, 46.5f)
            };

            for (int az = 0; az < AlphamapRes; az++)
            {
                float z = (az / (float)(AlphamapRes - 1)) * TerrainSize;
                for (int ax = 0; ax < AlphamapRes; ax++)
                {
                    float x = (ax / (float)(AlphamapRes - 1)) * TerrainSize;
                    Vector2 p = new Vector2(x, z);

                    float minPathDist = DistanceToPolyline(p, pathNodes);
                    float noise = Mathf.PerlinNoise(x * 0.25f + 5.1f, z * 0.25f + 8.9f);
                    float dirtWeight = 1f - Mathf.SmoothStep(1.6f, 4.1f, minPathDist + (noise - 0.5f) * 1.1f);

                    // Dirt pocket under campfire & Awakening plinth
                    float dCamp = Vector2.Distance(p, new Vector2(25.2f, 17.6f));
                    dirtWeight = Mathf.Max(dirtWeight, (1f - Mathf.SmoothStep(1.2f, 3.6f, dCamp)) * 0.92f);

                    // Worn clearing soil around Monolith & Shield relic
                    float dMono = Vector2.Distance(p, new Vector2(30.5f, 31.0f));
                    dirtWeight = Mathf.Max(dirtWeight, (1f - Mathf.SmoothStep(1.8f, 4.8f, dMono)) * 0.78f);

                    float dShield = Vector2.Distance(p, new Vector2(37.2f, 37.6f));
                    dirtWeight = Mathf.Max(dirtWeight, (1f - Mathf.SmoothStep(1.0f, 3.2f, dShield)) * 0.72f);

                    dirtWeight = Mathf.Clamp01(dirtWeight);
                    alpha[az, ax, 0] = 1f - dirtWeight;
                    alpha[az, ax, 1] = dirtWeight;
                }
            }
            td.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(td);

            GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
            terrainGo.name = "Terrain_BeautyCorner_60x60";
            terrainGo.transform.position = Vector3.zero;
            terrainGo.isStatic = true;

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.shadowCastingMode = ShadowCastingMode.Off; // Guardrail #8
            terrain.drawInstanced = true;

            // Ensure explicit URP Terrain/Lit material (no Built-in pink/gray fallback!)
            Shader urpTerrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (urpTerrainShader != null)
            {
                Material tMat = LoadOrCreateMaterial(BeautyMatsDir + "/Mat_Beauty_TerrainURP.mat", urpTerrainShader);
                terrain.materialTemplate = tMat;
            }

            return terrain;
        }

        private static TerrainLayer CreateOrUpdateTerrainLayer(string assetPath, string texPath, Vector2 tileSize, Color specular)
        {
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(assetPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, assetPath);
            }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            layer.tileSize = tileSize;
            layer.tileOffset = Vector2.zero;
            layer.smoothness = 0.08f;
            layer.metallic = 0.0f;
            layer.specular = specular;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static float DistanceToPolyline(Vector2 p, Vector2[] pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[i + 1];
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d = Vector2.Distance(p, a + ab * t);
                if (d < best) best = d;
            }
            return best;
        }

        // =====================================================================
        // 2. URP Lighting, Gradient Ambient, Mist Fog, ACES Volume & Mist Motes
        // =====================================================================

        private static void SetupLightingAndAtmosphere(Func<float, float, float> sampleY)
        {
            Transform lightRoot = new GameObject("--- LIGHTING & ATMOSPHERE ---").transform;

            // Key Directional Light: Cool misty moonlight angled across play axis (42 deg elev, -38 deg yaw)
            GameObject keyObj = new GameObject("DirectionalLight_MoonlightKey");
            keyObj.transform.SetParent(lightRoot, false);
            keyObj.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            Light keyLight = keyObj.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(0.75f, 0.85f, 0.94f, 1f); // #BFD9F0 cool moonlight
            keyLight.intensity = 1.48f;
            keyLight.shadows = LightShadows.Soft;
            keyLight.shadowStrength = 0.56f;
            keyLight.shadowBias = 0.04f;
            keyLight.shadowNormalBias = 0.35f;

            // Subtle non-shadowing deep-teal back rim light so dark faceted pine/armor planes read cleanly
            GameObject rimObj = new GameObject("DirectionalLight_MistRimFill");
            rimObj.transform.SetParent(lightRoot, false);
            rimObj.transform.rotation = Quaternion.Euler(28f, 145f, 0f);
            Light rimLight = rimObj.AddComponent<Light>();
            rimLight.type = LightType.Directional;
            rimLight.color = new Color(0.24f, 0.42f, 0.46f, 1f);
            rimLight.intensity = 0.30f;
            rimLight.shadows = LightShadows.None;

            // Environment Lighting -> Gradient (craft-game-floors: keeps shadow sides alive & projector-readable!)
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.26f, 0.36f, 0.45f, 1f);     // #425C73 cool twilight sky
            RenderSettings.ambientEquatorColor = new Color(0.19f, 0.27f, 0.32f, 1f); // #304552 misty slate mid
            RenderSettings.ambientGroundColor = new Color(0.13f, 0.17f, 0.18f, 1f);  // #212B2E deep moss bounce
            RenderSettings.sun = keyLight;

            // Palette-tinted mist fog (#1E2E38)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.118f, 0.180f, 0.220f, 1f);
            RenderSettings.fogDensity = 0.017f;

            // Global URP Post-Processing Volume (ACES + subtle Bloom + Vignette + ColorAdjustments + WhiteBalance)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                AssetDatabase.DeleteAsset(VolumeProfilePath);
            }
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            Tonemapping tm = profile.Add<Tonemapping>(true);
            tm.mode.value = TonemappingMode.ACES;
            AssetDatabase.AddObjectToAsset(tm, profile);

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.02f;
            bloom.intensity.value = 0.36f;
            bloom.scatter.value = 0.66f;
            AssetDatabase.AddObjectToAsset(bloom, profile);

            Vignette vig = profile.Add<Vignette>(true);
            vig.color.value = new Color(0.04f, 0.07f, 0.10f, 1f);
            vig.intensity.value = 0.28f;
            vig.smoothness.value = 0.44f;
            AssetDatabase.AddObjectToAsset(vig, profile);

            ColorAdjustments ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.value = 0.42f;
            ca.contrast.value = 10f;
            ca.saturation.value = 10f;
            AssetDatabase.AddObjectToAsset(ca, profile);

            WhiteBalance wb = profile.Add<WhiteBalance>(true);
            wb.temperature.value = -5f;
            wb.tint.value = -2f;
            AssetDatabase.AddObjectToAsset(wb, profile);

            EditorUtility.SetDirty(profile);

            GameObject volObj = new GameObject("GlobalVolume_BeautyCorner");
            volObj.transform.SetParent(lightRoot, false);
            volObj.layer = 0; // Default layer (in camera's volumeLayerMask)
            Volume vol = volObj.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;

            // Drifting Ambient Moonlight Mist Motes (craft-game-floors VFX rule: palette-tinted, subtle, alive!)
            CreateAmbientMistMotes(lightRoot, new Vector3(30f, sampleY(30f, 28f) + 2.4f, 28f));
        }

        private static void CreateAmbientMistMotes(Transform parent, Vector3 pos)
        {
            GameObject motesObj = new GameObject("AmbientMistMotesVFX");
            motesObj.transform.SetParent(parent, false);
            motesObj.transform.position = pos;

            ParticleSystem ps = motesObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.34f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            main.maxParticles = 45;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // Bloom-safe cool turquoise/silver dust palette (RGB <= 0.58, alpha <= 0.28)
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.42f, 0.56f, 0.60f, 0.24f),
                new Color(0.56f, 0.52f, 0.42f, 0.20f));

            var em = ps.emission;
            em.rateOverTime = 5.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 4.5f, 32f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            ParticleSystemRenderer psr = motesObj.GetComponent<ParticleSystemRenderer>();
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = LoadOrCreateMaterial(BeautyMatsDir + "/Mat_Beauty_MistMotes.mat", sh);
            mat.color = Color.white;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            Texture2D glowTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Materials/Tex_SoftGlowParticle.png");
            if (glowTex != null)
            {
                mat.mainTexture = glowTex;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", glowTex);
            }
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            EditorUtility.SetDirty(mat);
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        // =====================================================================
        // 3. Hand-Placed Cohesive LowPolyNature Composition (Art Bible + Guardrail #8)
        // =====================================================================

        private static void BuildEnvironmentComposition(Transform parent, Func<float, float, float> sampleY)
        {
            string[] pines =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/Pines/PinesVariantA/PineVariantAAdultA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/Pines/PinesVariantA/PineVariantAAdultB.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/Pines/PinesVariantA/PineVariantAAdultC.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/Pines/PinesVariantA/PineVariantAMatureA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/Pines/PinesVariantA/PineVariantAMatureB.prefab"
            };
            string[] withered =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/WitheredTrees/WitheredTreeA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/WitheredTrees/WitheredTreeB.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/WitheredTrees/SmallWitheredTreeA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/WitheredTrees/SmallWitheredTreeC.prefab"
            };
            string[] rocks =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Rocks/RockBigA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Rocks/RockBigB.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Rocks/RockBlueA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Rocks/RockBlueB.prefab"
            };
            string[] ferns =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Plants/Ferns/FernADenseDark.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Plants/Ferns/FernBCluster.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Plants/Ferns/FernCClusterSparse.prefab"
            };
            string[] bushes =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Bushes/Bush1.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Bushes/Bush3.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Bushes/Bush6.prefab"
            };
            string[] ruins =
            {
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Arch/Ruins/RuinedWalls/RuinedWallA.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Arch/Ruins/RuinedWalls/RuinedWallC.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Arch/Ruins/RuinedWalls/RuinedWallFCorner.prefab",
                "Assets/VertexRageStudio/LowPolyNature/Prefabs/Arch/Ruins/RuinedWalls/RuinedWallRubbleA.prefab"
            };

            // A. Warm Campfire Ember Pocket in Awakening Clearing (warm amber contrast against cool moonlight!)
            Vector3 campPos = new Vector3(26.2f, sampleY(26.2f, 17.8f), 17.8f);
            GameObject campGo = SpawnPrefab("Assets/VertexRageStudio/LowPolyNature/Prefabs/Props/Campfires/CampfireASmallEmissive.prefab",
                parent, "Campfire_AwakeningPocket", campPos, 24f, 1.35f, castShadows: true, layer: 0);
            if (campGo != null)
            {
                GameObject fireLightObj = new GameObject("Campfire_WarmAmberLight");
                fireLightObj.transform.SetParent(campGo.transform, false);
                fireLightObj.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                Light fireLight = fireLightObj.AddComponent<Light>();
                fireLight.type = LightType.Point;
                fireLight.color = new Color(0.90f, 0.52f, 0.18f, 1f); // #E6852E Art Bible warm amber
                fireLight.intensity = 5.4f;
                fireLight.range = 13.5f;
                fireLight.shadows = LightShadows.None;
            }
            // Seating log beside campfire
            SpawnPrefab("Assets/VertexRageStudio/LowPolyNature/Prefabs/Env/Trees/TreeLogs/TreeLogDarkA.prefab",
                parent, "Campfire_Log", new Vector3(24.4f, sampleY(24.4f, 16.4f), 16.4f), 42f, 0.92f, castShadows: false, layer: 0);

            // B. Ruined Ancient Stone Framing around Monolith Overlook & Wolf Glade
            var ruinSpecs = new (int idx, float x, float z, float yaw, float scale)[]
            {
                (0, 26.2f, 32.0f,  24f, 1.15f),
                (1, 35.0f, 31.8f, 162f, 1.10f),
                (3, 27.6f, 29.0f,  60f, 1.15f),
                (2, 38.6f, 38.2f, -45f, 1.25f), // Ruins sheltering the Kalkan Shield!
                (0, 22.0f, 42.0f,  75f, 1.20f),
                (1, 39.2f, 47.0f, -110f, 1.25f),
                (3, 33.4f, 48.2f,  18f, 1.20f),
                (0, 28.0f, 49.5f,  12f, 1.15f),
            };
            for (int i = 0; i < ruinSpecs.Length; i++)
            {
                var r = ruinSpecs[i];
                SpawnPrefab(ruins[r.idx % ruins.Length], parent, $"RuinWall_{i:00}",
                    new Vector3(r.x, sampleY(r.x, r.z) - 0.08f, r.z), r.yaw, r.scale, castShadows: false, layer: OccluderLayer);
            }

            // C. Dense Perimeter Pines & Withered Trees framing West, North & East ridges (NEVER South -Z sightline!)
            var rng = new System.Random(20261225);
            int treeIdx = 0;
            for (int i = 0; i < 68; i++)
            {
                float x = (float)(rng.NextDouble() * 52.0 + 4.0);
                float z = (float)(rng.NextDouble() * 48.0 + 10.0);

                // Guardrail #8: Keep South camera sightline & playable trail corridor completely unobstructed!
                if (z < 14.5f && x > 18f && x < 42f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(30f, 17f)) < 9.5f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(30.5f, 31f)) < 8.0f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(31.5f, 44.5f)) < 9.8f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(37.2f, 37.6f)) < 4.5f) continue;
                if (Mathf.Abs(x - 30.2f) < 5.5f && z > 13f && z < 47f) continue;

                bool useWithered = rng.NextDouble() < 0.26;
                string prefab = useWithered
                    ? withered[rng.Next(withered.Length)]
                    : pines[rng.Next(pines.Length)];
                float scale = (float)(0.88 + rng.NextDouble() * 0.55);
                float yaw = (float)(rng.NextDouble() * 360.0);

                SpawnPrefab(prefab, parent, $"ForestTree_{treeIdx++:00}",
                    new Vector3(x, sampleY(x, z) - 0.12f, z), yaw, scale, castShadows: false, layer: OccluderLayer);
            }

            // D. Mossy Boulders, Stumps, Ferns & Bushes framing perimeter (keep Awakening Clearing foreground crisp & clean!)
            var rockCoords = new (float x, float z, float s)[]
            {
                (19.8f, 21.8f, 0.72f), (38.8f, 20.4f, 0.80f), (23.2f, 26.2f, 0.75f), (36.2f, 25.8f, 0.82f),
                (23.8f, 36.2f, 0.85f), (40.2f, 35.0f, 0.88f), (21.5f, 48.2f, 0.95f), (38.5f, 48.2f, 0.90f),
                (20.2f, 15.8f, 0.70f), (39.6f, 16.2f, 0.76f), (35.8f, 13.8f, 0.62f)
            };
            for (int i = 0; i < rockCoords.Length; i++)
            {
                var rc = rockCoords[i];
                SpawnPrefab(rocks[i % rocks.Length], parent, $"Rock_{i:00}",
                    new Vector3(rc.x, sampleY(rc.x, rc.z) - 0.14f, rc.z), (i * 53f) % 360f, rc.s, castShadows: false, layer: 0);
            }

            // Ferns & low bushes framing outer clearing edges (keep center sightline clean!)
            for (int i = 0; i < 40; i++)
            {
                float x = (float)(rng.NextDouble() * 34.0 + 13.0);
                float z = (float)(rng.NextDouble() * 38.0 + 12.0);
                if (Vector2.Distance(new Vector2(x, z), new Vector2(30.4f, 20.0f)) < 3.6f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(26.2f, 17.8f)) < 3.2f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(30.5f, 31.0f)) < 3.2f) continue;
                if (Vector2.Distance(new Vector2(x, z), new Vector2(30.0f, 14.5f)) < 4.0f) continue;

                bool isBush = (i % 4 == 0);
                string pPath = isBush ? bushes[rng.Next(bushes.Length)] : ferns[rng.Next(ferns.Length)];
                float s = isBush
                    ? (float)(0.48 + rng.NextDouble() * 0.24)
                    : (float)(0.80 + rng.NextDouble() * 0.45);
                SpawnPrefab(pPath, parent, $"Foliage_{i:00}",
                    new Vector3(x, sampleY(x, z) - 0.04f, z), (float)(rng.NextDouble() * 360.0), s, castShadows: false, layer: 0, disableColliders: true);
            }
        }

        private static void BuildPlayablePerimeterColliders(Transform parent)
        {
            Transform wallRoot = new GameObject("PlayablePerimeterWalls").transform;
            wallRoot.SetParent(parent, false);

            var walls = new (string name, Vector3 pos, Vector3 size)[]
            {
                ("Wall_West",  new Vector3(11.5f, 3f, 31f), new Vector3(1.5f, 8f, 46f)),
                ("Wall_East",  new Vector3(48.5f, 3f, 31f), new Vector3(1.5f, 8f, 46f)),
                ("Wall_South", new Vector3(30.0f, 3f, 10.5f), new Vector3(40f, 8f, 1.5f)),
                ("Wall_North", new Vector3(30.0f, 3f, 52.5f), new Vector3(40f, 8f, 1.5f))
            };

            foreach (var w in walls)
            {
                GameObject go = new GameObject(w.name);
                go.transform.SetParent(wallRoot, false);
                go.transform.position = w.pos;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = w.size;
                var mod = go.AddComponent<NavMeshModifier>();
                mod.overrideArea = true;
                mod.area = 1; // Not Walkable
            }
        }

        // =====================================================================
        // 4. Core Systems, Unarmed Hero & Focal Landmarks
        // =====================================================================

        private static GameManager CreateCoreSystems(Transform parent)
        {
            GameObject gmObj = new GameObject("GameManager");
            gmObj.transform.SetParent(parent, false);
            GameManager gm = gmObj.AddComponent<GameManager>();

            GameObject audioObj = new GameObject("AudioManager");
            audioObj.transform.SetParent(parent, false);
            audioObj.AddComponent<AudioManager>();

            GameObject howlObj = new GameObject("AmbientHowlEmitter");
            howlObj.transform.SetParent(parent, false);
            howlObj.AddComponent<AmbientHowlEmitter>();

            GameObject hitStopObj = new GameObject("HitStopManager");
            hitStopObj.transform.SetParent(parent, false);
            hitStopObj.AddComponent<HitStopManager>();

            return gm;
        }

        private static GameObject SpawnUnarmedHero(Func<float, float, float> sampleY, GameManager gm)
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Player.prefab");
            GameObject playerObj;
            if (playerPrefab != null)
            {
                playerObj = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            }
            else
            {
                playerObj = new GameObject("Player");
                playerObj.tag = "Player";
                playerObj.AddComponent<CharacterController>();
                playerObj.AddComponent<HealthComponent>();
                playerObj.AddComponent<PlayerController>();
                playerObj.AddComponent<PlayerCombat>();
                playerObj.AddComponent<PlayerInteractor>();
                playerObj.AddComponent<PlayerInventory>();
            }

            playerObj.name = "Player_Alp";
            playerObj.tag = "Player";
            Vector3 spawnPos = new Vector3(30.0f, sampleY(30.0f, 14.5f) + 0.08f, 14.5f);
            playerObj.transform.position = spawnPos;
            playerObj.transform.rotation = Quaternion.identity;

            // Wire startingWeapon = Weapon_Unarmed (v2.0 D07: Alp awakens unarmed!)
            PlayerCombat combat = playerObj.GetComponent<PlayerCombat>();
            if (combat != null)
            {
                combat.startingWeapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(CharacterAnimationAssetBuilder.WeaponUnarmedAssetPath);
                combat.startingOffHand = null;
                combat.slashCrescentTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/VFX/Tex_SlashCrescent_URP.png");
                combat.slashRibbonTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/VFX/Tex_SlashRibbon_URP.png");
                combat.softGlowParticleTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Materials/Tex_SoftGlowParticle.png");
                EditorUtility.SetDirty(combat);
            }

            // Ensure CharacterVisualRig uses our Layer-0-only full-body Humanoid Controller
            CharacterVisualRig rig = playerObj.GetComponentInChildren<CharacterVisualRig>();
            if (rig != null && rig.optionalAnimator != null)
            {
                var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CharacterAnimationAssetBuilder.AlpHumanoidControllerPath);
                if (ctrl != null)
                    rig.optionalAnimator.runtimeAnimatorController = ctrl;
                rig.castDynamicShadows = true;
                rig.receiveShadows = true;
                EditorUtility.SetDirty(rig);
            }

            // Wire GameManager serialized player references
            SerializedObject gmSo = new SerializedObject(gm);
            gmSo.FindProperty("playerTransform").objectReferenceValue = playerObj.transform;
            gmSo.FindProperty("playerHealth").objectReferenceValue = playerObj.GetComponent<HealthComponent>();
            gmSo.FindProperty("totalLoreSigns").intValue = 2;
            gmSo.ApplyModifiedPropertiesWithoutUndo();

            return playerObj;
        }

        private static void BuildEmbeddedSwordPlinth(Transform parent, float groundY, Vector3 pos)
        {
            GameObject root = new GameObject("RelicPlinth_1HSword");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(pos.x, groundY - 0.06f, pos.z);

            // Stone Plinth FBX
            GameObject plinthModel = SpawnFbxChild(CharacterAnimationAssetBuilder.SwordStonePlinthFbxPath, root.transform, "SwordStonePlinth_Mesh",
                Vector3.zero, Quaternion.identity, Vector3.one * 1.15f, castShadows: true);
            ApplyFacetedUrpMaterials(plinthModel,
                new Color(0.24f, 0.27f, 0.30f, 1f),
                new Color(0.20f, 0.30f, 0.22f, 1f),
                new Color(0.22f, 0.56f, 0.60f, 1f), emitSlot2: true);

            // Embedded Relic 1H Sword plunged diagonally deep into the glowing turquoise fissure of the upright mossy plinth!
            GameObject swordHolder = new GameObject("EmbeddedSwordVisual");
            swordHolder.transform.SetParent(root.transform, false);
            swordHolder.transform.localPosition = new Vector3(0.0f, 1.32f, 0.0f);
            swordHolder.transform.localRotation = Quaternion.Euler(166f, 24f, 10f); // Grip high at y=1.32m, blade buried 40cm into y=0.88m stone cleft!
            GameObject swordMesh = SpawnFbxChild(CharacterAnimationAssetBuilder.Relic1HSwordFbxPath, swordHolder.transform, "Relic_1HSword_Mesh",
                Vector3.zero, Quaternion.identity, Vector3.one * 1.15f, castShadows: true);
            ApplySwordUrpMaterials(swordMesh);

            // Soft pale turquoise rune beacon light (Bloom-safe accent!)
            GameObject lightObj = new GameObject("SwordRuneBeaconLight");
            lightObj.transform.SetParent(root.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.30f, 0.65f, 0.68f, 1f);
            l.intensity = 2.6f;
            l.range = 7.5f;
            l.shadows = LightShadows.None;

            // Trigger collider for [E] interaction + solid small base collider
            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.8f, 0f);
            trigger.radius = 1.65f;

            WeaponRelicPickup pickup = root.AddComponent<WeaponRelicPickup>();
            pickup.weaponToEquip = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(CharacterAnimationAssetBuilder.Weapon1HSwordAssetPath);
            pickup.awakeningMemoryData = AssetDatabase.LoadAssetAtPath<LoreSignDataSO>("Assets/_Project/Data/Story/Story_MEM_SWORD_01.asset");
            pickup.pickupVisualRoot = swordHolder;
            pickup.runePointLight = l;
            pickup.runeAccentColor = new Color(0.26f, 0.62f, 0.65f, 1f);
            pickup.promptTr = "[E] Kadim Kılıcı Kavra";
            pickup.promptEn = "[E] Grasp the Ancient Blade";
            pickup.combatHintTr = "[Sol Tık] 3'lü Kılıç Kombosu  ·  [Boşluk] Sıyrıl";
            pickup.combatHintEn = "[LMB] 3-Hit Sword Combo  ·  [Space] Dodge Roll";
        }

        private static void BuildGokturkMonolith(Transform parent, string name, Vector3 pos, float yaw, string storyAssetPath, Color accentColor)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(pos.x, pos.y - 0.08f, pos.z);
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            GameObject meshObj = SpawnFbxChild(CharacterAnimationAssetBuilder.InscriptionMonolithFbxPath, root.transform, "Monolith_Mesh",
                Vector3.zero, Quaternion.identity, Vector3.one * 1.12f, castShadows: true);
            ApplyFacetedUrpMaterials(meshObj,
                new Color(0.22f, 0.26f, 0.29f, 1f),
                new Color(0.18f, 0.28f, 0.21f, 1f),
                new Color(Mathf.Clamp(accentColor.r, 0f, 0.64f), Mathf.Clamp(accentColor.g, 0f, 0.64f), Mathf.Clamp(accentColor.b, 0f, 0.64f), 1f),
                emitSlot2: true);

            GameObject lightObj = new GameObject("MonolithRuneLight");
            lightObj.transform.SetParent(root.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 1.45f, -0.55f);
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = accentColor;
            l.intensity = 2.2f;
            l.range = 8.0f;
            l.shadows = LightShadows.None;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.15f, 0f);
            col.size = new Vector3(1.1f, 2.3f, 0.7f);

            SphereCollider interactTrigger = root.AddComponent<SphereCollider>();
            interactTrigger.isTrigger = true;
            interactTrigger.center = new Vector3(0f, 1.0f, 0f);
            interactTrigger.radius = 2.0f;

            LoreSign sign = root.AddComponent<LoreSign>();
            LoreSignDataSO data = AssetDatabase.LoadAssetAtPath<LoreSignDataSO>(storyAssetPath);
            SerializedObject so = new SerializedObject(sign);
            so.FindProperty("data").objectReferenceValue = data;
            so.FindProperty("runeGlowLight").objectReferenceValue = l;
            so.FindProperty("glowMinIntensity").floatValue = 1.5f;
            so.FindProperty("glowMaxIntensity").floatValue = 2.7f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildShieldRelicPickup(Transform parent, Vector3 pos)
        {
            GameObject root = new GameObject("RelicPickup_KalkanShield");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            GameObject visualHolder = new GameObject("ShieldVisual");
            visualHolder.transform.SetParent(root.transform, false);
            visualHolder.transform.localPosition = new Vector3(0f, 0.48f, 0f);
            visualHolder.transform.localRotation = Quaternion.Euler(-14f, -36f, 8f);
            GameObject shieldMesh = SpawnFbxChild(CharacterAnimationAssetBuilder.RelicRoundShieldFbxPath, visualHolder.transform, "Relic_RoundShield_Mesh",
                Vector3.zero, Quaternion.identity, Vector3.one * 1.18f, castShadows: true);
            ApplyFacetedUrpMaterials(shieldMesh,
                new Color(0.30f, 0.22f, 0.14f, 1f),
                new Color(0.36f, 0.40f, 0.44f, 1f),
                new Color(0.58f, 0.44f, 0.22f, 1f), emitSlot2: false);

            GameObject lightObj = new GameObject("ShieldWarmGlow");
            lightObj.transform.SetParent(root.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            Light l = lightObj.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.75f, 0.56f, 0.28f, 1f);
            l.intensity = 1.8f;
            l.range = 6.0f;
            l.shadows = LightShadows.None;

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.55f, 0f);
            trigger.radius = 1.65f;

            WeaponRelicPickup pickup = root.AddComponent<WeaponRelicPickup>();
            pickup.offHandToEquip = AssetDatabase.LoadAssetAtPath<OffHandDefinition>(CharacterAnimationAssetBuilder.OffHandShieldAssetPath);
            pickup.awakeningMemoryData = AssetDatabase.LoadAssetAtPath<LoreSignDataSO>("Assets/_Project/Data/Story/Story_MEM_SUBBOSS_01.asset");
            pickup.pickupVisualRoot = visualHolder;
            pickup.runePointLight = l;
            pickup.runeAccentColor = new Color(0.62f, 0.46f, 0.22f, 1f);
            pickup.subtleFloatWhenGrounded = true;
            pickup.promptTr = "[E] Kadim Bozkır Kalkanını Kuşan (Sol El)";
            pickup.promptEn = "[E] Equip Ancient Steppe Shield (Off-Hand)";
            pickup.combatHintTr = "Sol el kalkan soketi etkin  ·  -%15 Gelen Hasar";
            pickup.combatHintEn = "Off-Hand shield socket active  ·  -15% Incoming Damage";
        }

        private static void SpawnBeautyWolf(Transform parent, string name, Vector3 pos, Func<float, float, float> sampleY)
        {
            GameObject wolfPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemies/Jackal.prefab");
            if (wolfPrefab == null)
                return;

            GameObject wolf = (GameObject)PrefabUtility.InstantiatePrefab(wolfPrefab);
            wolf.name = name;
            wolf.transform.SetParent(parent, false);
            wolf.transform.position = new Vector3(pos.x, pos.y + 0.06f, pos.z);
            wolf.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            // Create 2 clean patrol waypoints around the northern Wolf Glade
            GameObject wp1 = new GameObject(name + "_WP1");
            wp1.transform.SetParent(parent, false);
            wp1.transform.position = new Vector3(pos.x - 2.6f, sampleY(pos.x - 2.6f, pos.z - 1.5f), pos.z - 1.5f);

            GameObject wp2 = new GameObject(name + "_WP2");
            wp2.transform.SetParent(parent, false);
            wp2.transform.position = new Vector3(pos.x + 2.6f, sampleY(pos.x + 2.6f, pos.z + 1.8f), pos.z + 1.8f);

            JackalAI ai = wolf.GetComponent<JackalAI>();
            if (ai != null)
            {
                SerializedObject so = new SerializedObject(ai);
                SerializedProperty wps = so.FindProperty("patrolWaypoints");
                if (wps != null)
                {
                    wps.arraySize = 2;
                    wps.GetArrayElementAtIndex(0).objectReferenceValue = wp1.transform;
                    wps.GetArrayElementAtIndex(1).objectReferenceValue = wp2.transform;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // =====================================================================
        // 5. Camera (URP Post-Processing ON) & Styled Orhun UI Canvas
        // =====================================================================

        private static void CreateGameplayCamera(Transform playerTarget)
        {
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.position = playerTarget.position + new Vector3(0f, 10.5f, -9.2f);
            camObj.transform.rotation = Quaternion.Euler(51f, 0f, 0f);

            Camera cam = camObj.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.12f, 0.15f, 1f);
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.25f;
            cam.farClipPlane = 120f;
            cam.allowHDR = true;

            camObj.AddComponent<AudioListener>();

            // URP camera data: explicitly enable post-processing & include Default Volume layer!
            UniversalAdditionalCameraData uacd = camObj.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask = ~0;
            uacd.renderShadows = true;

            CameraFollow3D follow = camObj.AddComponent<CameraFollow3D>();
            follow.target = playerTarget;
            follow.offset = new Vector3(0f, 10.5f, -9.2f);
            follow.pitchAngle = 51f;
            follow.enableMenuDiorama = true;
            follow.menuCameraOffset = new Vector3(-2.6f, 2.8f, -5.2f);
            follow.menuLookTargetOffset = new Vector3(0.4f, 1.15f, 2.6f);

            CameraOcclusionFader fader = camObj.AddComponent<CameraOcclusionFader>();
            fader.target = playerTarget;
            fader.occluderLayers = 1 << OccluderLayer;
            fader.minBoundsHeightAboveTarget = 2.0f;
            fader.minOccluderTopHeightAboveTarget = 2.0f;
        }

        private static void CreateOrhunUICanvas(GameManager gm, GameObject playerObj)
        {
            // Unity 6 InputSystemUIInputModule (Rule #3: NEVER StandaloneInputModule!)
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();

            Font cinzelBold = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/UI/Fonts/Cinzel-Bold.ttf");
            Font alegreyaBold = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/UI/Fonts/Alegreya-Bold.ttf");
            Font alegreyaReg = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/UI/Fonts/Alegreya-Regular.ttf");

            Sprite spStone = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_frame_stone_panel.png");
            Sprite spLoreTab = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_frame_lore_tablet.png");
            Sprite spHudBar = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_frame_hud_bar.png");
            Sprite spFillHp = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_bar_fill_hp.png");
            Sprite spFillDash = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_bar_fill_dash.png");
            Sprite spBtnPrimary = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_btn_primary.png");
            Sprite spBtnIron = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_btn_iron.png");
            Sprite spSlot = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_slot_frame.png");
            Sprite spKeycap = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_keycap.png");
            Sprite spPromptPill = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_prompt_pill.png");
            Sprite spDivider = LoadSprite("Assets/_Project/Art/UI/Sprites/ui_divider_orhun.png");
            Sprite spIconHealth = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_health_crest.png");
            Sprite spIconDash = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_dash_wing.png");
            Sprite spIconRune = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_runestone.png");
            Sprite spIconPotion = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_potion_flask.png");
            Sprite spIconFang = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_wolf_fang.png");
            Sprite spIconRelic = LoadSprite("Assets/_Project/Art/UI/Sprites/icon_sacred_relic.png");

            GameObject canvasObj = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            ForestUIManager ui = canvasObj.AddComponent<ForestUIManager>();
            SerializedObject uiSo = new SerializedObject(ui);
            SetObjRef(uiSo, "gameManager", gm);
            SetObjRef(uiSo, "playerHealth", playerObj.GetComponent<HealthComponent>());
            SetObjRef(uiSo, "playerController", playerObj.GetComponent<PlayerController>());
            SetObjRef(uiSo, "playerCombat", playerObj.GetComponent<PlayerCombat>());
            SetObjRef(uiSo, "playerInteractor", playerObj.GetComponent<PlayerInteractor>());
            SetObjRef(uiSo, "playerInventory", playerObj.GetComponent<PlayerInventory>());
            SetObjRef(uiSo, "displayFontOverride", cinzelBold);
            SetObjRef(uiSo, "bodyBoldFontOverride", alegreyaBold);
            SetObjRef(uiSo, "bodyRegularFontOverride", alegreyaReg);
            SetObjRef(uiSo, "stonePanelSpriteOverride", spStone);
            SetObjRef(uiSo, "primaryButtonSpriteOverride", spBtnPrimary);
            SetObjRef(uiSo, "ironButtonSpriteOverride", spBtnIron);
            SetObjRef(uiSo, "slotFrameSpriteOverride", spSlot);
            SetObjRef(uiSo, "keycapSpriteOverride", spKeycap);
            SetObjRef(uiSo, "dividerSpriteOverride", spDivider);
            SetObjRef(uiSo, "skillIconSpriteOverride", spIconRune);
            SetObjRef(uiSo, "dashIconSpriteOverride", spIconDash);
            SetObjRef(uiSo, "healthIconSpriteOverride", spIconHealth);
            SetObjRef(uiSo, "victoryEmblemSprite", spIconRelic);
            SetObjRef(uiSo, "defeatEmblemSprite", spIconFang);

            Color bone = new Color(0.94f, 0.90f, 0.80f, 1f);
            Color turquoise = new Color(0.42f, 0.78f, 0.80f, 1f);
            Color amber = new Color(0.88f, 0.66f, 0.32f, 1f);

            // --- A. Main Menu Panel (Atmospheric left-aligned diorama title over Awakening Clearing!) ---
            GameObject menuPanel = CreatePanel(canvasObj.transform, "MainMenuPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.07f, 0.34f), null);
            GameObject menuCard = CreatePanel(menuPanel.transform, "TitleCard", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(360f, 0f), new Vector2(560f, 460f), new Color(0.08f, 0.11f, 0.14f, 0.88f), spStone);
            CreateUiText(menuCard.transform, "TitleMain", "ISSIZ ORMAN", cinzelBold, 54, bone, TextAnchor.MiddleCenter, new Vector2(0.06f, 0.68f), new Vector2(0.94f, 0.90f));
            CreateUiText(menuCard.transform, "TitleSub", "GÖKTÜRK ANILARI · BEAUTY & COMBAT CORNER", alegreyaBold, 17, turquoise, TextAnchor.MiddleCenter, new Vector2(0.06f, 0.56f), new Vector2(0.94f, 0.68f));
            CreatePanel(menuCard.transform, "TitleDivider", new Vector2(0.14f, 0.51f), new Vector2(0.86f, 0.55f), Vector2.zero, Vector2.zero, amber, spDivider);
            SetObjRef(uiSo, "startButton", CreateUiButton(menuCard.transform, "StartButton", "ORMANA ADIM AT", cinzelBold, 22, bone, new Vector2(0.5f, 0.34f), new Vector2(340f, 58f), spBtnPrimary, new Color(0.95f, 0.92f, 0.86f, 1f)));
            SetObjRef(uiSo, "quitButton", CreateUiButton(menuCard.transform, "QuitButton", "ÇIKIŞ", cinzelBold, 18, bone, new Vector2(0.5f, 0.17f), new Vector2(240f, 46f), spBtnIron, new Color(0.88f, 0.90f, 0.92f, 1f)));
            SetObjRef(uiSo, "mainMenuPanel", menuPanel);

            // --- B. Gameplay HUD Panel ---
            GameObject hudPanel = CreatePanel(canvasObj.transform, "HUDPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear, null);
            SetObjRef(uiSo, "hudPanel", hudPanel);

            // Top-left Health & Dash stone cluster
            GameObject vitalBox = CreatePanel(hudPanel.transform, "VitalPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(210f, -68f), new Vector2(360f, 96f), new Color(0.08f, 0.11f, 0.14f, 0.84f), spStone);
            CreateUiIcon(vitalBox.transform, "HealthCrestIcon", spIconHealth, new Vector2(0f, 0.5f), new Vector2(34f, 16f), new Vector2(36f, 36f), bone);
            SetObjRef(uiSo, "hpSlider", CreateUiSlider(vitalBox.transform, "HpSlider", new Vector2(0f, 1f), new Vector2(198f, -30f), new Vector2(268f, 22f), spHudBar, spFillHp, new Color(0.76f, 0.24f, 0.20f, 1f)));
            SetObjRef(uiSo, "hpText", CreateUiText(vitalBox.transform, "HpText", "100 / 100", alegreyaBold, 16, bone, TextAnchor.MiddleCenter, new Vector2(0.18f, 0.55f), new Vector2(0.92f, 0.84f)));
            CreateUiIcon(vitalBox.transform, "DashWingIcon", spIconDash, new Vector2(0f, 0.5f), new Vector2(34f, -20f), new Vector2(30f, 30f), turquoise);
            SetObjRef(uiSo, "dashSlider", CreateUiSlider(vitalBox.transform, "DashSlider", new Vector2(0f, 1f), new Vector2(198f, -66f), new Vector2(268f, 14f), spHudBar, spFillDash, turquoise));

            // Top-right Objective & Lore Progress
            GameObject objBox = CreatePanel(hudPanel.transform, "ObjectivePanel", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-240f, -66f), new Vector2(420f, 88f), new Color(0.08f, 0.11f, 0.14f, 0.82f), spStone);
            SetObjRef(uiSo, "objectiveText", CreateUiText(objBox.transform, "ObjectiveText", "Yerdeki kadim kılıcı kavra [E] ve Göktürk yazıtını incele", alegreyaBold, 18, bone, TextAnchor.MiddleRight, new Vector2(0.05f, 0.42f), new Vector2(0.94f, 0.90f)));
            CreateUiIcon(objBox.transform, "HudRunestoneIcon", spIconRune, new Vector2(1f, 0f), new Vector2(-105f, 24f), new Vector2(24f, 24f), turquoise);
            SetObjRef(uiSo, "loreProgressText", CreateUiText(objBox.transform, "LoreProgressText", "0 / 2", cinzelBold, 17, bone, TextAnchor.MiddleRight, new Vector2(0.55f, 0.08f), new Vector2(0.94f, 0.42f)));

            // Bottom-left Belt Slots (Potion, Fang, Relic)
            GameObject belt = CreatePanel(hudPanel.transform, "BeltSlots", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(175f, 64f), new Vector2(300f, 76f), Color.clear, null);
            GameObject potSlot = CreatePanel(belt.transform, "PotionSlot", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(68f, 68f), new Color(0.92f, 0.94f, 0.96f, 0.92f), spSlot);
            SetObjRef(uiSo, "potionSlotGroup", potSlot.AddComponent<CanvasGroup>());
            SetObjRef(uiSo, "potionSlotIcon", CreateUiIcon(potSlot.transform, "PotionIcon", spIconPotion, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), bone));
            SetObjRef(uiSo, "potionCountText", CreateUiText(potSlot.transform, "PotionCount", "0", cinzelBold, 16, bone, TextAnchor.LowerRight, new Vector2(0.1f, 0.05f), new Vector2(0.92f, 0.45f)));
            CreateUiIcon(potSlot.transform, "KeycapQ", spKeycap, new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(24f, 24f), bone);

            GameObject fangSlot = CreatePanel(belt.transform, "FangSlot", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(128f, 0f), new Vector2(68f, 68f), new Color(0.92f, 0.94f, 0.96f, 0.92f), spSlot);
            SetObjRef(uiSo, "fangSlotIcon", CreateUiIcon(fangSlot.transform, "FangIcon", spIconFang, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), bone));
            SetObjRef(uiSo, "fangCountText", CreateUiText(fangSlot.transform, "FangCount", "0", cinzelBold, 16, bone, TextAnchor.LowerRight, new Vector2(0.1f, 0.05f), new Vector2(0.92f, 0.45f)));

            GameObject relicSlot = CreatePanel(belt.transform, "RelicSlot", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(210f, 0f), new Vector2(68f, 68f), new Color(0.92f, 0.94f, 0.96f, 0.92f), spSlot);
            SetObjRef(uiSo, "relicSlotGroup", relicSlot.AddComponent<CanvasGroup>());
            SetObjRef(uiSo, "relicSlotIcon", CreateUiIcon(relicSlot.transform, "RelicIcon", spIconRelic, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f), amber));
            SetObjRef(uiSo, "relicBadgeText", CreateUiText(relicSlot.transform, "RelicBadge", "", cinzelBold, 14, amber, TextAnchor.LowerCenter, new Vector2(0f, 0f), new Vector2(1f, 0.35f)));

            // Bottom-center Interact Prompt Pill & Toast
            GameObject promptObj = CreatePanel(hudPanel.transform, "InteractPromptRoot", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 76f), new Vector2(420f, 52f), new Color(0.10f, 0.14f, 0.17f, 0.92f), spPromptPill);
            SetObjRef(uiSo, "interactPromptText", CreateUiText(promptObj.transform, "InteractPromptText", "[E] Etkileşim", cinzelBold, 19, bone, TextAnchor.MiddleCenter, new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.92f)));
            SetObjRef(uiSo, "interactPromptRoot", promptObj);

            SetObjRef(uiSo, "toastText", CreateUiText(hudPanel.transform, "ToastText", "", alegreyaBold, 22, amber, TextAnchor.MiddleCenter, new Vector2(0.22f, 0.78f), new Vector2(0.78f, 0.86f)));

            // --- C. Legacy Lore Modal placeholder (hidden when RuneDecodeOverlay is active, keeps sprite references harvested) ---
            GameObject loreLegacy = CreatePanel(canvasObj.transform, "LoreModalPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.07f, 0.7f), null);
            GameObject loreCard = CreatePanel(loreLegacy.transform, "LoreTablet", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 420f), Color.white, spLoreTab);
            SetObjRef(uiSo, "loreRunestoneIcon", CreateUiIcon(loreCard.transform, "LoreRunestoneIcon", spIconRune, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(40f, 40f), turquoise));
            SetObjRef(uiSo, "loreTitleText", CreateUiText(loreCard.transform, "LoreTitleText", "Yazıt", cinzelBold, 26, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.72f), new Vector2(0.9f, 0.86f)));
            SetObjRef(uiSo, "loreBodyText", CreateUiText(loreCard.transform, "LoreBodyText", "", alegreyaReg, 20, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.24f), new Vector2(0.9f, 0.68f)));
            SetObjRef(uiSo, "loreCloseButton", CreateUiButton(loreCard.transform, "LoreCloseButton", "KAPAT", cinzelBold, 18, bone, new Vector2(0.5f, 0.12f), new Vector2(180f, 42f), spBtnIron, Color.white));
            loreLegacy.SetActive(false);
            SetObjRef(uiSo, "loreModalPanel", loreLegacy);

            // --- D. Pause, Inventory & End Screen Panels ---
            GameObject pausePanel = CreatePanel(canvasObj.transform, "PausePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.07f, 0.72f), null);
            GameObject pauseCard = CreatePanel(pausePanel.transform, "PauseCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 410f), new Color(0.09f, 0.12f, 0.15f, 0.96f), spStone);
            CreateUiText(pauseCard.transform, "PauseTitle", "DURAKLATILDI", cinzelBold, 30, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.78f), new Vector2(0.9f, 0.92f));
            SetObjRef(uiSo, "resumeButton", CreateUiButton(pauseCard.transform, "ResumeButton", "DEVAM ET", cinzelBold, 18, bone, new Vector2(0.5f, 0.62f), new Vector2(280f, 46f), spBtnPrimary, Color.white));
            Button pauseMuteBtn = CreateUiButton(pauseCard.transform, "PauseMuteButton", "SES: AÇIK", cinzelBold, 17, bone, new Vector2(0.5f, 0.46f), new Vector2(280f, 44f), spBtnIron, Color.white);
            SetObjRef(uiSo, "pauseMuteAudioButton", pauseMuteBtn);
            SetObjRef(uiSo, "pauseMuteAudioLabel", pauseMuteBtn.GetComponentInChildren<Text>());
            SetObjRef(uiSo, "pauseRestartButton", CreateUiButton(pauseCard.transform, "PauseRestartButton", "YENİDEN BAŞLAT", cinzelBold, 17, bone, new Vector2(0.5f, 0.30f), new Vector2(280f, 44f), spBtnIron, Color.white));
            SetObjRef(uiSo, "pauseMenuButton", CreateUiButton(pauseCard.transform, "PauseMenuButton", "ANA MENÜ", cinzelBold, 17, bone, new Vector2(0.5f, 0.14f), new Vector2(280f, 44f), spBtnIron, Color.white));
            pausePanel.SetActive(false);
            SetObjRef(uiSo, "pausePanel", pausePanel);

            GameObject invPanel = CreatePanel(canvasObj.transform, "InventoryPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.07f, 0.68f), null);
            GameObject invCard = CreatePanel(invPanel.transform, "InvCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 380f), new Color(0.09f, 0.12f, 0.15f, 0.96f), spStone);
            CreateUiText(invCard.transform, "InvTitle", "HEYBE", cinzelBold, 28, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.80f), new Vector2(0.9f, 0.94f));
            SetObjRef(uiSo, "inventoryListText", CreateUiText(invCard.transform, "InvList", "", alegreyaReg, 19, bone, TextAnchor.UpperLeft, new Vector2(0.1f, 0.28f), new Vector2(0.9f, 0.76f)));
            SetObjRef(uiSo, "usePotionButton", CreateUiButton(invCard.transform, "UsePotionBtn", "ŞİFA İKSİRİ [Q]", cinzelBold, 16, bone, new Vector2(0.32f, 0.14f), new Vector2(200f, 42f), spBtnPrimary, Color.white));
            SetObjRef(uiSo, "inventoryCloseButton", CreateUiButton(invCard.transform, "InvCloseBtn", "KAPAT [TAB]", cinzelBold, 16, bone, new Vector2(0.70f, 0.14f), new Vector2(180f, 42f), spBtnIron, Color.white));
            invPanel.SetActive(false);
            SetObjRef(uiSo, "inventoryPanel", invPanel);

            GameObject endPanel = CreatePanel(canvasObj.transform, "EndScreenPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.07f, 0.78f), null);
            GameObject endCard = CreatePanel(endPanel.transform, "EndCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 440f), new Color(0.09f, 0.12f, 0.15f, 0.96f), spStone);
            SetObjRef(uiSo, "endEmblemIcon", CreateUiIcon(endCard.transform, "EndEmblem", spIconRelic, new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(54f, 54f), amber));
            SetObjRef(uiSo, "endTitleText", CreateUiText(endCard.transform, "EndTitle", "SONUÇ", cinzelBold, 34, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.68f), new Vector2(0.9f, 0.82f)));
            SetObjRef(uiSo, "endSubtitleText", CreateUiText(endCard.transform, "EndSub", "", alegreyaReg, 20, turquoise, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.56f), new Vector2(0.9f, 0.68f)));
            SetObjRef(uiSo, "endStatsText", CreateUiText(endCard.transform, "EndStats", "", alegreyaReg, 18, bone, TextAnchor.MiddleCenter, new Vector2(0.1f, 0.26f), new Vector2(0.9f, 0.54f)));
            SetObjRef(uiSo, "endRestartButton", CreateUiButton(endCard.transform, "EndRestartBtn", "TEKRAR DENE", cinzelBold, 18, bone, new Vector2(0.32f, 0.13f), new Vector2(210f, 46f), spBtnPrimary, Color.white));
            SetObjRef(uiSo, "endMenuButton", CreateUiButton(endCard.transform, "EndMenuBtn", "ANA MENÜ", cinzelBold, 18, bone, new Vector2(0.70f, 0.13f), new Vector2(190f, 46f), spBtnIron, Color.white));
            endPanel.SetActive(false);
            SetObjRef(uiSo, "endScreenPanel", endPanel);

            uiSo.ApplyModifiedPropertiesWithoutUndo();

            // Attach Valheim-style Old Turkic RuneDecodeOverlay right on the Canvas
            canvasObj.AddComponent<RuneDecodeOverlay>();
        }

        private static void SetObjRef(SerializedObject so, string propName, UnityEngine.Object obj)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = obj;
            }
        }

        private static void BakeTerrainNavMesh(GameObject terrainObj)
        {
            NavMeshSurface surface = terrainObj.GetComponent<NavMeshSurface>();
            if (surface == null)
                surface = terrainObj.AddComponent<NavMeshSurface>();

            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.ignoreNavMeshObstacle = true; // Guardrail #9!
            surface.layerMask = ~0;
            surface.BuildNavMesh();
            EditorUtility.SetDirty(surface);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static GameObject SpawnPrefab(string assetPath, Transform parent, string name, Vector3 pos, float yaw, float scale, bool castShadows, int layer, bool disableColliders = false)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
                return null;

            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            go.isStatic = true;

            SetLayerRecursive(go, layer);
            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                rends[i].shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                rends[i].receiveShadows = true;
            }

            if (disableColliders)
            {
                Collider[] cols = go.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                    cols[i].enabled = false;
            }

            return go;
        }

        private static GameObject SpawnFbxChild(string fbxPath, Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector3 localScale, bool castShadows)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (prefab == null)
                return null;

            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            Renderer[] rends = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                rends[i].shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                rends[i].receiveShadows = true;
            }
            return go;
        }

        private static void ApplyFacetedUrpMaterials(GameObject target, Color c0, Color c1, Color c2, bool emitSlot2)
        {
            if (target == null) return;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return;

            string prefix = target.name.Replace(" ", "_");
            Material m0 = CreateUrpLitMat($"{BeautyMatsDir}/Mat_{prefix}_0.mat", lit, c0, 0.05f, 0.18f, false);
            Material m1 = CreateUrpLitMat($"{BeautyMatsDir}/Mat_{prefix}_1.mat", lit, c1, 0.02f, 0.14f, false);
            Material m2 = CreateUrpLitMat($"{BeautyMatsDir}/Mat_{prefix}_2.mat", lit, c2, 0.12f, 0.55f, emitSlot2);

            Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                int count = rends[i].sharedMaterials.Length;
                Material[] arr = new Material[count];
                for (int s = 0; s < count; s++)
                    arr[s] = s == 0 ? m0 : (s == 1 ? m1 : m2);
                rends[i].sharedMaterials = arr;
            }
        }

        private static void ApplySwordUrpMaterials(GameObject target)
        {
            if (target == null) return;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return;

            Material mBlade = CreateUrpLitMat($"{BeautyMatsDir}/Mat_RelicSword_Blade.mat", lit, new Color(0.68f, 0.72f, 0.76f, 1f), 0.78f, 0.66f, false);
            Material mBronze = CreateUrpLitMat($"{BeautyMatsDir}/Mat_RelicSword_Bronze.mat", lit, new Color(0.60f, 0.45f, 0.22f, 1f), 0.70f, 0.58f, false);
            Material mGrip = CreateUrpLitMat($"{BeautyMatsDir}/Mat_RelicSword_Leather.mat", lit, new Color(0.22f, 0.15f, 0.11f, 1f), 0.05f, 0.20f, false);
            Material mRune = CreateUrpLitMat($"{BeautyMatsDir}/Mat_RelicSword_Rune.mat", lit, new Color(0.24f, 0.60f, 0.64f, 1f), 0.10f, 0.62f, true);

            Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                int count = rends[i].sharedMaterials.Length;
                Material[] arr = new Material[count];
                for (int s = 0; s < count; s++)
                    arr[s] = s == 0 ? mBlade : (s == 1 ? mBronze : (s == 2 ? mGrip : mRune));
                rends[i].sharedMaterials = arr;
            }
        }

        private static Material CreateUrpLitMat(string path, Shader litShader, Color baseColor, float metallic, float smoothness, bool emissive)
        {
            Material mat = LoadOrCreateMaterial(path, litShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                // Guardrail #3: Strictly RGB <= 0.65
                Color safe = new Color(Mathf.Clamp(baseColor.r, 0f, 0.64f), Mathf.Clamp(baseColor.g, 0f, 0.64f), Mathf.Clamp(baseColor.b, 0f, 0.64f), 1f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", safe);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer <= 0) return;
            go.layer = layer;
            foreach (Transform c in go.transform)
                SetLayerRecursive(c.gameObject, layer);
        }

        private static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

        private static GameObject CreatePanel(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color color, Sprite sprite)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            }
            img.color = color;
            img.raycastTarget = color.a > 0.01f;
            return go;
        }

        private static Text CreateUiText(Transform parent, string name, string text, Font font, int fontSize, Color color, TextAnchor align, Vector2 aMin, Vector2 aMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Text t = go.GetComponent<Text>();
            t.text = text;
            t.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        private static Image CreateUiIcon(Transform parent, string name, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size, Color tint)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.color = tint;
            img.raycastTarget = false;
            return img;
        }

        private static Slider CreateUiSlider(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Sprite frameSprite, Sprite fillSprite, Color fillColor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            GameObject bg = CreatePanel(go.transform, "Background", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.16f, 0.20f, 0.24f, 0.92f), frameSprite);
            GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            RectTransform faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0.02f, 0.14f);
            faRt.anchorMax = new Vector2(0.98f, 0.86f);
            faRt.offsetMin = Vector2.zero;
            faRt.offsetMax = Vector2.zero;

            GameObject fill = CreatePanel(fillArea.transform, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, fillColor, fillSprite);
            Slider slider = go.GetComponent<Slider>();
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 1f;
            return slider;
        }

        private static Button CreateUiButton(Transform parent, string name, string label, Font font, int fontSize, Color textColor, Vector2 anchor, Vector2 size, Sprite sprite, Color tint)
        {
            GameObject go = CreatePanel(parent, name, anchor, anchor, Vector2.zero, size, tint, sprite);
            go.GetComponent<Image>().raycastTarget = true;
            Button btn = go.AddComponent<Button>();
            CreateUiText(go.transform, "Label", label, font, fontSize, textColor, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            return btn;
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (string.Equals(scenes[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string unityFolderPath)
        {
            string normalized = unityFolderPath.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized))
                return;
            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
#endif
