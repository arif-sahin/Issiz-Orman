using System;
using System.Collections.Generic;
using IssizOrman.Data;
using IssizOrman.Player;
using IssizOrman.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IssizOrman.Core
{
    public enum ObjectiveStage
    {
        AwakenFindBlade = 0,
        ExploreInscriptions = 1,
        ExploreForest = 2,
        AwakenedAltar = 3
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public static bool AutoStartOnReload { get; set; }

        [SerializeField] private Transform playerTransform;
        [SerializeField] private HealthComponent playerHealth;
        [SerializeField] private int totalLoreSigns = 1;
        [SerializeField] private bool autoCountSceneLoreSigns = true;

        private readonly HashSet<string> _readLoreSignIds = new HashSet<string>();
        private readonly HashSet<string> _awakenedMemoryIds = new HashSet<string>();
        private PlayerCombat _boundCombat;
        private bool _sceneHasUnarmedAwakening;

        public GameState State { get; private set; } = GameState.MainMenu;
        public Transform PlayerTransform => playerTransform;
        public HealthComponent PlayerHealth => playerHealth;
        public float RunElapsedSeconds { get; private set; }
        public int JackalsDefeated { get; private set; }
        public int LoreSignsReadCount => _readLoreSignIds.Count;
        public int TotalLoreSigns => totalLoreSigns;
        public IReadOnlyCollection<string> ReadLoreSignIds => _readLoreSignIds;
        public IReadOnlyCollection<string> AwakenedMemoryIds => _awakenedMemoryIds;
        public ObjectiveStage CurrentObjectiveStage { get; private set; } = ObjectiveStage.ExploreInscriptions;
        public bool HasSacredRelic { get; private set; }
        public bool AlphaDefeated { get; private set; }
        public bool IsInCombat { get; private set; }
        public bool IsBossActive { get; private set; }
        public float KutDamageMultiplier { get; private set; } = 1f;
        public string CurrentObjectiveText { get; private set; } = string.Empty;

        public event Action<GameState> OnGameStateChanged;
        public event Action OnRunStarted;
        public event Action<LoreSignDataSO> OnLoreOpened;
        public event Action<LoreSignDataSO, string, string> OnMemoryAwakeningTriggered;
        public event Action<int, int> OnLoreProgressChanged;
        public event Action<LootItemSO> OnItemCollected;
        public event Action<string> OnObjectiveChanged;
        public event Action<string> OnToastMessage;
        public event Action<bool> OnRunEnded;
        public event Action<bool, bool> OnCombatMusicStateChanged;
        public event Action<float> OnKutDamageMultiplierGranted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            AutoStartOnReload = false;
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            SaveManager.EnsureInstance();
            ResolvePlayerReferences();
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;

            if (playerHealth != null)
            {
                playerHealth.OnDied += HandlePlayerDied;
            }

            BindCombatEvents();
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;

            if (playerHealth != null)
            {
                playerHealth.OnDied -= HandlePlayerDied;
            }

            UnbindCombatEvents();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            ResolvePlayerReferences();
            BindCombatEvents();

            if (autoCountSceneLoreSigns)
            {
                LoreSign[] sceneSigns = FindObjectsByType<LoreSign>(FindObjectsSortMode.None);
                if (sceneSigns != null && sceneSigns.Length > 0)
                {
                    totalLoreSigns = sceneSigns.Length;
                }
            }

            _sceneHasUnarmedAwakening = DetectUnarmedAwakeningScene();

            if (playerHealth != null)
            {
                playerHealth.OnDied -= HandlePlayerDied;
                playerHealth.OnDied += HandlePlayerDied;
            }

            SetObjectiveStage(_sceneHasUnarmedAwakening ? ObjectiveStage.AwakenFindBlade : ObjectiveStage.ExploreInscriptions, forceNotify: true);
            OnLoreProgressChanged?.Invoke(LoreSignsReadCount, totalLoreSigns);

            if (AutoStartOnReload)
            {
                AutoStartOnReload = false;
                StartGame();
            }
            else
            {
                SetState(GameState.MainMenu);
            }
        }

        private void Update()
        {
            if (State == GameState.Playing)
            {
                RunElapsedSeconds += Time.deltaTime;
            }
        }

        public void StartGame()
        {
            BeginRunInternal();
        }

        /// <summary>
        /// Clears any existing JSON save file and starts a fresh run from the awakening state.
        /// </summary>
        public void StartNewGame()
        {
            SaveManager.EnsureInstance().DeleteSave();
            BeginRunInternal();
        }

        /// <summary>
        /// Enters Playing mode and immediately applies the saved JSON snapshot (equipment, inscriptions,
        /// memories, campfires, shortcuts, inventory, health, and checkpoint position).
        /// </summary>
        public bool ContinueFromSave()
        {
            SaveManager save = SaveManager.EnsureInstance();
            if (!save.HasSaveForActiveScene())
            {
                BeginRunInternal();
                return false;
            }

            BeginRunInternal();
            return save.ApplyLoadedSaveToScene(showToast: true);
        }

        private void BeginRunInternal()
        {
            RunElapsedSeconds = 0f;
            JackalsDefeated = 0;
            HasSacredRelic = false;
            AlphaDefeated = false;
            KutDamageMultiplier = 1f;
            _readLoreSignIds.Clear();
            _awakenedMemoryIds.Clear();
            SaveManager.Instance?.ResetSessionTracking();

            ObjectiveStage initialStage = _sceneHasUnarmedAwakening
                ? ObjectiveStage.AwakenFindBlade
                : ObjectiveStage.ExploreInscriptions;
            SetObjectiveStage(initialStage, forceNotify: true);
            OnLoreProgressChanged?.Invoke(0, totalLoreSigns);
            SetState(GameState.Playing);
            ReportCombatActivity(false, false);
            OnRunStarted?.Invoke();
        }

        /// <summary>
        /// Restores GameManager progression fields from a loaded GameSaveData snapshot.
        /// </summary>
        public void RestoreSaveProgress(GameSaveData data)
        {
            if (data == null)
                return;

            RunElapsedSeconds = Mathf.Max(0f, data.runElapsedSeconds);
            JackalsDefeated = Mathf.Max(0, data.jackalsDefeated);
            HasSacredRelic = data.hasSacredRelic;
            AlphaDefeated = data.alphaDefeated;
            KutDamageMultiplier = data.kutDamageMultiplier > 0.01f ? data.kutDamageMultiplier : 1f;

            _readLoreSignIds.Clear();
            if (data.readLoreSignIds != null)
            {
                for (int i = 0; i < data.readLoreSignIds.Count; i++)
                {
                    if (!string.IsNullOrEmpty(data.readLoreSignIds[i]))
                        _readLoreSignIds.Add(data.readLoreSignIds[i]);
                }
            }

            _awakenedMemoryIds.Clear();
            if (data.awakenedMemoryIds != null)
            {
                for (int i = 0; i < data.awakenedMemoryIds.Count; i++)
                {
                    if (!string.IsNullOrEmpty(data.awakenedMemoryIds[i]))
                        _awakenedMemoryIds.Add(data.awakenedMemoryIds[i]);
                }
            }

            ObjectiveStage restoredStage = (ObjectiveStage)Mathf.Clamp(
                data.objectiveStage,
                (int)ObjectiveStage.AwakenFindBlade,
                (int)ObjectiveStage.AwakenedAltar);
            SetObjectiveStage(restoredStage, forceNotify: true);
            OnLoreProgressChanged?.Invoke(LoreSignsReadCount, totalLoreSigns);
        }

        public void RestartGame()
        {
            HitStopManager.Instance?.CancelHitStop();
            Time.timeScale = 1f;
            AutoStartOnReload = true;
            ReloadActiveScene();
        }

        public void ReturnToMainMenu()
        {
            if (State == GameState.Playing ||
                State == GameState.Paused ||
                State == GameState.InventoryOpen ||
                State == GameState.LoreReading)
            {
                SaveManager.Instance?.SaveGame(showToast: false);
            }

            HitStopManager.Instance?.CancelHitStop();
            Time.timeScale = 1f;

            if (State == GameState.MainMenu)
            {
                return;
            }

            AutoStartOnReload = false;
            ReloadActiveScene();
        }

        private static void ReloadActiveScene()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.buildIndex >= 0)
            {
                SceneManager.LoadScene(activeScene.buildIndex);
            }
            else if (!string.IsNullOrEmpty(activeScene.name))
            {
                SceneManager.LoadScene(activeScene.name);
            }
        }

        public void TogglePause()
        {
            if (State == GameState.Playing)
            {
                SetState(GameState.Paused);
            }
            else if (State == GameState.Paused)
            {
                SetState(GameState.Playing);
            }
        }

        public void ToggleInventory()
        {
            if (State == GameState.Playing)
            {
                SetState(GameState.InventoryOpen);
            }
            else if (State == GameState.InventoryOpen)
            {
                SetState(GameState.Playing);
            }
        }

        public void OpenLoreSign(LoreSignDataSO data)
        {
            if (data == null || State != GameState.Playing)
            {
                return;
            }

            string key = !string.IsNullOrEmpty(data.signId) ? data.signId : data.name;
            bool newlyRead = _readLoreSignIds.Add(key);
            if (newlyRead)
            {
                OnLoreProgressChanged?.Invoke(LoreSignsReadCount, totalLoreSigns);
                if (!AlphaDefeated && !HasSacredRelic && CurrentObjectiveStage < ObjectiveStage.ExploreForest)
                {
                    SetObjectiveStage(ObjectiveStage.ExploreForest);
                }

                SaveManager.Instance?.SaveGame(showToast: false);
            }

            SetState(GameState.LoreReading);
            OnLoreOpened?.Invoke(data);
        }

        public void CloseLoreSign()
        {
            if (State == GameState.LoreReading)
            {
                SetState(GameState.Playing);
            }
        }

        public void TriggerMemoryAwakening(LoreSignDataSO memoryData, string combatHintTr = null, string combatHintEn = null)
        {
            if (memoryData == null)
                return;

            string key = !string.IsNullOrEmpty(memoryData.signId) ? memoryData.signId : memoryData.name;
            bool newlyAwakened = _awakenedMemoryIds.Add(key);
            OnMemoryAwakeningTriggered?.Invoke(memoryData, combatHintTr, combatHintEn);

            if (newlyAwakened && State == GameState.Playing)
            {
                SaveManager.Instance?.SaveGame(showToast: false);
            }
        }

        public void NotifyItemCollected(LootItemSO item)
        {
            if (item == null)
            {
                return;
            }

            if (item.itemType == LootItemType.SacredRelic)
            {
                HasSacredRelic = true;
                SetObjectiveStage(ObjectiveStage.AwakenedAltar);
                SaveManager.Instance?.SaveGame(showToast: false);
            }

            OnItemCollected?.Invoke(item);

            string itemLabel = GetLocalizedLootName(item);
            if (!string.IsNullOrEmpty(itemLabel))
            {
                ShowToast($"+ {itemLabel}");
            }
        }

        public void NotifyJackalDefeated(bool isAlpha)
        {
            JackalsDefeated++;

            if (isAlpha)
            {
                AlphaDefeated = true;
                SetObjectiveStage(ObjectiveStage.AwakenedAltar);
                ShowToast(LocalizationService.Pick(
                    "Kara Çakal (Alfa) yenildi! Kadim Sunak uyandı!",
                    "Black Jackal (Alpha) defeated! The Ancient Altar awakens!"));
                SaveManager.Instance?.SaveGame(showToast: false);
            }
            else if (!AlphaDefeated && !HasSacredRelic && CurrentObjectiveStage == ObjectiveStage.ExploreInscriptions && LoreSignsReadCount > 0)
            {
                SetObjectiveStage(ObjectiveStage.ExploreForest);
            }
        }

        public void ReportCombatActivity(bool anyAlerted, bool alphaAlerted)
        {
            if (State != GameState.Playing)
            {
                anyAlerted = false;
                alphaAlerted = false;
            }

            bool inCombat = anyAlerted || alphaAlerted;
            if (inCombat == IsInCombat && alphaAlerted == IsBossActive)
            {
                return;
            }

            IsInCombat = inCombat;
            IsBossActive = alphaAlerted;
            OnCombatMusicStateChanged?.Invoke(IsInCombat, IsBossActive);
        }

        public void GrantKutBlessing(float multiplier)
        {
            if (multiplier <= 0f)
            {
                return;
            }

            KutDamageMultiplier *= multiplier;
            OnKutDamageMultiplierGranted?.Invoke(multiplier);
        }

        public void TriggerVictory()
        {
            if (State == GameState.Victory || State == GameState.Defeat)
            {
                return;
            }

            SaveManager.Instance?.SaveGame(showToast: false);
            SetState(GameState.Victory);
            OnRunEnded?.Invoke(true);
        }

        public void ShowToast(string msg)
        {
            if (!string.IsNullOrEmpty(msg))
            {
                OnToastMessage?.Invoke(msg);
            }
        }

        public static string GetLocalizedLootName(LootItemSO item)
        {
            if (item == null)
                return string.Empty;

            if (!LocalizationService.IsEnglish)
                return !string.IsNullOrWhiteSpace(item.displayName) ? item.displayName : item.itemType.ToString();

            switch (item.itemType)
            {
                case LootItemType.HealingPotion:
                    return "Healing Potion";
                case LootItemType.JackalFang:
                    return "Jackal Fang";
                case LootItemType.SacredRelic:
                    return "Sacred Seal";
                default:
                    return !string.IsNullOrWhiteSpace(item.displayName) ? item.displayName : item.itemType.ToString();
            }
        }

        private void HandlePlayerDied()
        {
            if (State == GameState.Victory || State == GameState.Defeat)
            {
                return;
            }

            SetState(GameState.Defeat);
            OnRunEnded?.Invoke(false);
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            SetObjectiveStage(CurrentObjectiveStage, forceNotify: true);
        }

        private void HandleWeaponEquipped(WeaponDefinition weapon)
        {
            if (weapon != null && weapon.isArmed && CurrentObjectiveStage == ObjectiveStage.AwakenFindBlade)
            {
                SetObjectiveStage(LoreSignsReadCount > 0 ? ObjectiveStage.ExploreForest : ObjectiveStage.ExploreInscriptions);
            }
        }

        private void SetState(GameState newState)
        {
            State = newState;

            if (newState != GameState.Playing)
            {
                HitStopManager.Instance?.CancelHitStop();
            }

            if (newState == GameState.MainMenu ||
                newState == GameState.Victory ||
                newState == GameState.Defeat)
            {
                if (IsInCombat || IsBossActive)
                {
                    IsInCombat = false;
                    IsBossActive = false;
                    OnCombatMusicStateChanged?.Invoke(false, false);
                }
            }

            bool shouldPauseTime =
                newState == GameState.LoreReading ||
                newState == GameState.InventoryOpen ||
                newState == GameState.Paused;

            Time.timeScale = shouldPauseTime ? 0f : 1f;

            OnGameStateChanged?.Invoke(State);
        }

        private void SetObjectiveStage(ObjectiveStage stage, bool forceNotify = false)
        {
            string localized = FormatObjectiveText(stage);
            if (!forceNotify && CurrentObjectiveStage == stage && CurrentObjectiveText == localized)
            {
                return;
            }

            CurrentObjectiveStage = stage;
            CurrentObjectiveText = localized;
            OnObjectiveChanged?.Invoke(CurrentObjectiveText);
        }

        private string FormatObjectiveText(ObjectiveStage stage)
        {
            switch (stage)
            {
                case ObjectiveStage.AwakenFindBlade:
                    return LocalizationService.Pick(
                        "Taşta saplı kadim kılıcı kavra [E]",
                        "Grasp the ancient blade [E]");

                case ObjectiveStage.ExploreInscriptions:
                    return _sceneHasUnarmedAwakening
                        ? LocalizationService.Pick(
                            "Göktürk yazıtlarını incele [E]",
                            "Inspect the Old Turkic runes [E]")
                        : LocalizationService.Pick(
                            "Patikayı takip et, Bengü Taşı'nı incele",
                            "Follow the path & inspect the Runestone");

                case ObjectiveStage.ExploreForest:
                    return LocalizationService.Pick(
                        "Orman patikasında ilerle, Kadim Açıklığa ulaş",
                        "Follow the trail to the Ancient Clearing");

                case ObjectiveStage.AwakenedAltar:
                    return LocalizationService.Pick(
                        "Kadim Sunak uyandı! Sunağa ulaş [E]",
                        "Ancient Altar awakened! Seal it [E]");

                default:
                    return LocalizationService.Pick(
                        "Orman patikasını takip et",
                        "Follow the forest path");
            }
        }

        private bool DetectUnarmedAwakeningScene()
        {
            if (_boundCombat != null && _boundCombat.startingWeapon != null && !_boundCombat.startingWeapon.isArmed)
                return true;

            WeaponRelicPickup[] pickups = FindObjectsByType<WeaponRelicPickup>(FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null && pickups[i].weaponToEquip != null && pickups[i].weaponToEquip.isArmed)
                    return true;
            }

            return false;
        }

        private void BindCombatEvents()
        {
            if (_boundCombat == null && playerTransform != null)
            {
                _boundCombat = playerTransform.GetComponent<PlayerCombat>();
            }
            if (_boundCombat == null)
            {
                _boundCombat = FindFirstObjectByType<PlayerCombat>();
            }
            if (_boundCombat != null)
            {
                _boundCombat.OnWeaponEquipped -= HandleWeaponEquipped;
                _boundCombat.OnWeaponEquipped += HandleWeaponEquipped;
            }
        }

        private void UnbindCombatEvents()
        {
            if (_boundCombat != null)
            {
                _boundCombat.OnWeaponEquipped -= HandleWeaponEquipped;
                _boundCombat = null;
            }
        }

        private void ResolvePlayerReferences()
        {
            if (playerTransform == null)
            {
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    playerTransform = playerObj.transform;
                }
            }

            if (playerHealth == null && playerTransform != null)
            {
                playerHealth = playerTransform.GetComponent<HealthComponent>();
            }
        }
    }
}
