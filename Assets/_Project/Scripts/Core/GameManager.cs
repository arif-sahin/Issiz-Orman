using System;
using System.Collections.Generic;
using IssizOrman.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IssizOrman.Core
{
    public class GameManager : MonoBehaviour
    {
        private const string InitialObjective = "Patikayı takip et ve Bengü Taşı'nı incele";
        private const string MidPathObjective = "Orman patikasında ilerle, Kadim Açıklığa ulaş";
        private const string AwakenedAltarObjective = "Kadim Sunak uyandı! Sunağa ulaş [E]";

        public static GameManager Instance { get; private set; }
        public static bool AutoStartOnReload { get; set; }

        [SerializeField] private Transform playerTransform;
        [SerializeField] private HealthComponent playerHealth;
        [SerializeField] private int totalLoreSigns = 1;
        [SerializeField] private bool autoCountSceneLoreSigns = true;

        private readonly HashSet<string> _readLoreSignIds = new HashSet<string>();
        private readonly HashSet<string> _awakenedMemoryIds = new HashSet<string>();

        public GameState State { get; private set; } = GameState.MainMenu;
        public Transform PlayerTransform => playerTransform;
        public HealthComponent PlayerHealth => playerHealth;
        public float RunElapsedSeconds { get; private set; }
        public int JackalsDefeated { get; private set; }
        public int LoreSignsReadCount => _readLoreSignIds.Count;
        public int TotalLoreSigns => totalLoreSigns;
        public bool HasSacredRelic { get; private set; }
        public bool AlphaDefeated { get; private set; }
        public bool IsInCombat { get; private set; }
        public bool IsBossActive { get; private set; }
        public float KutDamageMultiplier { get; private set; } = 1f;
        public string CurrentObjectiveText { get; private set; } = InitialObjective;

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
            ResolvePlayerReferences();
        }

        private void OnEnable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnDied += HandlePlayerDied;
            }
        }

        private void OnDisable()
        {
            if (playerHealth != null)
            {
                playerHealth.OnDied -= HandlePlayerDied;
            }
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

            if (autoCountSceneLoreSigns)
            {
                IssizOrman.World.LoreSign[] sceneSigns = FindObjectsByType<IssizOrman.World.LoreSign>(FindObjectsSortMode.None);
                if (sceneSigns != null && sceneSigns.Length > 0)
                {
                    totalLoreSigns = sceneSigns.Length;
                }
            }

            if (playerHealth != null)
            {
                playerHealth.OnDied -= HandlePlayerDied;
                playerHealth.OnDied += HandlePlayerDied;
            }

            CurrentObjectiveText = InitialObjective;
            OnLoreProgressChanged?.Invoke(LoreSignsReadCount, totalLoreSigns);
            OnObjectiveChanged?.Invoke(CurrentObjectiveText);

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
            RunElapsedSeconds = 0f;
            JackalsDefeated = 0;
            HasSacredRelic = false;
            AlphaDefeated = false;
            KutDamageMultiplier = 1f;
            _readLoreSignIds.Clear();

            SetObjective(InitialObjective);
            OnLoreProgressChanged?.Invoke(0, totalLoreSigns);
            SetState(GameState.Playing);
            ReportCombatActivity(false, false);
            OnRunStarted?.Invoke();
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
            if (_readLoreSignIds.Add(key))
            {
                OnLoreProgressChanged?.Invoke(LoreSignsReadCount, totalLoreSigns);
                if (!AlphaDefeated && !HasSacredRelic && CurrentObjectiveText == InitialObjective)
                {
                    SetObjective(MidPathObjective);
                }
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
            _awakenedMemoryIds.Add(key);
            OnMemoryAwakeningTriggered?.Invoke(memoryData, combatHintTr, combatHintEn);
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
                SetObjective(AwakenedAltarObjective);
            }

            OnItemCollected?.Invoke(item);

            if (!string.IsNullOrEmpty(item.displayName))
            {
                ShowToast($"+ {item.displayName}");
            }
        }

        public void NotifyJackalDefeated(bool isAlpha)
        {
            JackalsDefeated++;

            if (isAlpha)
            {
                AlphaDefeated = true;
                SetObjective(AwakenedAltarObjective);
                ShowToast("Kara Çakal (Alfa) yenildi! Kadim Sunak uyandı!");
            }
            else if (!AlphaDefeated && !HasSacredRelic && CurrentObjectiveText == InitialObjective)
            {
                SetObjective(MidPathObjective);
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

        private void HandlePlayerDied()
        {
            if (State == GameState.Victory || State == GameState.Defeat)
            {
                return;
            }

            SetState(GameState.Defeat);
            OnRunEnded?.Invoke(false);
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

        private void SetObjective(string objectiveText)
        {
            if (string.IsNullOrEmpty(objectiveText) || CurrentObjectiveText == objectiveText)
            {
                return;
            }

            CurrentObjectiveText = objectiveText;
            OnObjectiveChanged?.Invoke(CurrentObjectiveText);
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
