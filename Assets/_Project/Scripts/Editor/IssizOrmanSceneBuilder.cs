using System;
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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
    /// Manual / CLI master builder for the "Issız Orman" pure 3D Low-Poly URP vertical slice.
    /// Integrates:
    /// - 9-clip skeletal 3D Alp_LowPoly.fbx (Alp3DAnimatorController) & 12-clip skeletal Wolf_LowPoly.fbx (WolfAnimatorController)
    /// - Properly scaled LowPolyNature trees (0.26-0.42x) with strict South (-Z) camera sightline buffer & CameraOcclusionFader
    /// - Zero z-fighting 4x4 tiled LowPolyNature dirt path & mossy forest floor with moonlit lighting & depth fog
    /// - Real LowPolyNature ruins, stone lore shrines, sculpted potion/relic pickups, and Ancient Ruin Altar (zero greybox cubes)
    /// - Tactical NavMesh geometry: 7m corridors, cover islands, flanking lanes, 3 NavMeshLinks, 2 DestructibleBarricades, and multi-point patrol waypoints
    /// Never runs automatically on load (explicit menu item or CLI batchmode only).
    /// </summary>
    public static class IssizOrmanSceneBuilder
    {
        // =====================================================================
        // Paths
        // =====================================================================
        private const string ProjectRoot = "Assets/_Project";
        private const string MaterialsDir = ProjectRoot + "/Art/Materials";
        private const string LegacyWolfFbxPath = ProjectRoot + "/Art/Models/Wolf/wolf.FBX";
        private const string LowPolyPrefabsRoot = "Assets/VertexRageStudio/LowPolyNature/Prefabs";
        private const string InputActionsPath = "Assets/InputSystem_Actions.inputactions";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";

        private const string LoreDataDir = ProjectRoot + "/Data/Lore";
        private const string ItemsDataDir = ProjectRoot + "/Data/Items";
        private const string EnemiesDataDir = ProjectRoot + "/Data/Enemies";

        private const string PlayerPrefabPath = ProjectRoot + "/Prefabs/Player/Player.prefab";
        private const string JackalPrefabPath = ProjectRoot + "/Prefabs/Enemies/Jackal.prefab";
        private const string AlphaJackalPrefabPath = ProjectRoot + "/Prefabs/Enemies/AlphaJackal.prefab";
        private const string PathTrapPrefabPath = ProjectRoot + "/Prefabs/Traps/PathTrap.prefab";
        private const string LoreSignPrefabPath = ProjectRoot + "/Prefabs/Interactables/LoreSign.prefab";
        private const string LootPickupPrefabPath = ProjectRoot + "/Prefabs/Interactables/LootPickup.prefab";
        private const string RuinAltarPrefabPath = ProjectRoot + "/Prefabs/Interactables/RuinAltar.prefab";
        private const string BarricadePrefabPath = ProjectRoot + "/Prefabs/Traps/DestructibleBarricade.prefab";
        private const string CampfireShrinePrefabPath = ProjectRoot + "/Prefabs/Interactables/CampfireShrine.prefab";
        private const string KutShrinePrefabPath = ProjectRoot + "/Prefabs/Interactables/KutBlessingShrine.prefab";

        private const string TexForestMossPath = MaterialsDir + "/Tex_ForestMoss.png";
        private const string TexForestDirtPath = MaterialsDir + "/Tex_ForestDirt.png";
        private const string TexSoftGlowPath = MaterialsDir + "/Tex_SoftGlowParticle.png";

        private const string ScenesDir = ProjectRoot + "/Scenes";
        private const string MainScenePath = ScenesDir + "/ForestPath_Main.unity";
        private const string NavMeshAssetPath = ScenesDir + "/ForestPath_NavMesh.asset";

        // Layers (defined in ProjectSettings/TagManager.asset)
        private static int _layerGround;
        private static int _layerPlayer;
        private static int _layerEnemy;
        private static int _layerObstacle;
        private static int _layerInteractable;
        private static int _layerTrap;

        // =====================================================================
        // Data & Asset Context
        // =====================================================================
        private sealed class BuildContext
        {
            // Environment Materials
            public Material MatForestFloor;
            public Material MatDirtPath;
            public Material MatArenaStoneSlab;
            public Material MatPathEdgeStone;
            public Material MatBark;
            public Material MatPineDark;
            public Material MatPineMid;
            public Material MatWitheredWood;
            public Material MatRockDark;
            public Material MatRuinStone;
            public Material MatBush;
            public Material MatMushroomCap;
            public Material MatCampfireEmber;
            public Material MatKurganEmber;
            public Material MatKurganRune;
            public Material MatTorchWood;

            // Hero 3D Alp_LowPoly.fbx (8-slot Orhun URP/Lit) & CustomHero Humanoid Materials
            public Material MatAlpArmor;
            public Material MatAlpObsidian;
            public Material MatAlpCloak;
            public Material MatAlpGold;
            public Material MatAlpTurquoise;
            public Material MatAlpBone;
            public Material MatAlpBlade;
            public Material MatAlpSkin;

            public Material MatCustomHeroRanger;
            public Material MatCustomHeroSkin;
            public Material MatCustomHeroEyes;
            public Material MatCustomHeroHair;

            public Material MatHeroCloak;
            public Material MatHeroArmor;
            public Material MatHeroFur;
            public Material MatHeroSkin;
            public Material MatSwordBlade;
            public Material MatSwordGold;

            public Material MatWolfMain;
            public Material MatWolfLight;
            public Material MatWolfEyes;
            public Material MatWolfNose;

            public Material MatAlphaMain;
            public Material MatAlphaLight;
            public Material MatAlphaEyes;
            public Material MatAlphaNose;

            // VFX / World Materials
            public Material MatGroundShadow;
            public Material MatTrapPlate;
            public Material MatTrapSpikes;
            public Material MatRuneEngraved;
            public Material MatAltarRune;
            public Material MatLootFlask;
            public Material MatFlaskCork;
            public Material MatHealthBarBg;
            public Material MatHealthBarFill;
            public Material MatSpriteSafeUnlit;
            public Material MatSoftParticle;
            public Material MatSoftMistParticle;

            public Texture2D TexForestMoss;
            public Texture2D TexForestDirt;
            public Texture2D TexSoftGlow;

            // Data SOs
            public LoreSignDataSO Lore01;
            public LoreSignDataSO Lore02;
            public LoreSignDataSO Lore03;
            public LoreSignDataSO Lore04;

            public LootItemSO ItemPotion;
            public LootItemSO ItemFang;
            public LootItemSO ItemRelic;

            public EnemyStatsSO StatsJackal;
            public EnemyStatsSO StatsAlpha;

            // Prefabs
            public GameObject PlayerPrefab;
            public GameObject JackalPrefab;
            public GameObject AlphaJackalPrefab;
            public GameObject PathTrapPrefab;
            public GameObject LoreSignPrefab;
            public GameObject LootPickupPrefab;
            public GameObject RuinAltarPrefab;
            public GameObject BarricadePrefab;
            public GameObject CampfireShrinePrefab;
            public GameObject KutShrinePrefab;

            // LowPolyNature Pools
            public readonly LowPolyNatureCatalog LowPoly = new LowPolyNatureCatalog();
        }

        private sealed class LowPolyNatureCatalog
        {
            public bool IsAvailable;
            public readonly List<GameObject> Pines = new List<GameObject>();
            public readonly List<GameObject> WitheredTrees = new List<GameObject>();
            public readonly List<GameObject> Oaks = new List<GameObject>();
            public readonly List<GameObject> TreeLogs = new List<GameObject>();
            public readonly List<GameObject> TreeStumps = new List<GameObject>();
            public readonly List<GameObject> Rocks = new List<GameObject>();
            public readonly List<GameObject> RockPiles = new List<GameObject>();
            public readonly List<GameObject> FlatRocks = new List<GameObject>();
            public readonly List<GameObject> RuinedWalls = new List<GameObject>();
            public readonly List<GameObject> RuinedWallsRounded = new List<GameObject>();
            public readonly List<GameObject> Slabs = new List<GameObject>();
            public readonly List<GameObject> Rubble = new List<GameObject>();
            public readonly List<GameObject> Campfires = new List<GameObject>();
            public readonly List<GameObject> CampfireStones = new List<GameObject>();
            public readonly List<GameObject> Bushes = new List<GameObject>();
            public readonly List<GameObject> Ferns = new List<GameObject>();
            public readonly List<GameObject> Grass = new List<GameObject>();
            public readonly List<GameObject> Mushrooms = new List<GameObject>();
            public readonly List<GameObject> DirtTiles = new List<GameObject>();
            public readonly List<GameObject> GrassTiles = new List<GameObject>();
            public readonly List<GameObject> LowHills = new List<GameObject>();
            public readonly List<GameObject> Mounds = new List<GameObject>();
            public readonly List<GameObject> Fences = new List<GameObject>();
            public int PlacedInstanceCount;

            public void Scan()
            {
                Pines.Clear();
                WitheredTrees.Clear();
                Oaks.Clear();
                TreeLogs.Clear();
                TreeStumps.Clear();
                Rocks.Clear();
                RockPiles.Clear();
                FlatRocks.Clear();
                RuinedWalls.Clear();
                RuinedWallsRounded.Clear();
                Slabs.Clear();
                Rubble.Clear();
                Campfires.Clear();
                CampfireStones.Clear();
                Bushes.Clear();
                Ferns.Clear();
                Grass.Clear();
                Mushrooms.Clear();
                DirtTiles.Clear();
                GrassTiles.Clear();
                LowHills.Clear();
                Mounds.Clear();
                Fences.Clear();
                PlacedInstanceCount = 0;

                IsAvailable = AssetDatabase.IsValidFolder(LowPolyPrefabsRoot);
                if (!IsAvailable)
                {
                    return;
                }

                List<GameObject> fallbackCampfires = new List<GameObject>();
                List<GameObject> fallbackPines = new List<GameObject>();

                string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { LowPolyPrefabsRoot });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path)) continue;

                    string lower = path.Replace('\\', '/').ToLowerInvariant();
                    string fileLower = Path.GetFileNameWithoutExtension(lower);
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) continue;

                    if (lower.Contains("/env/trees/pines/"))
                    {
                        if (lower.Contains("dark")) Pines.Add(prefab);
                        else fallbackPines.Add(prefab);
                    }
                    else if (lower.Contains("/env/trees/witheredtrees/"))
                    {
                        WitheredTrees.Add(prefab);
                    }
                    else if (lower.Contains("/env/trees/oak/"))
                    {
                        if (!fileLower.Contains("trunk")) Oaks.Add(prefab);
                    }
                    else if (lower.Contains("/env/trees/treelogs/"))
                    {
                        // Exclude stark white birch logs so fallen logs match dark pine/oak forest
                        if (!fileLower.Contains("birch")) TreeLogs.Add(prefab);
                    }
                    else if (lower.Contains("/env/trees/treestump/"))
                    {
                        if (!fileLower.Contains("birch")) TreeStumps.Add(prefab);
                    }
                    else if (lower.Contains("/env/rocks/rockpiles/"))
                    {
                        RockPiles.Add(prefab);
                    }
                    else if (lower.Contains("/env/rocks/"))
                    {
                        if (fileLower.Contains("flat")) FlatRocks.Add(prefab);
                        else Rocks.Add(prefab);
                    }
                    else if (lower.Contains("/arch/ruins/ruinedwalls/"))
                    {
                        if (fileLower.Contains("slab")) Slabs.Add(prefab);
                        else if (fileLower.Contains("rubble")) Rubble.Add(prefab);
                        else if (fileLower.Contains("rounded") || fileLower.Contains("corner")) RuinedWallsRounded.Add(prefab);
                        else RuinedWalls.Add(prefab);
                    }
                    else if (lower.Contains("/props/campfires/"))
                    {
                        if (fileLower.Contains("stone")) CampfireStones.Add(prefab);
                        else if (fileLower.Contains("emissive")) Campfires.Add(prefab);
                        else if (fileLower.StartsWith("campfire") && !fileLower.Contains("burnedout"))
                            fallbackCampfires.Add(prefab);
                    }
                    else if (lower.Contains("/env/bushes/") || lower.Contains("/env/shrubs/"))
                    {
                        Bushes.Add(prefab);
                    }
                    else if (lower.Contains("/env/plants/ferns/"))
                    {
                        Ferns.Add(prefab);
                    }
                    else if (lower.Contains("/env/grass/"))
                    {
                        Grass.Add(prefab);
                    }
                    else if (lower.Contains("/env/mushrooms/"))
                    {
                        Mushrooms.Add(prefab);
                    }
                    else if (lower.Contains("/env/ground/flat4x4/"))
                    {
                        // Prefer uniform dark dirt & dark grass variants to eliminate 4x4 checkerboard contrast jumps
                        if (fileLower.Contains("flatgrounddark"))
                            DirtTiles.Add(prefab);
                        else if (fileLower.Contains("darkgrass"))
                            GrassTiles.Add(prefab);
                    }
                    else if (lower.Contains("/env/ground/lowhills/"))
                    {
                        LowHills.Add(prefab);
                    }
                    else if (lower.Contains("/env/ground/mounds/"))
                    {
                        Mounds.Add(prefab);
                    }
                    else if (lower.Contains("/arch/fence/simwoodfnc/swfmodules/"))
                    {
                        if (!fileLower.Contains("tiling")) Fences.Add(prefab);
                    }
                }

                if (Pines.Count == 0 && fallbackPines.Count > 0) Pines.AddRange(fallbackPines);
                if (Campfires.Count == 0 && fallbackCampfires.Count > 0) Campfires.AddRange(fallbackCampfires);
                if (RuinedWallsRounded.Count == 0 && RuinedWalls.Count > 0) RuinedWallsRounded.AddRange(RuinedWalls);
            }

            public GameObject Pick(List<GameObject> pool, System.Random rng)
            {
                if (pool == null || pool.Count == 0) return null;
                return pool[rng.Next(pool.Count)];
            }

            public string GetSummary()
            {
                return $"Pines:{Pines.Count}, Withered:{WitheredTrees.Count}, Oaks:{Oaks.Count}, Logs:{TreeLogs.Count}, Stumps:{TreeStumps.Count}, " +
                       $"Rocks:{Rocks.Count}, RockPiles:{RockPiles.Count}, FlatRocks:{FlatRocks.Count}, RuinedWalls:{RuinedWalls.Count}+{RuinedWallsRounded.Count}, " +
                       $"Slabs:{Slabs.Count}, Campfires:{Campfires.Count}, Bushes:{Bushes.Count}, Ferns:{Ferns.Count}, Grass:{Grass.Count}, " +
                       $"Mushrooms:{Mushrooms.Count}, DirtTiles:{DirtTiles.Count}, GrassTiles:{GrassTiles.Count}, Fences:{Fences.Count}";
            }
        }

        // =====================================================================
        // Entry Points (Manual Menu & Batchmode CLI — NO InitializeOnLoad!)
        // =====================================================================
        [MenuItem("Issiz Orman/1. Build Forest Path Prototype")]
        public static void BuildForestPathPrototypeMenu()
        {
            bool confirmed = EditorUtility.DisplayDialog(
                "Issız Orman — Orman Patikası Prototipi Kurulumu",
                "Alp animasyonlu low-poly sprite & 12-klip 3D kurt animasyonları, ScriptableObject verileri, " +
                "prefab'lar, yeniden tasarlanan taktiksel orman patikası sahnesi (NavMesh + NavMeshLink + Barikatlar) " +
                "ve tüm UI panelleri oluşturulacak.\n\nMevcut ForestPath_Main sahnesi güncellenecektir. Devam edilsin mi?",
                "Evet, Kur",
                "İptal");

            if (!confirmed)
            {
                return;
            }

            BuildAllInternal();
        }

        public static void BuildAllFromCli()
        {
            try
            {
                BuildAllInternal();
                Debug.Log("[IssizOrmanSceneBuilder] CLI build succeeded cleanly.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[IssizOrmanSceneBuilder] CLI build FAILED: {ex}");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
                else
                {
                    throw;
                }
            }
        }

        // =====================================================================
        // Master Build Pipeline
        // =====================================================================
        private static void BuildAllInternal()
        {
            ResolveLayers();
            EnsureProjectFolders();

            // 1. Configure handcrafted UI sprites/fonts + slice 3-view Alp sprite sheet & Wolf_LowPoly.fbx FIRST!
            UIAssetImporter.ConfigureAllUIAssets();
            CharacterAnimationAssetBuilder.BuildAllAnimations();

            BuildContext ctx = new BuildContext();
            ctx.LowPoly.Scan();
            Debug.Log(ctx.LowPoly.IsAvailable
                ? $"[IssizOrmanSceneBuilder] VertexRageStudio/LowPolyNature detected — {ctx.LowPoly.GetSummary()}."
                : "[IssizOrmanSceneBuilder] VertexRageStudio/LowPolyNature not found on disk — using sculpted low-poly URP/Lit proxy geometry.");

            BuildMaterials(ctx);
            BuildDataAssets(ctx);
            BuildPrefabs(ctx);
            BuildForestPathScene(ctx);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[IssizOrmanSceneBuilder] Complete! Placed {ctx.LowPoly.PlacedInstanceCount} real LowPolyNature instances. Scene saved to '{MainScenePath}', NavMesh persisted to '{NavMeshAssetPath}'.");
        }

        private static void ResolveLayers()
        {
            _layerGround = ResolveLayerOrFallback("Ground", 6);
            _layerPlayer = ResolveLayerOrFallback("Player", 7);
            _layerEnemy = ResolveLayerOrFallback("Enemy", 8);
            _layerObstacle = ResolveLayerOrFallback("Obstacle", 9);
            _layerInteractable = ResolveLayerOrFallback("Interactable", 10);
            _layerTrap = ResolveLayerOrFallback("Trap", 11);
        }

        private static int ResolveLayerOrFallback(string layerName, int fallbackIndex)
        {
            int idx = LayerMask.NameToLayer(layerName);
            return idx >= 0 ? idx : fallbackIndex;
        }

        private static void EnsureProjectFolders()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(LoreDataDir);
            EnsureFolder(ItemsDataDir);
            EnsureFolder(EnemiesDataDir);
            EnsureFolder(ProjectRoot + "/Prefabs/Player");
            EnsureFolder(ProjectRoot + "/Prefabs/Enemies");
            EnsureFolder(ProjectRoot + "/Prefabs/Traps");
            EnsureFolder(ProjectRoot + "/Prefabs/Interactables");
            EnsureFolder(ProjectRoot + "/Prefabs/Environment");
            EnsureFolder(ScenesDir);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        // =====================================================================
        // Step 1: Procedural Organic Textures + URP/Lit & Particle Materials
        // =====================================================================
        private static void BuildMaterials(BuildContext ctx)
        {
            // Generate tileable 256x256 mottled organic moss & dirt textures + 64x64 soft radial particle texture
            ctx.TexForestMoss = GenerateOrLoadGroundTexture(TexForestMossPath, isDirt: false);
            ctx.TexForestDirt = GenerateOrLoadGroundTexture(TexForestDirtPath, isDirt: true);
            ctx.TexSoftGlow = GenerateOrLoadSoftGlowTexture(TexSoftGlowPath);

            // Organic mottled ground materials (kills flat solid slabs & 8-bit point-light banding!)
            ctx.MatForestFloor = CreateOrUpdateLitMat("Mat_ForestFloor", Color.white, 0f, 0.06f);
            BindBaseMap(ctx.MatForestFloor, ctx.TexForestMoss, new Vector2(1.5f, 1.5f));

            ctx.MatDirtPath = CreateOrUpdateLitMat("Mat_DirtPath", Color.white, 0f, 0.08f);
            BindBaseMap(ctx.MatDirtPath, ctx.TexForestDirt, new Vector2(1.5f, 1.5f));

            // Bloom-safe neutral matte ash-stone (luminance ~0.35, RGB <= 0.65) so dark AlphaJackal_Boss silhouette pops off the floor
            ctx.MatArenaStoneSlab = CreateOrUpdateLitMat("Mat_ArenaStoneSlab", new Color(0.36f, 0.35f, 0.33f), 0f, 0.12f);

            ctx.MatPathEdgeStone = CreateOrUpdateLitMat("Mat_PathEdgeStone", new Color(0.34f, 0.38f, 0.42f), 0f, 0.14f);

            ctx.MatBark = CreateOrUpdateLitMat("Mat_Bark", new Color(0.28f, 0.20f, 0.14f), 0f, 0.08f);
            ctx.MatPineDark = CreateOrUpdateLitMat("Mat_PineFoliageDark", new Color(0.12f, 0.25f, 0.19f), 0f, 0.08f);
            ctx.MatPineMid = CreateOrUpdateLitMat("Mat_PineFoliageMid", new Color(0.17f, 0.34f, 0.24f), 0f, 0.10f);
            ctx.MatWitheredWood = CreateOrUpdateLitMat("Mat_WitheredWood", new Color(0.36f, 0.34f, 0.30f), 0f, 0.06f);
            ctx.MatRockDark = CreateOrUpdateLitMat("Mat_RockDark", new Color(0.30f, 0.33f, 0.38f), 0f, 0.14f);
            ctx.MatRuinStone = CreateOrUpdateLitMat("Mat_RuinStone", new Color(0.46f, 0.48f, 0.50f), 0f, 0.14f);
            ctx.MatBush = CreateOrUpdateLitMat("Mat_BushFoliage", new Color(0.16f, 0.30f, 0.20f), 0f, 0.08f);
            ctx.MatMushroomCap = CreateOrUpdateLitMat("Mat_MushroomCap", new Color(0.72f, 0.24f, 0.18f), 0f, 0.18f, new Color(0.26f, 0.08f, 0.05f));
            ctx.MatCampfireEmber = CreateOrUpdateLitMat("Mat_CampfireEmber", new Color(1.00f, 0.54f, 0.14f), 0f, 0.20f, new Color(2.4f, 1.10f, 0.20f));
            // Strictly Bloom-safe warm ember (#FF8A3D hue scaled <= 0.65) and Orhun turquoise rune inlay for Kadim Kurgan & landmarks
            ctx.MatKurganEmber = CreateOrUpdateLitMat("Mat_KurganEmber", new Color(0.64f, 0.35f, 0.16f), 0f, 0.18f, new Color(0.62f, 0.34f, 0.15f));
            ctx.MatKurganRune = CreateOrUpdateLitMat("Mat_KurganRune", new Color(0.26f, 0.56f, 0.54f), 0.12f, 0.24f, new Color(0.16f, 0.40f, 0.38f));
            ctx.MatTorchWood = CreateOrUpdateLitMat("Mat_TorchWood", new Color(0.28f, 0.19f, 0.12f), 0f, 0.08f);

            // Hero 3D Alp_LowPoly.fbx 8-slot Orhun URP/Lit materials (moonlight + campfire lit, Bloom-safe emissives <= 0.45, hit-flash ready)
            ctx.MatAlpArmor     = CreateOrUpdateLitMat("Mat_Alp_Armor",     new Color(0.32f, 0.34f, 0.38f), 0.58f, 0.42f, Color.black, forceEmissionKeyword: true);
            ctx.MatAlpObsidian  = CreateOrUpdateLitMat("Mat_Alp_Obsidian",  new Color(0.14f, 0.13f, 0.14f), 0.15f, 0.24f, Color.black, forceEmissionKeyword: true);
            ctx.MatAlpCloak     = CreateOrUpdateLitMat("Mat_Alp_Cloak",     new Color(0.58f, 0.16f, 0.14f), 0.04f, 0.14f, Color.black, forceEmissionKeyword: true);
            ctx.MatAlpGold      = CreateOrUpdateLitMat("Mat_Alp_Gold",      new Color(0.85f, 0.61f, 0.26f), 0.72f, 0.56f, new Color(0.12f, 0.08f, 0.02f), forceEmissionKeyword: true);
            ctx.MatAlpTurquoise = CreateOrUpdateLitMat("Mat_Alp_Turquoise", new Color(0.31f, 0.66f, 0.63f), 0.18f, 0.36f, new Color(0.14f, 0.36f, 0.34f), forceEmissionKeyword: true);
            ctx.MatAlpBone      = CreateOrUpdateLitMat("Mat_Alp_Bone",      new Color(0.86f, 0.82f, 0.74f), 0.00f, 0.12f, Color.black, forceEmissionKeyword: true);
            ctx.MatAlpBlade     = CreateOrUpdateLitMat("Mat_Alp_Blade",     new Color(0.82f, 0.88f, 0.94f), 0.82f, 0.68f, new Color(0.10f, 0.14f, 0.18f), forceEmissionKeyword: true);
            ctx.MatAlpSkin      = CreateOrUpdateLitMat("Mat_Alp_Skin",      new Color(0.82f, 0.65f, 0.50f), 0.00f, 0.14f, Color.black, forceEmissionKeyword: true);

            // CustomHero Humanoid Quaternius URP/Lit materials (Smoothness <= 0.35, Bloom-safe RGB <= 0.65 emission, hit-flash ready)
            BuildCustomHeroMaterials(ctx);

            // Hero fallback 3D primitive materials (inactive when Alp_LowPoly.fbx is active)
            ctx.MatHeroCloak = CreateOrUpdateLitMat("Mat_HeroCloak", new Color(0.42f, 0.12f, 0.14f), 0.05f, 0.14f, Color.black, forceEmissionKeyword: true);
            ctx.MatHeroArmor = CreateOrUpdateLitMat("Mat_HeroArmor", new Color(0.42f, 0.56f, 0.70f), 0.48f, 0.38f, Color.black, forceEmissionKeyword: true);
            ctx.MatHeroFur = CreateOrUpdateLitMat("Mat_HeroFur", new Color(0.68f, 0.58f, 0.46f), 0f, 0.08f, Color.black, forceEmissionKeyword: true);
            ctx.MatHeroSkin = CreateOrUpdateLitMat("Mat_HeroSkin", new Color(0.84f, 0.67f, 0.52f), 0f, 0.12f, Color.black, forceEmissionKeyword: true);
            ctx.MatSwordBlade = CreateOrUpdateLitMat("Mat_SwordBlade", new Color(0.88f, 0.94f, 1.0f), 0.78f, 0.68f, new Color(0.18f, 0.26f, 0.36f));
            ctx.MatSwordGold = CreateOrUpdateLitMat("Mat_SwordGold", new Color(0.92f, 0.74f, 0.28f), 0.68f, 0.58f, new Color(0.16f, 0.12f, 0.03f));

            // Quaternius Wolf_LowPoly.fbx 4-slot crisp URP/Lit materials (high contrast against forest earth!)
            // Guardrail #3: Mat_WolfEyes & Mat_AlphaEyes strictly clamped RGB <= 0.65 (base + emission) with _EMISSION enabled for MPB glint!
            ctx.MatWolfMain = CreateOrUpdateLitMat("Mat_WolfMain", new Color(0.545f, 0.514f, 0.471f), 0f, 0.10f, new Color(0.06f, 0.055f, 0.05f), forceEmissionKeyword: true);  // #8B8378
            ctx.MatWolfLight = CreateOrUpdateLitMat("Mat_WolfLight", new Color(0.769f, 0.725f, 0.647f), 0f, 0.10f, new Color(0.08f, 0.075f, 0.065f), forceEmissionKeyword: true); // #C4B9A5
            ctx.MatWolfEyes = CreateOrUpdateLitMat("Mat_WolfEyes", new Color(0.62f, 0.46f, 0.12f), 0f, 0.30f, new Color(0.45f, 0.32f, 0.08f), forceEmissionKeyword: true);
            ctx.MatWolfNose = CreateOrUpdateLitMat("Mat_WolfNose", new Color(0.16f, 0.15f, 0.16f), 0.05f, 0.28f, Color.black, forceEmissionKeyword: true);

            // Alpha Jackal dark charcoal + Bloom-safe crimson eyes (RGB <= 0.65)
            ctx.MatAlphaMain = CreateOrUpdateLitMat("Mat_AlphaMain", new Color(0.180f, 0.169f, 0.200f), 0.06f, 0.14f, new Color(0.14f, 0.03f, 0.04f), forceEmissionKeyword: true); // #2E2B33
            ctx.MatAlphaLight = CreateOrUpdateLitMat("Mat_AlphaLight", new Color(0.322f, 0.282f, 0.329f), 0.04f, 0.12f, new Color(0.16f, 0.04f, 0.05f), forceEmissionKeyword: true); // #524854
            ctx.MatAlphaEyes = CreateOrUpdateLitMat("Mat_AlphaEyes", new Color(0.64f, 0.12f, 0.08f), 0f, 0.30f, new Color(0.62f, 0.12f, 0.08f), forceEmissionKeyword: true);
            ctx.MatAlphaNose = CreateOrUpdateLitMat("Mat_AlphaNose", new Color(0.10f, 0.09f, 0.11f), 0.05f, 0.30f, Color.black, forceEmissionKeyword: true);

            // VFX, Traps, Lore & Pickups (Zero arcade floor arrows or neon '!' markers — diegetic wolf telegraphs only!)
            // Subtle soft shadow disc (alpha 0.25 calibrated with Selective Shadowing so dynamic + contact shadow never stack pitch-black)
            ctx.MatGroundShadow = CreateOrUpdateTransparentUnlitMat("Mat_GroundShadow", new Color(0.02f, 0.04f, 0.05f, 0.25f));

            ctx.MatTrapPlate = CreateOrUpdateLitMat("Mat_TrapPlate", new Color(0.30f, 0.27f, 0.24f), 0.45f, 0.24f, Color.black, forceEmissionKeyword: true);
            ctx.MatTrapSpikes = CreateOrUpdateLitMat("Mat_TrapSpikes", new Color(0.68f, 0.72f, 0.78f), 0.72f, 0.46f);
            // Muted Orhun turquoise carved rune inlay (low emission — zero neon glare!)
            ctx.MatRuneEngraved = CreateOrUpdateLitMat("Mat_RuneEngraved", new Color(0.310f, 0.659f, 0.627f), 0.12f, 0.25f, new Color(0.18f, 0.44f, 0.42f));
            ctx.MatAltarRune = CreateOrUpdateLitMat("Mat_AltarRune", new Color(0.88f, 0.72f, 0.30f), 0.25f, 0.35f, new Color(0.95f, 0.72f, 0.22f));
            ctx.MatLootFlask = CreateOrUpdateLitMat("Mat_LootFlask", Color.white, 0.12f, 0.45f, new Color(0.85f, 0.85f, 0.85f));
            ctx.MatFlaskCork = CreateOrUpdateLitMat("Mat_FlaskCork", new Color(0.55f, 0.38f, 0.22f), 0f, 0.12f);

            ctx.MatHealthBarBg = CreateOrUpdateUnlitMat("Mat_HealthBarBg", new Color(0.08f, 0.09f, 0.11f, 0.90f));
            ctx.MatHealthBarFill = CreateOrUpdateUnlitMat("Mat_HealthBarFill", new Color(0.88f, 0.18f, 0.16f, 1f));
            ctx.MatSpriteSafeUnlit = CreateOrUpdateSpriteSafeMat("Mat_SpriteSafeUnlit");

            // Real soft circular particle materials (kills giant untextured yellow square quads!)
            ctx.MatSoftParticle = CreateOrUpdateParticleMat("Mat_SoftParticle", ctx.TexSoftGlow, additive: true);
            ctx.MatSoftMistParticle = CreateOrUpdateParticleMat("Mat_SoftMistParticle", ctx.TexSoftGlow, additive: false);
        }

        private static void BindBaseMap(Material mat, Texture2D tex, Vector2 tiling)
        {
            if (mat == null || tex == null) return;
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", tex);
                mat.SetTextureScale("_MainTex", tiling);
            }
            EditorUtility.SetDirty(mat);
        }

        private static Texture2D GenerateOrLoadGroundTexture(string assetPath, bool isDirt)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true);
            Color[] pixels = new Color[size * size];

            Color baseCol = isDirt ? new Color(0.235f, 0.192f, 0.145f) : new Color(0.132f, 0.186f, 0.145f);
            Color darkPatch = isDirt ? new Color(0.165f, 0.132f, 0.102f) : new Color(0.088f, 0.128f, 0.104f);
            Color lightPatch = isDirt ? new Color(0.305f, 0.252f, 0.188f) : new Color(0.184f, 0.246f, 0.180f);
            Color speckCol = isDirt ? new Color(0.340f, 0.300f, 0.240f) : new Color(0.215f, 0.275f, 0.185f);

            float seed = isDirt ? 37.3f : 11.7f;

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // Seamless periodic multi-octave dappled noise (tileable across UV boundaries!)
                    float n1 = PeriodicNoise(u, v, 2f, seed);
                    float n2 = PeriodicNoise(u, v, 5f, seed + 19.1f);
                    float n3 = PeriodicNoise(u, v, 13f, seed + 43.7f);
                    float grit = Hash2D(x, y, isDirt ? 107 : 313);

                    float blend = n1 * 0.50f + n2 * 0.32f + n3 * 0.18f;
                    Color c = blend < 0.5f
                        ? Color.Lerp(darkPatch, baseCol, blend * 2f)
                        : Color.Lerp(baseCol, lightPatch, (blend - 0.5f) * 2f);

                    if (grit > 0.90f)
                    {
                        c = Color.Lerp(c, speckCol, (grit - 0.90f) * 5.0f);
                    }
                    else if (grit < 0.08f)
                    {
                        c *= 0.86f;
                    }

                    // Subtle micro-dither breaks 8-bit point-light banding rings
                    float dither = (grit - 0.5f) * 0.028f;
                    pixels[y * size + x] = new Color(
                        Mathf.Clamp01(c.r + dither),
                        Mathf.Clamp01(c.g + dither),
                        Mathf.Clamp01(c.b + dither),
                        1f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.filterMode = FilterMode.Bilinear;
                ti.anisoLevel = 4;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateOrLoadSoftGlowTexture(string assetPath)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float falloff = Mathf.Clamp01(1f - dist);
                    float alpha = Mathf.Pow(falloff, 2.2f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static float PeriodicNoise(float u, float v, float freq, float phase)
        {
            float tau = Mathf.PI * 2f;
            float a = Mathf.Sin((u * freq * tau) + phase) * Mathf.Cos((v * freq * tau) - phase * 0.7f);
            float b = Mathf.Sin(((u + v) * freq * tau) + phase * 1.3f);
            float c = Mathf.Cos(((u - v) * freq * tau) + phase * 0.5f);
            return Mathf.Clamp01(0.5f + (a * 0.45f + b * 0.30f + c * 0.25f) * 0.5f);
        }

        private static float Hash2D(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
            }
        }

        private static Material CreateOrUpdateParticleMat(string matName, Texture2D tex, bool additive)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");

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

            if (mat.HasProperty("_BaseMap") && tex != null) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex") && tex != null) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f); // 2=Additive, 0=Alpha
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            else mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateLitMat(
            string matName,
            Color baseColor,
            float metallic,
            float smoothness,
            Color? emission = null,
            bool forceEmissionKeyword = false)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (emission.HasValue || forceEmissionKeyword)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.SetColor("_EmissionColor", emission ?? Color.black);
                }
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateUnlitMat(string matName, Color color)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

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

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateTransparentUnlitMat(string matName, Color col)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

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

            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateSpriteSafeMat(string matName)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                ?? Shader.Find("Sprites/Default");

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

            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================
        // Step 2: ScriptableObject Data Assets
        // =====================================================================
        private static void BuildDataAssets(BuildContext ctx)
        {
            ctx.Lore01 = CreateOrUpdateAsset<LoreSignDataSO>($"{LoreDataDir}/Lore_01_Uyanis.asset", so =>
            {
                so.signId = "lore_01_uyanis";
                so.title = "I. Uyanış Yazıtı";
                so.bodyText =
                    "Adını unutan yolcu, soğuk ay altında uyanır.\n" +
                    "Elindeki pusat eski bir yeminin izini taşır; yol gölgeye çıkar.\n\n" +
                    "[WASD] Yürü   •   [Sol Tık] Kılıç Savur   •   [Boşluk] Atıl\n" +
                    "[E] Etkileşim   •   [Q] Şifa İksiri   •   [Tab] Çanta";
                so.runeColor = new Color(0.28f, 0.82f, 0.86f, 1f);
                so.signType = LoreSignType.Runestone;
            });

            ctx.Lore02 = CreateOrUpdateAsset<LoreSignDataSO>($"{LoreDataDir}/Lore_02_CakalIzi.asset", so =>
            {
                so.signId = "lore_02_cakal_izi";
                so.title = "II. Çakal Sürüsünün İzi";
                so.bodyText =
                    "Sis çöktüğünde bozkırın çakalları taşların ardına gizlenir.\n" +
                    "Sürüden biri seni görürse uluyarak diğerlerini kuşatmaya çağırır; kütüklerin üzerinden sıçrarlar.\n" +
                    "Kırmızı hamle izini gördüğünde [Boşluk] ile yana atıl.";
                so.runeColor = new Color(0.94f, 0.68f, 0.24f, 1f);
                so.signType = LoreSignType.WoodenSign;
            });

            ctx.Lore03 = CreateOrUpdateAsset<LoreSignDataSO>($"{LoreDataDir}/Lore_03_HarabeYaziti.asset", so =>
            {
                so.signId = "lore_03_harabe_yaziti";
                so.title = "III. Yol Kenarı Harabesi";
                so.bodyText =
                    "Eski korucular bu yıkık taşların ardında son ateşlerini yaktı.\n" +
                    "Ahşap barikatları kılıcınla kırıp kestirme geçit açabilir, kapanlara çakalları çekebilirsin.\n" +
                    "Kalan şifa iksirlerini kuşan ve [Q] ile yaralarını sar.";
                so.runeColor = new Color(0.32f, 0.88f, 0.62f, 1f);
                so.signType = LoreSignType.RuinTablet;
            });

            ctx.Lore04 = CreateOrUpdateAsset<LoreSignDataSO>($"{LoreDataDir}/Lore_04_KadimSunak.asset", so =>
            {
                so.signId = "lore_04_kadim_sunak";
                so.title = "IV. Kadim Sunak ve Kara Çakal";
                so.bodyText =
                    "Burası Issız Orman'ın kalbi, Kutlu Damga'nın mühürlendiği açıklıktır.\n" +
                    "Sürünün efendisi Kara Çakal düşmeden sunak uyanmaz.\n" +
                    "Taş siperleri kullan; gölgeyi dağıt ve Kadim Sunağı mühürle.";
                so.runeColor = new Color(0.98f, 0.78f, 0.28f, 1f);
                so.signType = LoreSignType.AncientAltar;
            });

            ctx.ItemPotion = CreateOrUpdateAsset<LootItemSO>($"{ItemsDataDir}/Item_HealingPotion.asset", so =>
            {
                so.itemId = "healing_potion";
                so.displayName = "Şifa İksiri";
                so.description = "Bozkır otlarıyla kaynatılmış kadim şifa özütü. İçildiğinde +35 Can yeniler.";
                so.itemType = LootItemType.HealingPotion;
                so.healAmount = 35;
                so.tintColor = new Color(0.24f, 0.90f, 0.50f, 1f);
            });

            ctx.ItemFang = CreateOrUpdateAsset<LootItemSO>($"{ItemsDataDir}/Item_JackalFang.asset", so =>
            {
                so.itemId = "jackal_fang";
                so.displayName = "Çakal Dişi";
                so.description = "Gece avcılarından düşen keskin ganimet. Avcının cesaretini kanıtlar.";
                so.itemType = LootItemType.JackalFang;
                so.healAmount = 0;
                so.tintColor = new Color(0.94f, 0.90f, 0.80f, 1f);
            });

            ctx.ItemRelic = CreateOrUpdateAsset<LootItemSO>($"{ItemsDataDir}/Item_SacredRelic.asset", so =>
            {
                so.itemId = "sacred_relic";
                so.displayName = "Kutlu Damga";
                so.description = "Kara Çakal'ın koruduğu kadim altın tılsım. Ormanın kalbindeki sunağı uyandırır.";
                so.itemType = LootItemType.SacredRelic;
                so.healAmount = 0;
                so.tintColor = new Color(1.00f, 0.78f, 0.24f, 1f);
            });

            ctx.StatsJackal = CreateOrUpdateAsset<EnemyStatsSO>($"{EnemiesDataDir}/Stats_Jackal.asset", so =>
            {
                so.displayName = "Bozkır Çakalı";
                so.isAlpha = false;
                so.maxHealth = 50;
                so.moveSpeed = 2.4f;
                so.chaseSpeed = 5.0f;
                so.detectionRange = 11.5f;
                so.attackRange = 2.3f;
                so.telegraphDuration = 0.42f;
                so.lungeDuration = 0.24f;
                so.lungeSpeed = 9.5f;
                so.attackDamage = 12;
                so.recoverDuration = 0.65f;
                so.visualScale = 1.0f;
                so.dropPotionChance = 0.4f;
            });

            ctx.StatsAlpha = CreateOrUpdateAsset<EnemyStatsSO>($"{EnemiesDataDir}/Stats_AlphaJackal.asset", so =>
            {
                so.displayName = "Kara Çakal (Alfa)";
                so.isAlpha = true;
                so.maxHealth = 260;
                so.moveSpeed = 2.6f;
                so.chaseSpeed = 5.6f;
                so.detectionRange = 14.0f;
                so.attackRange = 2.8f;
                so.telegraphDuration = 0.48f;
                so.lungeDuration = 0.28f;
                so.lungeSpeed = 11.5f;
                so.attackDamage = 20;
                so.recoverDuration = 0.68f;
                so.visualScale = 1.42f;
                so.dropPotionChance = 1.0f;
            });
        }

        private static T CreateOrUpdateAsset<T>(string path, Action<T> configure) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            configure(asset);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        // =====================================================================
        // Step 3: Prefabs
        // =====================================================================
        private static void BuildPrefabs(BuildContext ctx)
        {
            ctx.LootPickupPrefab = BuildLootPickupPrefab(ctx);
            ctx.LoreSignPrefab = BuildLoreSignPrefab(ctx);
            ctx.RuinAltarPrefab = BuildRuinAltarPrefab(ctx);
            ctx.CampfireShrinePrefab = BuildCampfireShrinePrefab(ctx);
            ctx.KutShrinePrefab = BuildKutBlessingShrinePrefab(ctx);
            ctx.PathTrapPrefab = BuildPathTrapPrefab(ctx);
            ctx.BarricadePrefab = BuildDestructibleBarricadePrefab(ctx);
            ctx.PlayerPrefab = BuildPlayerPrefab(ctx);
            ctx.JackalPrefab = BuildJackalPrefab(ctx, isAlpha: false, JackalPrefabPath);
            ctx.AlphaJackalPrefab = BuildJackalPrefab(ctx, isAlpha: true, AlphaJackalPrefabPath);
        }

        private static GameObject BuildPlayerPrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("Player");
            root.tag = "Player";
            SetLayerRecursive(root, _layerPlayer);

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.radius = 0.42f;
            cc.height = 1.80f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 45f;

            HealthComponent health = root.AddComponent<HealthComponent>();
            SerializedObject healthSo = new SerializedObject(health);
            SetIntProp(healthSo, "maxHealth", 100);
            SetColorProp(healthSo, "hitFlashColor", new Color(1f, 0.36f, 0.32f, 1f));
            SetFloatProp(healthSo, "hitFlashDuration", 0.14f);
            healthSo.ApplyModifiedPropertiesWithoutUndo();

            PlayerInventory inventory = root.AddComponent<PlayerInventory>();
            inventory.defaultPotionItem = ctx.ItemPotion;
            inventory.startingPotions = 1;

            PlayerInteractor interactor = root.AddComponent<PlayerInteractor>();
            interactor.interactRange = 3.1f;
            interactor.interactableLayerMask = 1 << _layerInteractable;

            PlayerCombat combat = root.AddComponent<PlayerCombat>();
            combat.damage = 25;
            combat.cooldown = 0.40f;
            combat.attackDuration = 0.13f;
            combat.range = 2.85f;
            combat.arcDegrees = 140f;
            // Muted moonlit steel-bronze slash (strictly below URP Bloom threshold — #67)
            combat.slashArcColor = new Color(0.62f, 0.54f, 0.42f, 0.44f);
            // Include Obstacle layer so sword slashes can smash DestructibleBarricades (IDamageable)!
            combat.hitLayerMask = (1 << _layerEnemy) | (1 << _layerObstacle);

            PlayerController controller = root.AddComponent<PlayerController>();
            controller.inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            controller.moveSpeed = 5.9f;
            controller.dashSpeed = 14.5f;
            controller.dashDuration = 0.18f;
            controller.dashCooldown = 1.10f;

            // Soft ground contact shadow disc (alpha 0.25, scale 0.85)
            CreateGroundShadowDisc(root.transform, ctx.MatGroundShadow, 0.85f);

            // Subtle warm-cool hero fill light so Alp pops clearly in forest clearings
            GameObject rimLightGo = new GameObject("HeroRimLight");
            rimLightGo.transform.SetParent(root.transform, false);
            rimLightGo.transform.localPosition = new Vector3(0f, 2.3f, -0.6f);
            Light rimLight = rimLightGo.AddComponent<Light>();
            rimLight.type = LightType.Point;
            rimLight.color = new Color(0.76f, 0.86f, 1.0f);
            rimLight.range = 6.5f;
            rimLight.intensity = 0.85f;
            rimLight.shadows = LightShadows.None;

            // VisualRoot (CharacterVisualRig)
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);
            CharacterVisualRig rig = visualRoot.AddComponent<CharacterVisualRig>();

            // Primary 3D Hero: Prefer CustomHero Humanoid Alp + Great Sword, with graceful fallback to Alp_LowPoly.fbx
            GameObject customHeroFbx = CharacterAnimationAssetBuilder.LoadCustomHeroModelPrefab();
            RuntimeAnimatorController customHeroController = customHeroFbx != null
                ? CharacterAnimationAssetBuilder.LoadOrBuildAlpHumanoidController()
                : null;
            bool usingHumanoidAlp = customHeroFbx != null && customHeroController != null;

            GameObject alp3DFbx = usingHumanoidAlp ? null : CharacterAnimationAssetBuilder.LoadAlp3DModelPrefab();
            RuntimeAnimatorController alp3DController = alp3DFbx != null
                ? CharacterAnimationAssetBuilder.LoadOrBuildAlp3DController()
                : null;

            GameObject placeholder = new GameObject("Placeholder3D");
            placeholder.transform.SetParent(visualRoot.transform, false);

            Transform swordPivot = null;
            Transform swordBaseSocket = null;
            Transform swordTipSocket = null;
            Animator activeAnimator = null;
            Sprite activeFallbackSprite = null;
            bool using3DAlp = usingHumanoidAlp || alp3DFbx != null;

            // Keep CustomSpriteRig child available (INACTIVE when 3D Alp is present)
            SpriteRenderer customSprite = CreateCustomSpriteRig(visualRoot.transform, ctx.MatSpriteSafeUnlit);

            if (usingHumanoidAlp)
            {
                GameObject alpInstance = (GameObject)PrefabUtility.InstantiatePrefab(customHeroFbx);
                alpInstance.name = "AlpHeroModel";
                alpInstance.transform.SetParent(placeholder.transform, false);
                alpInstance.transform.localPosition = Vector3.zero;
                alpInstance.transform.localRotation = Quaternion.identity;
                alpInstance.transform.localScale = Vector3.one;

                StripColliders(alpInstance);
                ApplyCustomHeroMaterials(alpInstance, ctx);

                Animator alpAnimator = alpInstance.GetComponent<Animator>();
                if (alpAnimator == null)
                {
                    alpAnimator = alpInstance.AddComponent<Animator>();
                }
                Avatar heroAvatar = CharacterAnimationAssetBuilder.LoadCustomHeroAvatar();
                if (heroAvatar != null)
                {
                    alpAnimator.avatar = heroAvatar;
                }
                alpAnimator.applyRootMotion = false;
                alpAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                alpAnimator.updateMode = AnimatorUpdateMode.Normal;
                alpAnimator.runtimeAnimatorController = customHeroController;
                activeAnimator = alpAnimator;

                if (alpInstance.GetComponent<HeroAnimationEventRelay>() == null)
                {
                    alpInstance.AddComponent<HeroAnimationEventRelay>();
                }

                // Mount Two-Handed Great Sword onto Humanoid RightHand -> WeaponSocket -> Alp_GreatSword -> SwordBase & SwordTip
                bool resolvedRightHandViaHuman = false;
                Transform rightHandBone = alpAnimator.isHuman
                    ? alpAnimator.GetBoneTransform(HumanBodyBones.RightHand)
                    : null;
                if (rightHandBone != null)
                {
                    resolvedRightHandViaHuman = true;
                }
                else
                {
                    rightHandBone = FindTransformRecursive(alpInstance.transform, "hand_r")
                        ?? FindTransformRecursive(alpInstance.transform, "RightHand")
                        ?? FindTransformRecursive(alpInstance.transform, "Hand.R");
                }

                Transform socketParent = rightHandBone != null ? rightHandBone : alpInstance.transform;
                GameObject weaponSocketGo = new GameObject("WeaponSocket");
                weaponSocketGo.transform.SetParent(socketParent, false);
                if (rightHandBone != null)
                {
                    // Calibrated against Quaternius hand_r local axes (+X=down, +Y=fingers, +Z=thumb) and Mixamo
                    // two-handed Great Sword Idle/Run/Attack1/Attack2 hand_l -> hand_r grip vector (-0.65, -0.10, +0.75).
                    weaponSocketGo.transform.localPosition = new Vector3(0.025f, 0.075f, 0.005f);
                    weaponSocketGo.transform.localRotation = Quaternion.Euler(-85f, -40f, 180f);
                }
                else
                {
                    weaponSocketGo.transform.localPosition = new Vector3(0.32f, 1.02f, 0.30f);
                    weaponSocketGo.transform.localRotation = Quaternion.identity;
                }

                Debug.Log($"[IssizOrmanSceneBuilder] Wired Humanoid AlpHeroModel: avatar='{(alpAnimator.avatar != null ? alpAnimator.avatar.name : "NULL")}' (valid={(alpAnimator.avatar != null && alpAnimator.avatar.isValid)}, isHuman={alpAnimator.isHuman}), rightHand='{(rightHandBone != null ? rightHandBone.name : "NULL")}' (viaHuman={resolvedRightHandViaHuman}), controller='{(customHeroController != null ? customHeroController.name : "NULL")}'.");

                GameObject swordFbx = CharacterAnimationAssetBuilder.LoadCustomHeroWeaponPrefab();
                Transform swordHostTransform = weaponSocketGo.transform;
                if (swordFbx != null)
                {
                    GameObject swordInstance = (GameObject)PrefabUtility.InstantiatePrefab(swordFbx);
                    swordInstance.name = "Alp_GreatSword";
                    swordInstance.transform.SetParent(weaponSocketGo.transform, false);
                    swordInstance.transform.localPosition = Vector3.zero;
                    swordInstance.transform.localRotation = Quaternion.identity;
                    swordInstance.transform.localScale = Vector3.one;

                    StripColliders(swordInstance);
                    ApplyAlpMaterials(swordInstance, ctx);
                    swordHostTransform = swordInstance.transform;
                }

                GameObject swordBaseGo = new GameObject("SwordBase");
                swordBaseGo.transform.SetParent(swordHostTransform, false);
                swordBaseGo.transform.localPosition = new Vector3(0f, 0.10f, 0f);
                swordBaseGo.transform.localRotation = Quaternion.identity;
                swordBaseSocket = swordBaseGo.transform;

                GameObject swordTipGo = new GameObject("SwordTip");
                swordTipGo.transform.SetParent(swordHostTransform, false);
                swordTipGo.transform.localPosition = new Vector3(0f, 1.22f, 0.08f);
                swordTipGo.transform.localRotation = Quaternion.identity;
                swordTipSocket = swordTipGo.transform;

                placeholder.SetActive(true);
                customSprite.gameObject.SetActive(false);
            }
            else if (alp3DFbx != null)
            {
                GameObject alpInstance = (GameObject)PrefabUtility.InstantiatePrefab(alp3DFbx);
                alpInstance.name = "AlpModel";
                alpInstance.transform.SetParent(placeholder.transform, false);
                alpInstance.transform.localPosition = Vector3.zero;
                alpInstance.transform.localRotation = Quaternion.identity;
                alpInstance.transform.localScale = Vector3.one;

                StripColliders(alpInstance);
                ApplyAlpMaterials(alpInstance, ctx);

                Animator alpAnimator = alpInstance.GetComponent<Animator>();
                if (alpAnimator == null)
                {
                    alpAnimator = alpInstance.AddComponent<Animator>();
                }
                alpAnimator.applyRootMotion = false;
                alpAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                alpAnimator.runtimeAnimatorController = alp3DController;
                activeAnimator = alpAnimator;

                if (alpInstance.GetComponent<HeroAnimationEventRelay>() == null)
                {
                    alpInstance.AddComponent<HeroAnimationEventRelay>();
                }

                swordBaseSocket = FindTransformRecursive(alpInstance.transform, "SwordBase")
                    ?? FindTransformRecursive(alpInstance.transform, "WeaponSocket");
                swordTipSocket = FindTransformRecursive(alpInstance.transform, "SwordTip")
                    ?? FindTransformRecursive(alpInstance.transform, "WeaponSocket");

                placeholder.SetActive(true);
                customSprite.gameObject.SetActive(false);
            }
            else
            {
                // Graceful fallback to legacy 3-view sprite or primitive 3D placeholder if Alp_LowPoly.fbx is absent
                UnityEngine.Object.DestroyImmediate(placeholder);
                placeholder = BuildHeroFallback3D(visualRoot.transform, ctx, out swordPivot);

                activeFallbackSprite = CharacterAnimationAssetBuilder.LoadAlpDefaultSprite();
                RuntimeAnimatorController alpSpriteController = CharacterAnimationAssetBuilder.LoadOrBuildAlpController();
                customSprite.sprite = activeFallbackSprite;

                Animator spriteAnimator = customSprite.gameObject.AddComponent<Animator>();
                spriteAnimator.applyRootMotion = false;
                spriteAnimator.runtimeAnimatorController = alpSpriteController;

                bool hasAlpSprite = activeFallbackSprite != null;
                customSprite.gameObject.SetActive(hasAlpSprite);
                placeholder.SetActive(!hasAlpSprite);
                activeAnimator = hasAlpSprite ? spriteAnimator : null;
            }

            // Optional CustomModelMount (INACTIVE by default)
            GameObject customMount = new GameObject("CustomModelMount");
            customMount.transform.SetParent(visualRoot.transform, false);
            customMount.SetActive(false);

            // Wire CharacterVisualRig
            rig.placeholder3DRoot = placeholder;
            rig.customSpriteRenderer = customSprite;
            rig.customModelMount = customMount.transform;
            rig.customSprite = using3DAlp ? null : activeFallbackSprite;
            rig.swordPivot = swordPivot;
            rig.swordBaseSocket = swordBaseSocket;
            rig.swordTipSocket = swordTipSocket;
            rig.optionalAnimator = activeAnimator;
            rig.castDynamicShadows = true;
            rig.receiveShadows = true;
            rig.turnSpeed = 16f;
            rig.walkBobAmplitude = 0f; // Driven smoothly by skeletal Alp3DAnimatorController!
            rig.hitFlashColor = new Color(0.65f, 0.34f, 0.28f, 1f);
            rig.hitFlashDuration = 0.12f;

            combat.visualRig = rig;
            controller.visualRig = rig;
            controller.playerCombat = combat;
            controller.playerInteractor = interactor;
            controller.playerInventory = inventory;

            SetLayerRecursive(root, _layerPlayer);
            return SaveAndDestroyPrefab(root, PlayerPrefabPath);
        }

        private static GameObject BuildHeroFallback3D(Transform parent, BuildContext ctx, out Transform swordPivotOut)
        {
            GameObject placeholder = new GameObject("Placeholder3D");
            placeholder.transform.SetParent(parent, false);

            CreateNoColPrimitive(PrimitiveType.Cube, "TorsoArmor", placeholder.transform, new Vector3(0f, 0.94f, 0f), Vector3.zero, new Vector3(0.52f, 0.72f, 0.32f), ctx.MatHeroArmor);
            CreateNoColPrimitive(PrimitiveType.Cube, "Cloak", placeholder.transform, new Vector3(0f, 0.80f, -0.22f), new Vector3(14f, 0f, 0f), new Vector3(0.64f, 1.10f, 0.08f), ctx.MatHeroCloak);
            CreateNoColPrimitive(PrimitiveType.Sphere, "Head", placeholder.transform, new Vector3(0f, 1.54f, 0.02f), Vector3.zero, new Vector3(0.32f, 0.34f, 0.32f), ctx.MatHeroSkin);
            CreateNoColPrimitive(PrimitiveType.Sphere, "HelmDome", placeholder.transform, new Vector3(0f, 1.72f, 0.01f), Vector3.zero, new Vector3(0.35f, 0.25f, 0.35f), ctx.MatHeroArmor);

            GameObject swordPivot = new GameObject("SwordPivot");
            swordPivot.transform.SetParent(placeholder.transform, false);
            swordPivot.transform.localPosition = new Vector3(0.40f, 1.00f, 0.22f);
            swordPivot.transform.localRotation = Quaternion.Euler(8f, 12f, 0f);
            CreateNoColPrimitive(PrimitiveType.Cube, "SwordGuard", swordPivot.transform, new Vector3(0f, 0f, 0.16f), Vector3.zero, new Vector3(0.28f, 0.06f, 0.07f), ctx.MatSwordGold);
            CreateNoColPrimitive(PrimitiveType.Cube, "SwordBlade", swordPivot.transform, new Vector3(0f, 0f, 0.74f), Vector3.zero, new Vector3(0.08f, 0.04f, 1.10f), ctx.MatSwordBlade);

            swordPivotOut = swordPivot.transform;
            return placeholder;
        }

        private static GameObject BuildJackalPrefab(BuildContext ctx, bool isAlpha, string prefabPath)
        {
            GameObject root = new GameObject(isAlpha ? "AlphaJackal" : "Jackal");
            root.tag = "Enemy";

            EnemyStatsSO stats = isAlpha ? ctx.StatsAlpha : ctx.StatsJackal;

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.speed = stats.moveSpeed;
            agent.angularSpeed = 420f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 0.2f;
            agent.radius = isAlpha ? 0.50f : 0.42f;
            agent.height = isAlpha ? 1.50f : 1.20f;
            agent.baseOffset = 0f;
            agent.updateRotation = false;
            agent.autoTraverseOffMeshLink = false; // Handled by JackalAI parabolic jump!
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.65f, 0f);
            col.radius = 0.50f;
            col.height = 1.35f;
            col.isTrigger = false;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            HealthComponent health = root.AddComponent<HealthComponent>();
            SerializedObject healthSo = new SerializedObject(health);
            SetIntProp(healthSo, "maxHealth", stats.maxHealth);
            SetColorProp(healthSo, "hitFlashColor", new Color(1f, 0.36f, 0.26f, 1f));
            SetFloatProp(healthSo, "hitFlashDuration", 0.13f);
            healthSo.ApplyModifiedPropertiesWithoutUndo();

            // Soft ground shadow disc (alpha 0.25, scale 1.2)
            CreateGroundShadowDisc(root.transform, ctx.MatGroundShadow, isAlpha ? 1.32f : 1.15f);

            // VisualRoot (CharacterVisualRig)
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);
            CharacterVisualRig rig = visualRoot.AddComponent<CharacterVisualRig>();

            // Placeholder3D — Quaternius Wolf_LowPoly.fbx with 12-clip WolfAnimatorController!
            GameObject placeholder = new GameObject("Placeholder3D");
            placeholder.transform.SetParent(visualRoot.transform, false);

            GameObject wolfFbx = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterAnimationAssetBuilder.WolfLowPolyFbxPath)
                ?? AssetDatabase.LoadAssetAtPath<GameObject>(LegacyWolfFbxPath);
            RuntimeAnimatorController wolfController = CharacterAnimationAssetBuilder.LoadOrBuildWolfController();
            Animator wolfAnimator = null;

            if (wolfFbx != null)
            {
                GameObject wolfInstance = (GameObject)PrefabUtility.InstantiatePrefab(wolfFbx);
                wolfInstance.name = "WolfModel";
                wolfInstance.transform.SetParent(placeholder.transform, false);
                wolfInstance.transform.localPosition = Vector3.zero;
                wolfInstance.transform.localRotation = Quaternion.identity;
                wolfInstance.transform.localScale = Vector3.one;

                StripColliders(wolfInstance);
                ApplyWolfMaterials(wolfInstance, ctx, isAlpha);

                wolfAnimator = wolfInstance.GetComponent<Animator>();
                if (wolfAnimator == null)
                {
                    wolfAnimator = wolfInstance.AddComponent<Animator>();
                }
                wolfAnimator.applyRootMotion = false;
                wolfAnimator.runtimeAnimatorController = wolfController;

                if (isAlpha)
                {
                    GameObject bossLightGo = new GameObject("AlphaAuraLight");
                    bossLightGo.transform.SetParent(placeholder.transform, false);
                    bossLightGo.transform.localPosition = new Vector3(0f, 1.15f, 0.25f);
                    Light bossLight = bossLightGo.AddComponent<Light>();
                    bossLight.type = LightType.Point;
                    bossLight.color = new Color(1.0f, 0.24f, 0.16f);
                    bossLight.range = 6.5f;
                    bossLight.intensity = 1.65f;
                    bossLight.shadows = LightShadows.None;
                }
            }
            else
            {
                BuildJackalFallbackGeometry(placeholder.transform, ctx, isAlpha);
            }

            // Tier 1 Gameplay Anchor: keep dynamic shadow casting explicitly On for Wolves & Alpha
            SetShadowModeRecursive(placeholder, ShadowCastingMode.On, receiveShadows: true);

            // CustomSpriteRig (INACTIVE by default)
            SpriteRenderer customSprite = CreateCustomSpriteRig(visualRoot.transform, ctx.MatSpriteSafeUnlit);

            // CustomModelMount (INACTIVE)
            GameObject customMount = new GameObject("CustomModelMount");
            customMount.transform.SetParent(visualRoot.transform, false);
            customMount.SetActive(false);

            rig.placeholder3DRoot = placeholder;
            rig.customSpriteRenderer = customSprite;
            rig.customModelMount = customMount.transform;
            rig.optionalAnimator = wolfAnimator;
            rig.walkBobAmplitude = 0f; // Real skeletal locomotion via 12-clip WolfAnimatorController!

            // WorldHealthBar (Zero arcade floor arrows or neon '!' markers — wolves telegraph diegetically!)
            GameObject hpBarGo = new GameObject("WorldHealthBar");
            hpBarGo.transform.SetParent(root.transform, false);
            hpBarGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            WorldHealthBar worldHp = hpBarGo.AddComponent<WorldHealthBar>();

            GameObject barRoot = new GameObject("BarRoot");
            barRoot.transform.SetParent(hpBarGo.transform, false);

            float barWidth = isAlpha ? 1.45f : 1.05f;
            CreateNoColPrimitive(PrimitiveType.Quad, "BgQuad", barRoot.transform, Vector3.zero, Vector3.zero, new Vector3(barWidth + 0.07f, 0.14f, 1f), ctx.MatHealthBarBg);
            GameObject fillQuad = CreateNoColPrimitive(PrimitiveType.Quad, "FillQuad", barRoot.transform, new Vector3(0f, 0f, -0.01f), Vector3.zero, new Vector3(barWidth, 0.088f, 1f), ctx.MatHealthBarFill);
            SetShadowModeRecursive(barRoot, ShadowCastingMode.Off, receiveShadows: false);

            SerializedObject hpBarSo = new SerializedObject(worldHp);
            SetObjProp(hpBarSo, "targetHealth", health);
            SetObjProp(hpBarSo, "barRoot", barRoot);
            SetObjProp(hpBarSo, "fillTransform", fillQuad.transform);
            SetObjProp(hpBarSo, "fillRenderer", fillQuad.GetComponent<Renderer>());
            SetBoolProp(hpBarSo, "hideWhenFull", !isAlpha);
            SetBoolProp(hpBarSo, "hideWhenDead", true);
            hpBarSo.ApplyModifiedPropertiesWithoutUndo();

            // Wire JackalAI
            JackalAI ai = root.AddComponent<JackalAI>();
            SerializedObject aiSo = new SerializedObject(ai);
            SetObjProp(aiSo, "stats", stats);
            SetObjProp(aiSo, "lootPickupPrefab", ctx.LootPickupPrefab);
            SetObjProp(aiSo, "fangItem", ctx.ItemFang);
            SetObjProp(aiSo, "potionItem", ctx.ItemPotion);
            SetObjProp(aiSo, "relicItem", ctx.ItemRelic);
            SetFloatProp(aiSo, "lungeHitRadius", isAlpha ? 1.40f : 1.15f);
            if (ctx.TexSoftGlow != null && aiSo.FindProperty("softGlowParticleTexture") != null)
            {
                SetObjProp(aiSo, "softGlowParticleTexture", ctx.TexSoftGlow);
            }
            if (isAlpha && ctx.JackalPrefab != null)
            {
                // Phase 2 (<= 50% HP) howl summons 2 reinforcement Normal Jackals on NavMesh!
                SetObjProp(aiSo, "reinforcementPrefab", ctx.JackalPrefab);
            }
            aiSo.ApplyModifiedPropertiesWithoutUndo();

            if (isAlpha)
            {
                root.transform.localScale = Vector3.one * stats.visualScale;
            }

            SetLayerRecursive(root, _layerEnemy);
            return SaveAndDestroyPrefab(root, prefabPath);
        }

        private static void BuildCustomHeroMaterials(BuildContext ctx)
        {
            if (!CharacterAnimationAssetBuilder.HasCustomHeroModel())
                return;

            EnsureFolder(CharacterAnimationAssetBuilder.CustomHeroMaterialsDir);
            string texDir = CharacterAnimationAssetBuilder.CustomHeroTexturesDir;

            Texture2D texRangerBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Ranger_2_BaseColor.png")
                ?? AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Ranger_BaseColor.png");
            Texture2D texRangerNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Ranger_Normal.png");
            Texture2D texSkinBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Superhero_Male_Ligh.png");
            Texture2D texSkinNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Superhero_Male_Normal.png");
            Texture2D texEyesBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Eye_Brown.png");
            Texture2D texHairBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/T_Hair_1_BaseColor.png");

            ctx.MatCustomHeroRanger = CreateOrUpdateCustomHeroLitMat(
                "Mat_Hero_Ranger",
                new Color(0.84f, 0.82f, 0.80f, 1f),
                metallic: 0.14f,
                smoothness: 0.28f,
                texRangerBase,
                texRangerNormal);

            ctx.MatCustomHeroSkin = CreateOrUpdateCustomHeroLitMat(
                "Mat_Hero_Skin",
                new Color(0.94f, 0.88f, 0.84f, 1f),
                metallic: 0f,
                smoothness: 0.18f,
                texSkinBase,
                texSkinNormal);

            ctx.MatCustomHeroEyes = CreateOrUpdateCustomHeroLitMat(
                "Mat_Hero_Eyes",
                Color.white,
                metallic: 0f,
                smoothness: 0.32f,
                texEyesBase,
                null);

            ctx.MatCustomHeroHair = CreateOrUpdateCustomHeroLitMat(
                "Mat_Hero_Hair",
                new Color(0.24f, 0.20f, 0.18f, 1f),
                metallic: 0f,
                smoothness: 0.16f,
                texHairBase,
                null);
        }

        private static Material CreateOrUpdateCustomHeroLitMat(
            string matName,
            Color baseColor,
            float metallic,
            float smoothness,
            Texture2D baseMap,
            Texture2D normalMap)
        {
            string matPath = $"{CharacterAnimationAssetBuilder.CustomHeroMaterialsDir}/{matName}.mat";
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (litShader != null && mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            float safeSmoothness = Mathf.Clamp(smoothness, 0f, 0.35f);
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", safeSmoothness);

            if (baseMap != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseMap);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseMap);
            }

            if (normalMap != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalMap);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.85f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.DisableKeyword("_NORMALMAP");
            }

            // Force _EMISSION keyword with black default so runtime MaterialPropertyBlock hit-flash works cleanly (Guardrail #3).
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            mat.EnableKeyword("_EMISSION");

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ApplyCustomHeroMaterials(GameObject alpInstance, BuildContext ctx)
        {
            Renderer[] renderers = alpInstance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                if (rend == null) continue;

                // Guardrail #8: Hero is a gameplay anchor — always casts and receives shadows!
                rend.shadowCastingMode = ShadowCastingMode.On;
                rend.receiveShadows = true;

                string objName = rend.gameObject.name.ToLowerInvariant();
                Material[] current = rend.sharedMaterials;
                Material[] mapped = new Material[current.Length];
                for (int m = 0; m < current.Length; m++)
                {
                    string slotName = current[m] != null ? current[m].name.ToLowerInvariant() : string.Empty;
                    if (objName.Contains("brow") || objName.Contains("beard") || objName.Contains("hair") || slotName.Contains("hair"))
                    {
                        mapped[m] = ctx.MatCustomHeroHair ?? ctx.MatAlpObsidian;
                    }
                    else if (slotName.Contains("eye") || objName.Contains("eye"))
                    {
                        mapped[m] = ctx.MatCustomHeroEyes ?? ctx.MatAlpObsidian;
                    }
                    else if (slotName.Contains("superhero") || slotName.Contains("skin") || objName.Contains("head_skin"))
                    {
                        mapped[m] = ctx.MatCustomHeroSkin ?? ctx.MatAlpSkin;
                    }
                    else
                    {
                        mapped[m] = ctx.MatCustomHeroRanger ?? ctx.MatAlpArmor;
                    }
                }

                rend.sharedMaterials = mapped;
            }
        }

        private static void ApplyAlpMaterials(GameObject alpInstance, BuildContext ctx)
        {
            Renderer[] renderers = alpInstance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                if (rend == null) continue;

                rend.shadowCastingMode = ShadowCastingMode.On;
                rend.receiveShadows = true;

                Material[] current = rend.sharedMaterials;
                Material[] mapped = new Material[current.Length];
                for (int m = 0; m < current.Length; m++)
                {
                    string slotName = current[m] != null ? current[m].name.ToLowerInvariant() : string.Empty;
                    if (slotName.Contains("obsidian")) mapped[m] = ctx.MatAlpObsidian;
                    else if (slotName.Contains("cloak") || slotName.Contains("cape")) mapped[m] = ctx.MatAlpCloak;
                    else if (slotName.Contains("gold") || slotName.Contains("hilt") || slotName.Contains("guard")) mapped[m] = ctx.MatAlpGold;
                    else if (slotName.Contains("turquoise") || slotName.Contains("rune") || slotName.Contains("kut")) mapped[m] = ctx.MatAlpTurquoise;
                    else if (slotName.Contains("bone") || slotName.Contains("fur") || slotName.Contains("trim")) mapped[m] = ctx.MatAlpBone;
                    else if (slotName.Contains("blade") || slotName.Contains("steel") || slotName.Contains("sword")) mapped[m] = ctx.MatAlpBlade;
                    else if (slotName.Contains("skin") || slotName.Contains("face")) mapped[m] = ctx.MatAlpSkin;
                    else mapped[m] = ctx.MatAlpArmor;
                }

                rend.sharedMaterials = mapped;
            }
        }

        private static Transform FindTransformRecursive(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
                return null;

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (string.Equals(transforms[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                    return transforms[i];
            }

            return null;
        }

        private static void ApplyWolfMaterials(GameObject wolfInstance, BuildContext ctx, bool isAlpha)
        {
            Material matMain = isAlpha ? ctx.MatAlphaMain : ctx.MatWolfMain;
            Material matLight = isAlpha ? ctx.MatAlphaLight : ctx.MatWolfLight;
            Material matEyes = isAlpha ? ctx.MatAlphaEyes : ctx.MatWolfEyes;
            Material matNose = isAlpha ? ctx.MatAlphaNose : ctx.MatWolfNose;

            Renderer[] renderers = wolfInstance.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                if (rend == null) continue;

                Material[] current = rend.sharedMaterials;
                Material[] mapped = new Material[current.Length];
                for (int m = 0; m < current.Length; m++)
                {
                    string slotName = current[m] != null ? current[m].name.ToLowerInvariant() : string.Empty;
                    if (slotName.Contains("light")) mapped[m] = matLight;
                    else if (slotName.Contains("eye")) mapped[m] = matEyes;
                    else if (slotName.Contains("nose")) mapped[m] = matNose;
                    else mapped[m] = matMain;
                }

                rend.sharedMaterials = mapped;
            }
        }

        private static void BuildJackalFallbackGeometry(Transform parent, BuildContext ctx, bool isAlpha)
        {
            Material bodyMat = isAlpha ? ctx.MatAlphaMain : ctx.MatWolfMain;
            Material eyeMat = isAlpha ? ctx.MatAlphaEyes : ctx.MatWolfEyes;
            CreateNoColPrimitive(PrimitiveType.Cube, "Body", parent, new Vector3(0f, 0.62f, 0f), Vector3.zero, new Vector3(0.46f, 0.42f, 1.05f), bodyMat);
            CreateNoColPrimitive(PrimitiveType.Cube, "Head", parent, new Vector3(0f, 0.82f, 0.62f), Vector3.zero, new Vector3(0.34f, 0.30f, 0.42f), bodyMat);
            CreateNoColPrimitive(PrimitiveType.Sphere, "EyeL", parent, new Vector3(-0.11f, 0.87f, 0.80f), Vector3.zero, Vector3.one * 0.07f, eyeMat);
            CreateNoColPrimitive(PrimitiveType.Sphere, "EyeR", parent, new Vector3(0.11f, 0.87f, 0.80f), Vector3.zero, Vector3.one * 0.07f, eyeMat);
        }

        private static GameObject BuildPathTrapPrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("PathTrap");
            root.tag = "Trap";

            // Non-carved trigger collider so both Alp and flanking Wolves can trigger traps
            BoxCollider trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.35f, 0f);
            trigger.size = new Vector3(1.85f, 0.70f, 1.85f);

            // Sits cleanly above y=0.02f dirt tiles (zero z-fighting)
            CreateNoColPrimitive(PrimitiveType.Cube, "FrameRim", root.transform, new Vector3(0f, 0.038f, 0f), Vector3.zero, new Vector3(1.94f, 0.04f, 1.94f), ctx.MatRockDark);
            GameObject plate = CreateNoColPrimitive(PrimitiveType.Cube, "TrapPlate", root.transform, new Vector3(0f, 0.068f, 0f), Vector3.zero, new Vector3(1.62f, 0.045f, 1.62f), ctx.MatTrapPlate);

            GameObject spikesRoot = new GameObject("SpikesVisual");
            spikesRoot.transform.SetParent(root.transform, false);
            spikesRoot.transform.localPosition = new Vector3(0f, -0.35f, 0f);

            Vector3[] spikeOffsets =
            {
                new Vector3(0f, 0.24f, 0f),
                new Vector3(-0.52f, 0.22f, -0.52f),
                new Vector3(0.52f, 0.22f, -0.52f),
                new Vector3(-0.52f, 0.22f, 0.52f),
                new Vector3(0.52f, 0.22f, 0.52f)
            };

            for (int i = 0; i < spikeOffsets.Length; i++)
            {
                CreateNoColPrimitive(
                    PrimitiveType.Cube,
                    $"Spike_{i}",
                    spikesRoot.transform,
                    spikeOffsets[i],
                    new Vector3(0f, 45f, 0f),
                    new Vector3(0.11f, 0.52f, 0.11f),
                    ctx.MatTrapSpikes);
            }

            PathTrap trap = root.AddComponent<PathTrap>();
            SerializedObject so = new SerializedObject(trap);
            SetIntProp(so, "damage", 15);
            SetFloatProp(so, "slowMultiplier", 0.6f);
            SetFloatProp(so, "slowDuration", 1.5f);
            SetFloatProp(so, "damageRadius", 1.25f);
            SetFloatProp(so, "telegraphDuration", 0.25f);
            SetFloatProp(so, "spikeUpDuration", 0.55f);
            SetFloatProp(so, "cooldownDuration", 4.0f);
            SetObjProp(so, "trapPlateRenderer", plate.GetComponent<Renderer>());
            SetObjProp(so, "spikesVisual", spikesRoot.transform);
            SetFloatProp(so, "spikesRetractedY", -0.35f);
            SetFloatProp(so, "spikesExtendedY", 0.18f);
            SetColorProp(so, "idleColor", new Color(0.24f, 0.22f, 0.20f, 1f));
            SetColorProp(so, "telegraphColor", new Color(0.76f, 0.28f, 0.08f, 1f));
            so.ApplyModifiedPropertiesWithoutUndo();

            SetShadowModeRecursive(root, ShadowCastingMode.Off, receiveShadows: true);
            SetLayerRecursive(root, _layerTrap);
            return SaveAndDestroyPrefab(root, PathTrapPrefabPath);
        }

        private static GameObject BuildDestructibleBarricadePrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("DestructibleBarricade");

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.85f, 0f);
            col.size = new Vector3(3.6f, 1.7f, 0.85f);

            NavMeshObstacle obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, 0.85f, 0f);
            obstacle.size = new Vector3(3.7f, 1.7f, 0.95f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;

            GameObject intactRoot = new GameObject("IntactVisual");
            intactRoot.transform.SetParent(root.transform, false);

            // Use real LowPolyNature SimWoodFnc wooden fence modules!
            GameObject fencePrefab = ctx.LowPoly.Fences.Count > 0 ? ctx.LowPoly.Fences[0] : null;
            if (fencePrefab != null)
            {
                GameObject left = (GameObject)PrefabUtility.InstantiatePrefab(fencePrefab);
                left.name = "FenceLeft";
                left.transform.SetParent(intactRoot.transform, false);
                left.transform.localPosition = new Vector3(-0.85f, 0f, 0f);
                left.transform.localScale = new Vector3(0.95f, 1.05f, 1.05f);
                StripColliders(left);

                GameObject right = (GameObject)PrefabUtility.InstantiatePrefab(fencePrefab);
                right.name = "FenceRight";
                right.transform.SetParent(intactRoot.transform, false);
                right.transform.localPosition = new Vector3(0.85f, 0f, 0.06f);
                right.transform.localRotation = Quaternion.Euler(0f, 6f, 0f);
                right.transform.localScale = new Vector3(0.95f, 1.05f, 1.05f);
                StripColliders(right);
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cube, "PlankTop", intactRoot.transform, new Vector3(0f, 1.15f, 0f), new Vector3(0f, 0f, 3f), new Vector3(3.5f, 0.24f, 0.16f), ctx.MatTorchWood);
                CreateNoColPrimitive(PrimitiveType.Cube, "PlankMid", intactRoot.transform, new Vector3(0f, 0.65f, 0f), new Vector3(0f, 0f, -2f), new Vector3(3.5f, 0.24f, 0.16f), ctx.MatBark);
                CreateNoColPrimitive(PrimitiveType.Cylinder, "PostL", intactRoot.transform, new Vector3(-1.35f, 0.8f, 0f), Vector3.zero, new Vector3(0.22f, 0.85f, 0.22f), ctx.MatBark);
                CreateNoColPrimitive(PrimitiveType.Cylinder, "PostR", intactRoot.transform, new Vector3(1.35f, 0.8f, 0f), Vector3.zero, new Vector3(0.22f, 0.85f, 0.22f), ctx.MatBark);
            }

            // Crossed weathered X-brace planks & warm amber glow so players instantly spot smashable barricades
            CreateNoColPrimitive(PrimitiveType.Cube, "BreakBraceA", intactRoot.transform, new Vector3(0f, 0.86f, 0.24f), new Vector3(0f, 0f, 28f), new Vector3(1.85f, 0.14f, 0.08f), ctx.MatSwordGold);
            CreateNoColPrimitive(PrimitiveType.Cube, "BreakBraceB", intactRoot.transform, new Vector3(0f, 0.86f, 0.24f), new Vector3(0f, 0f, -28f), new Vector3(1.85f, 0.14f, 0.08f), ctx.MatSwordGold);

            // Warm subtle amber ember marker on top so player recognizes smashable barricade
            GameObject markerLightGo = new GameObject("BarricadeHintLight");
            markerLightGo.transform.SetParent(intactRoot.transform, false);
            markerLightGo.transform.localPosition = new Vector3(0f, 1.50f, 0.25f);
            Light hintLight = markerLightGo.AddComponent<Light>();
            hintLight.type = LightType.Point;
            hintLight.color = new Color(1.0f, 0.68f, 0.26f);
            hintLight.range = 5.2f;
            hintLight.intensity = 1.40f;
            hintLight.shadows = LightShadows.None;

            DestructibleBarricade barricade = root.AddComponent<DestructibleBarricade>();
            SerializedObject so = new SerializedObject(barricade);
            SetIntProp(so, "maxHits", 2);
            SetObjProp(so, "intactVisualRoot", intactRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursive(root, _layerObstacle);
            return SaveAndDestroyPrefab(root, BarricadePrefabPath);
        }

        private static GameObject BuildLoreSignPrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("LoreSign");
            root.tag = "Interactable";

            SphereCollider interactTrigger = root.AddComponent<SphereCollider>();
            interactTrigger.isTrigger = true;
            interactTrigger.center = new Vector3(0f, 1.1f, 0f);
            interactTrigger.radius = 2.4f;

            // Physical stone base obstacle carved on NavMesh
            GameObject obstacleCore = new GameObject("StoneObstacleCore");
            obstacleCore.transform.SetParent(root.transform, false);
            obstacleCore.layer = _layerObstacle;
            BoxCollider coreCol = obstacleCore.AddComponent<BoxCollider>();
            coreCol.center = new Vector3(0f, 1.0f, 0f);
            coreCol.size = new Vector3(1.05f, 2.0f, 0.72f);
            NavMeshModifier mod = obstacleCore.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;

            // Real LowPolyNature RuinedWallSlab monolith + CampfireStone base (ZERO greybox cubes or cyan cross!)
            GameObject monolithRoot = new GameObject("MonolithVisual");
            monolithRoot.transform.SetParent(root.transform, false);

            GameObject slabPrefab = ctx.LowPoly.Slabs.Count > 0 ? ctx.LowPoly.Slabs[0] : null;
            if (slabPrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(slabPrefab);
                inst.name = "RunestoneSlab";
                inst.transform.SetParent(monolithRoot.transform, false);
                inst.transform.localPosition = new Vector3(0f, 1.15f, 0f);
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                inst.transform.localScale = new Vector3(0.85f, 0.85f, 1.15f);
                StripColliders(inst);
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cube, "SteleShaft", monolithRoot.transform, new Vector3(0f, 1.12f, 0f), Vector3.zero, new Vector3(0.76f, 2.05f, 0.34f), ctx.MatRuinStone);
            }

            // Stone base collar from LowPolyNature CampfireStoneA / FlatRock
            GameObject stoneBasePrefab = ctx.LowPoly.CampfireStones.Count > 0
                ? ctx.LowPoly.CampfireStones[0]
                : (ctx.LowPoly.FlatRocks.Count > 0 ? ctx.LowPoly.FlatRocks[0] : null);
            if (stoneBasePrefab != null)
            {
                for (int i = 0; i < 5; i++)
                {
                    float a = (i * 72f + 18f) * Mathf.Deg2Rad;
                    GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(stoneBasePrefab);
                    st.name = $"BaseStone_{i}";
                    st.transform.SetParent(monolithRoot.transform, false);
                    st.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.56f, 0.02f, Mathf.Sin(a) * 0.44f);
                    st.transform.localRotation = Quaternion.Euler(0f, i * 72f, 0f);
                    st.transform.localScale = Vector3.one * 0.68f;
                    StripColliders(st);
                }
            }

            // Subtle carved vertical Orhun rune inlay + bronze tamga diamond (no giant neon cyan cross!)
            GameObject pulseVisual = new GameObject("PulseVisual");
            pulseVisual.transform.SetParent(root.transform, false);
            pulseVisual.transform.localPosition = new Vector3(0f, 1.24f, 0f);

            GameObject runeStrip = CreateNoColPrimitive(PrimitiveType.Cube, "EngravedRuneStrip", pulseVisual.transform, new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(0.08f, 0.72f, 0.30f), ctx.MatRuneEngraved);
            CreateNoColPrimitive(PrimitiveType.Cube, "TamgaDiamond", pulseVisual.transform, new Vector3(0f, 0.46f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.16f, 0.16f, 0.31f), ctx.MatSwordGold);

            GameObject lightGo = new GameObject("RuneGlowLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.60f, -0.45f);
            Light glowLight = lightGo.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.31f, 0.66f, 0.63f);
            glowLight.range = 6.0f;
            glowLight.intensity = 1.15f;
            glowLight.shadows = LightShadows.None;

            LoreSign loreSign = root.AddComponent<LoreSign>();
            SerializedObject so = new SerializedObject(loreSign);
            SetObjProp(so, "data", ctx.Lore01);
            SetObjProp(so, "runeGlowLight", glowLight);
            SetObjProp(so, "pulseVisual", pulseVisual.transform);
            SetObjProp(so, "runeRenderer", runeStrip.GetComponent<Renderer>());
            SetFloatProp(so, "bobAmplitude", 0.02f);
            SetFloatProp(so, "glowMinIntensity", 0.85f);
            SetFloatProp(so, "glowMaxIntensity", 1.35f);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursive(root, _layerInteractable);
            obstacleCore.layer = _layerObstacle;
            return SaveAndDestroyPrefab(root, LoreSignPrefabPath);
        }

        private static GameObject BuildLootPickupPrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("LootPickup");
            root.tag = "LootPickup";

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 0.55f, 0f);
            trigger.radius = 1.10f;

            // Sculpted low-poly potion flask (round body + tapered neck + gold collar + cork — NO green cube!)
            GameObject visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);
            visualRoot.transform.localPosition = new Vector3(0f, 0.50f, 0f);

            GameObject flaskBody = CreateNoColPrimitive(PrimitiveType.Sphere, "FlaskBody", visualRoot.transform, new Vector3(0f, -0.06f, 0f), Vector3.zero, new Vector3(0.42f, 0.44f, 0.42f), ctx.MatLootFlask);
            CreateNoColPrimitive(PrimitiveType.Cylinder, "FlaskNeck", visualRoot.transform, new Vector3(0f, 0.20f, 0f), Vector3.zero, new Vector3(0.16f, 0.14f, 0.16f), ctx.MatLootFlask);
            CreateNoColPrimitive(PrimitiveType.Cylinder, "FlaskGoldRim", visualRoot.transform, new Vector3(0f, 0.14f, 0f), Vector3.zero, new Vector3(0.22f, 0.03f, 0.22f), ctx.MatSwordGold);
            CreateNoColPrimitive(PrimitiveType.Cylinder, "FlaskCork", visualRoot.transform, new Vector3(0f, 0.34f, 0f), Vector3.zero, new Vector3(0.13f, 0.07f, 0.13f), ctx.MatFlaskCork);

            GameObject lightGo = new GameObject("LootLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            Light lootLight = lightGo.AddComponent<Light>();
            lootLight.type = LightType.Point;
            lootLight.color = new Color(0.24f, 0.90f, 0.50f);
            lootLight.range = 4.2f;
            lootLight.intensity = 1.45f;
            lootLight.shadows = LightShadows.None;

            LootPickup pickup = root.AddComponent<LootPickup>();
            SerializedObject so = new SerializedObject(pickup);
            SetObjProp(so, "item", ctx.ItemPotion);
            SetObjProp(so, "visualRoot", visualRoot.transform);
            SetObjProp(so, "glowRenderer", flaskBody.GetComponent<Renderer>());
            SetObjProp(so, "pointLight", lootLight);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetShadowModeRecursive(visualRoot, ShadowCastingMode.Off, receiveShadows: false);
            SetLayerRecursive(root, _layerInteractable);
            return SaveAndDestroyPrefab(root, LootPickupPrefabPath);
        }

        private static GameObject BuildRuinAltarPrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("RuinAltar");
            root.tag = "Interactable";

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.2f, 0f);
            trigger.radius = 3.8f;

            // Physical center pedestal carved on NavMesh
            GameObject core = new GameObject("AltarObstacleCore");
            core.transform.SetParent(root.transform, false);
            core.layer = _layerObstacle;
            BoxCollider coreCol = core.AddComponent<BoxCollider>();
            coreCol.center = new Vector3(0f, 1.0f, 0f);
            coreCol.size = new Vector3(2.2f, 2.0f, 2.2f);
            NavMeshModifier mod = core.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;

            // Real LowPolyNature Sanctuary Arc + Slab Altar + CampfireStone Ring (ZERO greybox cylinders/beams!)
            GameObject archPrefab = ctx.LowPoly.RuinedWallsRounded.Count > 0 ? ctx.LowPoly.RuinedWallsRounded[0] : null;
            if (archPrefab != null)
            {
                GameObject backArcL = (GameObject)PrefabUtility.InstantiatePrefab(archPrefab);
                backArcL.name = "SanctuaryWallL";
                backArcL.transform.SetParent(root.transform, false);
                backArcL.transform.localPosition = new Vector3(-2.3f, 0f, 1.8f);
                backArcL.transform.localRotation = Quaternion.Euler(0f, -30f, 0f);
                backArcL.transform.localScale = Vector3.one * 0.95f;
                StripColliders(backArcL);

                GameObject backArcR = (GameObject)PrefabUtility.InstantiatePrefab(archPrefab);
                backArcR.name = "SanctuaryWallR";
                backArcR.transform.SetParent(root.transform, false);
                backArcR.transform.localPosition = new Vector3(2.3f, 0f, 1.8f);
                backArcR.transform.localRotation = Quaternion.Euler(0f, 30f, 0f);
                backArcR.transform.localScale = Vector3.one * 0.95f;
                StripColliders(backArcR);
            }

            // Central Slab Pedestal
            GameObject slabPrefab = ctx.LowPoly.Slabs.Count > 0 ? ctx.LowPoly.Slabs[0] : null;
            if (slabPrefab != null)
            {
                GameObject table = (GameObject)PrefabUtility.InstantiatePrefab(slabPrefab);
                table.name = "AltarTableSlab";
                table.transform.SetParent(root.transform, false);
                table.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                table.transform.localRotation = Quaternion.identity;
                table.transform.localScale = new Vector3(1.1f, 0.9f, 1.1f);
                StripColliders(table);

                GameObject baseSlab = (GameObject)PrefabUtility.InstantiatePrefab(slabPrefab);
                baseSlab.name = "AltarBaseSlab";
                baseSlab.transform.SetParent(root.transform, false);
                baseSlab.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                baseSlab.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                baseSlab.transform.localScale = new Vector3(1.45f, 0.75f, 1.45f);
                StripColliders(baseSlab);
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cube, "AltarPedestal", root.transform, new Vector3(0f, 0.65f, 0f), Vector3.zero, new Vector3(1.9f, 1.1f, 1.6f), ctx.MatRuinStone);
            }

            // Ceremonial CampfireStone Ring
            GameObject stonePrefab = ctx.LowPoly.CampfireStones.Count > 0 ? ctx.LowPoly.CampfireStones[0] : null;
            if (stonePrefab != null)
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = (i / 8f) * Mathf.PI * 2f;
                    GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab);
                    st.name = $"AltarRingStone_{i}";
                    st.transform.SetParent(root.transform, false);
                    st.transform.localPosition = new Vector3(Mathf.Cos(a) * 2.55f, 0.02f, Mathf.Sin(a) * 2.55f);
                    st.transform.localRotation = Quaternion.Euler(0f, i * 45f, 0f);
                    st.transform.localScale = Vector3.one * 0.90f;
                    StripColliders(st);
                }
            }

            // Sculpted Golden Lantern / Runic Brazier Centerpiece
            CreateNoColPrimitive(PrimitiveType.Cylinder, "LanternBase", root.transform, new Vector3(0f, 1.24f, 0f), Vector3.zero, new Vector3(0.75f, 0.12f, 0.75f), ctx.MatRockDark);
            GameObject runeCore = CreateNoColPrimitive(PrimitiveType.Sphere, "AltarLanternOrb", root.transform, new Vector3(0f, 1.66f, 0f), Vector3.zero, new Vector3(0.54f, 0.66f, 0.54f), ctx.MatAltarRune);
            SetShadowModeRecursive(runeCore, ShadowCastingMode.Off, receiveShadows: false);
            CreateNoColPrimitive(PrimitiveType.Cylinder, "LanternCrown", root.transform, new Vector3(0f, 2.02f, 0f), Vector3.zero, new Vector3(0.58f, 0.06f, 0.58f), ctx.MatSwordGold);

            // Warm Beacon PointLight
            GameObject lightGo = new GameObject("AltarGlowLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.4f, -0.4f);
            Light altarLight = lightGo.AddComponent<Light>();
            altarLight.type = LightType.Point;
            altarLight.color = new Color(0.32f, 0.58f, 0.74f);
            altarLight.range = 16.0f;
            altarLight.intensity = 1.6f;
            altarLight.shadows = LightShadows.None;

            // ActiveParticlesRoot — Soft glowing circular golden motes (kills giant untextured yellow squares!)
            GameObject activeRoot = new GameObject("ActiveParticlesRoot");
            activeRoot.transform.SetParent(root.transform, false);
            activeRoot.transform.localPosition = new Vector3(0f, 1.35f, 0f);

            ParticleSystem ps = activeRoot.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            // Strictly Bloom-safe (Guardrail #3: RGB <= 0.65, alpha <= 0.45)
            main.startColor = new Color(0.64f, 0.50f, 0.20f, 0.44f);
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 18f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.45f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystemRenderer psr = activeRoot.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = ctx.MatSoftParticle;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            activeRoot.SetActive(false);

            RuinAltar altar = root.AddComponent<RuinAltar>();
            SerializedObject so = new SerializedObject(altar);
            SetObjProp(so, "altarGlowLight", altarLight);
            SetObjProp(so, "runeRenderer", runeCore.GetComponent<Renderer>());
            SetObjProp(so, "activeParticlesRoot", activeRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursive(root, _layerInteractable);
            core.layer = _layerObstacle;
            return SaveAndDestroyPrefab(root, RuinAltarPrefabPath);
        }

        private static GameObject BuildCampfireShrinePrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("CampfireShrine");
            root.tag = "Interactable";

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.0f, 0f);
            trigger.radius = 2.85f;

            GameObject core = new GameObject("HearthObstacleCore");
            core.transform.SetParent(root.transform, false);
            core.layer = _layerObstacle;
            CapsuleCollider cc = core.AddComponent<CapsuleCollider>();
            cc.radius = 0.82f;
            cc.height = 1.2f;
            cc.center = new Vector3(0f, 0.6f, 0f);
            NavMeshModifier mod = core.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;

            GameObject firePrefab = ctx.LowPoly.Campfires.Count > 0 ? ctx.LowPoly.Campfires[0] : null;
            if (firePrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(firePrefab);
                inst.name = "CampfireMesh";
                inst.transform.SetParent(root.transform, false);
                inst.transform.localScale = Vector3.one * 1.15f;
                StripColliders(inst);
            }
            else
            {
                GameObject fallbackFlame = CreateNoColPrimitive(PrimitiveType.Cube, "FlameCore", root.transform, new Vector3(0f, 0.40f, 0f), new Vector3(25f, 45f, 18f), new Vector3(0.42f, 0.56f, 0.42f), ctx.MatCampfireEmber);
                SetShadowModeRecursive(fallbackFlame, ShadowCastingMode.Off, receiveShadows: false);
            }

            // Stone hearth ring
            GameObject stonePrefab = ctx.LowPoly.CampfireStones.Count > 0 ? ctx.LowPoly.CampfireStones[0] : null;
            if (stonePrefab != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    float a = (i / 6f) * Mathf.PI * 2f;
                    GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab);
                    st.name = $"HearthStone_{i}";
                    st.transform.SetParent(root.transform, false);
                    st.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.15f, 0.02f, Mathf.Sin(a) * 1.15f);
                    st.transform.localRotation = Quaternion.Euler(0f, i * 60f, 0f);
                    st.transform.localScale = Vector3.one * 0.72f;
                    StripColliders(st);
                }
            }

            // Continuous warm hearth embers
            AttachFireParticles(root.transform, ctx.MatSoftParticle, heightOffset: 0.35f, radius: 0.42f, rate: 14f, sizeMin: 0.12f, sizeMax: 0.24f);

            // One-shot warm emerald-gold heal burst played on Interact() (Guardrail #3 Bloom-safe RGB <= 0.65, alpha <= 0.45)
            ParticleSystem healBurst = CreateOneShotBurstParticles(root.transform, "HealBurstParticles", ctx.MatSoftParticle,
                new Color(0.30f, 0.64f, 0.42f, 0.44f), radius: 1.0f, burstCount: 28);

            GameObject lightGo = new GameObject("HearthLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.50f, 0f);
            Light hearthLight = lightGo.AddComponent<Light>();
            hearthLight.type = LightType.Point;
            hearthLight.color = new Color(1.0f, 0.62f, 0.26f);
            hearthLight.range = 14.5f;
            hearthLight.intensity = 3.0f;
            hearthLight.shadows = LightShadows.None;

            CampfireShrine shrine = root.AddComponent<CampfireShrine>();
            SerializedObject so = new SerializedObject(shrine);
            SetObjProp(so, "campfireLight", hearthLight);
            SetObjProp(so, "healParticles", healBurst);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursive(root, _layerInteractable);
            core.layer = _layerObstacle;
            return SaveAndDestroyPrefab(root, CampfireShrinePrefabPath);
        }

        private static GameObject BuildKutBlessingShrinePrefab(BuildContext ctx)
        {
            GameObject root = new GameObject("KutBlessingShrine");
            root.tag = "Interactable";

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.1f, 0f);
            trigger.radius = 2.85f;

            GameObject core = new GameObject("KutObstacleCore");
            core.transform.SetParent(root.transform, false);
            core.layer = _layerObstacle;
            BoxCollider bc = core.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 1.0f, 0f);
            bc.size = new Vector3(1.25f, 2.0f, 0.95f);
            NavMeshModifier mod = core.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;

            GameObject slabPrefab = ctx.LowPoly.Slabs.Count > 0 ? ctx.LowPoly.Slabs[0] : null;
            if (slabPrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(slabPrefab);
                inst.name = "KutAnvilSlab";
                inst.transform.SetParent(root.transform, false);
                inst.transform.localPosition = new Vector3(0f, 1.18f, 0f);
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                inst.transform.localScale = new Vector3(0.95f, 0.95f, 1.20f);
                StripColliders(inst);
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cube, "KutMonolith", root.transform, new Vector3(0f, 1.1f, 0f), Vector3.zero, new Vector3(0.90f, 2.1f, 0.42f), ctx.MatRuinStone);
            }

            GameObject stonePrefab = ctx.LowPoly.CampfireStones.Count > 0 ? ctx.LowPoly.CampfireStones[0] : null;
            if (stonePrefab != null)
            {
                for (int i = 0; i < 5; i++)
                {
                    float a = (i / 5f) * Mathf.PI * 2f;
                    GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab);
                    st.name = $"KutBaseStone_{i}";
                    st.transform.SetParent(root.transform, false);
                    st.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.72f, 0.02f, Mathf.Sin(a) * 0.56f);
                    st.transform.localRotation = Quaternion.Euler(0f, i * 72f, 0f);
                    st.transform.localScale = Vector3.one * 0.76f;
                    StripColliders(st);
                }
            }

            // Golden Bozkurt Kut seal & rune inlay
            GameObject runeBlade = CreateNoColPrimitive(PrimitiveType.Cube, "KutRuneInlay", root.transform, new Vector3(0f, 1.24f, 0f), Vector3.zero, new Vector3(0.10f, 0.88f, 0.34f), ctx.MatAltarRune);
            CreateNoColPrimitive(PrimitiveType.Cube, "KutCrownDiamond", root.transform, new Vector3(0f, 1.80f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.24f, 0.24f, 0.35f), ctx.MatSwordGold);

            // Subtle ambient golden motes + one-shot blessing burst (Guardrail #3 Bloom-safe RGB <= 0.65, alpha <= 0.45)
            AttachFireParticles(root.transform, ctx.MatSoftParticle, heightOffset: 0.9f, radius: 0.55f, rate: 8f, sizeMin: 0.10f, sizeMax: 0.20f,
                overrideColor: new Color(0.62f, 0.50f, 0.20f, 0.42f));
            ParticleSystem blessBurst = CreateOneShotBurstParticles(root.transform, "BlessingBurstParticles", ctx.MatSoftParticle,
                new Color(0.64f, 0.52f, 0.22f, 0.44f), radius: 0.85f, burstCount: 32);

            GameObject lightGo = new GameObject("KutShrineLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.75f, -0.45f);
            Light kutLight = lightGo.AddComponent<Light>();
            kutLight.type = LightType.Point;
            kutLight.color = new Color(0.95f, 0.74f, 0.26f);
            kutLight.range = 9.0f;
            kutLight.intensity = 2.2f;
            kutLight.shadows = LightShadows.None;

            KutBlessingShrine shrine = root.AddComponent<KutBlessingShrine>();
            SerializedObject so = new SerializedObject(shrine);
            SetFloatProp(so, "damageMultiplier", 1.35f);
            SetObjProp(so, "shrineGlowLight", kutLight);
            SetObjProp(so, "runeRenderer", runeBlade.GetComponent<Renderer>());
            SetObjProp(so, "blessingParticles", blessBurst);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursive(root, _layerInteractable);
            core.layer = _layerObstacle;
            return SaveAndDestroyPrefab(root, KutShrinePrefabPath);
        }

        private static SpriteRenderer CreateCustomSpriteRig(Transform visualRoot, Material safeSpriteMat)
        {
            GameObject spriteGo = new GameObject("CustomSpriteRig");
            spriteGo.transform.SetParent(visualRoot, false);
            spriteGo.transform.localPosition = Vector3.zero; // Pivot already grounded at boots!
            spriteGo.transform.localRotation = Quaternion.identity;
            spriteGo.transform.localScale = Vector3.one;

            SpriteRenderer sr = spriteGo.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = safeSpriteMat;
            sr.sortingOrder = 2;

            BillboardHelper bb = spriteGo.AddComponent<BillboardHelper>();
            bb.lockYAxisOnly = true;

            spriteGo.SetActive(false);
            return sr;
        }

        private static void CreateGroundShadowDisc(Transform parent, Material shadowMat, float diameter)
        {
            GameObject disc = CreateNoColPrimitive(
                PrimitiveType.Cylinder,
                "GroundShadowDisc",
                parent,
                new Vector3(0f, 0.035f, 0f), // Cleanly above y=0.02f dirt tiles
                Vector3.zero,
                new Vector3(diameter, 0.005f, diameter),
                shadowMat);
            Renderer r = disc.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private static GameObject SaveAndDestroyPrefab(GameObject root, string prefabPath)
        {
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            if (saved == null)
            {
                throw new InvalidOperationException($"[IssizOrmanSceneBuilder] Failed to save prefab at '{prefabPath}'.");
            }
            return saved;
        }

        // =====================================================================
        // Step 4: Tactical 140m Forest Scene + Sightline Buffer + NavMesh
        // =====================================================================
        private static void BuildForestPathScene(BuildContext ctx)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.Random rng = new System.Random(1071);

            // 1. Bright Readable Moonlit Lighting, Soft Blue-Teal Fog & URP Post-Processing
            BuildLightingAndAtmosphere();

            // 2. Environment Hierarchy
            GameObject envRoot = new GameObject("Environment");
            GameObject walkableRoot = new GameObject("WalkableRoot");
            walkableRoot.transform.SetParent(envRoot.transform, false);

            GameObject propsRoot = new GameObject("ForestProps");
            propsRoot.transform.SetParent(envRoot.transform, false);

            GameObject tacticalRoot = new GameObject("TacticalCoverAndLinks");
            tacticalRoot.transform.SetParent(envRoot.transform, false);

            GameObject lightingPropsRoot = new GameObject("TorchesAndCampfires");
            lightingPropsRoot.transform.SetParent(envRoot.transform, false);

            // Zero z-fighting 4x4 grid ground & dirt path + ash-stone arena & sanctuary paving
            BuildZeroZFightingTiledGround(ctx, walkableRoot.transform, rng);
            BuildArenaStonePaving(ctx, walkableRoot.transform);

            // Sightline-safe rescaled forest (0.26-0.42x trees, NO tall trees in South sightline!)
            BuildForestBoundariesAndProps(ctx, propsRoot.transform, rng);

            // Roadside Ruins + Kadim Kurgan Side Pocket + Tactical Cover Islands + 3 NavMeshLinks + Atmosphere Landmarks + Ambient FX
            BuildRoadsideRuinsArchitecture(ctx, propsRoot.transform, lightingPropsRoot.transform, rng);
            BuildKurganSidePocket(ctx, propsRoot.transform, lightingPropsRoot.transform, rng);
            BuildTacticalCoverAndNavMeshLinks(ctx, tacticalRoot.transform, rng);
            BuildPathTorchesAndCampfires(ctx, lightingPropsRoot.transform, rng);
            BuildAtmosphereLandmarks(ctx, propsRoot.transform, lightingPropsRoot.transform, rng);
            BuildAmbientForestParticles(ctx, envRoot.transform);

            // 3. Gameplay Entities (5 Beats)
            GameObject gameplayRoot = new GameObject("Gameplay");

            // Beat 0: Player Spawn (framed cleanly on right third in Main Menu diorama alongside StartCampfire!)
            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(ctx.PlayerPrefab);
            player.name = "Player";
            player.transform.SetParent(gameplayRoot.transform, false);
            player.transform.position = new Vector3(0f, 0.05f, 4f);
            player.transform.rotation = Quaternion.identity;

            // Single Meaningful Opening Lore Stone (Bengü Taş) + 2 Rewarding Shrines (Campfire Heal + Kut Blessing)
            GameObject loreRoot = new GameObject("LoreAndShrines");
            loreRoot.transform.SetParent(gameplayRoot.transform, false);

            Vector3 ruinsCenter = GetRuinsCenter();
            SpawnLoreSign(ctx, loreRoot.transform, "LoreSign_01_Uyanis", new Vector3(GetPathCenterX(16f) + 2.8f, 0f, 16f), 205f, ctx.Lore01);

            // Campfire Heal Shrine at Beat 3 Crossroads (z = 62) — one-time full heal before ruins/pass!
            GameObject campfireShrine = (GameObject)PrefabUtility.InstantiatePrefab(ctx.CampfireShrinePrefab);
            campfireShrine.name = "CampfireShrine_Crossroads";
            campfireShrine.transform.SetParent(loreRoot.transform, false);
            campfireShrine.transform.position = new Vector3(GetPathCenterX(62f) + 2.6f, 0f, 62f);

            // Ancient Kut Blessing Shrine inside Roadside Ruins — grants permanent +35% sword damage!
            GameObject kutShrine = (GameObject)PrefabUtility.InstantiatePrefab(ctx.KutShrinePrefab);
            kutShrine.name = "KutBlessingShrine_Ruins";
            kutShrine.transform.SetParent(loreRoot.transform, false);
            kutShrine.transform.position = ruinsCenter + new Vector3(1.6f, 0f, 1.4f);
            kutShrine.transform.rotation = Quaternion.Euler(0f, 215f, 0f);

            // Beat 3: Traps along pass (z = 68..90)
            GameObject trapsRoot = new GameObject("PathTraps");
            trapsRoot.transform.SetParent(gameplayRoot.transform, false);
            SpawnTrap(ctx, trapsRoot.transform, "PathTrap_01", new Vector3(GetPathCenterX(68f) - 0.8f, 0f, 68f));
            SpawnTrap(ctx, trapsRoot.transform, "PathTrap_02", new Vector3(GetPathCenterX(77f) + 1.0f, 0f, 77f));
            SpawnTrap(ctx, trapsRoot.transform, "PathTrap_03", new Vector3(GetPathCenterX(90f) - 0.5f, 0f, 90f));

            // 2 Destructible Wooden Barricades (dynamic NavMeshObstacle carving — clean clearance from stone walls!)
            GameObject barricadesRoot = new GameObject("DestructibleBarricades");
            barricadesRoot.transform.SetParent(gameplayRoot.transform, false);

            // Barricade #1: Guards western Hunter's Supply Nook around z=60 (contains bonus potion!)
            Vector3 nookCenter = GetBonusNookCenter();
            SpawnBarricade(ctx, barricadesRoot.transform, "Barricade_BonusNook",
                new Vector3((GetPathCenterX(60f) + nookCenter.x) * 0.5f + 0.8f, 0f, 60f), 90f);

            // Barricade #2: Cleanly placed inside northern shortcut gap out of Roadside Ruins (zero stone-wall clipping!)
            SpawnBarricade(ctx, barricadesRoot.transform, "Barricade_RuinsShortcut",
                ruinsCenter + new Vector3(-3.0f, 0f, 6.2f), 12f);

            // World Loot Pickups (2 in Roadside Ruins + 1 in Bonus Nook + 3 Jackal Fangs & 1 Potion in Kadim Kurgan Side Pocket)
            GameObject lootRoot = new GameObject("WorldLoot");
            lootRoot.transform.SetParent(gameplayRoot.transform, false);
            SpawnLoot(ctx, lootRoot.transform, "Loot_NookBonusPotion", nookCenter + new Vector3(-1.0f, 0f, 0.2f), ctx.ItemPotion);
            SpawnLoot(ctx, lootRoot.transform, "Loot_RuinsPotion_01", ruinsCenter + new Vector3(-1.6f, 0f, 1.8f), ctx.ItemPotion);
            SpawnLoot(ctx, lootRoot.transform, "Loot_RuinsPotion_02", ruinsCenter + new Vector3(1.2f, 0f, -2.0f), ctx.ItemPotion);

            Vector3 kurganCenter = GetKurganPocketCenter();
            SpawnLoot(ctx, lootRoot.transform, "Loot_KurganFang_01", kurganCenter + new Vector3(-2.8f, 0f, 2.2f), ctx.ItemFang);
            SpawnLoot(ctx, lootRoot.transform, "Loot_KurganFang_02", kurganCenter + new Vector3(-3.2f, 0f, 0.0f), ctx.ItemFang);
            SpawnLoot(ctx, lootRoot.transform, "Loot_KurganFang_03", kurganCenter + new Vector3(-2.4f, 0f, -2.0f), ctx.ItemFang);
            SpawnLoot(ctx, lootRoot.transform, "Loot_KurganPotion", kurganCenter + new Vector3(-0.6f, 0f, 2.8f), ctx.ItemPotion);

            // Beat 4: Ancient Ruin Altar (placed cleanly on north edge of clearing)
            GameObject altar = (GameObject)PrefabUtility.InstantiatePrefab(ctx.RuinAltarPrefab);
            altar.name = "RuinAltar";
            altar.transform.SetParent(gameplayRoot.transform, false);
            altar.transform.position = new Vector3(0f, 0f, 136.5f);

            // Enemies + Obstacle-Clear 3-Point Patrol Waypoints (12 placed + 2 Boss Phase-2 Summons = 14 Total!)
            GameObject enemiesRoot = new GameObject("Enemies");
            enemiesRoot.transform.SetParent(gameplayRoot.transform, false);

            // Beat 1/2 Entry Scouts (2 Jackals, z = 27-36)
            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_01_EntryScoutL",
                new Vector3(GetPathCenterX(28f) - 1.6f, 0f, 28f),
                new[]
                {
                    new Vector3(GetPathCenterX(25f) - 1.5f, 0f, 25f),
                    new Vector3(GetPathCenterX(30f) + 1.4f, 0f, 30f),
                    new Vector3(GetPathCenterX(33f) - 1.2f, 0f, 33f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_02_EntryScoutR",
                new Vector3(GetPathCenterX(35f) + 1.5f, 0f, 35f),
                new[]
                {
                    new Vector3(GetPathCenterX(32f) + 1.4f, 0f, 32f),
                    new Vector3(GetPathCenterX(37f) - 1.4f, 0f, 37f),
                    new Vector3(GetPathCenterX(34f) + 1.6f, 0f, 34f)
                });

            // Beat 2 Central Ambush Clearing (3 Jackals, z = 42-53)
            float bendX = GetPathCenterX(45f);
            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_03_AmbushLeft",
                new Vector3(bendX - 4.0f, 0f, 43.5f),
                new[]
                {
                    new Vector3(bendX - 4.4f, 0f, 40.5f),
                    new Vector3(bendX - 3.2f, 0f, 47.2f),
                    new Vector3(bendX - 0.8f, 0f, 49.0f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_04_AmbushRight",
                new Vector3(bendX + 3.6f, 0f, 48.0f),
                new[]
                {
                    new Vector3(bendX + 4.0f, 0f, 45.8f),
                    new Vector3(bendX + 2.0f, 0f, 51.8f),
                    new Vector3(bendX - 1.2f, 0f, 50.5f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_05_AmbushNorth",
                new Vector3(GetPathCenterX(54f) + 0.6f, 0f, 54f),
                new[]
                {
                    new Vector3(bendX + 1.0f, 0f, 50.5f),
                    new Vector3(GetPathCenterX(56f) - 1.6f, 0f, 56f),
                    new Vector3(GetPathCenterX(52f) + 1.8f, 0f, 52f)
                });

            // Beat 3 Ruins & Trap Pass (3 Jackals, z = 74-98)
            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_06_TrapPass",
                new Vector3(GetPathCenterX(74f) - 1.2f, 0f, 74f),
                new[]
                {
                    new Vector3(GetPathCenterX(70f) + 1.2f, 0f, 70f),
                    new Vector3(GetPathCenterX(76f) - 1.4f, 0f, 76f),
                    new Vector3(GetPathCenterX(80f) + 1.0f, 0f, 80f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_07_KutGuard",
                ruinsCenter + new Vector3(-2.6f, 0f, -1.2f),
                new[]
                {
                    ruinsCenter + new Vector3(-3.4f, 0f, -1.8f),
                    ruinsCenter + new Vector3(-1.4f, 0f, 2.2f),
                    ruinsCenter + new Vector3(1.2f, 0f, -1.6f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_08_PassStalker",
                new Vector3(GetPathCenterX(96f) + 1.2f, 0f, 96f),
                new[]
                {
                    new Vector3(GetPathCenterX(92f) + 1.6f, 0f, 92f),
                    new Vector3(GetPathCenterX(98f) - 1.8f, 0f, 98f),
                    new Vector3(GetPathCenterX(104f) + 1.2f, 0f, 104f)
                });

            // Beat 3 West Side Discovery Pocket: Kadim Kurgan Guardians (2 Jackals; waypoints strictly inside Kurgan >= 11.8m from main path)
            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_10_KurganGuardN",
                kurganCenter + new Vector3(-1.6f, 0f, 2.8f),
                new[]
                {
                    kurganCenter + new Vector3(-3.0f, 0f, 1.8f),
                    kurganCenter + new Vector3(0.8f, 0f, 3.2f),
                    kurganCenter + new Vector3(0.8f, 0f, 1.2f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_11_KurganGuardS",
                kurganCenter + new Vector3(-1.8f, 0f, -2.2f),
                new[]
                {
                    kurganCenter + new Vector3(-3.2f, 0f, -1.6f),
                    kurganCenter + new Vector3(0.6f, 0f, -2.8f),
                    kurganCenter + new Vector3(0.4f, 0f, -1.2f)
                });

            // Beat 4 Final Clearing (1 Alpha Boss 260 HP + 1 Helper + 2 Phase-2 Summons!)
            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: true, "AlphaJackal_Boss",
                new Vector3(0f, 0f, 128.5f),
                new[]
                {
                    new Vector3(-3.8f, 0f, 126.5f),
                    new Vector3(3.8f, 0f, 127.0f),
                    new Vector3(0.0f, 0f, 131.5f)
                });

            SpawnJackalWithPatrol(ctx, enemiesRoot.transform, isAlpha: false, "Jackal_09_ClearingHelper",
                new Vector3(5.8f, 0f, 121.5f),
                new[]
                {
                    new Vector3(7.6f, 0f, 121.0f),
                    new Vector3(2.8f, 0f, 129.0f),
                    new Vector3(7.8f, 0f, 129.8f)
                });

            // 4. Official Unity NavMeshSurface Bake & Persistence
            BakeAndPersistNavMesh(walkableRoot);

            // 5. Main Camera (51° CameraFollow3D + CameraOcclusionFader + PixelateToggle)
            PixelateToggle pixelateToggle = BuildMainCamera(player.transform);

            // 6. Core Systems (GameManager, HitStopManager, AudioManager, AmbientHowlEmitter)
            GameManager gameManager = BuildGameSystems(player);

            // 7. EventSystem (persistent InputSystemUIInputModule)
            BuildEventSystem();

            // 8. Complete Responsive uGUI ForestCanvas
            BuildForestCanvas(gameManager, player, pixelateToggle);

            // 9. Save Scene & Register as Scene #0
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, MainScenePath);
            if (!saved)
            {
                throw new InvalidOperationException($"[IssizOrmanSceneBuilder] Failed to save scene '{MainScenePath}'.");
            }

            RegisterSceneInBuildSettings(MainScenePath);
        }

        // =====================================================================
        // Path Math, Walkable Clearances & South Camera Sightline Buffer
        // =====================================================================
        private static float GetPathCenterX(float z)
        {
            if (z <= 8f) return 0f;
            if (z >= 120f) return 0f;

            float t = (z - 8f) / 112f;
            return -9.5f * Mathf.Sin(t * Mathf.PI * 2f) * Mathf.Sin(t * Mathf.PI);
        }

        private static Vector3 GetRuinsCenter()
        {
            return new Vector3(GetPathCenterX(82f) + 10.2f, 0f, 82f);
        }

        private static Vector3 GetBonusNookCenter()
        {
            return new Vector3(GetPathCenterX(60f) - 8.2f, 0f, 60f);
        }

        private static Vector3 GetKurganPocketCenter()
        {
            return new Vector3(-10.0f, 0f, 80.0f);
        }

        /// <summary>
        /// Dynamic Compression &amp; Release half-width profile along the 140m forest trail:
        /// - Beat 0 Exit (z &lt;= 17): 3.60m (7.2m — preserves Main Menu diorama &amp; frames LoreSign_01_Uyanis at z=16, +2.8m)
        /// - Beat 1 Scout Choke (z = 21..35): 2.75m (5.5m tense narrow trail)
        /// - Beat 2 Ambush Transition (z = 40..56): opens into r=9.4m clearing, 3.25m north exit
        /// - Beat 2.5 Crossroads Oasis (z = 59..64): 3.65m (7.3m — full clearance for CampfireShrine_Crossroads at z=62, +2.6m)
        /// - Beat 3 Trapped Pass (z = 67..76): 2.85m (5.7m tense trapped corridor)
        /// - Beat 3 Twin Fork Junction (z = 79..85): 3.25m (6.5m decision vista between West Kurgan &amp; East Kut Ruins)
        /// - Beat 3-&gt;4 Stalker Pass (z = 88..99): 2.85m (5.7m — safe clearance for PathTrap_03 &amp; Jackal_08_PassStalker)
        /// - Beat 4 Mist Threshold Gate (z = 104..114): 2.55m (5.1m claustrophobic choke opening into r=16.5m Boss Arena!)
        /// </summary>
        private static float GetPathHalfWidth(float z)
        {
            if (z <= 17f) return 3.60f;
            if (z < 21f) return Mathf.Lerp(3.60f, 2.75f, Mathf.InverseLerp(17f, 21f, z));
            if (z <= 35f) return 2.75f;
            if (z < 40f) return Mathf.Lerp(2.75f, 3.25f, Mathf.InverseLerp(35f, 40f, z));
            if (z <= 56f) return 3.25f;
            if (z < 59f) return Mathf.Lerp(3.25f, 3.65f, Mathf.InverseLerp(56f, 59f, z));
            if (z <= 64f) return 3.65f;
            if (z < 67f) return Mathf.Lerp(3.65f, 2.85f, Mathf.InverseLerp(64f, 67f, z));
            if (z <= 76f) return 2.85f;
            if (z < 79f) return Mathf.Lerp(2.85f, 3.25f, Mathf.InverseLerp(76f, 79f, z));
            if (z <= 85f) return 3.25f;
            if (z < 88f) return Mathf.Lerp(3.25f, 2.85f, Mathf.InverseLerp(85f, 88f, z));
            if (z <= 99f) return 2.85f;
            if (z < 104f) return Mathf.Lerp(2.85f, 2.55f, Mathf.InverseLerp(99f, 104f, z));
            if (z <= 114f) return 2.55f;
            return 3.25f;
        }

        private static bool IsInsideWalkableZone(float x, float z, float extraMargin)
        {
            // Main S-curved corridor with Compression & Release dynamic width (5.1m-7.3m)
            if (z >= -4f && z <= 138f)
            {
                float pathHalfWidth = GetPathHalfWidth(z) + extraMargin;
                if (Mathf.Abs(x - GetPathCenterX(z)) < pathHalfWidth)
                {
                    return true;
                }
            }

            // Beat 0: Start Campfire Clearing (Main Menu diorama preserved 100%)
            if (Vector2.Distance(new Vector2(x, z), new Vector2(0f, 4f)) < 8.2f + extraMargin)
            {
                return true;
            }

            // Beat 2: Wide Ambush Release Clearing with flanking cover lane (radius 9.4m = 18.8m diameter)
            float bendX = GetPathCenterX(45f);
            if (Vector2.Distance(new Vector2(x, z), new Vector2(bendX, 45.5f)) < 9.4f + extraMargin)
            {
                return true;
            }

            // Hunter's Bonus Supply Nook (west of path at z=60) + spur
            Vector3 nook = GetBonusNookCenter();
            if (Vector2.Distance(new Vector2(x, z), new Vector2(nook.x, nook.z)) < 4.4f + extraMargin)
            {
                return true;
            }
            float pathX60 = GetPathCenterX(60f);
            if (x >= nook.x - 1f && x <= pathX60 + 1f && Mathf.Abs(z - 60f) < 2.6f + extraMargin)
            {
                return true;
            }

            // Beat 3 West Side Discovery Pocket: Kadim Kurgan (Sönmüş Ocak Harabesi) + East entrance spur at z=78
            // Aligns cleanly with Flat4x4 grid cells (cx = -4..+1, cz = 18..21) and auto-protects South camera sightline!
            Vector3 kurgan = GetKurganPocketCenter();
            if (Vector2.Distance(new Vector2(x, z), new Vector2(kurgan.x, kurgan.z)) < 6.6f + extraMargin)
            {
                return true;
            }
            float pathX78 = GetPathCenterX(78f);
            if (x >= kurgan.x - 1f && x <= pathX78 + 1f && Mathf.Abs(z - 78f) < 2.8f + extraMargin)
            {
                return true;
            }

            // Beat 3: Roadside Ruins pocket + west entrance spur + north destructible-barricade shortcut lane!
            Vector3 ruins = GetRuinsCenter();
            if (Vector2.Distance(new Vector2(x, z), new Vector2(ruins.x, ruins.z)) < 7.4f + extraMargin)
            {
                return true;
            }
            float pathX82 = GetPathCenterX(82f);
            if (x >= pathX82 - 1f && x <= ruins.x + 1f && Mathf.Abs(z - 82f) < 3.4f + extraMargin)
            {
                return true;
            }
            // Northern shortcut lane from ruins (ruins.x - 2.4, z=86..94) back to main path at z=94
            float pathX94 = GetPathCenterX(94f);
            if (z >= 84f && z <= 95.5f)
            {
                float shortcutX = Mathf.Lerp(ruins.x - 2.0f, pathX94 + 2.0f, Mathf.InverseLerp(84f, 95f, z));
                if (Mathf.Abs(x - shortcutX) < 2.8f + extraMargin)
                {
                    return true;
                }
            }

            // Beat 4: Grand Torch-Lit Ancient Clearing (radius 16.5m = 33m diameter centered at z=128)
            if (Vector2.Distance(new Vector2(x, z), new Vector2(0f, 128f)) < 16.5f + extraMargin)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns true if a tall tree at (x, z) would sit SOUTH (-Z) of any walkable area
        /// (main path, Beat clearings, Bonus Nook, Kadim Kurgan pocket + entrance spur, Roadside Ruins)
        /// along the 51-degree camera's sightline from (0, 10.5, -9.2) toward +Z.
        /// Inside this zone we place ONLY low-height undergrowth (rocks, ferns, bushes, stumps, logs, mushrooms).
        /// </summary>
        private static bool IsInsideSouthCameraSightline(float x, float z)
        {
            for (float dz = 1.8f; dz <= 10.8f; dz += 1.5f)
            {
                float checkZ = z + dz;
                if (IsInsideWalkableZone(x, checkZ, 0.5f) ||
                    IsInsideWalkableZone(x - 2.2f, checkZ, 0.2f) ||
                    IsInsideWalkableZone(x + 2.2f, checkZ, 0.2f))
                {
                    return true;
                }
            }
            return false;
        }

        // =====================================================================
        // Bright, Readable Moonlit Lighting & Atmospheric Fog
        // =====================================================================
        private static void BuildLightingAndAtmosphere()
        {
            GameObject lightRoot = new GameObject("Lighting");

            // Strong Cool Moonlit Directional Key + Selective Soft Shadows (calibrated Euler 54/-42, shadowStrength 0.44)
            GameObject moonGo = new GameObject("MoonDirectionalLight");
            moonGo.transform.SetParent(lightRoot.transform, false);
            moonGo.transform.rotation = Quaternion.Euler(54f, -42f, 0f);
            Light moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.74f, 0.84f, 0.96f);
            moon.intensity = 1.55f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.44f;

            // Lifted Trilight Ambient Hemisphere (eliminates crushed black shadows!)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.30f, 0.40f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.30f, 0.28f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.18f, 0.16f);

            // Soft Blue-Teal Linear Depth Fog (#1B2934, 24m -> 64m)
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.106f, 0.161f, 0.204f);
            RenderSettings.fogStartDistance = 24f;
            RenderSettings.fogEndDistance = 64f;

            // Global URP Post-Processing Volume
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                GameObject volGo = new GameObject("GlobalVolume");
                volGo.transform.SetParent(lightRoot.transform, false);
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }
        }

        // =====================================================================
        // Zero Z-Fighting 4x4 Grid Tiled Ground (Flat4x4 Dirt & Dark Grass)
        // =====================================================================
        private static void BuildZeroZFightingTiledGround(BuildContext ctx, Transform walkableRoot, System.Random rng)
        {
            // 1. Invisible seamless solid physics/NavMesh collider plane (top flush at y = 0.00f)
            GameObject groundColliderGo = new GameObject("WalkableGroundCollider");
            groundColliderGo.transform.SetParent(walkableRoot, false);
            groundColliderGo.transform.position = new Vector3(0f, -0.5f, 70f);
            groundColliderGo.layer = _layerGround;
            BoxCollider groundCol = groundColliderGo.AddComponent<BoxCollider>();
            groundCol.size = new Vector3(110f, 1.0f, 200f);

            // Outer horizon backdrop floor safely below tiled meshes (y = -0.14f, ZERO z-fighting, Cast Off / Receive On!)
            GameObject outerFloor = CreateNoColPrimitive(
                PrimitiveType.Cube,
                "OuterBackdropFloor",
                walkableRoot,
                new Vector3(0f, -0.64f, 70f),
                Vector3.zero,
                new Vector3(180f, 1.0f, 260f),
                ctx.MatForestFloor);
            SetShadowModeRecursive(outerFloor, ShadowCastingMode.Off, receiveShadows: true);

            GameObject tilesRoot = new GameObject("TiledGroundVisuals");
            tilesRoot.transform.SetParent(walkableRoot, false);

            // Use 1 uniform Flat4x4 tile variant + uniform matte URP/Lit dirt & mossy grass materials
            // so sculpted low-poly terrain reads organically with ZERO 4x4 checkerboard contrast jumps!
            GameObject uniformDirtPrefab = ctx.LowPoly.DirtTiles.Count > 0 ? ctx.LowPoly.DirtTiles[0] : null;
            GameObject uniformGrassPrefab = ctx.LowPoly.GrassTiles.Count > 0 ? ctx.LowPoly.GrassTiles[0] : null;

            // LowPolyNature Flat4x4 prefabs span [-4, 0] x [-4, 0] from their corner pivot.
            // Placing each grid cell (cx, cz) at ((cx+1)*4, y, (cz+1)*4) guarantees 0.000m overlap -> ZERO z-fighting!
            for (int cz = -4; cz <= 39; cz++)
            {
                for (int cx = -8; cx <= 8; cx++)
                {
                    float cellCenterX = cx * 4f + 2f;
                    float cellCenterZ = cz * 4f + 2f;
                    float pivotX = (cx + 1) * 4f;
                    float pivotZ = (cz + 1) * 4f;

                    bool isWalkable = IsInsideWalkableZone(cellCenterX, cellCenterZ, extraMargin: 0.15f);

                    if (isWalkable)
                    {
                        if (uniformDirtPrefab != null)
                        {
                            GameObject tile = (GameObject)PrefabUtility.InstantiatePrefab(uniformDirtPrefab);
                            tile.name = $"DirtTile_{cx}_{cz}";
                            tile.transform.SetParent(tilesRoot.transform, false);
                            tile.transform.position = new Vector3(pivotX, 0.02f, pivotZ);
                            tile.transform.rotation = Quaternion.identity;
                            tile.transform.localScale = Vector3.one;
                            StripColliders(tile);
                            ApplyMaterialRecursive(tile, ctx.MatDirtPath);
                            SetShadowModeRecursive(tile, ShadowCastingMode.Off, receiveShadows: true);
                            ctx.LowPoly.PlacedInstanceCount++;
                        }
                        else
                        {
                            GameObject quad = CreateNoColPrimitive(PrimitiveType.Cube, $"DirtQuad_{cx}_{cz}", tilesRoot.transform,
                                new Vector3(cellCenterX, 0.01f, cellCenterZ), Vector3.zero, new Vector3(4.0f, 0.02f, 4.0f), ctx.MatDirtPath);
                            SetShadowModeRecursive(quad, ShadowCastingMode.Off, receiveShadows: true);
                        }
                    }
                    else
                    {
                        if (uniformGrassPrefab != null)
                        {
                            GameObject tile = (GameObject)PrefabUtility.InstantiatePrefab(uniformGrassPrefab);
                            tile.name = $"GrassTile_{cx}_{cz}";
                            tile.transform.SetParent(tilesRoot.transform, false);
                            tile.transform.position = new Vector3(pivotX, 0.0f, pivotZ);
                            tile.transform.rotation = Quaternion.identity;
                            tile.transform.localScale = Vector3.one;
                            StripColliders(tile);
                            ApplyMaterialRecursive(tile, ctx.MatForestFloor);
                            SetShadowModeRecursive(tile, ShadowCastingMode.Off, receiveShadows: true);
                            ctx.LowPoly.PlacedInstanceCount++;
                        }
                        else
                        {
                            GameObject quad = CreateNoColPrimitive(PrimitiveType.Cube, $"GrassQuad_{cx}_{cz}", tilesRoot.transform,
                                new Vector3(cellCenterX, -0.005f, cellCenterZ), Vector3.zero, new Vector3(4.0f, 0.01f, 4.0f), ctx.MatForestFloor);
                            SetShadowModeRecursive(quad, ShadowCastingMode.Off, receiveShadows: true);
                        }
                    }

                    // Dress organic path border transitions with low stones, ferns & grass clumps!
                    if (!isWalkable && IsInsideWalkableZone(cellCenterX, cellCenterZ, extraMargin: 2.3f))
                    {
                        SpawnBorderDetail(ctx, tilesRoot.transform, new Vector3(cellCenterX, 0f, cellCenterZ), rng);
                    }
                }
            }
        }

        /// <summary>
        /// Breaks every 90-degree dirt-to-grass border seam with dense asymmetric 3-scale LowPolyNature clusters
        /// (medium stone/bush + ferns + grass/mushroom tufts) so terrain feels natural and hand-dressed.
        /// </summary>
        private static void SpawnBorderDetail(BuildContext ctx, Transform parent, Vector3 cellCenter, System.Random rng)
        {
            // 1. Medium anchor prop (flat rock / small rock / bush) slightly straddling the 90-degree edge
            Vector3 anchorPos = cellCenter + new Vector3(((float)rng.NextDouble() - 0.5f) * 2.8f, 0f, ((float)rng.NextDouble() - 0.5f) * 2.8f);
            float anchorYaw = (float)rng.NextDouble() * 360f;
            double anchorRoll = rng.NextDouble();

            GameObject anchorPrefab = null;
            float anchorScale = 0.72f + (float)rng.NextDouble() * 0.42f;
            if (anchorRoll < 0.40 && ctx.LowPoly.FlatRocks.Count > 0)
            {
                anchorPrefab = ctx.LowPoly.Pick(ctx.LowPoly.FlatRocks, rng);
            }
            else if (anchorRoll < 0.72 && ctx.LowPoly.Bushes.Count > 0)
            {
                anchorPrefab = ctx.LowPoly.Pick(ctx.LowPoly.Bushes, rng);
                anchorScale = 0.52f + (float)rng.NextDouble() * 0.32f;
            }
            else if (ctx.LowPoly.Rocks.Count > 0)
            {
                anchorPrefab = ctx.LowPoly.Pick(ctx.LowPoly.Rocks, rng);
                anchorScale = 0.42f + (float)rng.NextDouble() * 0.28f;
            }

            if (anchorPrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(anchorPrefab);
                inst.transform.SetParent(parent, false);
                inst.transform.position = anchorPos;
                inst.transform.rotation = Quaternion.Euler(0f, anchorYaw, 0f);
                inst.transform.localScale = Vector3.one * anchorScale;
                StripColliders(inst);
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                ctx.LowPoly.PlacedInstanceCount++;
            }

            // 2. Two medium-small ferns / grass lumps tucked around the anchor
            for (int k = 0; k < 2; k++)
            {
                Vector3 subPos = anchorPos + new Vector3(((float)rng.NextDouble() - 0.5f) * 2.4f, 0f, ((float)rng.NextDouble() - 0.5f) * 2.4f);
                GameObject floraPrefab = (k == 0 && ctx.LowPoly.Ferns.Count > 0)
                    ? ctx.LowPoly.Pick(ctx.LowPoly.Ferns, rng)
                    : ctx.LowPoly.Pick(ctx.LowPoly.Grass, rng);
                if (floraPrefab != null)
                {
                    GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(floraPrefab);
                    inst.transform.SetParent(parent, false);
                    inst.transform.position = subPos;
                    inst.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    inst.transform.localScale = Vector3.one * (0.85f + (float)rng.NextDouble() * 0.40f);
                    StripColliders(inst);
                    SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: false);
                    ctx.LowPoly.PlacedInstanceCount++;
                }
            }

            // 3. Occasional forest mushroom accent for color richness
            if (rng.NextDouble() < 0.28 && ctx.LowPoly.Mushrooms.Count > 0)
            {
                GameObject mush = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Mushrooms, rng));
                mush.transform.SetParent(parent, false);
                mush.transform.position = anchorPos + new Vector3(((float)rng.NextDouble() - 0.5f) * 1.6f, 0f, ((float)rng.NextDouble() - 0.5f) * 1.6f);
                mush.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                mush.transform.localScale = Vector3.one * (0.85f + (float)rng.NextDouble() * 0.35f);
                StripColliders(mush);
                SetShadowModeRecursive(mush, ShadowCastingMode.Off, receiveShadows: false);
                ctx.LowPoly.PlacedInstanceCount++;
            }
        }

        /// <summary>
        /// Places zero-collider, ShadowCastingMode.Off (receiveShadows=true) neutral matte ash-stone paving slabs
        /// at y = 0.028 (safely above y=0.02 DirtTile and below y=0.035 GroundShadowDisc — zero Z-fighting!)
        /// so dark AlphaJackal_Boss silhouette pops cleanly off the Boss Arena floor and key sanctuaries feel handcrafted.
        /// </summary>
        private static void BuildArenaStonePaving(BuildContext ctx, Transform walkableRoot)
        {
            GameObject pavingRoot = new GameObject("ArenaAndSanctuaryPaving");
            pavingRoot.transform.SetParent(walkableRoot, false);

            // 1. Beat 4 Boss Arena Ash-Stone Center Ring (r = 9.5m at (0, 0.028, 128))
            GameObject bossCenterDisc = CreateNoColPrimitive(
                PrimitiveType.Cylinder,
                "BossArena_AshStoneCenterRing",
                pavingRoot.transform,
                new Vector3(0f, 0.028f, 128f),
                Vector3.zero,
                new Vector3(19.0f, 0.002f, 19.0f),
                ctx.MatArenaStoneSlab);
            SetShadowModeRecursive(bossCenterDisc, ShadowCastingMode.Off, receiveShadows: true);

            // Outer carved border stones defining the r = 9.5m Boss combat circle
            for (int i = 0; i < 12; i++)
            {
                float angleDeg = i * 30f;
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * 9.55f, 0.029f, 128f + Mathf.Sin(rad) * 9.55f);
                GameObject rimSlab = CreateNoColPrimitive(
                    PrimitiveType.Cube,
                    $"BossArena_RingSlab_{i + 1:00}",
                    pavingRoot.transform,
                    pos,
                    new Vector3(0f, -angleDeg + 90f, 0f),
                    new Vector3(2.4f, 0.006f, 0.65f),
                    ctx.MatPathEdgeStone);
                SetShadowModeRecursive(rimSlab, ShadowCastingMode.Off, receiveShadows: true);
            }

            // Ceremonial stepped ash-stone dais beneath RuinAltar (0, 0.0335, 136.5) — top 0.0347 sits cleanly above CenterRing (0.030) & RingSlab (0.032) and below GroundShadowDisc (0.040), zero Z-fighting!
            GameObject altarDais = CreateNoColPrimitive(
                PrimitiveType.Cylinder,
                "RuinAltar_AshStoneDais",
                pavingRoot.transform,
                new Vector3(0f, 0.0335f, 136.5f),
                Vector3.zero,
                new Vector3(6.6f, 0.0012f, 6.6f),
                ctx.MatArenaStoneSlab);
            SetShadowModeRecursive(altarDais, ShadowCastingMode.Off, receiveShadows: true);

            // 2. Beat 3 Kadim Kurgan & Roadside Ruins Kut Sanctuary courtyard ash-stone paving discs
            Vector3 kurganCenter = GetKurganPocketCenter();
            GameObject kurganDisc = CreateNoColPrimitive(
                PrimitiveType.Cylinder,
                "Kurgan_AshStoneHearthDisc",
                pavingRoot.transform,
                new Vector3(kurganCenter.x - 0.6f, 0.028f, kurganCenter.z + 0.3f),
                Vector3.zero,
                new Vector3(7.6f, 0.002f, 7.6f),
                ctx.MatArenaStoneSlab);
            SetShadowModeRecursive(kurganDisc, ShadowCastingMode.Off, receiveShadows: true);

            Vector3 ruinsCenter = GetRuinsCenter();
            GameObject ruinsDisc = CreateNoColPrimitive(
                PrimitiveType.Cylinder,
                "KutSanctuary_AshStoneDisc",
                pavingRoot.transform,
                new Vector3(ruinsCenter.x + 0.4f, 0.028f, ruinsCenter.z + 0.2f),
                Vector3.zero,
                new Vector3(8.4f, 0.002f, 8.4f),
                ctx.MatArenaStoneSlab);
            SetShadowModeRecursive(ruinsDisc, ShadowCastingMode.Off, receiveShadows: true);
        }

        // =====================================================================
        // Forest Dressing with Rescaled Trees (0.26-0.42x) & South Sightline Rule
        // =====================================================================
        private static void BuildForestBoundariesAndProps(BuildContext ctx, Transform propsRoot, System.Random rng)
        {
            for (float z = -8f; z <= 150f; z += 3.6f)
            {
                float clampedZ = Mathf.Clamp(z, 0f, 134f);
                float centerX = GetPathCenterX(clampedZ);
                float halfW = GetPathHalfWidth(clampedZ);

                for (int side = -1; side <= 1; side += 2)
                {
                    float[] offsets = { halfW + 1.85f, halfW + 5.4f, halfW + 9.8f, halfW + 14.5f };
                    for (int ring = 0; ring < offsets.Length; ring++)
                    {
                        float jitterX = ((float)rng.NextDouble() - 0.5f) * 2.2f;
                        float jitterZ = ((float)rng.NextDouble() - 0.5f) * 2.2f;
                        float x = centerX + side * offsets[ring] + jitterX;
                        float pz = z + jitterZ;

                        if (IsInsideWalkableZone(x, pz, extraMargin: 1.35f))
                        {
                            continue;
                        }

                        if (ring >= 2 && rng.NextDouble() < 0.32) continue;

                        // STRICT SOUTH SIGHTLINE RULE: Never place tall trees south of paths/clearings!
                        bool inSouthSightline = IsInsideSouthCameraSightline(x, pz);
                        if (inSouthSightline)
                        {
                            SpawnLowUndergrowthProp(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                            continue;
                        }

                        double roll = rng.NextDouble();
                        bool cursedZone = pz > 62f;

                        if (roll < 0.46)
                        {
                            SpawnPineTree(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                        }
                        else if (roll < 0.58 && ctx.LowPoly.Oaks.Count > 0)
                        {
                            SpawnOakTree(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                        }
                        else if (roll < (cursedZone ? 0.72 : 0.65))
                        {
                            SpawnWitheredTree(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                        }
                        else if (roll < 0.84)
                        {
                            SpawnBoulder(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                        }
                        else
                        {
                            SpawnLowUndergrowthProp(ctx, propsRoot, new Vector3(x, 0f, pz), rng);
                        }
                    }
                }
            }

            // Northern scenic backdrop ring behind Beat 4 Ancient Clearing (strictly north/side, never south!)
            for (int i = 0; i < 18; i++)
            {
                float angleDeg = -25f + (i / 17f) * 230f; // East -> North -> West arc only!
                float rad = angleDeg * Mathf.Deg2Rad;
                float r = 18.2f + (float)rng.NextDouble() * 3.5f;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * r, 0f, 128f + Mathf.Sin(rad) * r);
                if (IsInsideWalkableZone(pos.x, pos.z, 1.2f) || IsInsideSouthCameraSightline(pos.x, pos.z)) continue;

                if (i % 3 == 0) SpawnBoulder(ctx, propsRoot, pos, rng);
                else SpawnPineTree(ctx, propsRoot, pos, rng);
            }

            // Monumental North Boss Arena Backdrop Framing (non-walkable horizon arches + raised ridges, Cast Off, NavMesh untouched!)
            float[] northBackdropAngles = { 62f, 90f, 118f };
            for (int i = 0; i < northBackdropAngles.Length; i++)
            {
                float rad = northBackdropAngles[i] * Mathf.Deg2Rad;
                Vector3 archPos = new Vector3(Mathf.Cos(rad) * 19.2f, 0f, 128f + Mathf.Sin(rad) * 19.2f);
                if (!IsInsideWalkableZone(archPos.x, archPos.z, 1.5f))
                {
                    SpawnRuinWall(ctx, propsRoot, $"BossNorthBackdropWall_{i + 1:00}", archPos, -northBackdropAngles[i] + 90f, rng, scaleOverride: 1.25f, castShadows: false);
                }
            }

            // Dress southern foreground rim of Beat 0 and Beat 4 with low boulders/ferns/logs (zero occlusion!)
            for (int i = 0; i < 9; i++)
            {
                float angleDeg = 205f + (i / 8f) * 130f;
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(rad) * 17.8f, 0f, 128f + Mathf.Sin(rad) * 17.8f);
                if (!IsInsideWalkableZone(pos.x, pos.z, 0.8f))
                {
                    SpawnLowUndergrowthProp(ctx, propsRoot, pos, rng);
                }
            }

            // Frame outer valley corridor boundaries with progressively raised LowHills & Mounds (z >= 24 preserves Beat 0 diorama; Cast Off!)
            // CRITICAL: LowPolyNature LowHills reach up to 18.6m radius at scale 1.0 (Mounds up to 12.6m).
            // Measure exact worst-case world XZ footprint radius per prefab and enforce strict multi-zone clearance!
            if (ctx.LowPoly.LowHills.Count > 0 || ctx.LowPoly.Mounds.Count > 0)
            {
                int placedValleyHills = 0;
                int placedNorthRidges = 0;

                for (float z = 24f; z <= 144f; z += 11f)
                {
                    float clampedZ = Mathf.Clamp(z, 0f, 134f);
                    float cx = GetPathCenterX(clampedZ);
                    float halfW = GetPathHalfWidth(clampedZ);
                    float northProgress = Mathf.InverseLerp(24f, 144f, z);

                    for (int side = -1; side <= 1; side += 2)
                    {
                        bool pickHill = rng.NextDouble() < 0.55 && ctx.LowPoly.LowHills.Count > 0;
                        GameObject hillPrefab = pickHill
                            ? ctx.LowPoly.Pick(ctx.LowPoly.LowHills, rng)
                            : ctx.LowPoly.Pick(ctx.LowPoly.Mounds, rng);
                        if (hillPrefab == null) continue;

                        float baseRadius = EstimatePrefabMaxPlanarRadius(hillPrefab, pickHill ? 15.0f : 9.0f);
                        float scaleXZ = pickHill
                            ? Mathf.Lerp(0.68f, 0.90f, northProgress)
                            : Mathf.Lerp(0.75f, 1.02f, northProgress);
                        float scaleY = Mathf.Lerp(0.80f, 1.35f, northProgress) + (float)rng.NextDouble() * 0.22f;
                        float worldRadius = baseRadius * scaleXZ;

                        float hz = z + ((float)rng.NextDouble() - 0.5f) * 4.0f;
                        float baseOffset = halfW + worldRadius + 3.5f + (float)rng.NextDouble() * 3.8f;

                        // Try up to 4 outward nudges so hills wrap cleanly outside Beat 2, Kurgan, Ruins & Boss Arena
                        bool foundClearSpot = false;
                        float hx = 0f;
                        for (int attempt = 0; attempt < 4; attempt++)
                        {
                            float candidateX = cx + side * (baseOffset + attempt * 6.5f);
                            if (IsHillFootprintClear(candidateX, hz, worldRadius, safetyBuffer: 2.5f))
                            {
                                hx = candidateX;
                                foundClearSpot = true;
                                break;
                            }
                        }

                        if (!foundClearSpot) continue;

                        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(hillPrefab);
                        inst.transform.SetParent(propsRoot, false);
                        inst.transform.position = new Vector3(hx, -0.15f, hz);
                        inst.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                        inst.transform.localScale = new Vector3(scaleXZ, scaleY, scaleXZ);
                        StripColliders(inst);
                        SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                        ctx.LowPoly.PlacedInstanceCount++;
                        placedValleyHills++;
                    }
                }

                // Raised non-walkable northern perimeter backdrop ridge arc behind Boss Arena (strictly north, Cast Off!)
                for (int i = 0; i < 7; i++)
                {
                    float angleDeg = 32f + (i / 6f) * 116f; // Strictly north arc behind RuinAltar
                    float rad = angleDeg * Mathf.Deg2Rad;

                    bool pickHill = i % 2 == 0 && ctx.LowPoly.LowHills.Count > 0;
                    GameObject ridgePrefab = pickHill
                        ? ctx.LowPoly.Pick(ctx.LowPoly.LowHills, rng)
                        : ctx.LowPoly.Pick(ctx.LowPoly.Mounds, rng);
                    if (ridgePrefab == null) continue;

                    float baseRadius = EstimatePrefabMaxPlanarRadius(ridgePrefab, pickHill ? 15.0f : 9.0f);
                    float scaleXZ = 0.92f + (float)rng.NextDouble() * 0.24f;
                    float scaleY = 1.15f + (float)rng.NextDouble() * 0.42f;
                    float worldRadius = baseRadius * scaleXZ;

                    // Guaranteed >= 4.0m clear gap outside r=16.5m Boss Arena stone slab & behind RuinAltar!
                    float r = 16.5f + worldRadius + 4.2f + (float)rng.NextDouble() * 3.0f;
                    Vector3 ridgePos = new Vector3(Mathf.Cos(rad) * r, -0.15f, 128f + Mathf.Sin(rad) * r);
                    if (!IsHillFootprintClear(ridgePos.x, ridgePos.z, worldRadius, safetyBuffer: 3.5f)) continue;

                    GameObject ridge = (GameObject)PrefabUtility.InstantiatePrefab(ridgePrefab);
                    ridge.name = $"BossNorthBackdropRidge_{i + 1:00}";
                    ridge.transform.SetParent(propsRoot, false);
                    ridge.transform.position = ridgePos;
                    ridge.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    ridge.transform.localScale = new Vector3(scaleXZ, scaleY, scaleXZ);
                    StripColliders(ridge);
                    SetShadowModeRecursive(ridge, ShadowCastingMode.Off, receiveShadows: true);
                    ctx.LowPoly.PlacedInstanceCount++;
                    placedNorthRidges++;
                }

                Debug.Log($"[IssizOrmanSceneBuilder] Placed {placedValleyHills} clearance-verified valley hills/mounds and {placedNorthRidges} north Boss backdrop ridges (0 playable-zone overlap).");
            }

            // Tight playable-perimeter invisible boundary colliders + outer safety box fallback
            GameObject boundsRoot = new GameObject("SafetyBounds");
            boundsRoot.transform.SetParent(propsRoot, false);
            int perimeterSegments = BuildTightPlayablePerimeterWalls(boundsRoot.transform);
            CreateBoundaryWall(boundsRoot.transform, "SouthWall_OuterFallback", new Vector3(0f, 2f, -10f), new Vector3(68f, 4.5f, 1.5f));
            CreateBoundaryWall(boundsRoot.transform, "NorthWall_OuterFallback", new Vector3(0f, 2f, 152f), new Vector3(72f, 4.5f, 1.5f));
            CreateBoundaryWall(boundsRoot.transform, "WestWall_OuterFallback", new Vector3(-34f, 2f, 70f), new Vector3(1.5f, 4.5f, 170f));
            CreateBoundaryWall(boundsRoot.transform, "EastWall_OuterFallback", new Vector3(38f, 2f, 70f), new Vector3(1.5f, 4.5f, 170f));
            Debug.Log($"[IssizOrmanSceneBuilder] Built {perimeterSegments} watertight playable-perimeter boundary collider segments (+ 4 outer fallback walls).");
        }

        private static float EstimatePrefabMaxPlanarRadius(GameObject prefab, float fallbackRadius)
        {
            if (prefab == null) return fallbackRadius;

            float maxRadius = 0f;
            Matrix4x4 rootInv = prefab.transform.worldToLocalMatrix;
            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh mesh = filters[i].sharedMesh;
                if (mesh == null) continue;

                Bounds b = mesh.bounds;
                Matrix4x4 m = rootInv * filters[i].transform.localToWorldMatrix;
                Vector3 c = b.center;
                Vector3 e = b.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 corner = new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z);
                            Vector3 p = m.MultiplyPoint3x4(corner);
                            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
                            if (r > maxRadius) maxRadius = r;
                        }
                    }
                }
            }

            return maxRadius > 0.5f ? maxRadius : fallbackRadius;
        }

        private static bool IsHillFootprintClear(float hx, float hz, float worldRadius, float safetyBuffer)
        {
            float clearance = worldRadius + safetyBuffer;
            if (IsInsideWalkableZone(hx, hz, clearance))
                return false;

            // Never let a hill center OR its southern skirt creep into South camera sightlines
            if (IsInsideSouthCameraSightline(hx, hz) ||
                IsInsideSouthCameraSightline(hx, hz - worldRadius * 0.55f))
                return false;

            Vector2 hillPos = new Vector2(hx, hz);

            // True 2D distance along the entire S-curved main corridor (handles sharp bends & Z caps)
            for (float sz = -4f; sz <= 138f; sz += 2f)
            {
                Vector2 pathPt = new Vector2(GetPathCenterX(sz), sz);
                if (Vector2.Distance(hillPos, pathPt) < GetPathHalfWidth(sz) + clearance)
                    return false;
            }

            // Explicit high-priority landmark & arena clearances (zero clipping on clearings, shrines, paving slabs)
            if (Vector2.Distance(hillPos, new Vector2(0f, 4f)) < 8.2f + clearance)
                return false;

            float bendX = GetPathCenterX(45f);
            if (Vector2.Distance(hillPos, new Vector2(bendX, 45.5f)) < 9.4f + clearance)
                return false;

            Vector3 nook = GetBonusNookCenter();
            if (Vector2.Distance(hillPos, new Vector2(nook.x, nook.z)) < 4.8f + clearance)
                return false;

            Vector3 kurgan = GetKurganPocketCenter();
            if (Vector2.Distance(hillPos, new Vector2(kurgan.x, kurgan.z)) < 7.0f + clearance)
                return false;
            if (DistancePointToSegment2D(hillPos, new Vector2(kurgan.x, 78f), new Vector2(GetPathCenterX(78f), 78f)) < 3.2f + clearance)
                return false;

            Vector3 ruins = GetRuinsCenter();
            if (Vector2.Distance(hillPos, new Vector2(ruins.x, ruins.z)) < 8.0f + clearance)
                return false;
            // East Kut Blessing Shrine & ash-stone disc extra protection (>= 3.0m minimum buffer)
            Vector2 kutShrinePos = new Vector2(ruins.x + 1.6f, ruins.z + 1.4f);
            if (Vector2.Distance(hillPos, kutShrinePos) < 5.2f + worldRadius + Mathf.Max(safetyBuffer, 3.0f))
                return false;
            if (DistancePointToSegment2D(hillPos, new Vector2(GetPathCenterX(82f), 82f), new Vector2(ruins.x, 82f)) < 3.6f + clearance)
                return false;
            float pathX94 = GetPathCenterX(94f);
            for (float sz = 84f; sz <= 95.5f; sz += 2f)
            {
                float shortcutX = Mathf.Lerp(ruins.x - 2.0f, pathX94 + 2.0f, Mathf.InverseLerp(84f, 95f, sz));
                if (Vector2.Distance(hillPos, new Vector2(shortcutX, sz)) < 3.0f + clearance)
                    return false;
            }

            // North Boss Arena (r=16.5m Mat_ArenaStoneSlab) & RuinAltar (0, 136.5) (>= 3.5m minimum buffer)
            float bossBuffer = Mathf.Max(safetyBuffer, 3.5f);
            if (Vector2.Distance(hillPos, new Vector2(0f, 128f)) < 16.5f + worldRadius + bossBuffer)
                return false;
            if (Vector2.Distance(hillPos, new Vector2(0f, 136.5f)) < 5.0f + worldRadius + bossBuffer)
                return false;

            return true;
        }

        private static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float sqrLen = ab.sqrMagnitude;
            if (sqrLen <= 0.0001f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / sqrLen);
            return Vector2.Distance(p, a + ab * t);
        }

        private static int BuildTightPlayablePerimeterWalls(Transform boundsRoot)
        {
            // Watertight 2.0m-grid invisible collider ring hugging IsInsideWalkableZone(margin = 0.85m)
            // using 8-neighbor sealing so diagonal corners can never leak CharacterController off-trail.
            const float cellStep = 2.0f;
            const float walkableMargin = 0.85f;
            const int minIx = -17; // x = -34
            const int maxIx = 19;  // x = +38
            const int minIz = -5;  // z = -10
            const int maxIz = 76;  // z = +152

            int width = maxIx - minIx + 1;
            int depth = maxIz - minIz + 1;
            bool[,] walkable = new bool[width, depth];

            for (int gx = 0; gx < width; gx++)
            {
                float wx = (minIx + gx) * cellStep;
                for (int gz = 0; gz < depth; gz++)
                {
                    float wz = (minIz + gz) * cellStep;
                    walkable[gx, gz] = IsInsideWalkableZone(wx, wz, walkableMargin);
                }
            }

            bool[,] isBorderWall = new bool[width, depth];
            for (int gx = 1; gx < width - 1; gx++)
            {
                for (int gz = 1; gz < depth - 1; gz++)
                {
                    if (walkable[gx, gz]) continue;

                    bool touchesWalkable = false;
                    for (int dx = -1; dx <= 1 && !touchesWalkable; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            if (walkable[gx + dx, gz + dz])
                            {
                                touchesWalkable = true;
                                break;
                            }
                        }
                    }

                    isBorderWall[gx, gz] = touchesWalkable;
                }
            }

            // Merge consecutive Z runs per X column into clean BoxCollider segments
            int segmentCount = 0;
            for (int gx = 1; gx < width - 1; gx++)
            {
                float wx = (minIx + gx) * cellStep;
                int gz = 1;
                while (gz < depth - 1)
                {
                    if (!isBorderWall[gx, gz])
                    {
                        gz++;
                        continue;
                    }

                    int runStart = gz;
                    while (gz < depth - 1 && isBorderWall[gx, gz])
                    {
                        gz++;
                    }

                    int runLen = gz - runStart;
                    float zMin = (minIz + runStart) * cellStep - cellStep * 0.5f;
                    float zMax = (minIz + gz - 1) * cellStep + cellStep * 0.5f;
                    float zCenter = (zMin + zMax) * 0.5f;
                    float zSize = runLen * cellStep + 0.08f; // Slight overlap prevents corner seam leaks

                    segmentCount++;
                    CreateBoundaryWall(
                        boundsRoot,
                        $"PerimeterWall_{segmentCount:000}",
                        new Vector3(wx, 2.25f, zCenter),
                        new Vector3(cellStep + 0.08f, 4.5f, zSize));
                }
            }

            return segmentCount;
        }

        // =====================================================================
        // Tactical NavMesh Cover Islands & 3 NavMeshLink Jump Bridges
        // =====================================================================
        private static void BuildTacticalCoverAndNavMeshLinks(BuildContext ctx, Transform tacticalRoot, System.Random rng)
        {
            // --- BEAT 2: Central Fallen-Log & Ruin Cover Island + NavMeshLink #1 ---
            // Wolves can flank left/right around the cover OR vault directly over the fallen log via NavMeshLink!
            float bendX = GetPathCenterX(45f);
            Vector3 beat2CoverPos = new Vector3(bendX - 0.3f, 0f, 45.2f);
            SpawnJumpableCoverObstacle(ctx, tacticalRoot, "Beat2_FallenLogJumpCover", beat2CoverPos, 12f, isLog: true, rng: rng);
            CreateNavMeshJumpLink(tacticalRoot, "NavMeshLink_Beat2_LogVault", beat2CoverPos, 12f, halfSpan: 1.85f, width: 2.5f);

            // Secondary side boulder cover on east edge of Beat 2 (low < 1.4m tactical cover — Layer 1 Cast On)
            SpawnBoulder(ctx, tacticalRoot, new Vector3(bendX + 4.4f, 0f, 43.2f), rng, scaleOverride: 0.72f, castShadows: true);

            // --- BEAT 3: Roadside Ruins Low Vault Wall + NavMeshLink #2 ---
            Vector3 ruinsCenter = GetRuinsCenter();
            Vector3 beat3VaultPos = ruinsCenter + new Vector3(-4.2f, 0f, 2.2f);
            SpawnJumpableCoverObstacle(ctx, tacticalRoot, "Beat3_RuinLowWallVault", beat3VaultPos, 78f, isLog: false, rng: rng);
            CreateNavMeshJumpLink(tacticalRoot, "NavMeshLink_Beat3_RuinVault", beat3VaultPos, 78f, halfSpan: 1.90f, width: 2.4f);

            // Tactical rock cover island along Beat 3 trapped pass so wolves curve around boulders (Layer 1 Cast On)
            SpawnBoulder(ctx, tacticalRoot, new Vector3(GetPathCenterX(72f) + 2.4f, 0f, 72.5f), rng, scaleOverride: 0.68f, castShadows: true);

            // --- BEAT 4: Alpha Clearing Cover Islands + NavMeshLink #3 ---
            // Left and Right low (< 1.4m camera-safe) ruined stone pillars for dynamic flanking around cover (Layer 1 Cast On!)
            SpawnRuinWall(ctx, tacticalRoot, "ClearingCover_WestPillar", new Vector3(-6.2f, 0f, 125.0f), 62f, rng, scaleOverride: 0.78f, castShadows: true, yScaleOverride: 0.56f);
            SpawnRuinWall(ctx, tacticalRoot, "ClearingCover_EastPillar", new Vector3(6.4f, 0f, 127.5f), -58f, rng, scaleOverride: 0.78f, castShadows: true, yScaleOverride: 0.56f);

            // Jumpable fallen log ridge on southwest clearing flank + NavMeshLink #3
            Vector3 beat4VaultPos = new Vector3(-4.6f, 0f, 120.8f);
            SpawnJumpableCoverObstacle(ctx, tacticalRoot, "Beat4_ClearingLogVault", beat4VaultPos, -28f, isLog: true, rng: rng);
            CreateNavMeshJumpLink(tacticalRoot, "NavMeshLink_Beat4_ClearingVault", beat4VaultPos, -28f, halfSpan: 1.90f, width: 2.5f);
        }

        private static void SpawnJumpableCoverObstacle(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw, bool isLog, System.Random rng)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            GameObject prefab = null;
            if (isLog && ctx.LowPoly.TreeLogs.Count > 0)
            {
                // Prefer natural pine log over any straight/bright timber
                for (int i = 0; i < ctx.LowPoly.TreeLogs.Count; i++)
                {
                    if (ctx.LowPoly.TreeLogs[i].name.IndexOf("Pine", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        prefab = ctx.LowPoly.TreeLogs[i];
                        break;
                    }
                }
                if (prefab == null) prefab = ctx.LowPoly.Pick(ctx.LowPoly.TreeLogs, rng);
            }
            else if (!isLog)
            {
                prefab = ctx.LowPoly.Pick(ctx.LowPoly.RuinedWalls, rng);
            }

            if (prefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetParent(go.transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = isLog ? new Vector3(0.95f, 0.78f, 0.95f) : new Vector3(0.75f, 0.52f, 0.75f);
                StripColliders(inst);
                ctx.LowPoly.PlacedInstanceCount++;
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cylinder, "CoverLog", go.transform, new Vector3(0f, 0.36f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.72f, 1.5f, 0.72f), isLog ? ctx.MatBark : ctx.MatRuinStone);
            }

            // Dress both ends with organic small rocks & ferns so the obstacle looks rooted in the forest!
            if (ctx.LowPoly.Rocks.Count > 0)
            {
                for (int end = -1; end <= 1; end += 2)
                {
                    GameObject rock = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Rocks, rng));
                    rock.transform.SetParent(go.transform, false);
                    rock.transform.localPosition = new Vector3(end * 1.35f, 0f, end * 0.15f);
                    rock.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    rock.transform.localScale = Vector3.one * 0.42f;
                    StripColliders(rock);
                    ctx.LowPoly.PlacedInstanceCount++;
                }
            }

            // Layer 1 tactical cover casts clean grounding shadow
            SetShadowModeRecursive(go, ShadowCastingMode.On, receiveShadows: true);

            // Carve clean narrow obstacle footprint so start/end of NavMeshLink land squarely on NavMesh
            EnsureBoxObstacle(go, new Vector3(3.2f, 1.15f, 1.05f), new Vector3(0f, 0.58f, 0f));
        }

        private static void CreateNavMeshJumpLink(Transform parent, string name, Vector3 centerPos, float yaw, float halfSpan, float width)
        {
            GameObject linkGo = new GameObject(name);
            linkGo.transform.SetParent(parent, false);
            linkGo.transform.position = centerPos;
            linkGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            NavMeshLink link = linkGo.AddComponent<NavMeshLink>();
            link.startPoint = new Vector3(0f, 0f, -halfSpan);
            link.endPoint = new Vector3(0f, 0f, halfSpan);
            link.width = width;
            link.bidirectional = true;
            link.area = 0; // Walkable
            link.UpdateLink();
        }

        private static void BuildRoadsideRuinsArchitecture(BuildContext ctx, Transform propsRoot, Transform lightingRoot, System.Random rng)
        {
            Vector3 center = GetRuinsCenter();
            GameObject ruinsRoot = new GameObject("RoadsideRuins");
            ruinsRoot.transform.SetParent(propsRoot, false);

            // Real LowPolyNature RuinedWalls framing North-East, East, and South-East (leaving West entrance & North shortcut cleanly clear!)
            SpawnRuinWall(ctx, ruinsRoot.transform, "RuinWall_NorthEast", center + new Vector3(3.2f, 0f, 4.8f), 14f, rng, scaleOverride: 0.90f);
            SpawnRuinWall(ctx, ruinsRoot.transform, "RuinWall_East", center + new Vector3(5.2f, 0f, 0.2f), 90f, rng, scaleOverride: 0.95f);
            SpawnRuinWall(ctx, ruinsRoot.transform, "RuinWall_South", center + new Vector3(0.8f, 0f, -4.6f), 180f, rng, scaleOverride: 0.90f);

            // Scatter rubble & ferns around ruin walls for handcrafted character (Cast Off)
            if (ctx.LowPoly.Rubble.Count > 0)
            {
                for (int i = 0; i < 3; i++)
                {
                    GameObject rub = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Rubble, rng));
                    rub.transform.SetParent(ruinsRoot.transform, false);
                    rub.transform.position = center + new Vector3(2.6f + i * 0.8f, 0f, -3.2f + i * 2.4f);
                    rub.transform.rotation = Quaternion.Euler(0f, i * 115f, 0f);
                    rub.transform.localScale = Vector3.one * 0.8f;
                    StripColliders(rub);
                    SetShadowModeRecursive(rub, ShadowCastingMode.Off, receiveShadows: false);
                    ctx.LowPoly.PlacedInstanceCount++;
                }
            }

            // Orhun Turquoise Kut Spirit Brazier in East Ruins courtyard (crisp cold-turquoise contrast vs West Warm Kurgan!)
            SpawnKurganEmberBrazier(
                ctx, lightingRoot,
                "RuinsKutBrazier",
                center + new Vector3(-0.2f, 0f, -0.3f),
                lightRange: 13.5f,
                intensity: 2.85f,
                isCentralHearth: true,
                rng: rng,
                lightColorOverride: new Color(0.22f, 0.58f, 0.56f),
                particleColorOverride: new Color(0.24f, 0.60f, 0.58f, 0.40f),
                emberMatOverride: ctx.MatKurganRune);
        }

        /// <summary>
        /// Builds the Beat 3 West Side Discovery Pocket: Kadim Kurgan (Sönmüş Ocak Harabesi) at (-10, 0, 80),
        /// branching cleanly west from the main path at z = 78 right before the Roadside Ruins Kut Shrine (z = 82).
        /// Wordless Turkic kurgan storytelling + strictly Bloom-safe (#FF8A3D scaled &lt;= 0.65) warm ember guidance.
        /// </summary>
        private static void BuildKurganSidePocket(BuildContext ctx, Transform propsRoot, Transform lightingRoot, System.Random rng)
        {
            Vector3 center = GetKurganPocketCenter();
            GameObject kurganRoot = new GameObject("KadimKurganPocket");
            kurganRoot.transform.SetParent(propsRoot, false);

            // 1. Main-path West Fork Clue (z = 78): unmistakable warm ember brazier + weathered stone pillar + stepping stones
            float pathX78 = GetPathCenterX(78f);
            SpawnRunicMilestone(
                ctx, kurganRoot.transform, lightingRoot,
                "KurganForkPillar_N",
                new Vector3(pathX78 - 4.4f, 0f, 80.9f),
                yaw: 24f,
                height: 1.55f,
                lightColor: new Color(0.64f, 0.35f, 0.16f),
                lightRange: 0f,
                lightIntensity: 0f);

            // Low camera-safe warm brazier on south rim of fork (height ~1.12m, strictly Guardrail #3 & #8 safe)
            SpawnKurganEmberBrazier(
                ctx, lightingRoot,
                "KurganForkBrazier_S",
                new Vector3(pathX78 - 5.2f, 0f, 75.0f),
                lightRange: 10.5f,
                intensity: 2.9f,
                isCentralHearth: false,
                rng: rng);

            // Mid-spur ancient milestone on north rim of approach
            SpawnRunicMilestone(
                ctx, kurganRoot.transform, lightingRoot,
                "KurganSpurStone",
                new Vector3(-2.8f, 0f, 80.8f),
                yaw: -16f,
                height: 1.15f,
                lightColor: new Color(0.24f, 0.54f, 0.52f),
                lightRange: 0f,
                lightIntensity: 0f);

            // Stepping stones leading the player's eye down the dirt spur into the Kurgan (colliders stripped)
            Vector3[] spurStones =
            {
                new Vector3(0.4f, 0.02f, 77.8f),
                new Vector3(-1.9f, 0.02f, 78.3f),
                new Vector3(-4.3f, 0.02f, 78.7f)
            };
            for (int i = 0; i < spurStones.Length; i++)
            {
                GameObject stonePrefab = ctx.LowPoly.FlatRocks.Count > 0
                    ? ctx.LowPoly.Pick(ctx.LowPoly.FlatRocks, rng)
                    : ctx.LowPoly.Pick(ctx.LowPoly.Slabs, rng);
                if (stonePrefab != null)
                {
                    GameObject st = (GameObject)PrefabUtility.InstantiatePrefab(stonePrefab);
                    st.name = $"KurganSpurSteppingStone_{i + 1:00}";
                    st.transform.SetParent(kurganRoot.transform, false);
                    st.transform.position = spurStones[i];
                    st.transform.rotation = Quaternion.Euler(0f, 18f + i * 57f, 0f);
                    st.transform.localScale = new Vector3(0.78f, 0.35f, 0.78f);
                    StripColliders(st);
                    SetShadowModeRecursive(st, ShadowCastingMode.Off, receiveShadows: true);
                    ctx.LowPoly.PlacedInstanceCount++;
                }
                else
                {
                    GameObject stepStone = CreateNoColPrimitive(
                        PrimitiveType.Cylinder, $"KurganSpurSteppingStone_{i + 1:00}", kurganRoot.transform,
                        spurStones[i], new Vector3(0f, 18f + i * 57f, 0f), new Vector3(0.95f, 0.04f, 0.72f), ctx.MatPathEdgeStone);
                    SetShadowModeRecursive(stepStone, ShadowCastingMode.Off, receiveShadows: true);
                }
            }

            // 2. Central Sönmüş Ocak Ember Brazier (warm #FF8A3D anchor contrasting with cold moonlight!)
            SpawnKurganEmberBrazier(
                ctx, lightingRoot,
                "KurganCentralBrazier",
                center + new Vector3(-0.6f, 0f, 0.3f),
                lightRange: 14.5f,
                intensity: 3.4f,
                isCentralHearth: true,
                rng: rng);

            // 3. Weathered Turkic Kurgan Ruin Walls (North & West framing; East entrance wide open)
            SpawnRuinWall(ctx, kurganRoot.transform, "KurganWall_North", center + new Vector3(-0.4f, 0f, 5.2f), 6f, rng, scaleOverride: 0.85f);
            SpawnRuinWall(ctx, kurganRoot.transform, "KurganWall_West", center + new Vector3(-5.2f, 0f, 0.6f), 88f, rng, scaleOverride: 0.88f);

            // 4. Ancient Turkic Balbal / Runic Monolith on NW corner (pure wordless environmental storytelling — NOT a LoreSign!)
            SpawnRunicMilestone(
                ctx, kurganRoot.transform, lightingRoot,
                "KurganBalbal_Monolith",
                center + new Vector3(-3.8f, 0f, 3.6f),
                yaw: 135f,
                height: 2.35f,
                lightColor: new Color(0.24f, 0.54f, 0.52f),
                lightRange: 6.0f,
                lightIntensity: 1.65f);

            // 5. Fallen Pine Timber & Ruin Rubble / Slabs along NE & wall bases
            GameObject timberRoot = new GameObject("KurganFallenTimber_NE");
            timberRoot.transform.SetParent(kurganRoot.transform, false);
            timberRoot.transform.position = center + new Vector3(3.6f, 0f, 4.1f);
            timberRoot.transform.rotation = Quaternion.Euler(0f, -34f, 0f);
            GameObject logPrefab = ctx.LowPoly.Pick(ctx.LowPoly.TreeLogs, rng);
            if (logPrefab != null)
            {
                GameObject logInst = (GameObject)PrefabUtility.InstantiatePrefab(logPrefab);
                logInst.transform.SetParent(timberRoot.transform, false);
                logInst.transform.localPosition = Vector3.zero;
                logInst.transform.localRotation = Quaternion.identity;
                logInst.transform.localScale = new Vector3(0.72f, 0.68f, 0.72f);
                StripColliders(logInst);
                ctx.LowPoly.PlacedInstanceCount++;
            }
            else
            {
                CreateNoColPrimitive(PrimitiveType.Cylinder, "FallenLog", timberRoot.transform, new Vector3(0f, 0.28f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.50f, 1.15f, 0.50f), ctx.MatWitheredWood);
            }
            SetShadowModeRecursive(timberRoot, ShadowCastingMode.Off, receiveShadows: true);
            EnsureStaticObstacle(timberRoot, trunkRadius: 0.60f, trunkHeight: 0.90f);

            if (ctx.LowPoly.Rubble.Count > 0 || ctx.LowPoly.Slabs.Count > 0)
            {
                Vector3[] rubbleOffsets =
                {
                    new Vector3(-4.2f, 0f, -2.6f),
                    new Vector3(2.2f, 0f, 4.5f),
                    new Vector3(-4.6f, 0f, 2.2f)
                };
                for (int i = 0; i < rubbleOffsets.Length; i++)
                {
                    GameObject debrisPrefab = (i == 1 && ctx.LowPoly.Slabs.Count > 0)
                        ? ctx.LowPoly.Pick(ctx.LowPoly.Slabs, rng)
                        : ctx.LowPoly.Pick(ctx.LowPoly.Rubble, rng);
                    if (debrisPrefab == null) continue;
                    GameObject rub = (GameObject)PrefabUtility.InstantiatePrefab(debrisPrefab);
                    rub.name = $"KurganDebris_{i + 1:00}";
                    rub.transform.SetParent(kurganRoot.transform, false);
                    rub.transform.position = center + rubbleOffsets[i];
                    rub.transform.rotation = Quaternion.Euler(0f, 40f + i * 95f, 0f);
                    rub.transform.localScale = Vector3.one * 0.76f;
                    StripColliders(rub);
                    SetShadowModeRecursive(rub, ShadowCastingMode.Off, receiveShadows: false);
                    ctx.LowPoly.PlacedInstanceCount++;
                }
            }

            // 6. Low South Rim Stones (< 1.1m height — defines circular Kurgan boundary with ZERO 51-deg camera occlusion!)
            SpawnBoulder(ctx, kurganRoot.transform, center + new Vector3(-3.4f, 0f, -4.6f), rng, scaleOverride: 0.56f);
            SpawnBoulder(ctx, kurganRoot.transform, center + new Vector3(0.4f, 0f, -5.2f), rng, scaleOverride: 0.52f);
            SpawnBoulder(ctx, kurganRoot.transform, center + new Vector3(3.4f, 0f, -4.4f), rng, scaleOverride: 0.50f);

            // 7. Scenic North/West Forest Backdrop Ring around Kurgan (STRICTLY honors Guardrail #8 south sightline!)
            for (int i = 0; i < 12; i++)
            {
                float angleDeg = 65f + (i / 11f) * 150f; // NE -> N -> W -> SW arc only
                float rad = angleDeg * Mathf.Deg2Rad;
                float radius = 8.4f + (float)rng.NextDouble() * 2.6f;
                Vector3 pos = new Vector3(center.x + Mathf.Cos(rad) * radius, 0f, center.z + Mathf.Sin(rad) * radius);

                if (IsInsideWalkableZone(pos.x, pos.z, 1.35f) || IsInsideSouthCameraSightline(pos.x, pos.z))
                {
                    continue;
                }

                if (i % 4 == 0) SpawnWitheredTree(ctx, kurganRoot.transform, pos, rng);
                else if (i % 3 == 0) SpawnBoulder(ctx, kurganRoot.transform, pos, rng);
                else SpawnPineTree(ctx, kurganRoot.transform, pos, rng);
            }
        }

        /// <summary>
        /// Refines warm/cold light pockets and handcrafted environmental wayfinding landmarks along the main path
        /// and side forks (strictly z >= 36 — NEVER touches Beat 0 Main Menu diorama at (0,0.05,4) / StartCampfire!).
        /// </summary>
        private static void BuildAtmosphereLandmarks(BuildContext ctx, Transform propsRoot, Transform lightingRoot, System.Random rng)
        {
            GameObject landmarksRoot = new GameObject("AtmosphereLandmarks");
            landmarksRoot.transform.SetParent(propsRoot, false);

            // 1. Beat 1 -> Beat 2 Moonlit Threshold Stone (cold silver-blue cue into misty Wolf Ambush!)
            SpawnRunicMilestone(
                ctx, landmarksRoot.transform, lightingRoot,
                "Beat2_MoonlitMilestone",
                new Vector3(GetPathCenterX(36f) + 4.4f, 0f, 36.2f),
                yaw: -28f,
                height: 1.65f,
                lightColor: new Color(0.38f, 0.48f, 0.64f),
                lightRange: 9.5f,
                lightIntensity: 1.75f);

            // 2. Beat 3 Bonus Nook West Fork Ember Clue (draws eyes to smashable Barricade_BonusNook at z=60)
            SpawnKurganEmberBrazier(
                ctx, lightingRoot,
                "BonusNookForkClue",
                new Vector3(GetPathCenterX(60f) - 4.1f, 0f, 62.6f),
                lightRange: 7.5f,
                intensity: 1.85f,
                isCentralHearth: false,
                rng: rng);

            // 3. Beat 3 Roadside Ruins / Kut Shrine East Fork Rune Stone (distinct cool Orhun turquoise contrast vs West warm Kurgan!)
            SpawnRunicMilestone(
                ctx, landmarksRoot.transform, lightingRoot,
                "RuinsForkRuneStone",
                new Vector3(GetPathCenterX(82f) + 4.2f, 0f, 78.4f),
                yaw: 210f,
                height: 1.22f,
                lightColor: new Color(0.22f, 0.58f, 0.56f),
                lightRange: 9.0f,
                lightIntensity: 2.10f);

            // 4. Beat 4 Ancient Clearing Approach Gate Plinths (low < 1.2m camera-safe stones framing the narrow 5.1m mist threshold at z=111.5)
            float gateCenterX = GetPathCenterX(111.5f);
            SpawnRunicMilestone(
                ctx, landmarksRoot.transform, lightingRoot,
                "ClearingGate_West",
                new Vector3(gateCenterX - 3.35f, 0f, 111.5f),
                yaw: 15f,
                height: 1.18f,
                lightColor: new Color(0.36f, 0.46f, 0.62f),
                lightRange: 8.0f,
                lightIntensity: 1.55f);

            SpawnRunicMilestone(
                ctx, landmarksRoot.transform, lightingRoot,
                "ClearingGate_East",
                new Vector3(gateCenterX + 3.35f, 0f, 111.5f),
                yaw: -15f,
                height: 1.18f,
                lightColor: new Color(0.36f, 0.46f, 0.62f),
                lightRange: 8.0f,
                lightIntensity: 1.55f);
        }

        private static void SpawnKurganEmberBrazier(
            BuildContext ctx,
            Transform parent,
            string name,
            Vector3 pos,
            float lightRange,
            float intensity,
            bool isCentralHearth,
            System.Random rng,
            Color? lightColorOverride = null,
            Color? particleColorOverride = null,
            Material emberMatOverride = null,
            bool compactLowBrazier = false)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            if (isCentralHearth && ctx.LowPoly.CampfireStones.Count > 0)
            {
                GameObject stoneRing = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.CampfireStones, rng));
                stoneRing.transform.SetParent(root.transform, false);
                stoneRing.transform.localScale = Vector3.one * 1.12f;
                StripColliders(stoneRing);
                SetShadowModeRecursive(stoneRing, ShadowCastingMode.On, receiveShadows: true);
                ctx.LowPoly.PlacedInstanceCount++;
            }

            float bowlY = isCentralHearth ? 0.52f : (compactLowBrazier ? 0.72f : 0.82f);
            float baseHeight = isCentralHearth ? 0.44f : (compactLowBrazier ? 0.64f : 0.74f);
            float bowlScale = isCentralHearth ? 0.92f : (compactLowBrazier ? 0.66f : 0.52f);

            GameObject plinth = CreateNoColPrimitive(
                PrimitiveType.Cylinder, "StonePlinth", root.transform,
                new Vector3(0f, baseHeight * 0.5f, 0f), Vector3.zero,
                new Vector3(bowlScale * 0.85f, baseHeight * 0.5f, bowlScale * 0.85f), ctx.MatRuinStone);
            SetShadowModeRecursive(plinth, ShadowCastingMode.On, receiveShadows: true);

            GameObject bowl = CreateNoColPrimitive(
                PrimitiveType.Cylinder, "IronBowl", root.transform,
                new Vector3(0f, bowlY, 0f), Vector3.zero,
                new Vector3(bowlScale, 0.14f, bowlScale), ctx.MatRockDark);
            SetShadowModeRecursive(bowl, ShadowCastingMode.On, receiveShadows: true);

            // Light source core NEVER casts its own shadow!
            GameObject emberBed = CreateNoColPrimitive(
                PrimitiveType.Sphere, "EmberBed", root.transform,
                new Vector3(0f, bowlY + 0.14f, 0f), new Vector3(12f, 35f, 8f),
                new Vector3(bowlScale * 0.68f, 0.24f, bowlScale * 0.68f), emberMatOverride ?? ctx.MatKurganEmber);
            SetShadowModeRecursive(emberBed, ShadowCastingMode.Off, receiveShadows: false);

            GameObject lightGo = new GameObject("KurganEmberLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, bowlY + 0.85f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lightColorOverride ?? new Color(0.64f, 0.35f, 0.16f); // Warm #FF8A3D hue scaled strictly <= 0.65
            light.range = lightRange;
            light.intensity = intensity;
            light.shadows = LightShadows.None;

            AttachBloomSafeEmberParticles(
                root.transform,
                ctx.MatSoftParticle,
                heightOffset: bowlY + 0.20f,
                radius: isCentralHearth ? 0.34f : (compactLowBrazier ? 0.24f : 0.18f),
                rate: isCentralHearth ? 12f : (compactLowBrazier ? 9f : 6f),
                sizeMin: isCentralHearth ? 0.10f : 0.07f,
                sizeMax: isCentralHearth ? 0.22f : 0.16f,
                overrideColor: particleColorOverride);

            EnsureStaticObstacle(root, trunkRadius: isCentralHearth ? 0.85f : (compactLowBrazier ? 0.50f : 0.42f), trunkHeight: bowlY + 0.40f);
        }

        private static void SpawnRunicMilestone(
            BuildContext ctx,
            Transform parent,
            Transform lightingRoot,
            string name,
            Vector3 pos,
            float yaw,
            float height,
            Color lightColor,
            float lightRange,
            float lightIntensity)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float plinthH = Mathf.Min(0.28f, height * 0.22f);
            float shaftH = Mathf.Max(0.65f, height - plinthH);

            CreateNoColPrimitive(
                PrimitiveType.Cube, "SteppedPlinth", root.transform,
                new Vector3(0f, plinthH * 0.5f, 0f), Vector3.zero,
                new Vector3(0.95f, plinthH, 0.72f), ctx.MatRockDark);
            CreateNoColPrimitive(
                PrimitiveType.Cube, "MonolithShaft", root.transform,
                new Vector3(0f, plinthH + shaftH * 0.5f, 0f), new Vector3(0f, 0f, 2.5f),
                new Vector3(0.56f, shaftH, 0.34f), ctx.MatRuinStone);
            CreateNoColPrimitive(
                PrimitiveType.Cube, "RuneInlayBand", root.transform,
                new Vector3(0f, plinthH + shaftH * 0.58f, 0f), new Vector3(0f, 0f, 2.5f),
                new Vector3(0.60f, 0.16f, 0.38f), ctx.MatKurganRune);

            if (lightRange > 0.1f && lightIntensity > 0.05f && lightingRoot != null)
            {
                GameObject lightGo = new GameObject($"{name}_Light");
                lightGo.transform.SetParent(lightingRoot, false);
                lightGo.transform.position = pos + new Vector3(0f, height + 0.45f, 0f);
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = lightColor;
                l.range = lightRange;
                l.intensity = lightIntensity;
                l.shadows = LightShadows.None;
            }

            // Layer 2 monoliths / runic milestones: ShadowCastingMode.Off, receiveShadows = true
            SetShadowModeRecursive(root, ShadowCastingMode.Off, receiveShadows: true);
            EnsureStaticObstacle(root, trunkRadius: height > 1.8f ? 0.65f : 0.45f, trunkHeight: height);
        }

        private static void AttachBloomSafeEmberParticles(
            Transform parent,
            Material softMat,
            float heightOffset,
            float radius,
            float rate,
            float sizeMin,
            float sizeMax,
            Color? overrideColor = null)
        {
            GameObject fxGo = new GameObject("KurganEmbersFX");
            fxGo.transform.SetParent(parent, false);
            fxGo.transform.localPosition = new Vector3(0f, heightOffset, 0f);

            Color baseCol = overrideColor ?? new Color(0.64f, 0.35f, 0.15f, 0.42f);
            Color clampedStart = new Color(
                Mathf.Min(baseCol.r, 0.65f),
                Mathf.Min(baseCol.g, 0.65f),
                Mathf.Min(baseCol.b, 0.65f),
                Mathf.Min(baseCol.a, 0.45f));

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            // Strictly Bloom-safe (RGB <= 0.65, alpha <= 0.45)
            main.startColor = clampedStart;
            main.maxParticles = 28;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = rate;

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 18f;
            sh.radius = radius;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(clampedStart.r, clampedStart.g, clampedStart.b), 0f),
                    new GradientColorKey(new Color(clampedStart.r * 0.85f, clampedStart.g * 0.72f, clampedStart.b * 0.72f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(clampedStart.a, 0.22f),
                    new GradientAlphaKey(0f, 1f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = fxGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (softMat != null) psr.sharedMaterial = softMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
        }

        private static void BuildPathTorchesAndCampfires(BuildContext ctx, Transform lightingRoot, System.Random rng)
        {
            // Beat 0 Start Campfire positioned right-front of Alp (+2.3, 0, 5.4) — Main Menu diorama preserved 100%!
            SpawnCampfire(ctx, lightingRoot, "StartCampfire", new Vector3(2.3f, 0f, 5.4f), 14.5f, 3.4f, rng);

            // 4-Zone Lighting Temperature Storytelling (replaces uniform 9-torch boulevard with distinct emotional zones; Guardrail #3 RGB <= 0.65):
            // Zone 0-1: Warm camp exit farewell before the dark moonlit Beat 1 Scout Choke
            SpawnTorchPost(
                ctx, lightingRoot, "PathTorch_01_CampExit",
                new Vector3(GetPathCenterX(14f) - 3.65f, 0f, 14f),
                lightRange: 11.0f, intensity: 2.7f,
                lightColorOverride: new Color(0.64f, 0.36f, 0.16f),
                particleColorOverride: new Color(0.64f, 0.36f, 0.16f, 0.42f),
                flameMatOverride: ctx.MatKurganEmber);

            // Zone 2: Cold silver-blue ambush exit beacon (deliberately leaves Beat 2 clearing bathed in moonlit mist -> CampfireShrine z=62 pops as warm oasis!)
            SpawnTorchPost(
                ctx, lightingRoot, "PathTorch_02_AmbushGuide",
                new Vector3(GetPathCenterX(55.5f) - 3.85f, 0f, 55.5f),
                lightRange: 10.5f, intensity: 1.95f,
                lightColorOverride: new Color(0.38f, 0.50f, 0.64f),
                particleColorOverride: new Color(0.38f, 0.50f, 0.64f, 0.38f),
                flameMatOverride: ctx.MatKurganRune);

            // Zone 3A: Cold slate marker lighting Beat 3 Trapped Pass before the Warm Kurgan (West) vs Turquoise Kut (East) Twin Fork
            SpawnTorchPost(
                ctx, lightingRoot, "PathTorch_03_TrapPassGuide",
                new Vector3(GetPathCenterX(71f) - 3.35f, 0f, 71f),
                lightRange: 9.5f, intensity: 1.85f,
                lightColorOverride: new Color(0.38f, 0.48f, 0.62f),
                particleColorOverride: new Color(0.38f, 0.48f, 0.62f, 0.38f),
                flameMatOverride: ctx.MatKurganRune);

            // Zone 3B: Cool Orhun turquoise north-shortcut marker framing the east rim where East Kut Sanctuary rejoins the main path
            SpawnTorchPost(
                ctx, lightingRoot, "PathTorch_04_KutExitBeacon",
                new Vector3(GetPathCenterX(94f) + 5.6f, 0f, 94.5f),
                lightRange: 9.5f, intensity: 1.85f,
                lightColorOverride: new Color(0.22f, 0.58f, 0.56f),
                particleColorOverride: new Color(0.24f, 0.60f, 0.58f, 0.38f),
                flameMatOverride: ctx.MatKurganRune);

            // Zone 3C -> 4: Smoldering crimson-amber warning brazier post foreshadowing the Alpha Boss beyond the cold mist gate
            SpawnTorchPost(
                ctx, lightingRoot, "PathTorch_05_BossForeshadow",
                new Vector3(GetPathCenterX(95f) - 3.35f, 0f, 95f),
                lightRange: 10.5f, intensity: 2.25f,
                lightColorOverride: new Color(0.64f, 0.28f, 0.14f),
                particleColorOverride: new Color(0.64f, 0.28f, 0.14f, 0.42f),
                flameMatOverride: ctx.MatKurganEmber);

            // Zone 4: Beat 4 Boss Arena Ceremonial Crimson-Amber Fire Ring (r = 14.5m)
            // North 3 (30/90/150 deg): tall ceremonial torches; South 3 (210/270/330 deg): low camera-safe ember braziers (< 1.0m, ZERO south sightline block!)
            Color bossCrimsonLight = new Color(0.64f, 0.24f, 0.11f);
            Color bossCrimsonFx = new Color(0.64f, 0.26f, 0.12f, 0.42f);
            for (int i = 0; i < 6; i++)
            {
                float angleDeg = 30f + i * 60f;
                float angle = angleDeg * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * 14.5f, 0f, 128f + Mathf.Sin(angle) * 14.5f);
                bool isSouthArc = angleDeg > 180f;
                if (isSouthArc)
                {
                    SpawnKurganEmberBrazier(
                        ctx, lightingRoot, $"ClearingBrazier_{i + 1:00}", pos,
                        lightRange: 15.0f, intensity: 3.1f, isCentralHearth: false, rng: rng,
                        lightColorOverride: bossCrimsonLight,
                        particleColorOverride: bossCrimsonFx,
                        emberMatOverride: ctx.MatKurganEmber,
                        compactLowBrazier: true);
                }
                else
                {
                    SpawnTorchPost(
                        ctx, lightingRoot, $"ClearingTorch_{i + 1:00}", pos,
                        lightRange: 15.5f, intensity: 3.15f,
                        lightColorOverride: bossCrimsonLight,
                        particleColorOverride: bossCrimsonFx,
                        flameMatOverride: ctx.MatKurganEmber);
                }
            }
        }

        // =====================================================================
        // Smart LowPolyNature Prop Spawners (Trees strictly clamped 0.26-0.42x!)
        // =====================================================================
        private static void SpawnPineTree(BuildContext ctx, Transform parent, Vector3 pos, System.Random rng)
        {
            // Clamped strictly to 0.26 - 0.42x (~3.2m - 5.0m tall = 2-3x player height!)
            float scale = 0.26f + (float)rng.NextDouble() * 0.16f;
            float yaw = (float)rng.NextDouble() * 360f;

            GameObject prefab = ctx.LowPoly.Pick(ctx.LowPoly.Pines, rng);
            if (prefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * scale;
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                EnsureStaticObstacle(inst, trunkRadius: 0.45f, trunkHeight: 3.6f);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            GameObject tree = new GameObject("LowPolyPine");
            tree.transform.SetParent(parent, false);
            tree.transform.position = pos;
            tree.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            tree.transform.localScale = Vector3.one * (0.75f + (float)rng.NextDouble() * 0.25f);

            Material foliage = (rng.NextDouble() < 0.55) ? ctx.MatPineDark : ctx.MatPineMid;
            CreateNoColPrimitive(PrimitiveType.Cylinder, "Trunk", tree.transform, new Vector3(0f, 0.95f, 0f), Vector3.zero, new Vector3(0.32f, 0.95f, 0.32f), ctx.MatBark);
            CreateNoColPrimitive(PrimitiveType.Cube, "Tier1", tree.transform, new Vector3(0f, 2.0f, 0f), new Vector3(0f, 22f, 0f), new Vector3(1.85f, 1.15f, 1.85f), foliage);
            CreateNoColPrimitive(PrimitiveType.Cube, "Tier2", tree.transform, new Vector3(0f, 3.0f, 0f), new Vector3(0f, 55f, 0f), new Vector3(1.25f, 1.05f, 1.25f), foliage);
            SetShadowModeRecursive(tree, ShadowCastingMode.Off, receiveShadows: true);
            EnsureStaticObstacle(tree, trunkRadius: 0.45f, trunkHeight: 3.5f);
        }

        private static void SpawnOakTree(BuildContext ctx, Transform parent, Vector3 pos, System.Random rng)
        {
            float scale = 0.26f + (float)rng.NextDouble() * 0.12f;
            float yaw = (float)rng.NextDouble() * 360f;

            GameObject prefab = ctx.LowPoly.Pick(ctx.LowPoly.Oaks, rng);
            if (prefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * scale;
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                EnsureStaticObstacle(inst, trunkRadius: 0.50f, trunkHeight: 3.4f);
                ctx.LowPoly.PlacedInstanceCount++;
            }
        }

        private static void SpawnWitheredTree(BuildContext ctx, Transform parent, Vector3 pos, System.Random rng)
        {
            float scale = 0.28f + (float)rng.NextDouble() * 0.12f;
            float yaw = (float)rng.NextDouble() * 360f;

            GameObject prefab = ctx.LowPoly.Pick(ctx.LowPoly.WitheredTrees, rng);
            if (prefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * scale;
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                EnsureStaticObstacle(inst, trunkRadius: 0.42f, trunkHeight: 3.4f);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            GameObject tree = new GameObject("WitheredTree");
            tree.transform.SetParent(parent, false);
            tree.transform.position = pos;
            tree.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            CreateNoColPrimitive(PrimitiveType.Cylinder, "DeadTrunk", tree.transform, new Vector3(0f, 1.4f, 0f), new Vector3(0f, 0f, 7f), new Vector3(0.30f, 1.4f, 0.30f), ctx.MatWitheredWood);
            SetShadowModeRecursive(tree, ShadowCastingMode.Off, receiveShadows: true);
            EnsureStaticObstacle(tree, trunkRadius: 0.42f, trunkHeight: 3.0f);
        }

        private static void SpawnBoulder(BuildContext ctx, Transform parent, Vector3 pos, System.Random rng, float scaleOverride = -1f, bool castShadows = false)
        {
            float scale = scaleOverride > 0f ? scaleOverride : (0.55f + (float)rng.NextDouble() * 0.42f);
            float yaw = (float)rng.NextDouble() * 360f;
            ShadowCastingMode castMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;

            bool usePile = scaleOverride < 0f && rng.NextDouble() < 0.25 && ctx.LowPoly.RockPiles.Count > 0;
            GameObject prefab = usePile
                ? ctx.LowPoly.Pick(ctx.LowPoly.RockPiles, rng)
                : ctx.LowPoly.Pick(ctx.LowPoly.Rocks, rng);

            if (prefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * scale;
                SetShadowModeRecursive(inst, castMode, receiveShadows: true);
                EnsureStaticObstacle(inst, trunkRadius: 0.85f * scale, trunkHeight: 1.4f);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            GameObject rock = new GameObject("ForestBoulder");
            rock.transform.SetParent(parent, false);
            rock.transform.position = pos;
            rock.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            rock.transform.localScale = Vector3.one * scale;
            CreateNoColPrimitive(PrimitiveType.Cube, "RockMain", rock.transform, new Vector3(0f, 0.50f, 0f), new Vector3(12f, 28f, -9f), new Vector3(1.4f, 1.1f, 1.25f), ctx.MatRockDark);
            SetShadowModeRecursive(rock, castMode, receiveShadows: true);
            EnsureStaticObstacle(rock, trunkRadius: 0.82f, trunkHeight: 1.3f);
        }

        /// <summary>
        /// Low-height (&lt; 1.2m) props safe for South camera sightline borders (ALL ShadowCastingMode.Off):
        /// Rocks, Bushes, Ferns, TreeStumps, TreeLogs, Grass, and Mushrooms.
        /// </summary>
        private static void SpawnLowUndergrowthProp(BuildContext ctx, Transform parent, Vector3 pos, System.Random rng)
        {
            float yaw = (float)rng.NextDouble() * 360f;
            double pick = rng.NextDouble();

            if (pick < 0.22)
            {
                SpawnBoulder(ctx, parent, pos, rng, scaleOverride: 0.48f + (float)rng.NextDouble() * 0.28f, castShadows: false);
                return;
            }

            if (pick < 0.42 && ctx.LowPoly.Bushes.Count > 0)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Bushes, rng));
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * (0.55f + (float)rng.NextDouble() * 0.32f);
                StripColliders(inst);
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            if (pick < 0.60 && ctx.LowPoly.Ferns.Count > 0)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Ferns, rng));
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * (0.80f + (float)rng.NextDouble() * 0.35f);
                StripColliders(inst);
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: false);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            if (pick < 0.76 && (ctx.LowPoly.TreeStumps.Count > 0 || ctx.LowPoly.TreeLogs.Count > 0))
            {
                GameObject woodPrefab = (rng.NextDouble() < 0.55 && ctx.LowPoly.TreeStumps.Count > 0)
                    ? ctx.LowPoly.Pick(ctx.LowPoly.TreeStumps, rng)
                    : ctx.LowPoly.Pick(ctx.LowPoly.TreeLogs, rng);
                if (woodPrefab != null)
                {
                    GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(woodPrefab);
                    inst.transform.SetParent(parent, false);
                    inst.transform.position = pos;
                    inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    inst.transform.localScale = Vector3.one * (0.55f + (float)rng.NextDouble() * 0.25f);
                    SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: true);
                    EnsureStaticObstacle(inst, trunkRadius: 0.55f, trunkHeight: 0.9f);
                    ctx.LowPoly.PlacedInstanceCount++;
                    return;
                }
            }

            if (ctx.LowPoly.Mushrooms.Count > 0)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LowPoly.Pick(ctx.LowPoly.Mushrooms, rng));
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = Vector3.one * (0.80f + (float)rng.NextDouble() * 0.35f);
                StripColliders(inst);
                SetShadowModeRecursive(inst, ShadowCastingMode.Off, receiveShadows: false);
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            GameObject bush = new GameObject("ForestBush");
            bush.transform.SetParent(parent, false);
            bush.transform.position = pos;
            CreateNoColPrimitive(PrimitiveType.Sphere, "LeafA", bush.transform, new Vector3(0f, 0.38f, 0f), Vector3.zero, new Vector3(1.0f, 0.72f, 0.95f), ctx.MatBush);
            SetShadowModeRecursive(bush, ShadowCastingMode.Off, receiveShadows: true);
        }

        private static void SpawnRuinWall(
            BuildContext ctx,
            Transform parent,
            string name,
            Vector3 pos,
            float yaw,
            System.Random rng,
            float scaleOverride = 1.0f,
            bool castShadows = false,
            float yScaleOverride = -1f)
        {
            ShadowCastingMode castMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            float scaleY = yScaleOverride > 0f ? yScaleOverride : scaleOverride;
            float obstacleHeight = yScaleOverride > 0f ? Mathf.Min(1.35f, 2.2f * yScaleOverride) : 2.2f;

            GameObject wallPrefab = ctx.LowPoly.Pick(ctx.LowPoly.RuinedWalls, rng);
            if (wallPrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab);
                inst.name = name;
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                inst.transform.localScale = new Vector3(scaleOverride, scaleY, scaleOverride);
                SetShadowModeRecursive(inst, castMode, receiveShadows: true);
                EnsureBoxObstacle(inst, new Vector3(3.6f * scaleOverride, obstacleHeight, 0.85f), new Vector3(0f, obstacleHeight * 0.5f, 0f));
                ctx.LowPoly.PlacedInstanceCount++;
                return;
            }

            GameObject wall = new GameObject(name);
            wall.transform.SetParent(parent, false);
            wall.transform.position = pos;
            wall.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            float fallbackHeight = yScaleOverride > 0f ? Mathf.Min(1.25f, 1.8f * yScaleOverride) : 1.8f;
            CreateNoColPrimitive(PrimitiveType.Cube, "WallBase", wall.transform, new Vector3(0f, fallbackHeight * 0.5f, 0f), Vector3.zero, new Vector3(4.0f * scaleOverride, fallbackHeight, 0.72f), ctx.MatRuinStone);
            SetShadowModeRecursive(wall, castMode, receiveShadows: true);
            EnsureBoxObstacle(wall, new Vector3(4.0f * scaleOverride, obstacleHeight, 0.85f), new Vector3(0f, obstacleHeight * 0.5f, 0f));
        }

        private static void SpawnCampfire(BuildContext ctx, Transform parent, string name, Vector3 pos, float lightRange, float intensity, System.Random rng)
        {
            GameObject fireRoot = new GameObject(name);
            fireRoot.transform.SetParent(parent, false);
            fireRoot.transform.position = pos;

            GameObject firePrefab = ctx.LowPoly.Pick(ctx.LowPoly.Campfires, rng);
            if (firePrefab != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(firePrefab);
                inst.transform.SetParent(fireRoot.transform, false);
                StripColliders(inst);
                SetShadowModeRecursive(inst, ShadowCastingMode.On, receiveShadows: true);
                ctx.LowPoly.PlacedInstanceCount++;
            }
            else
            {
                GameObject logA = CreateNoColPrimitive(PrimitiveType.Cylinder, "LogA", fireRoot.transform, new Vector3(0f, 0.16f, 0f), new Vector3(90f, 35f, 0f), new Vector3(0.16f, 0.55f, 0.16f), ctx.MatTorchWood);
                SetShadowModeRecursive(logA, ShadowCastingMode.On, receiveShadows: true);
                GameObject flameCore = CreateNoColPrimitive(PrimitiveType.Cube, "FlameCore", fireRoot.transform, new Vector3(0f, 0.42f, 0f), new Vector3(25f, 45f, 18f), new Vector3(0.42f, 0.58f, 0.42f), ctx.MatCampfireEmber);
                SetShadowModeRecursive(flameCore, ShadowCastingMode.Off, receiveShadows: false);
            }

            GameObject lightGo = new GameObject("CampfireLight");
            lightGo.transform.SetParent(fireRoot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1.0f, 0.60f, 0.24f);
            light.range = lightRange;
            light.intensity = intensity;
            light.shadows = LightShadows.None;

            // Rising soft warm embers + subtle flame core particles (kills lifeless static campfires!)
            AttachFireParticles(fireRoot.transform, ctx.MatSoftParticle, heightOffset: 0.35f, radius: 0.38f, rate: 14f, sizeMin: 0.12f, sizeMax: 0.26f);

            EnsureStaticObstacle(fireRoot, trunkRadius: 0.75f, trunkHeight: 1.0f);
        }

        private static void SpawnTorchPost(
            BuildContext ctx,
            Transform parent,
            string name,
            Vector3 pos,
            float lightRange = 11.5f,
            float intensity = 2.45f,
            Color? lightColorOverride = null,
            Color? particleColorOverride = null,
            Material flameMatOverride = null)
        {
            GameObject torch = new GameObject(name);
            torch.transform.SetParent(parent, false);
            torch.transform.position = pos;

            // Layer 1 base anchors cast clean grounding shadow; flame visual NEVER casts shadow!
            GameObject post = CreateNoColPrimitive(PrimitiveType.Cylinder, "Post", torch.transform, new Vector3(0f, 0.95f, 0f), Vector3.zero, new Vector3(0.15f, 0.95f, 0.15f), ctx.MatTorchWood);
            SetShadowModeRecursive(post, ShadowCastingMode.On, receiveShadows: true);

            GameObject bowl = CreateNoColPrimitive(PrimitiveType.Cylinder, "BrazierBowl", torch.transform, new Vector3(0f, 1.92f, 0f), Vector3.zero, new Vector3(0.40f, 0.11f, 0.40f), ctx.MatRockDark);
            SetShadowModeRecursive(bowl, ShadowCastingMode.On, receiveShadows: true);

            GameObject flameCore = CreateNoColPrimitive(PrimitiveType.Sphere, "TorchFlameCore", torch.transform, new Vector3(0f, 2.12f, 0f), Vector3.zero, new Vector3(0.24f, 0.30f, 0.24f), flameMatOverride ?? ctx.MatKurganEmber);
            SetShadowModeRecursive(flameCore, ShadowCastingMode.Off, receiveShadows: false);

            GameObject lightGo = new GameObject("TorchLight");
            lightGo.transform.SetParent(torch.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lightColorOverride ?? new Color(0.64f, 0.36f, 0.16f);
            light.range = lightRange;
            light.intensity = intensity;
            light.shadows = LightShadows.None;

            // Bloom-safe rising sparks on every torch brazier
            AttachFireParticles(torch.transform, ctx.MatSoftParticle, heightOffset: 2.15f, radius: 0.16f, rate: 8f, sizeMin: 0.08f, sizeMax: 0.18f, overrideColor: particleColorOverride);

            EnsureStaticObstacle(torch, trunkRadius: 0.30f, trunkHeight: 2.0f);
        }

        private static void AttachFireParticles(
            Transform parent,
            Material softMat,
            float heightOffset,
            float radius,
            float rate,
            float sizeMin,
            float sizeMax,
            Color? overrideColor = null)
        {
            GameObject fxGo = new GameObject("FireEmbersFX");
            fxGo.transform.SetParent(parent, false);
            fxGo.transform.localPosition = new Vector3(0f, heightOffset, 0f);

            Color rawCol = overrideColor ?? new Color(0.64f, 0.36f, 0.16f, 0.42f);
            Color safeCol = new Color(
                Mathf.Min(rawCol.r, 0.65f),
                Mathf.Min(rawCol.g, 0.65f),
                Mathf.Min(rawCol.b, 0.65f),
                Mathf.Min(rawCol.a, 0.45f));

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 2.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = safeCol;
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = rate;

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 16f;
            sh.radius = radius;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(safeCol.r, safeCol.g, safeCol.b), 0f),
                    new GradientColorKey(new Color(safeCol.r * 0.85f, safeCol.g * 0.72f, safeCol.b * 0.70f), 1f)
                },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(safeCol.a, 0.2f), new GradientAlphaKey(0f, 1f) });
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = fxGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (softMat != null) psr.sharedMaterial = softMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
        }

        private static ParticleSystem CreateOneShotBurstParticles(
            Transform parent,
            string name,
            Material softMat,
            Color color,
            float radius,
            int burstCount)
        {
            GameObject fxGo = new GameObject(name);
            fxGo.transform.SetParent(parent, false);
            fxGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
            // Strictly Bloom-safe clamp (Guardrail #3: RGB <= 0.65, alpha <= 0.45)
            main.startColor = new Color(
                Mathf.Min(color.r, 0.65f),
                Mathf.Min(color.g, 0.65f),
                Mathf.Min(color.b, 0.65f),
                Mathf.Min(color.a, 0.45f));
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;

            ParticleSystemRenderer psr = fxGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (softMat != null) psr.sharedMaterial = softMat;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            return ps;
        }

        private static void BuildAmbientForestParticles(BuildContext ctx, Transform envRoot)
        {
            GameObject atmoRoot = new GameObject("ForestAtmosphereFX");
            atmoRoot.transform.SetParent(envRoot, false);

            // 1. Subtle drifting forest fireflies across the 140m trail (Guardrail #3 Bloom-safe RGB <= 0.65, alpha <= 0.45)
            GameObject firefliesGo = new GameObject("ForestFireflies");
            firefliesGo.transform.SetParent(atmoRoot.transform, false);
            firefliesGo.transform.position = new Vector3(0f, 1.8f, 68f);

            ParticleSystem ff = firefliesGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule ffMain = ff.main;
            ffMain.prewarm = true;
            ffMain.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            ffMain.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
            ffMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            ffMain.startColor = new Color(0.56f, 0.64f, 0.38f, 0.42f);
            ffMain.maxParticles = 90;

            ParticleSystem.EmissionModule ffEm = ff.emission;
            ffEm.rateOverTime = 14f;

            ParticleSystem.ShapeModule ffSh = ff.shape;
            ffSh.shapeType = ParticleSystemShapeType.Box;
            ffSh.scale = new Vector3(46f, 2.2f, 140f);

            ParticleSystemRenderer ffRend = firefliesGo.GetComponent<ParticleSystemRenderer>();
            if (ffRend != null)
            {
                if (ctx.MatSoftParticle != null) ffRend.sharedMaterial = ctx.MatSoftParticle;
                ffRend.shadowCastingMode = ShadowCastingMode.Off;
                ffRend.receiveShadows = false;
            }

            // 2. Low-lying drifting ground mist wisps
            GameObject mistGo = new GameObject("GroundMistWisps");
            mistGo.transform.SetParent(atmoRoot.transform, false);
            mistGo.transform.position = new Vector3(0f, 0.55f, 68f);

            ParticleSystem mist = mistGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule mistMain = mist.main;
            mistMain.prewarm = true;
            mistMain.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 10.0f);
            mistMain.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            mistMain.startSize = new ParticleSystem.MinMaxCurve(3.4f, 5.8f);
            mistMain.startColor = new Color(0.28f, 0.42f, 0.48f, 0.085f);
            mistMain.maxParticles = 45;

            ParticleSystem.EmissionModule mistEm = mist.emission;
            mistEm.rateOverTime = 5f;

            ParticleSystem.ShapeModule mistSh = mist.shape;
            mistSh.shapeType = ParticleSystemShapeType.Box;
            mistSh.scale = new Vector3(44f, 0.6f, 138f);

            ParticleSystemRenderer mistRend = mistGo.GetComponent<ParticleSystemRenderer>();
            if (mistRend != null)
            {
                if (ctx.MatSoftMistParticle != null) mistRend.sharedMaterial = ctx.MatSoftMistParticle;
                mistRend.shadowCastingMode = ShadowCastingMode.Off;
                mistRend.receiveShadows = false;
            }

            // 3. Dedicated warm amber ember/firefly drift inside Kadim Kurgan Side Pocket (strictly Bloom-safe RGB <= 0.65, alpha <= 0.45)
            Vector3 kurganCenter = GetKurganPocketCenter();
            GameObject kurganFxGo = new GameObject("KurganEmberFireflies");
            kurganFxGo.transform.SetParent(atmoRoot.transform, false);
            kurganFxGo.transform.position = kurganCenter + new Vector3(0f, 1.45f, 0f);

            ParticleSystem kff = kurganFxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule kffMain = kff.main;
            kffMain.prewarm = true;
            kffMain.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.0f);
            kffMain.startSpeed = new ParticleSystem.MinMaxCurve(0.10f, 0.28f);
            kffMain.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
            kffMain.startColor = new Color(0.62f, 0.44f, 0.20f, 0.42f);
            kffMain.maxParticles = 30;

            ParticleSystem.EmissionModule kffEm = kff.emission;
            kffEm.rateOverTime = 6f;

            ParticleSystem.ShapeModule kffSh = kff.shape;
            kffSh.shapeType = ParticleSystemShapeType.Box;
            kffSh.scale = new Vector3(12f, 2.0f, 12f);

            ParticleSystemRenderer kffRend = kurganFxGo.GetComponent<ParticleSystemRenderer>();
            if (kffRend != null)
            {
                if (ctx.MatSoftParticle != null) kffRend.sharedMaterial = ctx.MatSoftParticle;
                kffRend.shadowCastingMode = ShadowCastingMode.Off;
                kffRend.receiveShadows = false;
            }

            // 4. Cold silver-blue ground mist enveloping Beat 2 Wolf Ambush Clearing (Zone 2 atmosphere contrast before Campfire oasis)
            GameObject beat2MistGo = new GameObject("Beat2AmbushMist");
            beat2MistGo.transform.SetParent(atmoRoot.transform, false);
            beat2MistGo.transform.position = new Vector3(GetPathCenterX(45f), 0.50f, 45.5f);

            ParticleSystem b2Mist = beat2MistGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule b2Main = b2Mist.main;
            b2Main.prewarm = true;
            b2Main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
            b2Main.startSpeed = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
            b2Main.startSize = new ParticleSystem.MinMaxCurve(3.4f, 5.6f);
            b2Main.startColor = new Color(0.26f, 0.38f, 0.52f, 0.11f);
            b2Main.maxParticles = 26;

            ParticleSystem.EmissionModule b2Em = b2Mist.emission;
            b2Em.rateOverTime = 4.0f;

            ParticleSystem.ShapeModule b2Sh = b2Mist.shape;
            b2Sh.shapeType = ParticleSystemShapeType.Box;
            b2Sh.scale = new Vector3(18f, 0.6f, 16f);

            ParticleSystemRenderer b2Rend = beat2MistGo.GetComponent<ParticleSystemRenderer>();
            if (b2Rend != null)
            {
                if (ctx.MatSoftMistParticle != null) b2Rend.sharedMaterial = ctx.MatSoftMistParticle;
                b2Rend.shadowCastingMode = ShadowCastingMode.Off;
                b2Rend.receiveShadows = false;
            }

            // 5. Cool moonlit ground mist drift at Beat 4 Boss Clearing narrow threshold gate (z = 112.5)
            GameObject clearingMistGo = new GameObject("ClearingThresholdMist");
            clearingMistGo.transform.SetParent(atmoRoot.transform, false);
            clearingMistGo.transform.position = new Vector3(GetPathCenterX(112.5f), 0.52f, 112.5f);

            ParticleSystem cMist = clearingMistGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule cMistMain = cMist.main;
            cMistMain.prewarm = true;
            cMistMain.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
            cMistMain.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            cMistMain.startSize = new ParticleSystem.MinMaxCurve(3.2f, 5.4f);
            cMistMain.startColor = new Color(0.26f, 0.38f, 0.50f, 0.11f);
            cMistMain.maxParticles = 28;

            ParticleSystem.EmissionModule cMistEm = cMist.emission;
            cMistEm.rateOverTime = 4.2f;

            ParticleSystem.ShapeModule cMistSh = cMist.shape;
            cMistSh.shapeType = ParticleSystemShapeType.Box;
            cMistSh.scale = new Vector3(18f, 0.6f, 12f);

            ParticleSystemRenderer cMistRend = clearingMistGo.GetComponent<ParticleSystemRenderer>();
            if (cMistRend != null)
            {
                if (ctx.MatSoftMistParticle != null) cMistRend.sharedMaterial = ctx.MatSoftMistParticle;
                cMistRend.shadowCastingMode = ShadowCastingMode.Off;
                cMistRend.receiveShadows = false;
            }
        }

        private static void CreateBoundaryWall(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.layer = _layerObstacle;

            BoxCollider col = go.AddComponent<BoxCollider>();
            col.size = size;

            NavMeshModifier mod = go.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;
        }

        private static void EnsureStaticObstacle(GameObject go, float trunkRadius, float trunkHeight)
        {
            SetLayerRecursive(go, _layerObstacle);

            if (!HasEnabledCollider(go))
            {
                CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
                cc.radius = trunkRadius;
                cc.height = trunkHeight;
                cc.center = new Vector3(0f, trunkHeight * 0.5f, 0f);
            }

            NavMeshModifier mod = go.GetComponent<NavMeshModifier>();
            if (mod == null) mod = go.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;
        }

        private static void EnsureBoxObstacle(GameObject go, Vector3 size, Vector3 center)
        {
            SetLayerRecursive(go, _layerObstacle);

            if (!HasEnabledCollider(go))
            {
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = size;
                bc.center = center;
            }

            NavMeshModifier mod = go.GetComponent<NavMeshModifier>();
            if (mod == null) mod = go.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = GetNotWalkableArea();
            mod.applyToChildren = true;
        }

        private static bool HasEnabledCollider(GameObject go)
        {
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i].enabled)
                {
                    return true;
                }
            }
            return false;
        }

        // =====================================================================
        // Gameplay Spawners
        // =====================================================================
        private static void SpawnLoreSign(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw, LoreSignDataSO loreData)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LoreSignPrefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            LoreSign sign = go.GetComponent<LoreSign>();
            SerializedObject so = new SerializedObject(sign);
            SetObjProp(so, "data", loreData);
            so.ApplyModifiedPropertiesWithoutUndo();

            Light l = go.GetComponentInChildren<Light>();
            if (l != null && loreData != null)
            {
                l.color = loreData.runeColor;
                PrefabUtility.RecordPrefabInstancePropertyModifications(l);
            }
        }

        private static void SpawnTrap(BuildContext ctx, Transform parent, string name, Vector3 pos)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(ctx.PathTrapPrefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
        }

        private static void SpawnBarricade(BuildContext ctx, Transform parent, string name, Vector3 pos, float yaw)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(ctx.BarricadePrefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private static void SpawnLoot(BuildContext ctx, Transform parent, string name, Vector3 pos, LootItemSO itemData)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(ctx.LootPickupPrefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            LootPickup pickup = go.GetComponent<LootPickup>();
            SerializedObject so = new SerializedObject(pickup);
            SetObjProp(so, "item", itemData);
            so.ApplyModifiedPropertiesWithoutUndo();

            Light l = go.GetComponentInChildren<Light>();
            if (l != null && itemData != null)
            {
                l.color = itemData.tintColor;
                PrefabUtility.RecordPrefabInstancePropertyModifications(l);
            }
        }

        private static void SpawnJackalWithPatrol(
            BuildContext ctx,
            Transform parent,
            bool isAlpha,
            string name,
            Vector3 spawnPos,
            Vector3[] waypointPositions)
        {
            GameObject prefab = isAlpha ? ctx.AlphaJackalPrefab : ctx.JackalPrefab;
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = spawnPos;

            GameObject wpGroup = new GameObject($"{name}_Waypoints");
            wpGroup.transform.SetParent(parent, false);

            Transform[] wps = new Transform[waypointPositions.Length];
            for (int i = 0; i < waypointPositions.Length; i++)
            {
                GameObject wp = new GameObject($"WP_{i + 1}");
                wp.transform.SetParent(wpGroup.transform, false);
                wp.transform.position = waypointPositions[i];
                wps[i] = wp.transform;
            }

            JackalAI ai = go.GetComponent<JackalAI>();
            SerializedObject so = new SerializedObject(ai);
            SetObjArrayProp(so, "patrolWaypoints", wps);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // Official Unity NavMeshSurface Bake & Persistence
        // =====================================================================
        private static void BakeAndPersistNavMesh(GameObject walkableRoot)
        {
            NavMeshSurface surface = walkableRoot.GetComponent<NavMeshSurface>();
            if (surface == null)
            {
                surface = walkableRoot.AddComponent<NavMeshSurface>();
            }

            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = (1 << _layerGround) | (1 << _layerObstacle);
            surface.ignoreNavMeshAgent = true;
            surface.ignoreNavMeshObstacle = true;
            surface.defaultArea = 0;

            Physics.SyncTransforms();
            surface.BuildNavMesh();

            if (surface.navMeshData == null)
            {
                throw new InvalidOperationException("[IssizOrmanSceneBuilder] NavMeshSurface.BuildNavMesh() produced null navMeshData!");
            }

            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath) != null)
            {
                AssetDatabase.DeleteAsset(NavMeshAssetPath);
            }

            NavMeshData bakedData = surface.navMeshData;
            AssetDatabase.CreateAsset(bakedData, NavMeshAssetPath);
            AssetDatabase.SaveAssets();

            NavMeshData persisted = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            if (persisted == null)
            {
                throw new InvalidOperationException($"[IssizOrmanSceneBuilder] Failed to persist NavMeshData to '{NavMeshAssetPath}'.");
            }

            surface.navMeshData = persisted;
            surface.RemoveData();
            surface.AddData();
            EditorUtility.SetDirty(surface);

            // Refresh all NavMeshLinks after baking so they bind cleanly to the persisted NavMeshData
            NavMeshLink[] links = UnityEngine.Object.FindObjectsByType<NavMeshLink>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < links.Length; i++)
            {
                if (links[i] != null)
                {
                    links[i].UpdateLink();
                    EditorUtility.SetDirty(links[i]);
                }
            }
        }

        // =====================================================================
        // Main Camera (51° Isometric Follow + CameraOcclusionFader + PixelateToggle)
        // =====================================================================
        private static PixelateToggle BuildMainCamera(Transform playerTransform)
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.106f, 0.161f, 0.204f, 1f); // Matches linear blue-teal fog!
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.25f;
            cam.farClipPlane = 165f;

            UniversalAdditionalCameraData urpCam = camGo.GetComponent<UniversalAdditionalCameraData>();
            if (urpCam == null)
            {
                urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            }
            urpCam.renderPostProcessing = true;

            camGo.AddComponent<AudioListener>();

            CameraFollow3D follow = camGo.AddComponent<CameraFollow3D>();
            follow.target = playerTransform;
            follow.offset = new Vector3(0f, 10.5f, -9.2f);
            follow.pitchAngle = 51f;
            follow.yawAngle = 0f;
            follow.smoothTime = 0.14f;
            follow.lockRotationToPitch = true;
            follow.lookAheadDistance = 1.2f;
            follow.enableMenuDiorama = true;

            // Start at low-angle diorama camera in Edit Mode / Main Menu preview
            camGo.transform.position = playerTransform.position + follow.menuCameraOffset;
            camGo.transform.LookAt(playerTransform.position + follow.menuLookTargetOffset);

            // Attach CameraOcclusionFader so any edge canopy hides cleanly via Renderer.enabled = false + cached WorldBounds (zero ghost shadows)
            CameraOcclusionFader fader = camGo.AddComponent<CameraOcclusionFader>();
            fader.target = playerTransform;
            fader.occluderLayers = 1 << _layerObstacle;
            fader.castRadius = 0.9f;
            fader.useCanopyBoundsFallback = true;
            fader.restoreDelay = 0.10f;

            PixelateToggle pixelToggle = camGo.AddComponent<PixelateToggle>();
            pixelToggle.startInPixelMode = false;
            pixelToggle.pixelRenderScale = 0.40f;
            pixelToggle.enableF2Hotkey = true;

            return pixelToggle;
        }

        private static GameManager BuildGameSystems(GameObject player)
        {
            GameObject sysRoot = new GameObject("GameSystems");

            GameManager gm = sysRoot.AddComponent<GameManager>();
            SerializedObject gmSo = new SerializedObject(gm);
            SetObjProp(gmSo, "playerTransform", player.transform);
            SetObjProp(gmSo, "playerHealth", player.GetComponent<HealthComponent>());
            SetIntProp(gmSo, "totalLoreSigns", 1);
            gmSo.ApplyModifiedPropertiesWithoutUndo();

            sysRoot.AddComponent<HitStopManager>();
            AudioManager audioManager = sysRoot.AddComponent<AudioManager>();
            AutoWirePredatorAudioClips(audioManager);

            GameObject howlGo = new GameObject("AmbientHowlEmitter");
            howlGo.transform.SetParent(sysRoot.transform, false);
            howlGo.AddComponent<AudioSource>();
            howlGo.AddComponent<AmbientHowlEmitter>();

            return gm;
        }

        private static void AutoWirePredatorAudioClips(AudioManager audioManager)
        {
            if (audioManager == null)
            {
                return;
            }

            const string sfxFolder = "Assets/_Project/Audio/SFX";
            if (!AssetDatabase.IsValidFolder(sfxFolder))
            {
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { sfxFolder });
            if (guids == null || guids.Length == 0)
            {
                return;
            }

            List<AudioClip> clips = new List<AudioClip>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                {
                    clips.Add(clip);
                }
            }

            if (clips.Count == 0)
            {
                return;
            }

            SerializedObject audioSo = new SerializedObject(audioManager);
            WireMatchingClips(audioSo, "wolfGrowlWarnClips", clips, "Wolf_Growl_Warn");
            WireMatchingClips(audioSo, "wolfSnarlTelegraphClips", clips, "Wolf_Snarl_Telegraph");
            WireMatchingClips(audioSo, "wolfBiteSnapClips", clips, "Wolf_Bite_Snap");
            WireMatchingClips(audioSo, "wolfPounceWhooshClips", clips, "Wolf_Pounce_Whoosh");
            WireMatchingClips(audioSo, "wolfHitYelpClips", clips, "Wolf_Hit_Yelp");
            WireMatchingClips(audioSo, "wolfDeathWhimperClips", clips, "Wolf_Death_Whimper");
            WireMatchingClips(audioSo, "alphaHowlCommandClips", clips, "Alpha_Howl_Command");
            WireMatchingClips(audioSo, "wolfPawDirtClips", clips, "Footstep_Paw_Dirt");
            audioSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireMatchingClips(SerializedObject audioSo, string propName, List<AudioClip> allClips, string token)
        {
            List<UnityEngine.Object> matched = new List<UnityEngine.Object>();
            for (int i = 0; i < allClips.Count; i++)
            {
                AudioClip clip = allClips[i];
                if (clip != null && clip.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matched.Add(clip);
                }
            }

            if (matched.Count > 0 && audioSo.FindProperty(propName) != null)
            {
                SetObjArrayProp(audioSo, propName, matched.ToArray());
            }
        }

        private static void BuildEventSystem()
        {
            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            ObjectFactory.AddComponent<InputSystemUIInputModule>(esGo);
        }

        // =====================================================================
        // Handcrafted Orhun / Yenisey Responsive uGUI ForestCanvas (6 Panels)
        // =====================================================================
        private static void BuildForestCanvas(GameManager gm, GameObject player, PixelateToggle pixelToggle)
        {
            // Verified SIL OFL Turkish-glyph fonts (Cinzel + Alegreya, ZERO Arial/LegacyRuntime!)
            Font fontDisplayBold = UIAssetImporter.LoadFont("Cinzel-Bold");
            Font fontDisplaySemi = UIAssetImporter.LoadFont("Cinzel-SemiBold");
            Font fontBodyReg = UIAssetImporter.LoadFont("Alegreya-Regular");
            Font fontBodyBold = UIAssetImporter.LoadFont("Alegreya-Bold");
            Font fontBodyItalic = UIAssetImporter.LoadFont("Alegreya-Italic");

            // Handcrafted 9-slice frames, bars, ornaments & icons
            Sprite spStonePanel = UIAssetImporter.LoadSprite("ui_frame_stone_panel");
            Sprite spLoreTablet = UIAssetImporter.LoadSprite("ui_frame_lore_tablet");
            Sprite spHudBar = UIAssetImporter.LoadSprite("ui_frame_hud_bar");
            Sprite spBarHp = UIAssetImporter.LoadSprite("ui_bar_fill_hp");
            Sprite spBarDash = UIAssetImporter.LoadSprite("ui_bar_fill_dash");
            Sprite spBtnIron = UIAssetImporter.LoadSprite("ui_btn_iron");
            Sprite spBtnPrimary = UIAssetImporter.LoadSprite("ui_btn_primary");
            Sprite spSlotFrame = UIAssetImporter.LoadSprite("ui_slot_frame");
            Sprite spKeycap = UIAssetImporter.LoadSprite("ui_keycap");
            Sprite spPromptPill = UIAssetImporter.LoadSprite("ui_prompt_pill");
            Sprite spDivider = UIAssetImporter.LoadSprite("ui_divider_orhun");
            Sprite spVignette = UIAssetImporter.LoadSprite("ui_vignette_edge");

            Sprite icHealth = UIAssetImporter.LoadSprite("icon_health_crest");
            Sprite icDash = UIAssetImporter.LoadSprite("icon_dash_wing");
            Sprite icPotion = UIAssetImporter.LoadSprite("icon_potion_flask");
            Sprite icFang = UIAssetImporter.LoadSprite("icon_wolf_fang");
            Sprite icRunestone = UIAssetImporter.LoadSprite("icon_runestone");
            Sprite icRelic = UIAssetImporter.LoadSprite("icon_sacred_relic");

            // Orhun / Yenisey palette
            Color emberGold = new Color(0.851f, 0.608f, 0.263f, 1f);  // #D99B43
            Color boneText = new Color(0.918f, 0.878f, 0.800f, 1f);   // #EAE0CC
            Color mutedText = new Color(0.659f, 0.612f, 0.537f, 1f);  // #A89C89
            Color runeTeal = new Color(0.310f, 0.659f, 0.627f, 1f);   // #4FA8A0
            Color scrimModal = new Color(0.027f, 0.024f, 0.020f, 0.74f);
            Color scrimEnd = new Color(0.024f, 0.020f, 0.020f, 0.80f);

            GameObject canvasGo = new GameObject("ForestCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            ForestUIManager uiMgr = canvasGo.AddComponent<ForestUIManager>();

            // -----------------------------------------------------------------
            // 1. MainMenuPanel — Left-Third Layout Over Living Campfire Diorama
            //    (Frames Alp + glowing StartCampfire cleanly on the right third!)
            // -----------------------------------------------------------------
            GameObject mainMenuPanel = CreateFullscreenPanel(canvasGo.transform, "MainMenuPanel", Color.clear, raycastTarget: true);
            CreateFullscreenSprite(mainMenuPanel.transform, "VignetteBackdrop", spVignette, new Color(1f, 1f, 1f, 0.72f), raycastTarget: true);

            // Soft dark left-third vertical backdrop scrim so title & buttons pop without hiding the campfire diorama
            GameObject leftScrim = new GameObject("LeftScrim");
            leftScrim.transform.SetParent(mainMenuPanel.transform, false);
            RectTransform scrimRt = leftScrim.AddComponent<RectTransform>();
            scrimRt.anchorMin = new Vector2(0f, 0f);
            scrimRt.anchorMax = new Vector2(0f, 1f);
            scrimRt.pivot = new Vector2(0f, 0.5f);
            scrimRt.sizeDelta = new Vector2(680f, 0f);
            scrimRt.anchoredPosition = Vector2.zero;
            Image scrimImg = leftScrim.AddComponent<Image>();
            scrimImg.color = new Color(0.03f, 0.025f, 0.022f, 0.68f);
            scrimImg.raycastTarget = false;

            CreateUIText(mainMenuPanel.transform, "Title", "ISSIZ ORMAN", fontDisplayBold, 62, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(540f, 84f), new Vector2(356f, 204f), shadowAlpha: 0.90f);

            CreateUIIcon(mainMenuPanel.transform, "TitleDivider", spDivider, Color.white,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(380f, 20f), new Vector2(356f, 146f));

            CreateUIText(mainMenuPanel.transform, "Subtitle", "Bozkırın Gölgesi — Kadim Patika", fontBodyItalic, 23, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(520f, 36f), new Vector2(356f, 108f));

            Button startBtn = CreateForgedButton(mainMenuPanel.transform, "StartButton", "OYUNA BAŞLA", fontDisplayBold, 23, spBtnPrimary, boneText,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(316f, 62f), new Vector2(356f, -14f));

            Button muteAudioBtn = CreateForgedButton(mainMenuPanel.transform, "MuteAudioButton", "SES: AÇIK", fontDisplaySemi, 18, spBtnIron, boneText,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(260f, 50f), new Vector2(356f, -86f));
            Text muteAudioLabel = muteAudioBtn.GetComponentInChildren<Text>(true);

            Button quitBtn = CreateForgedButton(mainMenuPanel.transform, "QuitButton", "ÇIKIŞ", fontDisplaySemi, 18, spBtnIron, mutedText,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(260f, 50f), new Vector2(356f, -148f));

            CreateUIText(mainMenuPanel.transform, "WhisperControls",
                "WASD Hareket  ·  Sol Tık 3'lü Kombo  ·  Space Atılma  ·  E Etkileşim  ·  Q İksir",
                fontBodyReg, 16, FontStyle.Normal, new Color(mutedText.r, mutedText.g, mutedText.b, 0.84f), TextAnchor.MiddleLeft,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(780f, 30f), new Vector2(486f, 34f));

            // -----------------------------------------------------------------
            // 2. HUDPanel — Minimal Diegetic, Notch-Safe (86px L/R Insets, raycastTarget = false)
            // -----------------------------------------------------------------
            GameObject hudPanel = CreateFullscreenPanel(canvasGo.transform, "HUDPanel", Color.clear, raycastTarget: false);

            // Top-Left: Health Crest + Forged HP Bar & Dash Wing + Slim Turquoise Dash Bar (NO box!)
            CreateUIIcon(hudPanel.transform, "HealthCrestIcon", icHealth, Color.white,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(38f, 38f), new Vector2(105f, -52f));

            Slider hpSlider = CreateForgedSlider(hudPanel.transform, "HPSlider", spHudBar, spBarHp,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(238f, 26f), new Vector2(252f, -52f), 0f, 100f, 100f);
            Text hpText = CreateUIText(hpSlider.transform, "HPText", "100 / 100", fontBodyBold, 17, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(210f, 26f), Vector2.zero);

            CreateUIIcon(hudPanel.transform, "DashWingIcon", icDash, Color.white,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, 22f), new Vector2(105f, -86f));

            Slider dashSlider = CreateForgedSlider(hudPanel.transform, "DashSlider", spHudBar, spBarDash,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(170f, 12f), new Vector2(218f, -86f), 0f, 1f, 1f);

            // Top-Right: Minimal Notch-Safe Objective Whisper + Runestone Counter (NO box border!)
            Text objectiveText = CreateUIText(hudPanel.transform, "ObjectiveText", "Patikayı takip et ve yazıtları incele", fontBodyBold, 19, FontStyle.Normal, boneText, TextAnchor.MiddleRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(520f, 32f), new Vector2(-346f, -46f), shadowAlpha: 0.85f);

            CreateUIIcon(hudPanel.transform, "HudRunestoneIcon", icRunestone, Color.white,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(26f, 26f), new Vector2(-99f, -82f));

            Text loreProgressText = CreateUIText(hudPanel.transform, "LoreProgressText", "0 / 1", fontBodyBold, 20, FontStyle.Normal, runeTeal, TextAnchor.MiddleRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(110f, 28f), new Vector2(-176f, -82f), shadowAlpha: 0.85f);

            Text pixelModeBadgeText = CreateUIText(hudPanel.transform, "PixelModeBadgeText", "", fontBodyItalic, 15, FontStyle.Normal, mutedText, TextAnchor.MiddleRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(260f, 22f), new Vector2(-216f, -112f));
            pixelModeBadgeText.gameObject.SetActive(false);

            // Bottom-Left: 3 Handcrafted 62x62 Iron Belt Slots (Replaces Giant 800px QuickBar!)
            // Slot 1: Potion Flask + 'Q' Keycap + Count
            GameObject potionSlot = CreateSlicedFrame(hudPanel.transform, "PotionBeltSlot", spSlotFrame, Color.white,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 62f), new Vector2(117f, 66f), raycastTarget: false);
            CanvasGroup potionSlotGroup = potionSlot.AddComponent<CanvasGroup>();
            Image potionSlotIcon = CreateUIIcon(potionSlot.transform, "PotionIcon", icPotion, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, 40f), Vector2.zero);
            GameObject qKeycap = CreateSlicedFrame(potionSlot.transform, "KeycapQ", spKeycap, Color.white,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, 22f), new Vector2(9f, -9f), raycastTarget: false);
            CreateUIText(qKeycap.transform, "KeyQText", "Q", fontDisplayBold, 12, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Text potionCountText = CreateUIText(potionSlot.transform, "PotionCountText", "1", fontBodyBold, 19, FontStyle.Normal, boneText, TextAnchor.LowerRight,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(36f, 24f), new Vector2(-24f, 16f), shadowAlpha: 0.90f);

            // Slot 2: Wolf Fang + Count
            GameObject fangSlot = CreateSlicedFrame(hudPanel.transform, "FangBeltSlot", spSlotFrame, Color.white,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 62f), new Vector2(191f, 66f), raycastTarget: false);
            Image fangSlotIcon = CreateUIIcon(fangSlot.transform, "FangIcon", icFang, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, 40f), Vector2.zero);
            Text fangCountText = CreateUIText(fangSlot.transform, "FangCountText", "0", fontBodyBold, 19, FontStyle.Normal, boneText, TextAnchor.LowerRight,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(36f, 24f), new Vector2(-24f, 16f), shadowAlpha: 0.90f);

            // Slot 3: Sacred Relic (dims until acquired, illuminates gold when HasRelic)
            GameObject relicSlot = CreateSlicedFrame(hudPanel.transform, "RelicBeltSlot", spSlotFrame, Color.white,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(62f, 62f), new Vector2(265f, 66f), raycastTarget: false);
            CanvasGroup relicSlotGroup = relicSlot.AddComponent<CanvasGroup>();
            relicSlotGroup.alpha = 0.25f;
            Image relicSlotIcon = CreateUIIcon(relicSlot.transform, "RelicIcon", icRelic, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, 40f), Vector2.zero);
            Text relicBadgeText = CreateUIText(relicSlot.transform, "RelicBadgeText", "", fontBodyBold, 16, FontStyle.Normal, emberGold, TextAnchor.LowerRight,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(34f, 22f), new Vector2(-23f, 15f), shadowAlpha: 0.90f);

            // Bottom-Center: Contextual Slim Interact Prompt Pill (visible only near IInteractable)
            GameObject interactPromptRoot = CreateSlicedFrame(hudPanel.transform, "InteractPromptRoot", spPromptPill, Color.white,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(440f, 50f), new Vector2(0f, 64f), raycastTarget: false);
            Text interactPromptText = CreateUIText(interactPromptRoot.transform, "InteractPromptText", "[E] Etkileşim", fontBodyBold, 20, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(400f, 38f), Vector2.zero);
            interactPromptRoot.SetActive(false);

            // Upper-Center: Floating Atmospheric Toast
            Text toastText = CreateUIText(hudPanel.transform, "ToastText", "", fontBodyBold, 24, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(860f, 48f), new Vector2(0f, -96f), shadowAlpha: 0.90f);
            toastText.gameObject.SetActive(false);

            hudPanel.SetActive(false);

            // -----------------------------------------------------------------
            // 3. LoreModalPanel — Carved-Stone Orhun Lore Tablet
            // -----------------------------------------------------------------
            GameObject loreModalPanel = CreateFullscreenPanel(canvasGo.transform, "LoreModalPanel", scrimModal);
            GameObject loreCard = CreateSlicedFrame(loreModalPanel.transform, "LoreTablet", spLoreTablet, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(680f, 524f), Vector2.zero, raycastTarget: true);

            Image loreRunestoneIcon = CreateUIIcon(loreCard.transform, "LoreRunestoneIcon", icRunestone, runeTeal,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(46f, 46f), new Vector2(0f, -54f));

            Text loreTitleText = CreateUIText(loreCard.transform, "LoreTitleText", "Kadim Yazıt", fontDisplayBold, 30, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(580f, 44f), new Vector2(0f, -104f));

            CreateUIIcon(loreCard.transform, "LoreDivider", spDivider, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(420f, 20f), new Vector2(0f, -138f));

            Text loreBodyText = CreateUIText(loreCard.transform, "LoreBodyText", "", fontBodyReg, 22, FontStyle.Normal, boneText, TextAnchor.UpperCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(568f, 240f), new Vector2(0f, -22f));
            loreBodyText.lineSpacing = 1.32f;

            Button loreCloseBtn = CreateForgedButton(loreCard.transform, "LoreCloseButton", "DEVAM ET  [E]", fontDisplaySemi, 19, spBtnIron, boneText,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(264f, 54f), new Vector2(0f, 58f));

            loreModalPanel.SetActive(false);

            // -----------------------------------------------------------------
            // 4. InventoryPanel — Handcrafted 3-Slot Icon Grid
            // -----------------------------------------------------------------
            GameObject inventoryPanel = CreateFullscreenPanel(canvasGo.transform, "InventoryPanel", scrimModal);
            GameObject invCard = CreateSlicedFrame(inventoryPanel.transform, "InventoryFrame", spStonePanel, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(680f, 496f), Vector2.zero, raycastTarget: true);

            CreateUIText(invCard.transform, "InventoryTitle", "ÇANTA", fontDisplayBold, 32, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(560f, 46f), new Vector2(0f, -54f));

            CreateUIIcon(invCard.transform, "InventoryDivider", spDivider, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(420f, 20f), new Vector2(0f, -92f));

            // 3 Horizontal Handcrafted Item Cards
            GameObject invPotionCard = CreateSlicedFrame(invCard.transform, "InvPotionSlot", spSlotFrame, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(166f, 178f), new Vector2(-186f, 24f), raycastTarget: false);
            Image invPotionIcon = CreateUIIcon(invPotionCard.transform, "Icon", icPotion, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(66f, 66f), new Vector2(0f, 26f));
            CreateUIText(invPotionCard.transform, "Name", "Şifa İksiri", fontBodyBold, 18, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(148f, 26f), new Vector2(0f, 52f));
            Text invPotionCountText = CreateUIText(invPotionCard.transform, "Count", "x1", fontDisplayBold, 21, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(140f, 28f), new Vector2(0f, 24f));

            GameObject invFangCard = CreateSlicedFrame(invCard.transform, "InvFangSlot", spSlotFrame, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(166f, 178f), new Vector2(0f, 24f), raycastTarget: false);
            Image invFangIcon = CreateUIIcon(invFangCard.transform, "Icon", icFang, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(66f, 66f), new Vector2(0f, 26f));
            CreateUIText(invFangCard.transform, "Name", "Çakal Dişi", fontBodyBold, 18, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(148f, 26f), new Vector2(0f, 52f));
            Text invFangCountText = CreateUIText(invFangCard.transform, "Count", "x0", fontDisplayBold, 21, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(140f, 28f), new Vector2(0f, 24f));

            GameObject invRelicCard = CreateSlicedFrame(invCard.transform, "InvRelicSlot", spSlotFrame, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(166f, 178f), new Vector2(186f, 24f), raycastTarget: false);
            Image invRelicIcon = CreateUIIcon(invRelicCard.transform, "Icon", icRelic, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(66f, 66f), new Vector2(0f, 26f));
            CreateUIText(invRelicCard.transform, "Name", "Kutlu Damga", fontBodyBold, 18, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(148f, 26f), new Vector2(0f, 52f));
            Text invRelicStatusText = CreateUIText(invRelicCard.transform, "Status", "Mühürlü", fontBodyItalic, 18, FontStyle.Normal, mutedText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(140f, 28f), new Vector2(0f, 24f));

            Text inventoryListText = CreateUIText(invCard.transform, "InventorySummaryText", "", fontBodyItalic, 18, FontStyle.Normal, mutedText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(560f, 52f), new Vector2(0f, 128f));

            Button usePotionBtn = CreateForgedButton(invCard.transform, "UsePotionButton", "ŞİFA İKSİRİ İÇ", fontDisplaySemi, 18, spBtnPrimary, boneText,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(262f, 52f), new Vector2(-132f, 58f));

            Button invCloseBtn = CreateForgedButton(invCard.transform, "InventoryCloseButton", "KAPAT", fontDisplaySemi, 18, spBtnIron, boneText,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(212f, 52f), new Vector2(142f, 58f));

            inventoryPanel.SetActive(false);

            // -----------------------------------------------------------------
            // 5. PausePanel — Minimal Forged Stone Overlay (with Audio Toggle)
            // -----------------------------------------------------------------
            GameObject pausePanel = CreateFullscreenPanel(canvasGo.transform, "PausePanel", scrimModal);
            GameObject pauseCard = CreateSlicedFrame(pausePanel.transform, "PauseFrame", spStonePanel, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(436f, 488f), Vector2.zero, raycastTarget: true);

            CreateUIText(pauseCard.transform, "PauseTitle", "DURAKLATILDI", fontDisplayBold, 30, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(360f, 44f), new Vector2(0f, -52f));

            CreateUIIcon(pauseCard.transform, "PauseDivider", spDivider, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(280f, 18f), new Vector2(0f, -88f));

            Button resumeBtn = CreateForgedButton(pauseCard.transform, "ResumeButton", "DEVAM ET", fontDisplayBold, 20, spBtnPrimary, boneText,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(304f, 52f), new Vector2(0f, 92f));

            Button pauseMuteAudioBtn = CreateForgedButton(pauseCard.transform, "PauseMuteAudioButton", "SES: AÇIK", fontDisplaySemi, 17, spBtnIron, boneText,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(304f, 46f), new Vector2(0f, 32f));
            Text pauseMuteAudioLabel = pauseMuteAudioBtn.GetComponentInChildren<Text>(true);

            Button togglePixelBtn = CreateForgedButton(pauseCard.transform, "TogglePixelButton", "3D LOW-POLY [F2]", fontDisplaySemi, 17, spBtnIron, boneText,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(304f, 46f), new Vector2(0f, -26f));

            Button pauseRestartBtn = CreateForgedButton(pauseCard.transform, "PauseRestartButton", "YENİDEN BAŞLA", fontDisplaySemi, 18, spBtnIron, boneText,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(304f, 46f), new Vector2(0f, -84f));

            Button pauseMenuBtn = CreateForgedButton(pauseCard.transform, "PauseMenuButton", "ANA MENÜ", fontDisplaySemi, 18, spBtnIron, mutedText,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(304f, 46f), new Vector2(0f, -142f));

            pausePanel.SetActive(false);

            // -----------------------------------------------------------------
            // 6. EndScreenPanel — Atmospheric Victory / Defeat Ledger
            // -----------------------------------------------------------------
            GameObject endScreenPanel = CreateFullscreenPanel(canvasGo.transform, "EndScreenPanel", scrimEnd);
            CreateFullscreenSprite(endScreenPanel.transform, "EndVignette", spVignette, new Color(1f, 1f, 1f, 0.70f), raycastTarget: false);

            GameObject endCard = CreateSlicedFrame(endScreenPanel.transform, "EndFrame", spStonePanel, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(660f, 514f), Vector2.zero, raycastTarget: true);

            Image endEmblemIcon = CreateUIIcon(endCard.transform, "EndEmblemIcon", icRelic, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(62f, 62f), new Vector2(0f, -58f));

            Text endTitleText = CreateUIText(endCard.transform, "EndTitleText", "ZAFER!", fontDisplayBold, 40, FontStyle.Normal, emberGold, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(580f, 52f), new Vector2(0f, -118f));

            Text endSubtitleText = CreateUIText(endCard.transform, "EndSubtitleText", "Kadim Sunak mühürlendi.", fontBodyItalic, 21, FontStyle.Normal, mutedText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(560f, 34f), new Vector2(0f, -158f));

            CreateUIIcon(endCard.transform, "EndDivider", spDivider, Color.white,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(420f, 20f), new Vector2(0f, -188f));

            Text endStatsText = CreateUIText(endCard.transform, "EndStatsText", "", fontBodyReg, 21, FontStyle.Normal, boneText, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(560f, 184f), new Vector2(0f, -38f));
            endStatsText.lineSpacing = 1.28f;

            Button endRestartBtn = CreateForgedButton(endCard.transform, "EndRestartButton", "TEKRAR OYNA", fontDisplayBold, 20, spBtnPrimary, boneText,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(246f, 54f), new Vector2(-136f, 58f));

            Button endMenuBtn = CreateForgedButton(endCard.transform, "EndMenuButton", "ANA MENÜ", fontDisplaySemi, 19, spBtnIron, boneText,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(226f, 54f), new Vector2(136f, 58f));

            endScreenPanel.SetActive(false);

            // -----------------------------------------------------------------
            // Wire EVERY Existing + New #66 SerializedField on ForestUIManager
            // -----------------------------------------------------------------
            SerializedObject uiSo = new SerializedObject(uiMgr);

            SetObjProp(uiSo, "gameManager", gm);
            SetObjProp(uiSo, "playerHealth", player.GetComponent<HealthComponent>());
            SetObjProp(uiSo, "playerController", player.GetComponent<PlayerController>());
            SetObjProp(uiSo, "playerInteractor", player.GetComponent<PlayerInteractor>());
            SetObjProp(uiSo, "playerInventory", player.GetComponent<PlayerInventory>());
            SetObjProp(uiSo, "pixelateToggle", pixelToggle);

            SetObjProp(uiSo, "mainMenuPanel", mainMenuPanel);
            SetObjProp(uiSo, "hudPanel", hudPanel);
            SetObjProp(uiSo, "loreModalPanel", loreModalPanel);
            SetObjProp(uiSo, "inventoryPanel", inventoryPanel);
            SetObjProp(uiSo, "pausePanel", pausePanel);
            SetObjProp(uiSo, "endScreenPanel", endScreenPanel);

            SetObjProp(uiSo, "startButton", startBtn);
            SetObjProp(uiSo, "quitButton", quitBtn);

            SetObjProp(uiSo, "hpSlider", hpSlider);
            SetObjProp(uiSo, "hpText", hpText);
            SetObjProp(uiSo, "dashSlider", dashSlider);
            SetObjProp(uiSo, "potionCountText", potionCountText);
            SetObjProp(uiSo, "fangCountText", fangCountText);
            SetObjProp(uiSo, "loreProgressText", loreProgressText);
            SetObjProp(uiSo, "objectiveText", objectiveText);
            SetObjProp(uiSo, "interactPromptRoot", interactPromptRoot);
            SetObjProp(uiSo, "interactPromptText", interactPromptText);
            SetObjProp(uiSo, "toastText", toastText);
            SetObjProp(uiSo, "pixelModeBadgeText", pixelModeBadgeText);

            // New #66 HUD Belt Slots & Icons
            SetObjProp(uiSo, "potionSlotIcon", potionSlotIcon);
            SetObjProp(uiSo, "fangSlotIcon", fangSlotIcon);
            SetObjProp(uiSo, "relicSlotIcon", relicSlotIcon);
            SetObjProp(uiSo, "relicBadgeText", relicBadgeText);
            SetObjProp(uiSo, "potionSlotGroup", potionSlotGroup);
            SetObjProp(uiSo, "relicSlotGroup", relicSlotGroup);

            // Lore Modal + Runestone Emblem
            SetObjProp(uiSo, "loreTitleText", loreTitleText);
            SetObjProp(uiSo, "loreBodyText", loreBodyText);
            SetObjProp(uiSo, "loreCloseButton", loreCloseBtn);
            SetObjProp(uiSo, "loreRunestoneIcon", loreRunestoneIcon);

            // Inventory 3-Slot Handcrafted Grid
            SetObjProp(uiSo, "inventoryListText", inventoryListText);
            SetObjProp(uiSo, "usePotionButton", usePotionBtn);
            SetObjProp(uiSo, "inventoryCloseButton", invCloseBtn);
            SetObjProp(uiSo, "invPotionIcon", invPotionIcon);
            SetObjProp(uiSo, "invPotionCountText", invPotionCountText);
            SetObjProp(uiSo, "invFangIcon", invFangIcon);
            SetObjProp(uiSo, "invFangCountText", invFangCountText);
            SetObjProp(uiSo, "invRelicIcon", invRelicIcon);
            SetObjProp(uiSo, "invRelicStatusText", invRelicStatusText);

            // Pause + Audio Toggle (Main Menu & Pause)
            SetObjProp(uiSo, "resumeButton", resumeBtn);
            SetObjProp(uiSo, "togglePixelButton", togglePixelBtn);
            SetObjProp(uiSo, "pauseRestartButton", pauseRestartBtn);
            SetObjProp(uiSo, "pauseMenuButton", pauseMenuBtn);
            SetObjProp(uiSo, "muteAudioButton", muteAudioBtn);
            SetObjProp(uiSo, "muteAudioLabel", muteAudioLabel);
            SetObjProp(uiSo, "pauseMuteAudioButton", pauseMuteAudioBtn);
            SetObjProp(uiSo, "pauseMuteAudioLabel", pauseMuteAudioLabel);

            // End Screen + Crest Emblems
            SetObjProp(uiSo, "endTitleText", endTitleText);
            SetObjProp(uiSo, "endSubtitleText", endSubtitleText);
            SetObjProp(uiSo, "endStatsText", endStatsText);
            SetObjProp(uiSo, "endRestartButton", endRestartBtn);
            SetObjProp(uiSo, "endMenuButton", endMenuBtn);
            SetObjProp(uiSo, "endEmblemIcon", endEmblemIcon);
            SetObjProp(uiSo, "victoryEmblemSprite", icRelic);
            SetObjProp(uiSo, "defeatEmblemSprite", icHealth);

            SetBoolProp(uiSo, "showPixelModeBadgeInHud", false);
            SetBoolProp(uiSo, "compactGameplayHud", false);

            uiSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // Handcrafted uGUI Helper Factories (9-Slice Frames, Icons, Forged Buttons)
        // =====================================================================
        private static GameObject CreateFullscreenPanel(Transform parent, string name, Color bgColor, bool raycastTarget = true)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            if (bgColor.a > 0.001f)
            {
                Image img = go.AddComponent<Image>();
                img.color = bgColor;
                img.raycastTarget = raycastTarget;
            }

            return go;
        }

        private static Image CreateFullscreenSprite(Transform parent, string name, Sprite sprite, Color tint, bool raycastTarget)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Simple;
            img.color = sprite != null ? tint : new Color(0.03f, 0.03f, 0.03f, 0.55f);
            img.raycastTarget = raycastTarget;
            return img;
        }

        private static GameObject CreateSlicedFrame(
            Transform parent,
            string name,
            Sprite sprite,
            Color tint,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 size,
            Vector2 anchoredPos,
            bool raycastTarget)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = sprite != null ? tint : new Color(0.08f, 0.07f, 0.06f, 0.92f);
            img.raycastTarget = raycastTarget;
            return go;
        }

        private static Image CreateUIIcon(
            Transform parent,
            string name,
            Sprite sprite,
            Color tint,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 size,
            Vector2 anchoredPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = tint;
            img.raycastTarget = false;
            return img;
        }

        private static Text CreateUIText(
            Transform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 size,
            Vector2 anchoredPos,
            float shadowAlpha = 0.78f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Text t = go.AddComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = alignment;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;

            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, shadowAlpha);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            return t;
        }

        private static Button CreateForgedButton(
            Transform parent,
            string name,
            string label,
            Font font,
            int fontSize,
            Sprite buttonSprite,
            Color textColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 size,
            Vector2 anchoredPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Image img = go.AddComponent<Image>();
            img.sprite = buttonSprite;
            img.type = buttonSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = buttonSprite != null ? Color.white : new Color(0.18f, 0.16f, 0.14f, 0.96f);

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;

            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.12f, 1.04f, 1f);
            cb.pressedColor = new Color(0.80f, 0.76f, 0.72f, 1f);
            cb.selectedColor = new Color(1.10f, 1.06f, 1.00f, 1f);
            cb.disabledColor = new Color(0.45f, 0.44f, 0.42f, 0.55f);
            btn.colors = cb;

            CreateUIText(go.transform, "Label", label, font, fontSize, FontStyle.Normal, textColor, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, shadowAlpha: 0.85f);

            return btn;
        }

        private static Slider CreateForgedSlider(
            Transform parent,
            string name,
            Sprite frameSprite,
            Sprite fillSprite,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 size,
            Vector2 anchoredPos,
            float minValue,
            float maxValue,
            float value)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;

            Image bg = go.AddComponent<Image>();
            bg.sprite = frameSprite;
            bg.type = frameSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bg.pixelsPerUnitMultiplier = 1f;
            bg.color = frameSprite != null ? Color.white : new Color(0.12f, 0.11f, 0.10f, 0.95f);
            bg.raycastTarget = false;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            RectTransform areaRt = fillArea.AddComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(4f, 3f);
            areaRt.offsetMax = new Vector2(-4f, -3f);

            GameObject fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillArea.transform, false);
            RectTransform fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = fillSprite;
            fillImg.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            fillImg.pixelsPerUnitMultiplier = 1f;
            fillImg.color = Color.white;
            fillImg.raycastTarget = false;

            Slider slider = go.AddComponent<Slider>();
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fillRt;
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.value = value;

            return slider;
        }

        // =====================================================================
        // Scene Registration & General Helpers
        // =====================================================================
        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(scenePath, true)
            };

            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && !string.Equals(existing[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(existing[i].path))
                    {
                        scenes.Add(existing[i]);
                    }
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static GameObject CreateNoColPrimitive(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
            }

            return go;
        }

        private static void DisableShadowCasting(GameObject go)
        {
            SetShadowModeRecursive(go, ShadowCastingMode.Off, receiveShadows: false);
        }

        private static void SetShadowModeRecursive(GameObject go, ShadowCastingMode castMode, bool receiveShadows)
        {
            if (go == null) return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].shadowCastingMode = castMode;
                renderers[i].receiveShadows = receiveShadows;
                if (PrefabUtility.IsPartOfPrefabInstance(renderers[i]))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderers[i]);
                }
            }
        }

        private static void ApplyMaterialRecursive(GameObject go, Material mat)
        {
            if (mat == null) return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].sharedMaterial = mat;
                    if (PrefabUtility.IsPartOfPrefabInstance(renderers[i]))
                    {
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderers[i]);
                    }
                }
            }
        }

        private static void StripColliders(GameObject go)
        {
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(cols[i]))
                {
                    cols[i].enabled = false;
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(cols[i]);
                }
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }

        private static int GetNotWalkableArea()
        {
            int area = NavMesh.GetAreaFromName("Not Walkable");
            return area >= 0 ? area : 1;
        }

        // =====================================================================
        // Strict SerializedObject Helpers (Throw on Missing Field Name!)
        // =====================================================================
        private static void SetObjProp(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }
            prop.objectReferenceValue = value;
        }

        private static void SetObjArrayProp(SerializedObject so, string propName, UnityEngine.Object[] values)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null || !prop.isArray)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing array SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }

            prop.arraySize = values != null ? values.Length : 0;
            for (int i = 0; i < prop.arraySize; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static void SetIntProp(SerializedObject so, string propName, int value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }
            prop.intValue = value;
        }

        private static void SetFloatProp(SerializedObject so, string propName, float value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }
            prop.floatValue = value;
        }

        private static void SetBoolProp(SerializedObject so, string propName, bool value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }
            prop.boolValue = value;
        }

        private static void SetColorProp(SerializedObject so, string propName, Color value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                throw new InvalidOperationException(
                    $"[IssizOrmanSceneBuilder] Missing SerializedProperty '{propName}' on {so.targetObject.GetType().Name}.");
            }
            prop.colorValue = value;
        }
    }
}
