#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using IssizOrman.Data;

namespace IssizOrman.Editor
{
    /// <summary>
    /// Slices Alp's 16-row 3-view (South / Side / North) animated low-poly sprite sheet
    /// (with planted-legs Attack1 sweep & Attack2 heavy slam + 30fps Roll Dash), configures
    /// Quaternius Wolf_LowPoly.fbx, and generates Unity 6.3 AnimatorControllers & AnimationClips
    /// for both Hero and Wolves. Called explicitly by IssizOrmanSceneBuilder (no InitializeOnLoad).
    /// </summary>
    public static class CharacterAnimationAssetBuilder
    {
        public const string AlpSpriteSheetPath = "Assets/_Project/Art/Sprites/Hero/Alp_SpriteSheet.png";
        public const string AlpLowPolyFbxPath = "Assets/_Project/Art/Models/Hero/Alp_LowPoly.fbx";
        public const string CustomHeroDir = "Assets/_Project/Art/Models/Hero/CustomHero";
        public const string CustomHeroFbxPath = CustomHeroDir + "/Alp_Hero.fbx";
        public const string CustomHeroWeaponsDir = CustomHeroDir + "/Weapons";
        public const string CustomHeroGreatSwordFbxPath = CustomHeroWeaponsDir + "/Alp_GreatSword.fbx";
        public const string CustomHeroAnimationsDir = CustomHeroDir + "/Animations";
        public const string CustomHeroTexturesDir = CustomHeroDir + "/Textures";
        public const string CustomHeroMaterialsDir = CustomHeroDir + "/Materials";
        public const string HeroAnimDir = "Assets/_Project/Animations/Hero";
        public const string AlpControllerPath = HeroAnimDir + "/AlpSpriteController.controller";
        public const string Alp3DControllerPath = HeroAnimDir + "/Alp3DAnimatorController.controller";
        public const string AlpHumanoidControllerPath = HeroAnimDir + "/Alp3DAnimatorController_Humanoid.controller";
        public const string UalAnimationsDir = "Assets/_Project/Art/Models/Hero/UAL_Animations";
        public const string AocUnarmedPath = HeroAnimDir + "/AOC_Alp_Unarmed.overrideController";
        public const string AocSword1HPath = HeroAnimDir + "/AOC_Alp_1HSword.overrideController";
        public const string WeaponsDataDir = "Assets/_Project/Data/Weapons";
        public const string WeaponUnarmedAssetPath = WeaponsDataDir + "/Weapon_Unarmed.asset";
        public const string Weapon1HSwordAssetPath = WeaponsDataDir + "/Weapon_1HSword_Relic.asset";
        public const string OffHandShieldAssetPath = WeaponsDataDir + "/OffHand_KalkanShield.asset";
        public const string Relic1HSwordFbxPath = "Assets/_Project/Art/Models/Weapons/Relic_1HSword.fbx";
        public const string RelicRoundShieldFbxPath = "Assets/_Project/Art/Models/Weapons/Relic_RoundShield.fbx";
        public const string InscriptionMonolithFbxPath = "Assets/_Project/Art/Models/Props/Inscription_Monolith_A.fbx";
        public const string SwordStonePlinthFbxPath = "Assets/_Project/Art/Models/Props/SwordStone_Plinth.fbx";

        // Kevin Iglesias Human Basic Motions FREE (0-degree straight upright forward In-Place Humanoid locomotion)
        public const string KevinWalkForwardFbxPath = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Movement/Walk/HumanM@Walk01_Forward.fbx";
        public const string KevinRunForwardFbxPath = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Movement/Run/HumanM@Run01_Forward.fbx";

        public const string WolfLowPolyFbxPath = "Assets/_Project/Art/Models/Wolf/Wolf_LowPoly.fbx";
        public const string WolfAnimDir = "Assets/_Project/Animations/Wolf";
        public const string WolfControllerPath = WolfAnimDir + "/WolfAnimatorController.controller";

        private const int SheetCols = 8;
        private const int SheetRows = 16;
        private const int CellSize = 256;
        private const int SheetHeight = SheetRows * CellSize; // 4096

        private struct SpriteRowSpec
        {
            public string Name;
            public int RowIndex; // 0 = top row of PNG
            public int FrameCount;
            public float Fps;
            public bool Loop;
            public float PivotY; // Measured per-view boot baseline so feet lock cleanly at y=0 across S/Side/N
        }

        // FacingDir contract: 0 = South (Front), 1 = Side (East-Right / flipX West-Left), 2 = North (Back)
        private static readonly string[] DirSuffixes = { "South", "Side", "North" };

        private static readonly SpriteRowSpec[] HeroRows =
        {
            // FacingDir = 0 (South / Front — measured Idle boot y=192/256 -> pivotY=0.250)
            new SpriteRowSpec { Name = "Alp_Idle_South",    RowIndex = 0,  FrameCount = 6, Fps = 8f,  Loop = true,  PivotY = 0.250f },
            new SpriteRowSpec { Name = "Alp_Run_South",     RowIndex = 1,  FrameCount = 8, Fps = 14f, Loop = true,  PivotY = 0.250f },
            new SpriteRowSpec { Name = "Alp_Dash_South",    RowIndex = 2,  FrameCount = 6, Fps = 30f, Loop = false, PivotY = 0.250f },
            new SpriteRowSpec { Name = "Alp_Attack1_South", RowIndex = 3,  FrameCount = 5, Fps = 20f, Loop = false, PivotY = 0.250f },
            new SpriteRowSpec { Name = "Alp_Attack2_South", RowIndex = 4,  FrameCount = 6, Fps = 18f, Loop = false, PivotY = 0.250f },

            // FacingDir = 1 (Side / East-Right, mirrored via flipX for West-Left — measured boot y=194/256 -> pivotY=0.242)
            new SpriteRowSpec { Name = "Alp_Idle_Side",     RowIndex = 5,  FrameCount = 6, Fps = 8f,  Loop = true,  PivotY = 0.242f },
            new SpriteRowSpec { Name = "Alp_Run_Side",      RowIndex = 6,  FrameCount = 8, Fps = 14f, Loop = true,  PivotY = 0.242f },
            new SpriteRowSpec { Name = "Alp_Dash_Side",     RowIndex = 7,  FrameCount = 6, Fps = 30f, Loop = false, PivotY = 0.242f },
            new SpriteRowSpec { Name = "Alp_Attack1_Side",  RowIndex = 8,  FrameCount = 5, Fps = 20f, Loop = false, PivotY = 0.242f },
            new SpriteRowSpec { Name = "Alp_Attack2_Side",  RowIndex = 9,  FrameCount = 6, Fps = 18f, Loop = false, PivotY = 0.242f },

            // FacingDir = 2 (North / Back — measured Idle boot y=203/256 -> pivotY=0.207)
            new SpriteRowSpec { Name = "Alp_Idle_North",    RowIndex = 10, FrameCount = 6, Fps = 8f,  Loop = true,  PivotY = 0.207f },
            new SpriteRowSpec { Name = "Alp_Run_North",     RowIndex = 11, FrameCount = 8, Fps = 14f, Loop = true,  PivotY = 0.207f },
            new SpriteRowSpec { Name = "Alp_Dash_North",    RowIndex = 12, FrameCount = 6, Fps = 30f, Loop = false, PivotY = 0.207f },
            new SpriteRowSpec { Name = "Alp_Attack1_North", RowIndex = 13, FrameCount = 5, Fps = 20f, Loop = false, PivotY = 0.207f },
            new SpriteRowSpec { Name = "Alp_Attack2_North", RowIndex = 14, FrameCount = 6, Fps = 18f, Loop = false, PivotY = 0.207f },

            // Shared Death
            new SpriteRowSpec { Name = "Alp_Death",         RowIndex = 15, FrameCount = 6, Fps = 12f, Loop = false, PivotY = 0.242f },
        };

        private static readonly string[] LegacyClipsToClean =
        {
            "Alp_Idle", "Alp_Run", "Alp_Dash", "Alp_Attack",
            "Alp_Attack_South", "Alp_Attack_Side", "Alp_Attack_North"
        };

        /// <summary>
        /// Builds/refreshes CustomHero Humanoid Great Sword animations (when staged), fallback Alp_LowPoly.fbx
        /// animations, legacy 3-view sprite fallback, and Wolf 3D skeletal animations.
        /// Safe to call repeatedly (idempotent; no InitializeOnLoad).
        /// </summary>
        public static void BuildAllAnimations()
        {
            EnsureFolder(HeroAnimDir);
            EnsureFolder(WolfAnimDir);

            BuildCustomHeroHumanoidAnimations();
            BuildHero3DSkeletalAnimations();
            BuildHeroSpriteAnimations();
            BuildWolfSkeletalAnimations();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static bool HasCustomHeroModel()
        {
            return File.Exists(CustomHeroFbxPath);
        }

        public static GameObject LoadCustomHeroModelPrefab()
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(CustomHeroFbxPath);
        }

        public static GameObject LoadCustomHeroWeaponPrefab()
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(CustomHeroGreatSwordFbxPath);
        }

        public static Avatar LoadCustomHeroAvatar()
        {
            if (!HasCustomHeroModel())
                return null;

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(CustomHeroFbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Avatar avatar && avatar.isValid && avatar.isHuman)
                    return avatar;
            }

