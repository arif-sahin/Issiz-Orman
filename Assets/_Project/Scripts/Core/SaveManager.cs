using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using IssizOrman.Data;
using IssizOrman.Player;
using IssizOrman.World;

namespace IssizOrman.Core
{
    /// <summary>
    /// Serializable JSON snapshot for Issiz Orman auto-save & continue flow (D05, Phase 2).
    /// Stores modular equipment, read Old Turkic inscriptions, awakened memories,
    /// language preference, campfire/world checkpoint, shortcuts, and run vitals.
    /// </summary>
    [Serializable]
    public class GameSaveData
    {
        public int version = 1;
        public string sceneName = string.Empty;
        public string savedAtUtc = string.Empty;
        public int language = (int)GameLanguage.Turkish;

        // Modular equipment (D07)
        public string equippedWeaponId = string.Empty;
        public string equippedOffHandId = string.Empty;
        public List<string> collectedRelicIds = new List<string>();

        // Narrative & Old Turkic inscriptions (D08 / D13)
        public List<string> readLoreSignIds = new List<string>();
        public List<string> awakenedMemoryIds = new List<string>();

        // World checkpoint & persistent shortcuts (D05)
        public bool hasCheckpoint;
        public float checkpointX;
        public float checkpointY;
        public float checkpointZ;
        public float checkpointYaw;
        public List<string> usedCampfireIds = new List<string>();
        public List<string> brokenBarricadeIds = new List<string>();

        // Run & combat progress
        public int objectiveStage;
        public int playerHealth = 100;
        public int playerMaxHealth = 100;
        public int potionCount;
        public int fangCount;
        public int totalFangsSpent;
        public bool hasSacredRelic;
        public bool alphaDefeated;
        public int activeKutBlessing;
        public int fangDamageBonusCount;
        public float kutDamageMultiplier = 1f;
        public int jackalsDefeated;
        public float runElapsedSeconds;
    }

    /// <summary>
    /// Atomic JSON auto-save manager persisted to Application.persistentDataPath/issiz_orman_save.json.
    /// Auto-creates itself via EnsureInstance() if not pre-placed in a scene so every scene
    /// (BeautyCorner_IssizOrman, ForestPath_Main, and future handcrafted scenes) gets seamless save/load.
    /// </summary>
    public class SaveManager : MonoBehaviour
    {
        public const string SaveFileName = "issiz_orman_save.json";

        public static SaveManager Instance { get; private set; }

        [Header("Optional Extra Equipment Catalog (Scene Pickups Are Auto-Discovered)")]
        [SerializeField] private WeaponDefinition[] weaponCatalog;
        [SerializeField] private OffHandDefinition[] offHandCatalog;

        private readonly HashSet<string> _collectedRelicIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _usedCampfireIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _brokenBarricadeIds = new HashSet<string>(StringComparer.Ordinal);

        private GameSaveData _cachedSave;
        private bool _cacheChecked;
        private bool _isRestoring;
        private bool _hasExplicitCheckpoint;
        private Vector3 _explicitCheckpointPos;
        private float _explicitCheckpointYaw;

        public bool IsRestoring => _isRestoring;
        public string SaveFilePath => Path.Combine(Application.persistentDataPath, SaveFileName);
        public GameSaveData CachedSave
        {
            get
            {
                EnsureCacheLoaded();
                return _cachedSave;
            }
        }

        public event Action<GameSaveData> OnSaveChanged;
        public event Action<GameSaveData> OnSaveApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        public static SaveManager EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            SaveManager existing = FindFirstObjectByType<SaveManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            GameObject go = new GameObject("SaveManager");
            GameObject systemsRoot = GameObject.Find("--- SYSTEMS ---");
            if (systemsRoot != null)
            {
                go.transform.SetParent(systemsRoot.transform, false);
            }

            Instance = go.AddComponent<SaveManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureCacheLoaded();

            // Sync persisted JSON language on startup if a save file exists and differs.
            if (_cachedSave != null)
            {
                GameLanguage savedLang = _cachedSave.language == (int)GameLanguage.English
                    ? GameLanguage.English
                    : GameLanguage.Turkish;
                if (LocalizationService.CurrentLanguage != savedLang)
                {
                    LocalizationService.SetLanguage(savedLang);
                }
            }
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnApplicationQuit()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || _isRestoring)
                return;

            if (gm.State == GameState.Playing ||
                gm.State == GameState.Paused ||
                gm.State == GameState.InventoryOpen ||
                gm.State == GameState.LoreReading)
            {
                SaveGame(showToast: false);
            }
        }

        public bool HasSaveFile()
        {
            EnsureCacheLoaded();
            return _cachedSave != null;
        }

        public bool HasSaveForActiveScene()
        {
            EnsureCacheLoaded();
            if (_cachedSave == null)
                return false;

            string activeScene = SceneManager.GetActiveScene().name;
            return string.IsNullOrEmpty(_cachedSave.sceneName) ||
                   string.Equals(_cachedSave.sceneName, activeScene, StringComparison.Ordinal);
        }

        public string GetSaveSummaryText()
        {
            EnsureCacheLoaded();
            if (_cachedSave == null)
                return string.Empty;

            bool en = LocalizationService.IsEnglish;
            int readCount = _cachedSave.readLoreSignIds != null ? _cachedSave.readLoreSignIds.Count : 0;
            int totalLore = GameManager.Instance != null ? Mathf.Max(1, GameManager.Instance.TotalLoreSigns) : Mathf.Max(1, readCount);

            string weaponLabel = ResolveSavedWeaponDisplayName(_cachedSave.equippedWeaponId, en);
            bool hasShield = !string.IsNullOrEmpty(_cachedSave.equippedOffHandId);

            StringBuilder sb = new StringBuilder();
            sb.Append(en ? "Saved: " : "Kayıt: ");
            sb.Append(weaponLabel);
            if (hasShield)
            {
                sb.Append(en ? " + Shield" : " + Kalkan");
            }
            sb.Append("  ·  ");
            sb.Append(en ? $"Inscriptions {readCount}/{totalLore}" : $"Yazıt {readCount}/{totalLore}");

            if (_cachedSave.awakenedMemoryIds != null && _cachedSave.awakenedMemoryIds.Count > 0)
            {
                sb.Append("  ·  ");
                sb.Append(en
                    ? $"Memories {_cachedSave.awakenedMemoryIds.Count}"
                    : $"Anı {_cachedSave.awakenedMemoryIds.Count}");
            }

            return sb.ToString();
        }

        public void ResetSessionTracking()
        {
            _collectedRelicIds.Clear();
            _usedCampfireIds.Clear();
            _brokenBarricadeIds.Clear();
            _hasExplicitCheckpoint = false;
        }

        public void RecordRelicCollectedAndSave(string relicId)
        {
            if (_isRestoring)
                return;

            if (!string.IsNullOrWhiteSpace(relicId))
            {
                _collectedRelicIds.Add(relicId);
            }

            SaveGame(showToast: false);
        }

        public void RecordCampfireRestAndSave(string campfireId, Vector3 checkpointPosition, float checkpointYaw)
        {
            if (_isRestoring)
                return;

            if (!string.IsNullOrWhiteSpace(campfireId))
            {
                _usedCampfireIds.Add(campfireId);
            }

            _hasExplicitCheckpoint = true;
            _explicitCheckpointPos = checkpointPosition;
            _explicitCheckpointYaw = checkpointYaw;
            SaveGame(showToast: false);
        }

        public void RecordBarricadeBrokenAndSave(string barricadeId)
        {
            if (_isRestoring)
                return;

            if (!string.IsNullOrWhiteSpace(barricadeId))
            {
                _brokenBarricadeIds.Add(barricadeId);
            }

            SaveGame(showToast: false);
        }

        /// <summary>
        /// Captures current scene progression into JSON using atomic temp-file replacement.
        /// </summary>
        public bool SaveGame(bool showToast = false)
        {
            if (_isRestoring)
                return false;

            GameManager gm = GameManager.Instance;
            if (gm == null)
                return false;

            // Avoid overwriting a valid save from MainMenu/Defeat unless explicitly saved during active play.
            if (gm.State == GameState.MainMenu || gm.State == GameState.Defeat)
                return false;

            GameSaveData data = CaptureCurrentState(gm);
            if (WriteSaveFileAtomic(data))
            {
                _cachedSave = data;
                _cacheChecked = true;
                OnSaveChanged?.Invoke(data);

                if (showToast)
                {
                    gm.ShowToast(LocalizationService.Pick("İlerleme kaydedildi", "Progress saved"));
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Applies the loaded JSON snapshot onto the active scene (weapons, shield, inscriptions,
        /// memories, shortcuts, campfires, inventory, health, and player/camera position).
        /// Must be called right after GameManager enters Playing and fires OnRunStarted.
        /// </summary>
        public bool ApplyLoadedSaveToScene(bool showToast = true)
        {
            EnsureCacheLoaded();
            if (_cachedSave == null || !HasSaveForActiveScene())
                return false;

            GameManager gm = GameManager.Instance;
            if (gm == null)
                return false;

            GameSaveData data = _cachedSave;
            _isRestoring = true;
            try
            {
                // 1. Language
                GameLanguage savedLang = data.language == (int)GameLanguage.English
                    ? GameLanguage.English
                    : GameLanguage.Turkish;
                LocalizationService.SetLanguage(savedLang);

                // 2. Session tracking sets
                _collectedRelicIds.Clear();
                if (data.collectedRelicIds != null)
                {
                    for (int i = 0; i < data.collectedRelicIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(data.collectedRelicIds[i]))
                            _collectedRelicIds.Add(data.collectedRelicIds[i]);
                    }
                }

                _usedCampfireIds.Clear();
                if (data.usedCampfireIds != null)
                {
                    for (int i = 0; i < data.usedCampfireIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(data.usedCampfireIds[i]))
                            _usedCampfireIds.Add(data.usedCampfireIds[i]);
                    }
                }

                _brokenBarricadeIds.Clear();
                if (data.brokenBarricadeIds != null)
                {
                    for (int i = 0; i < data.brokenBarricadeIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(data.brokenBarricadeIds[i]))
                            _brokenBarricadeIds.Add(data.brokenBarricadeIds[i]);
                    }
                }

                // 3. GameManager progression (read inscriptions, awakened memories, objective, stats)
                gm.RestoreSaveProgress(data);

                // 4. Modular Equipment (Weapon FIRST so allowOffHandShield validates before equipping Off-Hand!)
                PlayerCombat combat = FindFirstObjectByType<PlayerCombat>();
                if (combat != null)
                {
                    BuildEquipmentLookup(combat, out Dictionary<string, WeaponDefinition> weapons, out Dictionary<string, OffHandDefinition> offHands);

                    if (!string.IsNullOrEmpty(data.equippedWeaponId) &&
                        weapons.TryGetValue(data.equippedWeaponId, out WeaponDefinition savedWeapon) &&
                        savedWeapon != null)
                    {
                        combat.EquipWeapon(savedWeapon, playFeedback: false);
                    }

                    if (!string.IsNullOrEmpty(data.equippedOffHandId) &&
                        offHands.TryGetValue(data.equippedOffHandId, out OffHandDefinition savedOffHand) &&
                        savedOffHand != null)
                    {
                        combat.EquipOffHand(savedOffHand, playFeedback: false);
                    }

                    KutBlessingType savedBlessing = (KutBlessingType)data.activeKutBlessing;
                    if (savedBlessing != KutBlessingType.None)
                    {
                        combat.ApplyKutBlessing(savedBlessing);
                    }

                    for (int i = 0; i < data.fangDamageBonusCount; i++)
                    {
                        combat.ApplyFangDamageUpgrade(KutBlessingCatalog.DamageExchangeMultiplier);
                    }
                }

                // 5. Inventory
                PlayerInventory inventory = FindFirstObjectByType<PlayerInventory>();
                if (inventory != null)
                {
                    inventory.RestoreFromSave(
                        data.potionCount,
                        data.fangCount,
                        data.totalFangsSpent,
                        data.hasSacredRelic
                    );
                }

                // 6. Health
                HealthComponent health = gm.PlayerHealth;
                if (health == null && gm.PlayerTransform != null)
                {
                    health = gm.PlayerTransform.GetComponent<HealthComponent>();
                }
                if (health != null && data.playerMaxHealth > 0)
                {
                    int safeHp = Mathf.Clamp(data.playerHealth > 0 ? data.playerHealth : data.playerMaxHealth, 1, data.playerMaxHealth);
                    health.RestoreHealth(safeHp, data.playerMaxHealth);
                }

                // 7. World objects (Relics, Campfires, Barricades, Kut Shrine)
                ApplyWorldPersistence(data);

                // 8. Safe CharacterController teleport to saved checkpoint / last position
                if (data.hasCheckpoint && gm.PlayerTransform != null)
                {
                    Vector3 savedPos = new Vector3(data.checkpointX, data.checkpointY, data.checkpointZ);
                    _hasExplicitCheckpoint = true;
                    _explicitCheckpointPos = savedPos;
                    _explicitCheckpointYaw = data.checkpointYaw;

                    TeleportPlayerSafely(gm.PlayerTransform, savedPos, data.checkpointYaw);
                    CameraFollow3D.Instance?.SnapToGameplayPose();
                }

                OnSaveApplied?.Invoke(data);

                if (showToast)
                {
                    gm.ShowToast(LocalizationService.Pick("Kayıt yüklendi", "Save loaded"));
                }

                return true;
            }
            finally
            {
                _isRestoring = false;
            }
        }

        public void DeleteSave()
        {
            _cachedSave = null;
            _cacheChecked = true;
            ResetSessionTracking();

            try
            {
                if (File.Exists(SaveFilePath))
                {
                    File.Delete(SaveFilePath);
                }

                string tmpPath = SaveFilePath + ".tmp";
                if (File.Exists(tmpPath))
                {
                    File.Delete(tmpPath);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Failed to delete save file: {ex.Message}");
            }

            OnSaveChanged?.Invoke(null);
        }

        public void ReloadCacheFromDisk()
        {
            _cacheChecked = false;
            EnsureCacheLoaded();
            OnSaveChanged?.Invoke(_cachedSave);
        }

        private GameSaveData CaptureCurrentState(GameManager gm)
        {
            GameSaveData data = new GameSaveData
            {
                version = 1,
                sceneName = SceneManager.GetActiveScene().name,
                savedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                language = (int)LocalizationService.CurrentLanguage,
                objectiveStage = (int)gm.CurrentObjectiveStage,
                hasSacredRelic = gm.HasSacredRelic,
                alphaDefeated = gm.AlphaDefeated,
                kutDamageMultiplier = gm.KutDamageMultiplier,
                jackalsDefeated = gm.JackalsDefeated,
                runElapsedSeconds = gm.RunElapsedSeconds
            };

            // Read lore signs & awakened memories
            foreach (string id in gm.ReadLoreSignIds)
            {
                if (!string.IsNullOrEmpty(id))
                    data.readLoreSignIds.Add(id);
            }

            foreach (string id in gm.AwakenedMemoryIds)
            {
                if (!string.IsNullOrEmpty(id))
                    data.awakenedMemoryIds.Add(id);
            }

            // Equipment & combat upgrades
            PlayerCombat combat = FindFirstObjectByType<PlayerCombat>();
            if (combat != null)
            {
                if (combat.EquippedWeapon != null)
                {
                    data.equippedWeaponId = combat.EquippedWeapon.weaponId;
                }
                if (combat.EquippedOffHand != null)
                {
                    data.equippedOffHandId = combat.EquippedOffHand.offHandId;
                }
                data.activeKutBlessing = (int)combat.ActiveKutBlessing;
                data.fangDamageBonusCount = combat.FangDamageBonusCount;
            }

            // Inventory
            PlayerInventory inventory = FindFirstObjectByType<PlayerInventory>();
            if (inventory != null)
            {
                data.potionCount = inventory.PotionCount;
                data.fangCount = inventory.FangCount;
                data.totalFangsSpent = inventory.TotalFangsSpent;
                if (inventory.HasRelic)
                    data.hasSacredRelic = true;
            }

            // Health
            HealthComponent health = gm.PlayerHealth;
            if (health != null)
            {
                data.playerMaxHealth = Mathf.Max(1, health.MaxHealth);
                data.playerHealth = Mathf.Clamp(health.CurrentHealth, 1, data.playerMaxHealth);
            }

            // Collect scene persistence IDs (union with runtime tracking so nothing is missed)
            WeaponRelicPickup[] relics = FindObjectsByType<WeaponRelicPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < relics.Length; i++)
            {
                if (relics[i] != null && relics[i].IsCollected)
                {
                    _collectedRelicIds.Add(relics[i].PersistenceId);
                }
            }
            foreach (string id in _collectedRelicIds)
            {
                data.collectedRelicIds.Add(id);
            }

            CampfireShrine[] campfires = FindObjectsByType<CampfireShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < campfires.Length; i++)
            {
                if (campfires[i] != null && campfires[i].IsUsed)
                {
                    _usedCampfireIds.Add(campfires[i].PersistenceId);
                }
            }
            foreach (string id in _usedCampfireIds)
            {
                data.usedCampfireIds.Add(id);
            }

            DestructibleBarricade[] barricades = FindObjectsByType<DestructibleBarricade>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < barricades.Length; i++)
            {
                if (barricades[i] != null && barricades[i].IsDestroyed)
                {
                    _brokenBarricadeIds.Add(barricades[i].PersistenceId);
                }
            }
            foreach (string id in _brokenBarricadeIds)
            {
                data.brokenBarricadeIds.Add(id);
            }

            // Position / Checkpoint (prefer active player position when grounded/alive, fallback to last campfire)
            if (gm.PlayerTransform != null)
            {
                Vector3 pos = gm.PlayerTransform.position;
                data.hasCheckpoint = true;
                data.checkpointX = pos.x;
                data.checkpointY = pos.y;
                data.checkpointZ = pos.z;
                data.checkpointYaw = gm.PlayerTransform.eulerAngles.y;
            }
            else if (_hasExplicitCheckpoint)
            {
                data.hasCheckpoint = true;
                data.checkpointX = _explicitCheckpointPos.x;
                data.checkpointY = _explicitCheckpointPos.y;
                data.checkpointZ = _explicitCheckpointPos.z;
                data.checkpointYaw = _explicitCheckpointYaw;
            }

            return data;
        }

        private void ApplyWorldPersistence(GameSaveData data)
        {
            WeaponRelicPickup[] relics = FindObjectsByType<WeaponRelicPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < relics.Length; i++)
            {
                WeaponRelicPickup relic = relics[i];
                if (relic == null)
                    continue;

                bool collectedById = _collectedRelicIds.Contains(relic.PersistenceId);
                bool alreadyEquippedWeapon = relic.weaponToEquip != null &&
                    !string.IsNullOrEmpty(data.equippedWeaponId) &&
                    string.Equals(relic.weaponToEquip.weaponId, data.equippedWeaponId, StringComparison.Ordinal);
                bool alreadyEquippedOffHand = relic.offHandToEquip != null &&
                    !string.IsNullOrEmpty(data.equippedOffHandId) &&
                    string.Equals(relic.offHandToEquip.offHandId, data.equippedOffHandId, StringComparison.Ordinal);

                if (collectedById || alreadyEquippedWeapon || alreadyEquippedOffHand)
                {
                    relic.RestoreCollectedSilent();
                }
            }

            CampfireShrine[] campfires = FindObjectsByType<CampfireShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < campfires.Length; i++)
            {
                CampfireShrine shrine = campfires[i];
                if (shrine != null && _usedCampfireIds.Contains(shrine.PersistenceId))
                {
                    shrine.RestoreUsedSilent();
                }
            }

            DestructibleBarricade[] barricades = FindObjectsByType<DestructibleBarricade>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < barricades.Length; i++)
            {
                DestructibleBarricade barricade = barricades[i];
                if (barricade != null && _brokenBarricadeIds.Contains(barricade.PersistenceId))
                {
                    barricade.RestoreDestroyedSilent();
                }
            }

            KutBlessingType blessing = (KutBlessingType)data.activeKutBlessing;
            if (blessing != KutBlessingType.None)
            {
                KutBlessingShrine[] kutShrines = FindObjectsByType<KutBlessingShrine>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < kutShrines.Length; i++)
                {
                    if (kutShrines[i] != null)
                    {
                        kutShrines[i].RestoreClaimedSilent(blessing);
                    }
                }
            }
        }

        private void BuildEquipmentLookup(
            PlayerCombat combat,
            out Dictionary<string, WeaponDefinition> weapons,
            out Dictionary<string, OffHandDefinition> offHands)
        {
            Dictionary<string, WeaponDefinition> weaponMap = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
            Dictionary<string, OffHandDefinition> offHandMap = new Dictionary<string, OffHandDefinition>(StringComparer.Ordinal);

            void RegisterWeapon(WeaponDefinition w)
            {
                if (w != null && !string.IsNullOrEmpty(w.weaponId) && !weaponMap.ContainsKey(w.weaponId))
                    weaponMap[w.weaponId] = w;
            }

            void RegisterOffHand(OffHandDefinition o)
            {
                if (o != null && !string.IsNullOrEmpty(o.offHandId) && !offHandMap.ContainsKey(o.offHandId))
                    offHandMap[o.offHandId] = o;
            }

            if (combat != null)
            {
                RegisterWeapon(combat.startingWeapon);
                RegisterWeapon(combat.EquippedWeapon);
                RegisterOffHand(combat.startingOffHand);
                RegisterOffHand(combat.EquippedOffHand);
            }

            if (weaponCatalog != null)
            {
                for (int i = 0; i < weaponCatalog.Length; i++)
                    RegisterWeapon(weaponCatalog[i]);
            }

            if (offHandCatalog != null)
            {
                for (int i = 0; i < offHandCatalog.Length; i++)
                    RegisterOffHand(offHandCatalog[i]);
            }

            WeaponRelicPickup[] relics = FindObjectsByType<WeaponRelicPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < relics.Length; i++)
            {
                if (relics[i] != null)
                {
                    RegisterWeapon(relics[i].weaponToEquip);
                    RegisterOffHand(relics[i].offHandToEquip);
                }
            }

            WeaponDefinition[] resWeapons = Resources.LoadAll<WeaponDefinition>(string.Empty);
            if (resWeapons != null)
            {
                for (int i = 0; i < resWeapons.Length; i++)
                    RegisterWeapon(resWeapons[i]);
            }

            OffHandDefinition[] resOffHands = Resources.LoadAll<OffHandDefinition>(string.Empty);
            if (resOffHands != null)
            {
                for (int i = 0; i < resOffHands.Length; i++)
                    RegisterOffHand(resOffHands[i]);
            }

            weapons = weaponMap;
            offHands = offHandMap;
        }

        private string ResolveSavedWeaponDisplayName(string weaponId, bool english)
        {
            if (string.IsNullOrEmpty(weaponId))
                return english ? "Unarmed" : "Silahsız";

            PlayerCombat combat = FindFirstObjectByType<PlayerCombat>();
            BuildEquipmentLookup(combat, out Dictionary<string, WeaponDefinition> weapons, out _);
            if (weapons.TryGetValue(weaponId, out WeaponDefinition def) && def != null)
            {
                return def.GetLocalizedName(english);
            }

            return weaponId;
        }

        private static void TeleportPlayerSafely(Transform playerTransform, Vector3 targetPos, float targetYaw)
        {
            if (playerTransform == null)
                return;

            // Clamp Y safely above active Terrain so a saved position never sinks underground.
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                float terrainY = terrain.SampleHeight(targetPos) + terrain.GetPosition().y;
                if (targetPos.y < terrainY + 0.02f)
                {
                    targetPos.y = terrainY + 0.05f;
                }
            }

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            bool hadCc = cc != null && cc.enabled;
            if (hadCc)
                cc.enabled = false;

            playerTransform.SetPositionAndRotation(targetPos, Quaternion.Euler(0f, targetYaw, 0f));

            if (hadCc)
                cc.enabled = true;
        }

        private void HandleLanguageChanged(GameLanguage newLanguage)
        {
            if (_isRestoring)
                return;

            // Keep existing JSON save's language field synchronized when user toggles language in menu or pause.
            EnsureCacheLoaded();
            if (_cachedSave != null)
            {
                _cachedSave.language = (int)newLanguage;
                WriteSaveFileAtomic(_cachedSave);
            }
        }

        private void EnsureCacheLoaded()
        {
            if (_cacheChecked)
                return;

            _cacheChecked = true;
            _cachedSave = ReadSaveFile();
        }

        private GameSaveData ReadSaveFile()
        {
            try
            {
                string path = SaveFilePath;
                if (!File.Exists(path))
                    return null;

                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return null;

                GameSaveData data = JsonUtility.FromJson<GameSaveData>(json);
                if (data == null || data.version <= 0)
                    return null;

                data.collectedRelicIds ??= new List<string>();
                data.readLoreSignIds ??= new List<string>();
                data.awakenedMemoryIds ??= new List<string>();
                data.usedCampfireIds ??= new List<string>();
                data.brokenBarricadeIds ??= new List<string>();
                return data;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Could not read save JSON (ignoring corrupt file): {ex.Message}");
                return null;
            }
        }

        private bool WriteSaveFileAtomic(GameSaveData data)
        {
            if (data == null)
                return false;

            try
            {
                string path = SaveFilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(data, prettyPrint: true);
                string tmpPath = path + ".tmp";
                File.WriteAllText(tmpPath, json, Encoding.UTF8);
                File.Copy(tmpPath, path, overwrite: true);
                File.Delete(tmpPath);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Failed to write save JSON: {ex.Message}");
                return false;
            }
        }
    }
}