            return null;
        }

        public static RuntimeAnimatorController LoadOrBuildAlpHumanoidController()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AlpHumanoidControllerPath);
            if (ctrl != null)
                return ctrl;

            if (!HasCustomHeroModel())
                return null;

            EnsureFolder(HeroAnimDir);
            BuildCustomHeroHumanoidAnimations();
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AlpHumanoidControllerPath);
        }

        public static GameObject LoadAlp3DModelPrefab()
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(AlpLowPolyFbxPath);
        }

        public static RuntimeAnimatorController LoadOrBuildAlp3DController()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Alp3DControllerPath);
            if (ctrl != null)
                return ctrl;

            EnsureFolder(HeroAnimDir);
            BuildHero3DSkeletalAnimations();
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Alp3DControllerPath);
        }

        public static RuntimeAnimatorController LoadOrBuildAlpController()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AlpControllerPath);
            if (ctrl != null)
                return ctrl;

            EnsureFolder(HeroAnimDir);
            BuildHeroSpriteAnimations();
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AlpControllerPath);
        }

        public static Sprite LoadAlpDefaultSprite()
        {
            Sprite[] sprites = LoadSpritesFromSheet(AlpSpriteSheetPath);
            if (sprites.Length == 0 && File.Exists(AlpSpriteSheetPath))
            {
                SliceAlpSpriteSheet();
                sprites = LoadSpritesFromSheet(AlpSpriteSheetPath);
            }

            string[] preferred = { "Alp_Idle_South_0", "Alp_Idle_Side_0", "Alp_Idle_0" };
            for (int p = 0; p < preferred.Length; p++)
            {
                for (int i = 0; i < sprites.Length; i++)
                {
                    if (sprites[i].name == preferred[p])
                        return sprites[i];
                }
            }

            return sprites.Length > 0 ? sprites[0] : null;
        }

        public static RuntimeAnimatorController LoadOrBuildWolfController()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(WolfControllerPath);
            if (ctrl != null)
                return ctrl;

            EnsureFolder(WolfAnimDir);
            BuildWolfSkeletalAnimations();
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(WolfControllerPath);
        }

        // =========================================================================
        // 1. HERO 16-ROW 3-VIEW ANIMATED LOW-POLY SPRITE SHEET + ANIMATOR CONTROLLER
        // =========================================================================

        private static void SliceAlpSpriteSheet()
        {
            var importer = AssetImporter.GetAtPath(AlpSpriteSheetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] Hero sprite sheet not found at {AlpSpriteSheetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 90f;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            // Exact power-of-2 2048x4096 atlas — must be 4096 so Unity never downscales 256x256 rects!
            importer.maxTextureSize = 4096;

            var metaList = new List<SpriteMetaData>(105);
            for (int r = 0; r < HeroRows.Length; r++)
            {
                SpriteRowSpec spec = HeroRows[r];
                // Unity SpriteMetaData.rect uses bottom-left origin (y=0 at bottom of PNG).
                float unityY = SheetHeight - (spec.RowIndex + 1) * CellSize;

                for (int c = 0; c < spec.FrameCount; c++)
                {
                    metaList.Add(new SpriteMetaData
                    {
                        name = $"{spec.Name}_{c}",
                        rect = new Rect(c * CellSize, unityY, CellSize, CellSize),
                        alignment = (int)SpriteAlignment.Custom,
                        pivot = new Vector2(0.50f, spec.PivotY),
                        border = Vector4.zero
                    });
                }
            }

#pragma warning disable CS0618
            importer.spritesheet = metaList.ToArray();
#pragma warning restore CS0618

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static void BuildHeroSpriteAnimations()
        {
            if (AssetImporter.GetAtPath(AlpSpriteSheetPath) == null)
            {
                AssetDatabase.ImportAsset(AlpSpriteSheetPath, ImportAssetOptions.ForceUpdate);
            }

            SliceAlpSpriteSheet();

            Sprite[] allSprites = LoadSpritesFromSheet(AlpSpriteSheetPath);
            if (allSprites.Length == 0)
            {
                Debug.LogWarning("[CharacterAnimationAssetBuilder] No sliced sprites found in Alp_SpriteSheet.png.");
                return;
            }

            var spriteByName = new Dictionary<string, Sprite>(allSprites.Length);
            for (int i = 0; i < allSprites.Length; i++)
            {
                spriteByName[allSprites[i].name] = allSprites[i];
            }

            // Clean up legacy clips from earlier builds
            for (int i = 0; i < LegacyClipsToClean.Length; i++)
            {
                string oldPath = $"{HeroAnimDir}/{LegacyClipsToClean[i]}.anim";
                if (AssetDatabase.LoadAssetAtPath<AnimationClip>(oldPath) != null)
                {
                    AssetDatabase.DeleteAsset(oldPath);
                }
            }

            var clips = new Dictionary<string, AnimationClip>(HeroRows.Length);
            for (int r = 0; r < HeroRows.Length; r++)
            {
                SpriteRowSpec spec = HeroRows[r];
                var frames = new List<Sprite>(spec.FrameCount);
                for (int c = 0; c < spec.FrameCount; c++)
                {
                    if (spriteByName.TryGetValue($"{spec.Name}_{c}", out Sprite s))
                    {
                        frames.Add(s);
                    }
                }

                if (frames.Count == 0)
                    continue;

                string clipPath = $"{HeroAnimDir}/{spec.Name}.anim";
                AnimationClip clip = CreateOrUpdateSpriteClip(clipPath, frames, spec.Fps, spec.Loop);
                clips[spec.Name] = clip;
            }

            // Build fresh 16-state 3-View AnimatorController with ComboStep support
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(AlpControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(AlpControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(AlpControllerPath);
            controller.AddParameter("FacingDir", AnimatorControllerParameterType.Int);
            controller.AddParameter("ComboStep", AnimatorControllerParameterType.Int);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsDashing", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            var idleStates    = new AnimatorState[3];
            var runStates     = new AnimatorState[3];
            var dashStates    = new AnimatorState[3];
            var attack1States = new AnimatorState[3];
            var attack2States = new AnimatorState[3];

            for (int d = 0; d < 3; d++)
            {
                string dir = DirSuffixes[d];
                float yOffset = d * 120f;

                idleStates[d]    = sm.AddState($"Idle_{dir}",    new Vector3(240f,  yOffset, 0f));
                runStates[d]     = sm.AddState($"Run_{dir}",     new Vector3(480f,  yOffset, 0f));
                dashStates[d]    = sm.AddState($"Dash_{dir}",    new Vector3(720f,  yOffset, 0f));
                attack1States[d] = sm.AddState($"Attack1_{dir}", new Vector3(960f,  yOffset, 0f));
                attack2States[d] = sm.AddState($"Attack2_{dir}", new Vector3(1200f, yOffset, 0f));

                if (clips.TryGetValue($"Alp_Idle_{dir}", out AnimationClip cIdle))       idleStates[d].motion = cIdle;
                if (clips.TryGetValue($"Alp_Run_{dir}", out AnimationClip cRun))         runStates[d].motion = cRun;
                if (clips.TryGetValue($"Alp_Dash_{dir}", out AnimationClip cDash))       dashStates[d].motion = cDash;
                if (clips.TryGetValue($"Alp_Attack1_{dir}", out AnimationClip cAttack1)) attack1States[d].motion = cAttack1;
                if (clips.TryGetValue($"Alp_Attack2_{dir}", out AnimationClip cAttack2)) attack2States[d].motion = cAttack2;
            }

            AnimatorState stDeath = sm.AddState("Death", new Vector3(240f, 380f, 0f));
            if (clips.TryGetValue("Alp_Death", out AnimationClip cDeath)) stDeath.motion = cDeath;

            sm.defaultState = idleStates[0]; // Idle_South

            // Idle <-> Idle, Idle -> Run, Run <-> Run, Run -> Idle across all 3 FacingDir values
            for (int src = 0; src < 3; src++)
            {
                for (int dst = 0; dst < 3; dst++)
                {
                    if (src != dst)
                    {
                        var tIdleTurn = idleStates[src].AddTransition(idleStates[dst]);
                        ConfigureInstantTransition(tIdleTurn, hasExitTime: false);
                        tIdleTurn.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
                        tIdleTurn.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                        var tRunTurn = runStates[src].AddTransition(runStates[dst]);
                        ConfigureInstantTransition(tRunTurn, hasExitTime: false);
                        tRunTurn.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");
                        tRunTurn.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");
                    }

                    var tIdleToRun = idleStates[src].AddTransition(runStates[dst]);
                    ConfigureInstantTransition(tIdleToRun, hasExitTime: false);
                    tIdleToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");
                    tIdleToRun.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tRunToIdle = runStates[src].AddTransition(idleStates[dst]);
                    ConfigureInstantTransition(tRunToIdle, hasExitTime: false);
                    tRunToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
                    tRunToIdle.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");
                }
            }

            // AnyState -> Dash_d (canTransitionToSelf = false so full 6-frame roll plays cleanly!)
            // AnyState -> Attack1_d (ComboStep <= 2, planted sweep) & Attack2_d (ComboStep >= 3, planted heavy slam)
            for (int d = 0; d < 3; d++)
            {
                var tAnyDash = sm.AddAnyStateTransition(dashStates[d]);
                ConfigureInstantTransition(tAnyDash, hasExitTime: false);
                tAnyDash.canTransitionToSelf = false;
                tAnyDash.AddCondition(AnimatorConditionMode.If, 0f, "IsDashing");
                tAnyDash.AddCondition(AnimatorConditionMode.Equals, d, "FacingDir");

                // Attack1 (ComboStep 0, 1, 2 -> Less 3)
                var tAnyAttack1 = sm.AddAnyStateTransition(attack1States[d]);
                ConfigureInstantTransition(tAnyAttack1, hasExitTime: false);
                tAnyAttack1.canTransitionToSelf = true;
                tAnyAttack1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                tAnyAttack1.AddCondition(AnimatorConditionMode.Less, 3, "ComboStep");
                tAnyAttack1.AddCondition(AnimatorConditionMode.Equals, d, "FacingDir");

                // Attack2 (ComboStep >= 3 -> Greater 2, heavy overhead finisher)
                var tAnyAttack2 = sm.AddAnyStateTransition(attack2States[d]);
                ConfigureInstantTransition(tAnyAttack2, hasExitTime: false);
                tAnyAttack2.canTransitionToSelf = true;
                tAnyAttack2.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                tAnyAttack2.AddCondition(AnimatorConditionMode.Greater, 2, "ComboStep");
                tAnyAttack2.AddCondition(AnimatorConditionMode.Equals, d, "FacingDir");

                for (int dst = 0; dst < 3; dst++)
                {
                    var tDashToRun = dashStates[d].AddTransition(runStates[dst]);
                    ConfigureInstantTransition(tDashToRun, hasExitTime: false);
                    tDashToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDashing");
                    tDashToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");
                    tDashToRun.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tDashToIdle = dashStates[d].AddTransition(idleStates[dst]);
                    ConfigureInstantTransition(tDashToIdle, hasExitTime: false);
                    tDashToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDashing");
                    tDashToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
                    tDashToIdle.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tAtk1ToRun = attack1States[d].AddTransition(runStates[dst]);
                    ConfigureInstantTransition(tAtk1ToRun, hasExitTime: true, exitTime: 0.92f);
                    tAtk1ToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");
                    tAtk1ToRun.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tAtk1ToIdle = attack1States[d].AddTransition(idleStates[dst]);
                    ConfigureInstantTransition(tAtk1ToIdle, hasExitTime: true, exitTime: 0.92f);
                    tAtk1ToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
                    tAtk1ToIdle.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tAtk2ToRun = attack2States[d].AddTransition(runStates[dst]);
                    ConfigureInstantTransition(tAtk2ToRun, hasExitTime: true, exitTime: 0.92f);
                    tAtk2ToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");
                    tAtk2ToRun.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");

                    var tAtk2ToIdle = attack2States[d].AddTransition(idleStates[dst]);
                    ConfigureInstantTransition(tAtk2ToIdle, hasExitTime: true, exitTime: 0.92f);
                    tAtk2ToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
                    tAtk2ToIdle.AddCondition(AnimatorConditionMode.Equals, dst, "FacingDir");
                }
            }

            // AnyState -> Death (canTransitionToSelf = false)
            var tAnyToDeath = sm.AddAnyStateTransition(stDeath);
            ConfigureInstantTransition(tAnyToDeath, hasExitTime: false);
            tAnyToDeath.canTransitionToSelf = false;
            tAnyToDeath.AddCondition(AnimatorConditionMode.If, 0f, "Die");

            EditorUtility.SetDirty(controller);
            Debug.Log($"[CharacterAnimationAssetBuilder] Built 16-state 3-view Combo AlpSpriteController with {clips.Count} clips ({allSprites.Length} sprites).");
        }

        private static AnimationClip CreateOrUpdateSpriteClip(string assetPath, List<Sprite> frames, float fps, bool loop)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            bool isNew = clip == null;
            if (isNew)
            {
                clip = new AnimationClip();
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = fps;

            var keyframes = new ObjectReferenceKeyframe[frames.Count + 1];
            for (int i = 0; i < frames.Count; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe
                {
                    time = i / fps,
                    value = frames[i]
                };
            }

            keyframes[frames.Count] = new ObjectReferenceKeyframe
            {
                time = frames.Count / fps,
                value = loop ? frames[0] : frames[frames.Count - 1]
            };

            EditorCurveBinding binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            if (isNew)
            {
                AssetDatabase.CreateAsset(clip, assetPath);
            }

            var clipSo = new SerializedObject(clip);
            SerializedProperty loopProp = clipSo.FindProperty("m_AnimationClipSettings.m_LoopTime");
            if (loopProp != null)
            {
                loopProp.boolValue = loop;
            }
            clipSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(clip);
            return clip;
        }

        // =========================================================================
        // 1A. CUSTOM HERO HUMANOID ALP + GREAT SWORD ANIMATIONS & CONTROLLER
        // =========================================================================

        private struct AnimEventSpec
        {
            public float NormalizedTime;
            public string FunctionName;

            public AnimEventSpec(float normalizedTime, string functionName)
            {
                NormalizedTime = normalizedTime;
                FunctionName = functionName;
            }
        }

        private struct HumanoidAnimClipSpec
        {
            public string FileName;
            public string ClipName;
            public bool Loop;
            public float FirstFrame; // < 0 means keep full source clip start
            public float LastFrame;  // < 0 means keep full source clip end
            public float RotationOffset; // Degrees applied to Root Transform Rotation Offset (orientationOffsetY)
            public AnimEventSpec[] Events;
        }

        private static readonly HumanoidAnimClipSpec[] CustomHeroAnimSpecs =
        {
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Idle.fbx",
                ClipName = "Idle",
                Loop = true,
                FirstFrame = -1f,
                LastFrame = -1f,
                RotationOffset = 0f, // Shoulders already +4.5 deg forward
                Events = null
            },
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Walk.fbx",
                ClipName = "Walk",
                Loop = true,
                FirstFrame = -1f,
                LastFrame = -1f,
                RotationOffset = 26f, // Fallback Mixamo walk yaw correction when Kevin Iglesias pack is absent
                Events = null
            },
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Run.fbx",
                ClipName = "Run",
                Loop = true,
                FirstFrame = -1f,
                LastFrame = -1f,
                RotationOffset = 45f, // Fallback Mixamo run yaw correction (measured +47..+52 deg twist)
                Events = null
            },
            // Attack1: Mixamo great sword slash.fbx (30 fps, trim 5..34 = 0.967s @ 1.85x -> ~0.52s)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Attack1.fbx",
                ClipName = "Attack1",
                Loop = false,
                FirstFrame = 5f,
                LastFrame = 34f,
                Events = new[]
                {
                    new AnimEventSpec(0.31f, "AnimEvent_SwingStart"),
                    new AnimEventSpec(0.46f, "AnimEvent_HitImpact"),
                    new AnimEventSpec(0.62f, "AnimEvent_SwingEnd"),
                    new AnimEventSpec(0.69f, "AnimEvent_ComboCancelOpen")
                }
            },
            // Attack2: Mixamo great sword slash (3).fbx (30 fps, trim 12..44 = 1.067s @ 1.90x -> ~0.56s)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Attack2.fbx",
                ClipName = "Attack2",
                Loop = false,
                FirstFrame = 12f,
                LastFrame = 44f,
                Events = new[]
                {
                    new AnimEventSpec(0.34f, "AnimEvent_SwingStart"),
                    new AnimEventSpec(0.53f, "AnimEvent_HitImpact"),
                    new AnimEventSpec(0.69f, "AnimEvent_SwingEnd"),
                    new AnimEventSpec(0.75f, "AnimEvent_ComboCancelOpen")
                }
            },
            // Attack3: Mixamo great sword slash (4).fbx (30 fps, trim 5..46 = 1.367s @ 1.90x -> ~0.72s)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Attack3.fbx",
                ClipName = "Attack3",
                Loop = false,
                FirstFrame = 5f,
                LastFrame = 46f,
                Events = new[]
                {
                    new AnimEventSpec(0.34f, "AnimEvent_SwingStart"),
                    new AnimEventSpec(0.46f, "AnimEvent_HitImpact"),
                    new AnimEventSpec(0.59f, "AnimEvent_SwingEnd"),
                    new AnimEventSpec(0.68f, "AnimEvent_ComboCancelOpen")
                }
            },
            // Skill (Kut Darbesi): Mixamo great sword high spin attack.fbx (30 fps, trim 18..44 = 0.867s @ 1.40x -> ~619ms)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Skill.fbx",
                ClipName = "Skill",
                Loop = false,
                FirstFrame = 18f,
                LastFrame = 44f,
                Events = new[]
                {
                    new AnimEventSpec(0.30f, "AnimEvent_SwingStart"),
                    new AnimEventSpec(0.42f, "AnimEvent_HitImpact"),
                    new AnimEventSpec(0.58f, "AnimEvent_SwingEnd"),
                    new AnimEventSpec(0.70f, "AnimEvent_ComboCancelOpen")
                }
            },
            // DashRoll: Mixamo Stand To Roll.fbx (In Place, trim 13..57 -> 44f @ 2.60x)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_DashRoll.fbx",
                ClipName = "DashRoll",
                Loop = false,
                FirstFrame = 13f,
                LastFrame = 57f,
                Events = null
            },
            // Hit: Mixamo great sword impact.fbx (trim 1..22 @ 1.60x)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Hit.fbx",
                ClipName = "Hit",
                Loop = false,
                FirstFrame = 1f,
                LastFrame = 22f,
                Events = null
            },
            // Death: Mixamo two handed sword death.fbx (full clip @ 1.15x)
            new HumanoidAnimClipSpec
            {
                FileName = "Anim_Death.fbx",
                ClipName = "Death",
                Loop = false,
                FirstFrame = -1f,
                LastFrame = -1f,
                Events = null
            }
        };

        private static Avatar ConfigureCustomHeroFbxImporter()
        {
            if (AssetImporter.GetAtPath(CustomHeroFbxPath) == null)
            {
                AssetDatabase.ImportAsset(CustomHeroFbxPath, ImportAssetOptions.ForceUpdate);
            }

            var importer = AssetImporter.GetAtPath(CustomHeroFbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] CustomHero FBX not found at {CustomHeroFbxPath}");
                return null;
            }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false; // CRITICAL: keep hand_r / RightHand exposed for WeaponSocket!
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.addCollider = false;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.globalScale = 1f;
            importer.useFileScale = true;

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            // Quaternius rigs have a floor 'root' bone above 'pelvis'. Unity's auto-mapper often assigns
            // Hips -> 'root' instead of 'pelvis', distorting leg/hip retargeting. Remap Hips -> 'pelvis' when present.
            HumanDescription desc = importer.humanDescription;
            bool hasPelvisBone = false;
            if (desc.skeleton != null)
            {
                for (int i = 0; i < desc.skeleton.Length; i++)
                {
                    if (string.Equals(desc.skeleton[i].name, "pelvis", StringComparison.OrdinalIgnoreCase))
                    {
                        hasPelvisBone = true;
                        break;
                    }
                }
            }

            if (hasPelvisBone && desc.human != null)
            {
                bool remapped = false;
                for (int i = 0; i < desc.human.Length; i++)
                {
                    if (string.Equals(desc.human[i].humanName, "Hips", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(desc.human[i].boneName, "root", StringComparison.OrdinalIgnoreCase))
                    {
                        desc.human[i].boneName = "pelvis";
                        remapped = true;
                        break;
                    }
                }

                if (remapped)
                {
                    importer.humanDescription = desc;
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                }
            }

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(CustomHeroFbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Avatar avatar && avatar.isValid)
                    return avatar;
            }

            Debug.LogWarning($"[CharacterAnimationAssetBuilder] Valid Humanoid Avatar not generated for {CustomHeroFbxPath}.");
            return null;
        }

        private static void ConfigureCustomHeroWeaponImporter()
        {
            if (!File.Exists(CustomHeroGreatSwordFbxPath))
                return;

            if (AssetImporter.GetAtPath(CustomHeroGreatSwordFbxPath) == null)
            {
                AssetDatabase.ImportAsset(CustomHeroGreatSwordFbxPath, ImportAssetOptions.ForceUpdate);
            }

            var importer = AssetImporter.GetAtPath(CustomHeroGreatSwordFbxPath) as ModelImporter;
            if (importer == null)
                return;

            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.addCollider = false; // Weapons must NEVER carry colliders!
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.globalScale = 1f;
            importer.useFileScale = true;

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static void ConfigureCustomHeroTextures()
        {
            if (!Directory.Exists(CustomHeroTexturesDir))
                return;

            string[] pngFiles = Directory.GetFiles(CustomHeroTexturesDir, "*.png", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < pngFiles.Length; i++)
            {
                string assetPath = pngFiles[i].Replace('\\', '/');
                if (AssetImporter.GetAtPath(assetPath) == null)
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                }

                var texImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (texImporter == null)
                    continue;

                string fileName = Path.GetFileName(assetPath);
                bool isNormal = fileName.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isNormal && texImporter.textureType != TextureImporterType.NormalMap)
                {
                    // Guardrail #2: ReadTextureSettings BEFORE applying updates.
                    var settings = new TextureImporterSettings();
                    texImporter.ReadTextureSettings(settings);
                    texImporter.textureType = TextureImporterType.NormalMap;
                    settings.textureType = TextureImporterType.NormalMap;
                    texImporter.SetTextureSettings(settings);
                    EditorUtility.SetDirty(texImporter);
                    texImporter.SaveAndReimport();
                }
            }
        }

        private static AnimationClip ConfigureCustomHeroAnimationFbx(HumanoidAnimClipSpec spec)
        {
            string fbxPath = $"{CustomHeroAnimationsDir}/{spec.FileName}";
            if (!File.Exists(fbxPath))
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] CustomHero animation FBX missing: {fbxPath}");
                return null;
            }

            if (AssetImporter.GetAtPath(fbxPath) == null)
            {
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
            }

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return null;

            // IMPORTANT: Mixamo animation FBXs use mixamorig:* bones while Alp_Hero.fbx uses Quaternius bones
            // (root/pelvis/hand_r). CopyFromOther fails with Rig Error across different bone hierarchies;
            // CreateFromThisModel builds each clip's own Humanoid Avatar so Mecanim retargets cleanly at runtime!
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;

            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            // Ensure Humanoid avatar + defaultClipAnimations exist before configuring clip trims & events
            if (importer.defaultClipAnimations == null || importer.defaultClipAnimations.Length == 0)
            {
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
            }

            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults != null && defaults.Length > 0)
            {
                ModelImporterClipAnimation c = defaults[0];
                // Rename default mixamo.com take to exact gameplay role name
                c.name = spec.ClipName;
                c.loopTime = spec.Loop;
                c.loopPose = spec.Loop;

                // Root Transform Locks (Guardrail #6 & Apply Root Motion = false):
                // Rotation -> Bake Into Pose (Original), Y -> Bake Into Pose (Feet), XZ -> Bake Into Pose (Original)
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.rotationOffset = spec.RotationOffset;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = true;

                // Apply dead lead-in / tail frame trims so attacks & rolls hit exact studio ms budgets
                if (spec.FirstFrame >= 0f && spec.LastFrame > spec.FirstFrame)
                {
                    float clampedStart = Mathf.Clamp(spec.FirstFrame, c.firstFrame, c.lastFrame - 1f);
                    float clampedEnd = Mathf.Clamp(spec.LastFrame, clampedStart + 1f, c.lastFrame);
                    c.firstFrame = clampedStart;
                    c.lastFrame = clampedEnd;
                }

                // Optional safe frame trim (cuts dead Mixamo lead-in/tail frames)
                if (spec.FirstFrame >= 0f && spec.LastFrame > spec.FirstFrame)
                {
                    float clampedStart = Mathf.Clamp(spec.FirstFrame, c.firstFrame, c.lastFrame - 1f);
                    float clampedEnd = Mathf.Clamp(spec.LastFrame, clampedStart + 1f, c.lastFrame);
                    c.firstFrame = clampedStart;
                    c.lastFrame = clampedEnd;
                }

                // Inject normalized [0..1] combat AnimationEvents for HeroAnimationEventRelay
                if (spec.Events != null && spec.Events.Length > 0)
                {
                    var events = new AnimationEvent[spec.Events.Length];
                    for (int e = 0; e < spec.Events.Length; e++)
                    {
                        events[e] = new AnimationEvent
                        {
                            time = Mathf.Clamp01(spec.Events[e].NormalizedTime),
                            functionName = spec.Events[e].FunctionName
                        };
                    }
                    c.events = events;
                }
                else
                {
                    c.events = Array.Empty<AnimationEvent>();
                }

                importer.clipAnimations = new[] { c };
            }

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            return null;
        }

        private static AnimationClip LoadExternalHumanoidClip(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath))
                return null;

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip &&
                    !clip.name.StartsWith("__preview__", StringComparison.Ordinal) &&
                    clip.isHumanMotion)
                {
                    return clip;
                }
            }

            return null;
        }

        private static readonly HumanoidAnimClipSpec[] UalAnimSpecs =
        {
            new HumanoidAnimClipSpec { FileName = "UAL_Idle_Loop.fbx",       ClipName = "UAL_Idle",          Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Walk_Loop.fbx",       ClipName = "UAL_Walk",          Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Jog_Fwd_Loop.fbx",    ClipName = "UAL_Run",           Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Sword1H_Idle.fbx",    ClipName = "UAL_Sword1H_Idle",  Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Sword1H_Walk.fbx",    ClipName = "UAL_Sword1H_Walk",  Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Sword1H_Run.fbx",     ClipName = "UAL_Sword1H_Run",   Loop = true,  FirstFrame = -1f, LastFrame = -1f, Events = null },
            // Attack1 (30 fps): trim 3..27 (24f = 0.800s @ 1.80x -> 444ms; peak slash f10 -> norm 0.33)
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Sword1H_Attack1.fbx",
                ClipName = "UAL_Sword1H_Attack1",
                Loop = false,
                FirstFrame = 3f,
                LastFrame = 27f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.22f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.33f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.46f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.64f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            // Attack2 (30 fps): trim 20..35 (15f = 0.500s @ 1.08x -> 463ms; cuts 20f dead preamble, peak backhand f26 -> norm 0.40)
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Sword1H_Attack2.fbx",
                ClipName = "UAL_Sword1H_Attack2",
                Loop = false,
                FirstFrame = 20f,
                LastFrame = 35f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.27f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.40f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.53f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.67f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            // Attack3 (30 fps): trim 1..30 (29f = 0.967s @ 1.60x -> 604ms; heavy finisher cleave f11 -> norm 0.36)
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Sword1H_Attack3.fbx",
                ClipName = "UAL_Sword1H_Attack3",
                Loop = false,
                FirstFrame = 1f,
                LastFrame = 30f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.27f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.36f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.48f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.62f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Punch_Jab.fbx",
                ClipName = "UAL_Punch_Jab",
                Loop = false,
                FirstFrame = -1f,
                LastFrame = -1f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.22f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.42f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.65f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.74f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Punch_Cross.fbx",
                ClipName = "UAL_Punch_Cross",
                Loop = false,
                FirstFrame = -1f,
                LastFrame = -1f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.25f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.46f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.68f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.76f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            new HumanoidAnimClipSpec
            {
                FileName = "UAL_Spell_Shoot.fbx",
                ClipName = "UAL_Spell_Shoot",
                Loop = false,
                FirstFrame = -1f,
                LastFrame = -1f,
                Events = new[]
                {
                    new AnimEventSpec { NormalizedTime = 0.24f, FunctionName = "AnimEvent_SwingStart" },
                    new AnimEventSpec { NormalizedTime = 0.50f, FunctionName = "AnimEvent_HitImpact" },
                    new AnimEventSpec { NormalizedTime = 0.74f, FunctionName = "AnimEvent_SwingEnd" },
                    new AnimEventSpec { NormalizedTime = 0.82f, FunctionName = "AnimEvent_ComboCancelOpen" }
                }
            },
            // DashRoll (30 fps): trim 1..28 (27f = 0.900s @ 3.75x -> 240ms exact sync with dashDuration = 0.24s)
            new HumanoidAnimClipSpec { FileName = "UAL_Roll.fbx",            ClipName = "UAL_DashRoll",      Loop = false, FirstFrame = 1f, LastFrame = 28f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Hit_Chest.fbx",       ClipName = "UAL_Hit",           Loop = false, FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Death01.fbx",         ClipName = "UAL_Death",         Loop = false, FirstFrame = -1f, LastFrame = -1f, Events = null },
            new HumanoidAnimClipSpec { FileName = "UAL_Interact.fbx",        ClipName = "UAL_Interact",      Loop = false, FirstFrame = -1f, LastFrame = -1f, Events = null }
        };

        /// <summary>
        /// Non-destructive Phase 1 builder: imports CC0 Quaternius UAL animations, rebuilds the full-body
        /// Layer-0-only Alp3DAnimatorController_Humanoid, generates AOC_Alp_Unarmed & AOC_Alp_1HSword,
        /// configures modular weapon/prop FBXs, and creates/updates WeaponDefinition & OffHandDefinition assets.
        /// Never touches ForestPath_Main.unity.
        /// </summary>
        [MenuItem("Issiz Orman/2. Build Modular Weapons & Full-Body UAL Animator")]
        public static void BuildModularWeaponsAndFullBodyAnimator()
        {
            EnsureFolder(HeroAnimDir);
            EnsureFolder(WeaponsDataDir);
            ConfigureStaticPropFbxImporter(Relic1HSwordFbxPath, addCollider: false);
            ConfigureStaticPropFbxImporter(RelicRoundShieldFbxPath, addCollider: false);
            ConfigureStaticPropFbxImporter(InscriptionMonolithFbxPath, addCollider: false);
            ConfigureStaticPropFbxImporter(SwordStonePlinthFbxPath, addCollider: false);
            BuildCustomHeroHumanoidAnimations();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CharacterAnimationAssetBuilder] Modular Weapons & Full-Body UAL Animator build complete.");
        }

        private static void ConfigureStaticPropFbxImporter(string fbxPath, bool addCollider)
        {
            if (!File.Exists(fbxPath))
                return;

            if (AssetImporter.GetAtPath(fbxPath) == null)
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return;

            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.addCollider = addCollider;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static AnimationClip ConfigureUalAnimationFbx(HumanoidAnimClipSpec spec)
        {
            string fbxPath = $"{UalAnimationsDir}/{spec.FileName}";
            if (!File.Exists(fbxPath))
                return null;

            if (AssetImporter.GetAtPath(fbxPath) == null)
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return null;

            // Guardrail #10: Always CreateFromThisModel (never CopyFromOther across distinct bone rigs)
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            // Quaternius UAL rigs have 'root' above 'DEF-hips'. Ensure Hips maps to 'DEF-hips' (Guardrail #10).
            HumanDescription desc = importer.humanDescription;
            bool hasDefHips = false;
            if (desc.skeleton != null)
            {
                for (int i = 0; i < desc.skeleton.Length; i++)
                {
                    if (string.Equals(desc.skeleton[i].name, "DEF-hips", StringComparison.OrdinalIgnoreCase))
                    {
                        hasDefHips = true;
                        break;
                    }
                }
            }

            if (hasDefHips && desc.human != null)
            {
                bool remapped = false;
                for (int i = 0; i < desc.human.Length; i++)
                {
                    if (string.Equals(desc.human[i].humanName, "Hips", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(desc.human[i].boneName, "root", StringComparison.OrdinalIgnoreCase))
                    {
                        desc.human[i].boneName = "DEF-hips";
                        remapped = true;
                        break;
                    }
                }

                if (remapped)
                {
                    importer.humanDescription = desc;
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                }
            }

            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults != null && defaults.Length > 0)
            {
                ModelImporterClipAnimation c = defaults[0];
                c.name = spec.ClipName;
                c.loopTime = spec.Loop;
                c.loopPose = spec.Loop;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.rotationOffset = spec.RotationOffset;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = true;

                // Apply dead lead-in / tail frame trims so attacks & rolls hit exact studio ms budgets
                if (spec.FirstFrame >= 0f && spec.LastFrame > spec.FirstFrame)
                {
                    float clampedStart = Mathf.Clamp(spec.FirstFrame, c.firstFrame, c.lastFrame - 1f);
                    float clampedEnd = Mathf.Clamp(spec.LastFrame, clampedStart + 1f, c.lastFrame);
                    c.firstFrame = clampedStart;
                    c.lastFrame = clampedEnd;
                }

                if (spec.Events != null && spec.Events.Length > 0)
                {
                    var events = new AnimationEvent[spec.Events.Length];
                    for (int e = 0; e < spec.Events.Length; e++)
                    {
                        events[e] = new AnimationEvent
                        {
                            time = Mathf.Clamp01(spec.Events[e].NormalizedTime),
                            functionName = spec.Events[e].FunctionName
                        };
                    }
                    c.events = events;
                }
                else
                {
                    c.events = Array.Empty<AnimationEvent>();
                }

                importer.clipAnimations = new[] { c };
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
            }

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            return null;
        }

        private static AnimatorOverrideController CreateOrUpdateOverrideController(
            string assetPath,
            AnimatorController baseController,
            Dictionary<AnimationClip, AnimationClip> swapMap)
        {
            AnimatorOverrideController aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(assetPath);
            if (aoc == null)
            {
                aoc = new AnimatorOverrideController(baseController);
                AssetDatabase.CreateAsset(aoc, assetPath);
            }
            else
            {
                aoc.runtimeAnimatorController = baseController;
            }

            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(aoc.overridesCount);
            aoc.GetOverrides(overrides);
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip orig = overrides[i].Key;
                if (orig != null && swapMap.TryGetValue(orig, out AnimationClip replacement) && replacement != null)
                {
                    overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(orig, replacement);
                }
            }
            aoc.ApplyOverrides(overrides);
            EditorUtility.SetDirty(aoc);
            return aoc;
        }

        private static void CreateOrUpdateDefaultWeaponAssets(
            AnimatorOverrideController aocUnarmed,
            AnimatorOverrideController aocSword1H)
        {
            EnsureFolder(WeaponsDataDir);

            // Load real CC0 SFX clips from Resources/Audio/SFX
            AudioClip swing1 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_sword_swing_01.ogg");
            AudioClip swing2 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_sword_swing_02.ogg");
            AudioClip swing3 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_sword_swing_03.ogg");
            AudioClip hitFlesh1 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_hit_flesh_01.ogg");
            AudioClip hitFlesh2 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_hit_flesh_02.ogg");
            AudioClip hitMetal1 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_hit_metal_01.ogg");
            AudioClip air1 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_dash_01.ogg");
            AudioClip air2 = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_dash_02.ogg");
            AudioClip equipSword = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_sword_equip.ogg");
            AudioClip equipShield = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Resources/Audio/SFX/sfx_wood_hit.ogg");

            // 1. Weapon_Unarmed.asset
            WeaponDefinition unarmed = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(WeaponUnarmedAssetPath);
            if (unarmed == null)
            {
                unarmed = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(unarmed, WeaponUnarmedAssetPath);
            }
            unarmed.weaponId = "weapon_unarmed";
            unarmed.displayNameTr = "Silahsız";
            unarmed.displayNameEn = "Unarmed";
            unarmed.category = WeaponCategory.Unarmed;
            unarmed.isArmed = false;
            unarmed.allowOffHandShield = false;
            unarmed.weaponModelPrefab = null;
            unarmed.animatorOverrideController = aocUnarmed;
            unarmed.attackSpeedScale = 1.0f;
            unarmed.baseDamage = 10;
            unarmed.baseRange = 1.85f;
            unarmed.closeGraceRadius = 0.85f;
            unarmed.comboResetWindow = 0.55f;
            unarmed.hasSlashVfx = false;
            unarmed.slashArcColor = new Color(0.42f, 0.48f, 0.52f, 0.25f);
            unarmed.finisherSlashColor = new Color(0.50f, 0.55f, 0.58f, 0.28f);
            unarmed.swingClips = FilterValidClips(air1, air2);
            unarmed.hitClips = FilterValidClips(hitFlesh1, hitFlesh2);
            unarmed.equipClip = null;
            unarmed.comboSteps = new[]
            {
                new WeaponComboStepSpec
                {
                    baseDamage = 10, rangeBonus = 0.0f, arcDegrees = 95f, sweepSign = 1f,
                    lungeDistance = 0.16f, lungeDuration = 0.07f, hitStopDuration = 0.028f,
                    knockbackScale = 0.65f, deferredKnockbackDistance = 0.14f,
                    fallbackSwingStart = 0.08f, fallbackHitImpact = 0.16f, fallbackSwingEnd = 0.24f,
                    fallbackComboCancel = 0.28f, maxSafetyDuration = 0.55f
                },
                new WeaponComboStepSpec
                {
                    baseDamage = 13, rangeBonus = 0.05f, arcDegrees = 100f, sweepSign = -1f,
                    lungeDistance = 0.20f, lungeDuration = 0.08f, hitStopDuration = 0.032f,
                    knockbackScale = 0.80f, deferredKnockbackDistance = 0.18f,
                    fallbackSwingStart = 0.09f, fallbackHitImpact = 0.18f, fallbackSwingEnd = 0.27f,
                    fallbackComboCancel = 0.31f, maxSafetyDuration = 0.58f
                },
                new WeaponComboStepSpec
                {
                    baseDamage = 17, rangeBonus = 0.10f, arcDegrees = 110f, sweepSign = 1f,
                    lungeDistance = 0.25f, lungeDuration = 0.09f, hitStopDuration = 0.045f,
                    knockbackScale = 1.05f, deferredKnockbackDistance = 0.28f,
                    fallbackSwingStart = 0.10f, fallbackHitImpact = 0.20f, fallbackSwingEnd = 0.30f,
                    fallbackComboCancel = 0.35f, maxSafetyDuration = 0.64f
                }
            };
            EditorUtility.SetDirty(unarmed);

            // 2. Weapon_1HSword_Relic.asset
            WeaponDefinition sword1H = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Weapon1HSwordAssetPath);
            if (sword1H == null)
            {
                sword1H = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(sword1H, Weapon1HSwordAssetPath);
            }
            sword1H.weaponId = "weapon_1h_sword_relic";
            sword1H.displayNameTr = "Kadim Tek Elli Kılıç";
            sword1H.displayNameEn = "Ancient One-Handed Sword";
            sword1H.category = WeaponCategory.OneHandedSword;
            sword1H.isArmed = true;
            sword1H.allowOffHandShield = true;
            sword1H.weaponModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Relic1HSwordFbxPath);
            sword1H.handLocalPosition = new Vector3(0.015f, 0.065f, 0.01f);
            sword1H.handLocalEuler = new Vector3(-86f, -32f, 180f);
            sword1H.handLocalScale = Vector3.one;
            sword1H.swordBaseLocalOffset = new Vector3(0f, 0.12f, 0f);
            sword1H.swordTipLocalOffset = new Vector3(0f, 1.04f, 0.04f);
            sword1H.animatorOverrideController = aocSword1H;
            sword1H.attackSpeedScale = 1.0f;
            sword1H.baseDamage = 24;
            sword1H.baseRange = 2.65f;
            sword1H.closeGraceRadius = 0.88f;
            sword1H.comboResetWindow = 0.62f;
            sword1H.hasSlashVfx = true;
            sword1H.slashArcColor = new Color(0.54f, 0.60f, 0.64f, 0.42f);
            sword1H.finisherSlashColor = new Color(0.64f, 0.46f, 0.24f, 0.45f);
            sword1H.swingClips = FilterValidClips(swing1, swing2, swing3);
            sword1H.hitClips = FilterValidClips(hitFlesh1, hitFlesh2, hitMetal1);
            sword1H.equipClip = equipSword;
            sword1H.comboSteps = new[]
            {
                new WeaponComboStepSpec
                {
                    baseDamage = 24, rangeBonus = 0.00f, arcDegrees = 120f, sweepSign = 1f,
                    lungeDistance = 0.24f, lungeDuration = 0.080f, hitStopDuration = 0.040f,
                    knockbackScale = 1.00f, deferredKnockbackDistance = 0.24f,
                    fallbackSwingStart = 0.11f, fallbackHitImpact = 0.155f, fallbackSwingEnd = 0.225f,
                    fallbackComboCancel = 0.285f, maxSafetyDuration = 0.48f
                },
                new WeaponComboStepSpec
                {
                    baseDamage = 29, rangeBonus = 0.12f, arcDegrees = 135f, sweepSign = -1f,
                    lungeDistance = 0.28f, lungeDuration = 0.085f, hitStopDuration = 0.048f,
                    knockbackScale = 1.18f, deferredKnockbackDistance = 0.32f,
                    fallbackSwingStart = 0.115f, fallbackHitImpact = 0.165f, fallbackSwingEnd = 0.235f,
                    fallbackComboCancel = 0.300f, maxSafetyDuration = 0.50f
                },
                new WeaponComboStepSpec
                {
                    baseDamage = 44, rangeBonus = 0.28f, arcDegrees = 155f, sweepSign = 1f,
                    lungeDistance = 0.42f, lungeDuration = 0.100f, hitStopDuration = 0.072f,
                    knockbackScale = 1.80f, deferredKnockbackDistance = 0.58f,
                    fallbackSwingStart = 0.175f, fallbackHitImpact = 0.230f, fallbackSwingEnd = 0.315f,
                    fallbackComboCancel = 0.375f, maxSafetyDuration = 0.64f
                }
            };
            EditorUtility.SetDirty(sword1H);

            // 3. OffHand_KalkanShield.asset (Left-hand shield socket ready!)
            OffHandDefinition shield = AssetDatabase.LoadAssetAtPath<OffHandDefinition>(OffHandShieldAssetPath);
            if (shield == null)
            {
                shield = ScriptableObject.CreateInstance<OffHandDefinition>();
                AssetDatabase.CreateAsset(shield, OffHandShieldAssetPath);
            }
            shield.offHandId = "offhand_kalkan_shield";
            shield.displayNameTr = "Kadim Bozkır Kalkanı";
            shield.displayNameEn = "Ancient Steppe Shield";
            shield.category = OffHandCategory.Shield;
            shield.offHandModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RelicRoundShieldFbxPath);
            shield.handLocalPosition = new Vector3(-0.02f, 0.06f, 0.06f);
            shield.handLocalEuler = new Vector3(12f, 92f, 88f);
            shield.handLocalScale = Vector3.one;
            shield.passiveDamageReduction = 0.15f;
            shield.optionalAnimatorOverride = null;
            shield.equipClip = equipShield;
            EditorUtility.SetDirty(shield);
        }

        private static AudioClip[] FilterValidClips(params AudioClip[] clips)
        {
            var list = new List<AudioClip>();
            if (clips != null)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                        list.Add(clips[i]);
                }
            }
            return list.ToArray();
        }

        private static void BuildCustomHeroHumanoidAnimations()
        {
            if (!HasCustomHeroModel())
            {
                Debug.Log($"[CharacterAnimationAssetBuilder] CustomHero not staged at {CustomHeroFbxPath}; keeping Alp_LowPoly.fbx fallback.");
                return;
            }

            EnsureFolder(CustomHeroMaterialsDir);
            ConfigureCustomHeroTextures();
            Avatar heroAvatar = ConfigureCustomHeroFbxImporter();
            ConfigureCustomHeroWeaponImporter();

            // Import CC0 Quaternius UAL full-body clips (primary v2.0 source)
            var ualClips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            int ualHumanCount = 0;
            for (int i = 0; i < UalAnimSpecs.Length; i++)
            {
                AnimationClip clip = ConfigureUalAnimationFbx(UalAnimSpecs[i]);
                if (clip != null)
                {
                    ualClips[UalAnimSpecs[i].ClipName] = clip;
                    if (clip.isHumanMotion)
                        ualHumanCount++;
                }
            }

            // Also keep legacy Mixamo clips configured as safe fallback
            var legacyClips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < CustomHeroAnimSpecs.Length; i++)
            {
                AnimationClip clip = ConfigureCustomHeroAnimationFbx(CustomHeroAnimSpecs[i]);
                if (clip != null)
                    legacyClips[CustomHeroAnimSpecs[i].ClipName] = clip;
            }

            bool hasUal = ualClips.Count >= 6;
            if (!hasUal && legacyClips.Count == 0)
            {
                Debug.LogWarning("[CharacterAnimationAssetBuilder] No Humanoid AnimationClips found; skipping Alp3DAnimatorController_Humanoid build.");
                return;
            }

            AnimatorController controller = LoadOrResetAnimatorControllerInPlace(AlpHumanoidControllerPath);
            AddHeroCombatParameters(controller);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // Base Layer (Layer 0 ONLY — robotic Layer 1 GreatSwordCarryLayer permanently removed per D07!)
            // Default base slots use full-body 1H Sword clips so AnimatorOverrideControllers can cleanly swap
            // between Unarmed, 1H Sword, and future weapon categories without any upper-body AvatarMask stiffness.
            AnimationClip baseIdle    = GetClip(ualClips, "UAL_Sword1H_Idle", "UAL_Idle")    ?? GetClip(legacyClips, "Idle");
            AnimationClip baseWalk    = GetClip(ualClips, "UAL_Sword1H_Walk", "UAL_Walk")    ?? LoadExternalHumanoidClip(KevinWalkForwardFbxPath) ?? GetClip(legacyClips, "Walk", "Idle");
            AnimationClip baseRun     = GetClip(ualClips, "UAL_Sword1H_Run", "UAL_Run")      ?? LoadExternalHumanoidClip(KevinRunForwardFbxPath)  ?? GetClip(legacyClips, "Run", "Walk", "Idle");
            AnimationClip baseAttack1 = GetClip(ualClips, "UAL_Sword1H_Attack1")             ?? GetClip(legacyClips, "Attack1", "Idle");
            AnimationClip baseAttack2 = GetClip(ualClips, "UAL_Sword1H_Attack2", "UAL_Sword1H_Attack1") ?? GetClip(legacyClips, "Attack2", "Attack1");
            AnimationClip baseAttack3 = GetClip(ualClips, "UAL_Sword1H_Attack3", "UAL_Sword1H_Attack1") ?? GetClip(legacyClips, "Attack3", "Attack2", "Attack1");
            // Kut Darbesi uses full spinning sword cleave (Anim_Skill) instead of tiny 12-frame caster shoot
            AnimationClip baseSkill   = GetClip(legacyClips, "Skill")                        ?? GetClip(ualClips, "UAL_Sword1H_Attack3", "UAL_Spell_Shoot") ?? baseAttack3;
            AnimationClip baseDash    = GetClip(ualClips, "UAL_DashRoll")                    ?? GetClip(legacyClips, "DashRoll", "Run");
            AnimationClip baseHit     = GetClip(ualClips, "UAL_Hit")                         ?? GetClip(legacyClips, "Hit", "Idle");
            AnimationClip baseDeath   = GetClip(ualClips, "UAL_Death")                       ?? GetClip(legacyClips, "Death", "Idle");

            // 1D Full-Body Locomotion BlendTree (Idle @ 0.0 -> Walk @ 2.2 -> Run @ 4.5). Stationary swings force Speed=0f (Guardrail #6).
            BlendTree locoTree = new BlendTree
            {
                name = "AlpHumanoidLocomotionBlendTree",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            if (baseIdle != null) locoTree.AddChild(baseIdle, 0.0f);
            if (baseWalk != null) locoTree.AddChild(baseWalk, 2.2f);
            if (baseRun != null)  locoTree.AddChild(baseRun, 4.5f);

            AnimatorState stLoco = sm.AddState("Locomotion", new Vector3(240f, 80f, 0f));
            stLoco.motion = locoTree;
            sm.defaultState = stLoco;

            // Studio-tuned full-body 1H combat speeds synced to trimmed frames (444ms / 463ms / 604ms / 619ms / 240ms)
            AnimatorState stAttack1 = sm.AddState("Attack1", new Vector3(560f, -60f, 0f));
            stAttack1.motion = baseAttack1;
            stAttack1.speed = hasUal ? 1.80f : 1.85f;
            stAttack1.speedParameter = "AttackSpeed";
            stAttack1.speedParameterActive = true;

            AnimatorState stAttack2 = sm.AddState("Attack2", new Vector3(560f, 40f, 0f));
            stAttack2.motion = baseAttack2;
            stAttack2.speed = hasUal ? 1.08f : 1.90f;
            stAttack2.speedParameter = "AttackSpeed";
            stAttack2.speedParameterActive = true;

            AnimatorState stAttack3 = sm.AddState("Attack3", new Vector3(560f, 140f, 0f));
            stAttack3.motion = baseAttack3;
            stAttack3.speed = hasUal ? 1.60f : 1.90f;
            stAttack3.speedParameter = "AttackSpeed";
            stAttack3.speedParameterActive = true;

            AnimatorState stSkill = sm.AddState("Skill", new Vector3(560f, 250f, 0f));
            stSkill.motion = baseSkill;
            stSkill.speed = 1.40f;
            stSkill.speedParameter = "AttackSpeed";
            stSkill.speedParameterActive = true;

            AnimatorState stDash = sm.AddState("DashRoll", new Vector3(240f, -110f, 0f));
            stDash.motion = baseDash;
            stDash.speed = hasUal ? 3.75f : 2.60f;

            AnimatorState stHit = sm.AddState("Hit", new Vector3(20f, -110f, 0f));
            stHit.motion = baseHit;
            stHit.speed = hasUal ? 1.15f : 1.60f;

            AnimatorState stDeath = sm.AddState("Death", new Vector3(20f, 230f, 0f));
            stDeath.motion = baseDeath;
            stDeath.speed = 1.15f;

            WireLinearCombatStateMachine(sm, stLoco, stAttack1, stAttack2, stAttack3, stSkill, stDash, stHit, stDeath);

            EditorUtility.SetDirty(controller);

            // Build Modular Full-Body AnimatorOverrideControllers (Unarmed & 1H Sword)
            var unarmedSwap = new Dictionary<AnimationClip, AnimationClip>();
            if (baseIdle != null)    unarmedSwap[baseIdle]    = GetClip(ualClips, "UAL_Idle") ?? baseIdle;
            if (baseWalk != null)    unarmedSwap[baseWalk]    = GetClip(ualClips, "UAL_Walk") ?? baseWalk;
            if (baseRun != null)     unarmedSwap[baseRun]     = GetClip(ualClips, "UAL_Run") ?? baseRun;
            if (baseAttack1 != null) unarmedSwap[baseAttack1] = GetClip(ualClips, "UAL_Punch_Jab") ?? baseAttack1;
            if (baseAttack2 != null) unarmedSwap[baseAttack2] = GetClip(ualClips, "UAL_Punch_Cross", "UAL_Punch_Jab") ?? baseAttack2;
            if (baseAttack3 != null) unarmedSwap[baseAttack3] = GetClip(ualClips, "UAL_Punch_Jab") ?? baseAttack3;
            AnimatorOverrideController aocUnarmed = CreateOrUpdateOverrideController(AocUnarmedPath, controller, unarmedSwap);

            var sword1HSwap = new Dictionary<AnimationClip, AnimationClip>();
            if (baseIdle != null)    sword1HSwap[baseIdle]    = GetClip(ualClips, "UAL_Sword1H_Idle") ?? baseIdle;
            if (baseWalk != null)    sword1HSwap[baseWalk]    = GetClip(ualClips, "UAL_Sword1H_Walk") ?? baseWalk;
            if (baseRun != null)     sword1HSwap[baseRun]     = GetClip(ualClips, "UAL_Sword1H_Run") ?? baseRun;
            if (baseAttack1 != null) sword1HSwap[baseAttack1] = GetClip(ualClips, "UAL_Sword1H_Attack1") ?? baseAttack1;
            if (baseAttack2 != null) sword1HSwap[baseAttack2] = GetClip(ualClips, "UAL_Sword1H_Attack2") ?? baseAttack2;
            if (baseAttack3 != null) sword1HSwap[baseAttack3] = GetClip(ualClips, "UAL_Sword1H_Attack3") ?? baseAttack3;
            AnimatorOverrideController aocSword1H = CreateOrUpdateOverrideController(AocSword1HPath, controller, sword1HSwap);

            CreateOrUpdateDefaultWeaponAssets(aocUnarmed, aocSword1H);

            Debug.Log($"[CharacterAnimationAssetBuilder] Built Full-Body Alp3DAnimatorController_Humanoid (LayerCount={controller.layers.Length}, NO Layer1 mask): Avatar='{(heroAvatar != null ? heroAvatar.name : "NULL")}' (valid={(heroAvatar != null && heroAvatar.isValid)}), UALClips={ualClips.Count} (human={ualHumanCount}), AOC_Unarmed & AOC_1HSword & WeaponDefinitions updated.");
        }

        // =========================================================================
        // 1B. HERO 3D SKELETAL FBX IMPORTER + ALP3DANIMATORCONTROLLER (FALLBACK)
        // =========================================================================

        private static void ConfigureAlpFbxImporter()
        {
            var importer = AssetImporter.GetAtPath(AlpLowPolyFbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] Alp 3D FBX not found at {AlpLowPolyFbxPath}");
                return;
            }

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.optimizeGameObjects = false; // Keep WeaponSocket / SwordTip bones exposed as live Transforms!
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.globalScale = 1f;
            importer.useFileScale = true;

            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults != null && defaults.Length > 0)
            {
                var clips = new ModelImporterClipAnimation[defaults.Length];
                for (int i = 0; i < defaults.Length; i++)
                {
                    ModelImporterClipAnimation c = defaults[i];
                    string cleanName = ExtractCleanClipName(c.takeName);
                    c.name = cleanName;

                    bool shouldLoop =
                        string.Equals(cleanName, "Idle", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(cleanName, "Run", StringComparison.OrdinalIgnoreCase);

                    c.loopTime = shouldLoop;
                    c.loopPose = shouldLoop;
                    c.lockRootRotation = true;
                    c.lockRootHeightY = true;
                    c.lockRootPositionXZ = true;
                    c.keepOriginalOrientation = true;
                    c.keepOriginalPositionY = true;
                    c.keepOriginalPositionXZ = true;
                    clips[i] = c;
                }

                importer.clipAnimations = clips;
            }

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static void BuildHero3DSkeletalAnimations()
        {
            if (!File.Exists(AlpLowPolyFbxPath))
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] Alp_LowPoly.fbx not found at {AlpLowPolyFbxPath}; skipping Alp3DAnimatorController build.");
                return;
            }

            if (AssetImporter.GetAtPath(AlpLowPolyFbxPath) == null)
            {
                AssetDatabase.ImportAsset(AlpLowPolyFbxPath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureAlpFbxImporter();

            var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(AlpLowPolyFbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    clips[ExtractCleanClipName(clip.name)] = clip;
                }
            }

            if (clips.Count == 0)
            {
                Debug.LogWarning("[CharacterAnimationAssetBuilder] No AnimationClips found in Alp_LowPoly.fbx.");
                return;
            }

            AnimatorController controller = LoadOrResetAnimatorControllerInPlace(Alp3DControllerPath);
            AddHeroCombatParameters(controller);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimationClip clipIdle    = GetClip(clips, "Idle", "Idle_Sword", "Idle_swordRight");
            AnimationClip clipRun     = GetClip(clips, "Run", "Walk", "Idle");
            AnimationClip clipAttack1 = GetClip(clips, "Attack1", "Attack", "Slash1");
            AnimationClip clipAttack2 = GetClip(clips, "Attack2", "Attack1", "Attack");
            AnimationClip clipAttack3 = GetClip(clips, "Attack3", "Attack2", "Attack1");
            AnimationClip clipSkill   = GetClip(clips, "Skill", "KutDarbesi", "Attack3", "Attack2");
            AnimationClip clipDash    = GetClip(clips, "DashRoll", "Dash", "Roll", "Run");
            AnimationClip clipHit     = GetClip(clips, "Hit", "HitReact", "Damage", "Idle");
            AnimationClip clipDeath   = GetClip(clips, "Death", "Die", "Idle");

            // Locomotion 1D BlendTree (Idle @ 0 -> Run @ 4.5). Stationary swings force Speed=0f (Guardrail #6).
            BlendTree locoTree = new BlendTree
            {
                name = "AlpLocomotionBlendTree",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            if (clipIdle != null) locoTree.AddChild(clipIdle, 0.0f);
            if (clipRun != null)  locoTree.AddChild(clipRun, 4.5f);

            AnimatorState stLoco = sm.AddState("Locomotion", new Vector3(260f, 80f, 0f));
            stLoco.motion = locoTree;
            sm.defaultState = stLoco;

            AnimatorState stAttack1 = sm.AddState("Attack1", new Vector3(560f, -60f, 0f));
            stAttack1.motion = clipAttack1;
            stAttack1.speed = 1.15f;
            stAttack1.speedParameter = "AttackSpeed";
            stAttack1.speedParameterActive = true;

            AnimatorState stAttack2 = sm.AddState("Attack2", new Vector3(560f, 40f, 0f));
            stAttack2.motion = clipAttack2;
            stAttack2.speed = 1.15f;
            stAttack2.speedParameter = "AttackSpeed";
            stAttack2.speedParameterActive = true;

            AnimatorState stAttack3 = sm.AddState("Attack3", new Vector3(560f, 140f, 0f));
            stAttack3.motion = clipAttack3;
            stAttack3.speed = 1.15f;
            stAttack3.speedParameter = "AttackSpeed";
            stAttack3.speedParameterActive = true;

            AnimatorState stSkill = sm.AddState("Skill", new Vector3(560f, 240f, 0f));
            stSkill.motion = clipSkill;
            stSkill.speed = 1.05f;
            stSkill.speedParameter = "AttackSpeed";
            stSkill.speedParameterActive = true;

            AnimatorState stDash = sm.AddState("DashRoll", new Vector3(260f, -100f, 0f));
            stDash.motion = clipDash;
            stDash.speed = 1.35f;

            AnimatorState stHit = sm.AddState("Hit", new Vector3(40f, -100f, 0f));
            stHit.motion = clipHit;
            stHit.speed = 1.15f;

            AnimatorState stDeath = sm.AddState("Death", new Vector3(40f, 220f, 0f));
            stDeath.motion = clipDeath;

            WireLinearCombatStateMachine(sm, stLoco, stAttack1, stAttack2, stAttack3, stSkill, stDash, stHit, stDeath);

            EditorUtility.SetDirty(controller);
            Debug.Log($"[CharacterAnimationAssetBuilder] Built Alp3DAnimatorController with {clips.Count} embedded FBX clips.");
        }

        private static AnimatorController LoadOrResetAnimatorControllerInPlace(string assetPath)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(assetPath);
            if (controller == null)
            {
                return AnimatorController.CreateAnimatorControllerAtPath(assetPath);
            }

            // Preserve asset GUID so Player.prefab & AnimatorOverrideControllers never lose their reference!
            while (controller.layers.Length > 1)
            {
                controller.RemoveLayer(controller.layers.Length - 1);
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            sm.anyStateTransitions = Array.Empty<AnimatorStateTransition>();
            sm.entryTransitions = Array.Empty<AnimatorTransition>();
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                sm.RemoveState(states[i].state);
            }
            ChildAnimatorStateMachine[] subMachines = sm.stateMachines;
            for (int i = 0; i < subMachines.Length; i++)
            {
                sm.RemoveStateMachine(subMachines[i].stateMachine);
            }

            // Clean up orphaned sub-asset BlendTrees from prior builds
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is BlendTree bt)
                {
                    UnityEngine.Object.DestroyImmediate(bt, allowDestroyingAssets: true);
                }
            }

            while (controller.parameters.Length > 0)
            {
                controller.RemoveParameter(controller.parameters.Length - 1);
            }

            return controller;
        }

        private static void AddHeroCombatParameters(AnimatorController controller)
        {
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsDashing", AnimatorControllerParameterType.Bool);
            controller.AddParameter("ComboStep", AnimatorControllerParameterType.Int);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "AttackSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            controller.AddParameter("CanMoveCancel", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Skill", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
        }

        /// <summary>
        /// Deterministic linear combo state machine (COMBAT_ANIMATION_RD_AND_HANDOFF.md §3.2):
        /// Zero AnyState -> Attack1/2/3 self-transitions, Source interruption on recovery exits,
        /// CanMoveCancel early locomotion exit (zero foot-sliding), and Guardrail #5 emergency interrupts.
        /// </summary>
        private static void WireLinearCombatStateMachine(
            AnimatorStateMachine sm,
            AnimatorState stLoco,
            AnimatorState stAttack1,
            AnimatorState stAttack2,
            AnimatorState stAttack3,
            AnimatorState stSkill,
            AnimatorState stDash,
            AnimatorState stHit,
            AnimatorState stDeath)
        {
            // 1. Locomotion -> Attack1/2/3 (supports fresh start + resuming combo within comboResetWindow)
            var tLocoAtk1 = stLoco.AddTransition(stAttack1);
            ConfigureSmoothTransition(tLocoAtk1, hasExitTime: false, duration: 0.05f);
            tLocoAtk1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tLocoAtk1.AddCondition(AnimatorConditionMode.Equals, 1, "ComboStep");

            var tLocoAtk2 = stLoco.AddTransition(stAttack2);
            ConfigureSmoothTransition(tLocoAtk2, hasExitTime: false, duration: 0.05f);
            tLocoAtk2.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tLocoAtk2.AddCondition(AnimatorConditionMode.Equals, 2, "ComboStep");

            var tLocoAtk3 = stLoco.AddTransition(stAttack3);
            ConfigureSmoothTransition(tLocoAtk3, hasExitTime: false, duration: 0.05f);
            tLocoAtk3.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tLocoAtk3.AddCondition(AnimatorConditionMode.Equals, 3, "ComboStep");

            // 2. Linear Combo Chain: Attack1 -> Attack2 -> Attack3 -> (after commit lock) Attack1
            var tAtk1To2 = stAttack1.AddTransition(stAttack2);
            ConfigureSmoothTransition(tAtk1To2, hasExitTime: false, duration: 0.06f);
            tAtk1To2.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tAtk1To2.AddCondition(AnimatorConditionMode.Equals, 2, "ComboStep");

            var tAtk2To3 = stAttack2.AddTransition(stAttack3);
            ConfigureSmoothTransition(tAtk2To3, hasExitTime: false, duration: 0.07f);
            tAtk2To3.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tAtk2To3.AddCondition(AnimatorConditionMode.Equals, 3, "ComboStep");

            var tAtk3To1 = stAttack3.AddTransition(stAttack1);
            ConfigureSmoothTransition(tAtk3To1, hasExitTime: false, duration: 0.06f);
            tAtk3To1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tAtk3To1.AddCondition(AnimatorConditionMode.Equals, 1, "ComboStep");

            // 3. Natural & Early Move-Cancel Exits -> Locomotion (InterruptionSource = Source prevents latched triggers!)
            WireAttackExitsToLocomotion(stAttack1, stLoco, exitTime: 0.90f, exitDur: 0.10f);
            WireAttackExitsToLocomotion(stAttack2, stLoco, exitTime: 0.90f, exitDur: 0.10f);
            WireAttackExitsToLocomotion(stAttack3, stLoco, exitTime: 0.92f, exitDur: 0.12f);

            // 4. Kut Darbesi (Skill) linear transitions (no AnyState self-retrigger)
            var tLocoSkill = stLoco.AddTransition(stSkill);
            ConfigureSmoothTransition(tLocoSkill, hasExitTime: false, duration: 0.05f);
            tLocoSkill.AddCondition(AnimatorConditionMode.If, 0f, "Skill");

            var tAtk1Skill = stAttack1.AddTransition(stSkill);
            ConfigureSmoothTransition(tAtk1Skill, hasExitTime: false, duration: 0.06f);
            tAtk1Skill.AddCondition(AnimatorConditionMode.If, 0f, "Skill");

            var tAtk2Skill = stAttack2.AddTransition(stSkill);
            ConfigureSmoothTransition(tAtk2Skill, hasExitTime: false, duration: 0.06f);
            tAtk2Skill.AddCondition(AnimatorConditionMode.If, 0f, "Skill");

            var tAtk3Skill = stAttack3.AddTransition(stSkill);
            ConfigureSmoothTransition(tAtk3Skill, hasExitTime: false, duration: 0.06f);
            tAtk3Skill.AddCondition(AnimatorConditionMode.If, 0f, "Skill");

            var tSkillToAtk1 = stSkill.AddTransition(stAttack1);
            ConfigureSmoothTransition(tSkillToAtk1, hasExitTime: false, duration: 0.06f);
            tSkillToAtk1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tSkillToAtk1.AddCondition(AnimatorConditionMode.Equals, 1, "ComboStep");

            WireAttackExitsToLocomotion(stSkill, stLoco, exitTime: 0.90f, exitDur: 0.12f);

            // 5. CRITICAL GUARDRAIL (#5): Emergency AnyState interrupts ONLY (DashRoll, Hit, Death) — ALL canTransitionToSelf = false!
            var tAnyDash = sm.AddAnyStateTransition(stDash);
            ConfigureInstantTransition(tAnyDash, hasExitTime: false);
            tAnyDash.canTransitionToSelf = false;
            tAnyDash.AddCondition(AnimatorConditionMode.If, 0f, "IsDashing");

            var tDashToAtk1 = stDash.AddTransition(stAttack1);
            ConfigureSmoothTransition(tDashToAtk1, hasExitTime: false, duration: 0.05f);
            tDashToAtk1.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDashing");
            tDashToAtk1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            tDashToAtk1.AddCondition(AnimatorConditionMode.Equals, 1, "ComboStep");

            var tDashBack = stDash.AddTransition(stLoco);
            ConfigureSmoothTransition(tDashBack, hasExitTime: false, duration: 0.06f);
            tDashBack.interruptionSource = TransitionInterruptionSource.Source;
            tDashBack.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDashing");

            var tAnyHit = sm.AddAnyStateTransition(stHit);
            ConfigureSmoothTransition(tAnyHit, hasExitTime: false, duration: 0.04f);
            tAnyHit.canTransitionToSelf = false;
            tAnyHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            tAnyHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDashing");

            var tHitBack = stHit.AddTransition(stLoco);
            ConfigureSmoothTransition(tHitBack, hasExitTime: true, duration: 0.08f, exitTime: 0.85f);
            tHitBack.interruptionSource = TransitionInterruptionSource.Source;

            var tAnyDeath = sm.AddAnyStateTransition(stDeath);
            ConfigureInstantTransition(tAnyDeath, hasExitTime: false);
            tAnyDeath.canTransitionToSelf = false;
            tAnyDeath.AddCondition(AnimatorConditionMode.If, 0f, "Die");
        }

        private static void WireAttackExitsToLocomotion(AnimatorState attackState, AnimatorState stLoco, float exitTime, float exitDur)
        {
            var tMoveCancel = attackState.AddTransition(stLoco);
            ConfigureSmoothTransition(tMoveCancel, hasExitTime: false, duration: 0.08f);
            tMoveCancel.interruptionSource = TransitionInterruptionSource.Source;
            tMoveCancel.AddCondition(AnimatorConditionMode.If, 0f, "CanMoveCancel");
            tMoveCancel.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");

            var tExit = attackState.AddTransition(stLoco);
            ConfigureSmoothTransition(tExit, hasExitTime: true, duration: exitDur, exitTime: exitTime);
            tExit.interruptionSource = TransitionInterruptionSource.Source;
        }

        // =========================================================================
        // 2. WOLF 3D SKELETAL FBX IMPORTER + BLENDTREE ANIMATOR CONTROLLER
        // =========================================================================

        private static void ConfigureWolfFbxImporter()
        {
            var importer = AssetImporter.GetAtPath(WolfLowPolyFbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[CharacterAnimationAssetBuilder] Wolf FBX not found at {WolfLowPolyFbxPath}");
                return;
            }

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.globalScale = 1f;
            importer.useFileScale = true;

            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults != null && defaults.Length > 0)
            {
                var clips = new ModelImporterClipAnimation[defaults.Length];
                for (int i = 0; i < defaults.Length; i++)
                {
                    ModelImporterClipAnimation c = defaults[i];
                    string cleanName = ExtractCleanClipName(c.takeName);
                    c.name = cleanName;

                    bool shouldLoop =
                        cleanName == "Idle" ||
                        cleanName == "Idle_2" ||
                        cleanName == "Idle_2_HeadLow" ||
                        cleanName == "Walk" ||
                        cleanName == "Gallop" ||
                        cleanName == "Eating";

                    c.loopTime = shouldLoop;
                    c.loopPose = shouldLoop;
                    c.lockRootRotation = true;
                    c.lockRootHeightY = true;
                    c.lockRootPositionXZ = true;
                    c.keepOriginalOrientation = true;
                    c.keepOriginalPositionY = true;
                    c.keepOriginalPositionXZ = true;
                    clips[i] = c;
                }

                importer.clipAnimations = clips;
            }

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        public static void RebuildWolfAnimatorOnly()
        {
            BuildWolfSkeletalAnimations();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void BuildWolfSkeletalAnimations()
        {
            if (AssetImporter.GetAtPath(WolfLowPolyFbxPath) == null)
            {
                AssetDatabase.ImportAsset(WolfLowPolyFbxPath, ImportAssetOptions.ForceUpdate);
            }

            ConfigureWolfFbxImporter();

            var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(WolfLowPolyFbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    clips[ExtractCleanClipName(clip.name)] = clip;
                }
            }

            if (clips.Count == 0)
            {
                Debug.LogWarning("[CharacterAnimationAssetBuilder] No AnimationClips found in Wolf_LowPoly.fbx.");
                return;
            }

            // Preserve WolfAnimatorController GUID in place so Jackal.prefab & AlphaJackal.prefab never lose references!
            AnimatorController controller = LoadOrResetAnimatorControllerInPlace(WolfControllerPath);
            // 11 active parameters aligned 1:1 with JackalAI & AlphaBossController
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "SpeedScale",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            controller.AddParameter("IsTelegraphing", AnimatorControllerParameterType.Bool);
            controller.AddParameter("PatrolVariant", AnimatorControllerParameterType.Int);
            controller.AddParameter("HitSide", AnimatorControllerParameterType.Float);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Lunge", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Land", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Slam", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // Map ALL 12 embedded clips from Wolf_LowPoly.fbx
            AnimationClip clipIdle = GetClip(clips, "Idle", "Idle_2");
            AnimationClip clipWalk = GetClip(clips, "Walk", "Gallop");
            AnimationClip clipGallop = GetClip(clips, "Gallop", "Walk");
            AnimationClip clipIdle2 = GetClip(clips, "Idle_2", "Idle");
            AnimationClip clipEating = GetClip(clips, "Eating", "Idle_2", "Idle");
            AnimationClip clipTelegraph = GetClip(clips, "Idle_2_HeadLow", "Idle");
            AnimationClip clipAttack = GetClip(clips, "Attack", "Gallop_Jump");
            AnimationClip clipLunge = GetClip(clips, "Gallop_Jump", "Attack", "Gallop");
            AnimationClip clipJumpToIdle = GetClip(clips, "Jump_ToIdle", "Gallop_Jump", "Idle");
            AnimationClip clipHitLeft = GetClip(clips, "Idle_HitReact_Left", "Idle_HitReact_Right", "Idle");
            AnimationClip clipHitRight = GetClip(clips, "Idle_HitReact_Right", "Idle_HitReact_Left", "Idle");
            AnimationClip clipDeath = GetClip(clips, "Death", "Idle");

            // 1. Locomotion 1D BlendTree (Idle 0.0, Walk 2.1, Gallop 4.6)
            BlendTree locoTree = new BlendTree
            {
                name = "LocomotionBlendTree",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            if (clipIdle != null) locoTree.AddChild(clipIdle, 0.0f);
            if (clipWalk != null) locoTree.AddChild(clipWalk, 2.1f);
            if (clipGallop != null) locoTree.AddChild(clipGallop, 4.6f);

            AnimatorState stLoco = sm.AddState("Locomotion", new Vector3(260, 60, 0));
            stLoco.motion = locoTree;
            sm.defaultState = stLoco;

            // 2. Calm Patrol Flavor States (Idle_2 + Eating)
            AnimatorState stPatrolLook = sm.AddState("PatrolLookAround", new Vector3(260, -90, 0));
            stPatrolLook.motion = clipIdle2;
            stPatrolLook.speed = 1.0f;

            AnimatorState stPatrolForage = sm.AddState("PatrolForage", new Vector3(260, 200, 0));
            stPatrolForage.motion = clipEating;
            stPatrolForage.speed = 0.95f;

            // 3. StalkCoil Telegraph State (tense predatory crouch, driven by SpeedScale)
            AnimatorState stStalkCoil = sm.AddState("StalkCoil", new Vector3(560, 60, 0));
            stStalkCoil.motion = clipTelegraph;
            stStalkCoil.speed = 1.75f;
            stStalkCoil.speedParameter = "SpeedScale";
            stStalkCoil.speedParameterActive = true;

            // 4. Snappy Predatory Combat States (SpeedScale accelerates Alpha Boss Phase 2/3!)
            AnimatorState stQuickBite = sm.AddState("QuickBite", new Vector3(520, 180, 0));
            stQuickBite.motion = clipAttack;
            stQuickBite.speed = 1.85f;
            stQuickBite.speedParameter = "SpeedScale";
            stQuickBite.speedParameterActive = true;

            AnimatorState stPounceLeap = sm.AddState("PounceLeap", new Vector3(520, -60, 0));
            stPounceLeap.motion = clipLunge;
            stPounceLeap.speed = 1.55f;
            stPounceLeap.speedParameter = "SpeedScale";
            stPounceLeap.speedParameterActive = true;

            AnimatorState stLandingSkid = sm.AddState("LandingSkid", new Vector3(760, -60, 0));
            stLandingSkid.motion = clipJumpToIdle;
            stLandingSkid.speed = 1.50f;
            stLandingSkid.speedParameter = "SpeedScale";
            stLandingSkid.speedParameterActive = true;

            AnimatorState stBossSlam = sm.AddState("BossSlam", new Vector3(760, 180, 0));
            stBossSlam.motion = clipJumpToIdle;
            stBossSlam.speed = 1.35f;
            stBossSlam.speedParameter = "SpeedScale";
            stBossSlam.speedParameterActive = true;

            // 5. Directional HitReact 1D BlendTree (HitSide < 0 => Left, >= 0 => Right)
            BlendTree hitTree = new BlendTree
            {
                name = "HitReactBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "HitSide",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(hitTree, controller);

            if (clipHitLeft != null) hitTree.AddChild(clipHitLeft, -0.5f);
            if (clipHitRight != null) hitTree.AddChild(clipHitRight, 0.0f);

            AnimatorState stHit = sm.AddState("HitReact", new Vector3(40, -60, 0));
            stHit.motion = hitTree;
            stHit.speed = 1.45f;

            // 6. Death State
            AnimatorState stDeath = sm.AddState("Death", new Vector3(40, 200, 0));
            stDeath.motion = clipDeath;
            stDeath.speed = 1.05f;

            // --- Transitions ---
            // Locomotion <-> StalkCoil (direct coil->attack paths prevent popping through Locomotion!)
            var tToCoil = stLoco.AddTransition(stStalkCoil);
            ConfigureSmoothTransition(tToCoil, hasExitTime: false, duration: 0.06f);
            tToCoil.AddCondition(AnimatorConditionMode.If, 0f, "IsTelegraphing");

            var tCoilToBite = stStalkCoil.AddTransition(stQuickBite);
            ConfigureSmoothTransition(tCoilToBite, hasExitTime: false, duration: 0.04f);
            tCoilToBite.AddCondition(AnimatorConditionMode.If, 0f, "Attack");

            var tCoilToLeap = stStalkCoil.AddTransition(stPounceLeap);
            ConfigureSmoothTransition(tCoilToLeap, hasExitTime: false, duration: 0.04f);
            tCoilToLeap.AddCondition(AnimatorConditionMode.If, 0f, "Lunge");

            var tCoilToSlam = stStalkCoil.AddTransition(stBossSlam);
            ConfigureSmoothTransition(tCoilToSlam, hasExitTime: false, duration: 0.05f);
            tCoilToSlam.AddCondition(AnimatorConditionMode.If, 0f, "Slam");

            var tFromCoil = stStalkCoil.AddTransition(stLoco);
            ConfigureSmoothTransition(tFromCoil, hasExitTime: false, duration: 0.08f);
            tFromCoil.interruptionSource = TransitionInterruptionSource.Source;
            tFromCoil.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTelegraphing");

            // Locomotion <-> PatrolLookAround (PatrolVariant == 1)
            var tToLook = stLoco.AddTransition(stPatrolLook);
            ConfigureSmoothTransition(tToLook, hasExitTime: false, duration: 0.18f);
            tToLook.AddCondition(AnimatorConditionMode.Equals, 1, "PatrolVariant");
            tToLook.AddCondition(AnimatorConditionMode.Less, 0.25f, "Speed");
            tToLook.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTelegraphing");

            var tLookExitVariant = stPatrolLook.AddTransition(stLoco);
            ConfigureSmoothTransition(tLookExitVariant, hasExitTime: false, duration: 0.08f);
            tLookExitVariant.AddCondition(AnimatorConditionMode.NotEqual, 1, "PatrolVariant");

            var tLookExitSpeed = stPatrolLook.AddTransition(stLoco);
            ConfigureSmoothTransition(tLookExitSpeed, hasExitTime: false, duration: 0.08f);
            tLookExitSpeed.AddCondition(AnimatorConditionMode.Greater, 0.35f, "Speed");

            var tLookToCoil = stPatrolLook.AddTransition(stStalkCoil);
            ConfigureSmoothTransition(tLookToCoil, hasExitTime: false, duration: 0.06f);
            tLookToCoil.AddCondition(AnimatorConditionMode.If, 0f, "IsTelegraphing");

            // Locomotion <-> PatrolForage (PatrolVariant == 2)
            var tToForage = stLoco.AddTransition(stPatrolForage);
            ConfigureSmoothTransition(tToForage, hasExitTime: false, duration: 0.22f);
            tToForage.AddCondition(AnimatorConditionMode.Equals, 2, "PatrolVariant");
            tToForage.AddCondition(AnimatorConditionMode.Less, 0.25f, "Speed");
            tToForage.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTelegraphing");

            var tForageExitVariant = stPatrolForage.AddTransition(stLoco);
            ConfigureSmoothTransition(tForageExitVariant, hasExitTime: false, duration: 0.08f);
            tForageExitVariant.AddCondition(AnimatorConditionMode.NotEqual, 2, "PatrolVariant");

            var tForageExitSpeed = stPatrolForage.AddTransition(stLoco);
            ConfigureSmoothTransition(tForageExitSpeed, hasExitTime: false, duration: 0.08f);
            tForageExitSpeed.AddCondition(AnimatorConditionMode.Greater, 0.35f, "Speed");

            var tForageToCoil = stPatrolForage.AddTransition(stStalkCoil);
            ConfigureSmoothTransition(tForageToCoil, hasExitTime: false, duration: 0.06f);
            tForageToCoil.AddCondition(AnimatorConditionMode.If, 0f, "IsTelegraphing");

            // AnyState -> QuickBite
            var tAnyAttack = sm.AddAnyStateTransition(stQuickBite);
            ConfigureSmoothTransition(tAnyAttack, hasExitTime: false, duration: 0.05f);
            tAnyAttack.canTransitionToSelf = false;
            tAnyAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");

            var tAttackBack = stQuickBite.AddTransition(stLoco);
            ConfigureSmoothTransition(tAttackBack, hasExitTime: true, duration: 0.09f, exitTime: 0.86f);
            tAttackBack.interruptionSource = TransitionInterruptionSource.Source;

            // AnyState -> PounceLeap
            var tAnyLunge = sm.AddAnyStateTransition(stPounceLeap);
            ConfigureSmoothTransition(tAnyLunge, hasExitTime: false, duration: 0.05f);
            tAnyLunge.canTransitionToSelf = false;
            tAnyLunge.AddCondition(AnimatorConditionMode.If, 0f, "Lunge");

            var tLungeBack = stPounceLeap.AddTransition(stLoco);
            ConfigureSmoothTransition(tLungeBack, hasExitTime: true, duration: 0.10f, exitTime: 0.86f);
            tLungeBack.interruptionSource = TransitionInterruptionSource.Source;

            // AnyState -> LandingSkid (SkidRecovery / RecoilHop landing)
            var tAnyLand = sm.AddAnyStateTransition(stLandingSkid);
            ConfigureSmoothTransition(tAnyLand, hasExitTime: false, duration: 0.05f);
            tAnyLand.canTransitionToSelf = false;
            tAnyLand.AddCondition(AnimatorConditionMode.If, 0f, "Land");

            var tLandBack = stLandingSkid.AddTransition(stLoco);
            ConfigureSmoothTransition(tLandBack, hasExitTime: true, duration: 0.09f, exitTime: 0.84f);
            tLandBack.interruptionSource = TransitionInterruptionSource.Source;

            // AnyState -> BossSlam (Alpha Phase 2 Ground Slam)
            var tAnySlam = sm.AddAnyStateTransition(stBossSlam);
            ConfigureSmoothTransition(tAnySlam, hasExitTime: false, duration: 0.05f);
            tAnySlam.canTransitionToSelf = false;
            tAnySlam.AddCondition(AnimatorConditionMode.If, 0f, "Slam");

            var tSlamBack = stBossSlam.AddTransition(stLoco);
            ConfigureSmoothTransition(tSlamBack, hasExitTime: true, duration: 0.10f, exitTime: 0.86f);
            tSlamBack.interruptionSource = TransitionInterruptionSource.Source;

            // AnyState -> HitReact (directional L/R via HitSide)
            var tAnyHit = sm.AddAnyStateTransition(stHit);
            ConfigureSmoothTransition(tAnyHit, hasExitTime: false, duration: 0.04f);
            tAnyHit.canTransitionToSelf = false;
            tAnyHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");

            var tHitBack = stHit.AddTransition(stLoco);
            ConfigureSmoothTransition(tHitBack, hasExitTime: true, duration: 0.08f, exitTime: 0.84f);
            tHitBack.interruptionSource = TransitionInterruptionSource.Source;

            // CRITICAL GUARDRAIL (#5): AnyState -> Death MUST have canTransitionToSelf = false, hasExitTime = false, duration = 0!
            var tAnyDeath = sm.AddAnyStateTransition(stDeath);
            ConfigureInstantTransition(tAnyDeath, hasExitTime: false);
            tAnyDeath.canTransitionToSelf = false;
            tAnyDeath.AddCondition(AnimatorConditionMode.If, 0f, "Die");

            EditorUtility.SetDirty(controller);
            Debug.Log($"[CharacterAnimationAssetBuilder] Built WolfAnimatorController (12/12 clip mapping) with {clips.Count} embedded FBX clips.");
        }

        // =========================================================================
        // HELPERS
        // =========================================================================

        private static Sprite[] LoadSpritesFromSheet(string assetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            var list = new List<Sprite>();
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite s)
                {
                    list.Add(s);
                }
            }
            return list.ToArray();
        }

        private static string ExtractCleanClipName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName))
                return string.Empty;

            int lastPipe = rawName.LastIndexOf('|');
            return lastPipe >= 0 && lastPipe < rawName.Length - 1
                ? rawName.Substring(lastPipe + 1).Trim()
                : rawName.Trim();
        }

        private static AnimationClip GetClip(Dictionary<string, AnimationClip> dict, params string[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                if (dict.TryGetValue(candidates[i], out AnimationClip clip) && clip != null)
                    return clip;
            }

            foreach (var kv in dict)
            {
                if (kv.Value != null)
                    return kv.Value;
            }

            return null;
        }

        private static void ConfigureInstantTransition(AnimatorStateTransition t, bool hasExitTime, float exitTime = 1f)
        {
            t.hasExitTime = hasExitTime;
            t.exitTime = exitTime;
            t.hasFixedDuration = true;
            t.duration = 0f;
            t.offset = 0f;
        }

        private static void ConfigureSmoothTransition(AnimatorStateTransition t, bool hasExitTime, float duration, float exitTime = 0.9f)
        {
            t.hasExitTime = hasExitTime;
            t.exitTime = exitTime;
            t.hasFixedDuration = true;
            t.duration = duration;
            t.offset = 0f;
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
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
#endif
