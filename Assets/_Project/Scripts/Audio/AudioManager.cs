using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using IssizOrman.Core;

namespace IssizOrman.Audio
{
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Mixer Routing (Optional)")]
        [SerializeField] private AudioMixerGroup ambientMixerGroup;
        [SerializeField] private AudioMixerGroup musicMixerGroup;
        [SerializeField] private AudioMixerGroup sfxMixerGroup;

        [Header("Volumes & Crossfade")]
        [Range(0f, 1f)] [SerializeField] private float ambientVolume = 0.24f;
        [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.36f;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = 0.80f;
        [SerializeField] private float musicCrossfadeDuration = 1.2f;
        [SerializeField] private int sfxPoolSize = 12;

        [Header("3D Spatial Predator Audio Pool")]
        [SerializeField] private int spatialSfxPoolSize = 10;
        [Range(0.72f, 0.85f)] [SerializeField] private float defaultSpatialBlend = 0.78f;
        [SerializeField] private float defaultSpatialMinDistance = 3.5f;
        [SerializeField] private float defaultSpatialMaxDistance = 28f;
        [SerializeField] private float spatialSpreadDegrees = 30f;

        [Header("Ambient & 3-Layer Music Clips (Leave Empty for Procedural Fallback)")]
        [SerializeField] private AudioClip ambientForestLoop;
        [SerializeField] private AudioClip musicExploreClip;
        [SerializeField] private AudioClip musicCombatClip;
        [SerializeField] private AudioClip musicBossClip;

        [Header("Combat & Movement SFX")]
        [SerializeField] private AudioClip[] swordSwingClips;
        [SerializeField] private AudioClip[] swordHitClips;
        [SerializeField] private AudioClip[] dashClips;
        [SerializeField] private AudioClip[] footstepClips;
        [SerializeField] private AudioClip[] playerHurtClips;

        [Header("Great Sword 3-Layer SFX (Optional: Drop WAV/OGG in Resources/Audio/SFX/Hero/)")]
        [SerializeField] private AudioClip[] greatSwordWhooshClips;
        [SerializeField] private AudioClip[] greatSwordEdgeWhistleClips;
        [SerializeField] private AudioClip[] greatSwordFinisherShimmerClips;
        [SerializeField] private AudioClip[] greatSwordMetalBiteClips;
        [SerializeField] private AudioClip[] greatSwordFleshThumpClips;
        [SerializeField] private AudioClip[] finisherRuneResonanceClips;

        [Header("Enemy, Boss & World SFX")]
        [SerializeField] private AudioClip[] jackalHowlClips;
        [SerializeField] private AudioClip[] jackalHurtClips;
        [SerializeField] private AudioClip[] jackalDeathClips;
        [SerializeField] private AudioClip[] bossShockwaveClips;
        [SerializeField] private AudioClip[] trapTriggerClips;
        [SerializeField] private AudioClip[] shrineBlessingClips;

        [Header("3D Predator SFX (Drop CC0 Mono WAV/OGG in Assets/_Project/Audio/SFX/Wolf/)")]
        [SerializeField] private AudioClip[] wolfGrowlWarnClips;
        [SerializeField] private AudioClip[] wolfSnarlTelegraphClips;
        [SerializeField] private AudioClip[] wolfBiteSnapClips;
        [SerializeField] private AudioClip[] wolfPounceWhooshClips;
        [SerializeField] private AudioClip[] wolfHitYelpClips;
        [SerializeField] private AudioClip[] wolfDeathWhimperClips;
        [SerializeField] private AudioClip[] alphaHowlCommandClips;
        [SerializeField] private AudioClip[] wolfPawDirtClips;

        [Header("Loot, Lore & UI SFX")]
        [SerializeField] private AudioClip[] lootPickupClips;
        [SerializeField] private AudioClip[] potionDrinkClips;
        [SerializeField] private AudioClip[] loreOpenClips;
        [SerializeField] private AudioClip[] uiClickClips;

        [Header("Run Stingers")]
        [SerializeField] private AudioClip[] victoryClips;
        [SerializeField] private AudioClip[] defeatClips;

        public AudioMixerGroup AmbientMixerGroup => ambientMixerGroup;
        public AudioMixerGroup MusicMixerGroup => musicMixerGroup != null ? musicMixerGroup : ambientMixerGroup;
        public AudioMixerGroup SfxMixerGroup => sfxMixerGroup;

        public bool IsMuted => _isMuted;
        public float MusicUserVolume => _musicUserVolume;
        public float SfxUserVolume => _sfxUserVolume;
        public event Action<bool> OnMuteChanged;
        public event Action<float, float> OnUserVolumesChanged;

        private const string PrefKeyMusicVol = "IssizOrman_MusicUserVolume";
        private const string PrefKeySfxVol = "IssizOrman_SfxUserVolume";

        private static bool _persistedMuted;
        private static bool _userVolLoaded;
        private static float _persistedMusicVol = 1f;
        private static float _persistedSfxVol = 1f;

        private bool _isMuted;
        private float _musicUserVolume = 1f;
        private float _sfxUserVolume = 1f;

        private AudioSource _ambientSource;
        private AudioSource _musicExploreSource;
        private AudioSource _musicCombatSource;
        private AudioSource _musicBossSource;
        private AudioSource[] _sfxPool;
        private float[] _sfxSourceBusyUntil;
        private int _nextPoolIndex;

        private int _lastHeroWhooshClipIdx = -1;
        private int _lastHeroThumpClipIdx = -1;
        private int _lastHeroResonanceClipIdx = -1;
        private float _lastFinisherResonanceTime = -10f;

        private enum PredatorSfxCategory
        {
            GrowlWarn = 0,
            SnarlTelegraph = 1,
            BiteSnap = 2,
            PounceWhoosh = 3,
            HitYelp = 4,
            DeathWhimper = 5,
            AlphaHowlCommand = 6,
            PawDirt = 7,
            BossShockwave = 8,
            DistantAmbientHowl = 9,
            Count = 10
        }

        private AudioSource[] _spatialSfxPool;
        private int[] _spatialSourceCategory;
        private float[] _spatialSourceEndTime;
        private int[] _spatialSourcePriority;
        private int _nextSpatialPoolIndex;
        private float[] _categoryLastPlayTime;
        private int[] _categoryLastClipIndex;

        private float _lastFootstepTime = -10f;
        private float _lastVictoryTime = -10f;
        private float _lastDefeatTime = -10f;

        private GameManager _boundGameManager;
        private GameState _currentGameState = GameState.MainMenu;
        private bool _inCombat;
        private bool _isBossActive;

        private float _exploreWeight = 0.78f;
        private float _combatWeight;
        private float _bossWeight;
        private float _ambientWeight = 0.85f;
        private float _lastRuneDecodeTickTime = -10f;
        private float _lastUiHoverTime = -10f;

        private AudioClip[] _weaponEquipClips;
        private AudioClip[] _runeChimeClips;
        private AudioClip[] _runeTickClips;
        private AudioClip[] _stoneRumbleClips;
        private AudioClip[] _kutSkillClips;
        private AudioClip[] _memoryAwakeningClips;
        private AudioClip[] _uiHoverClips;

        public int LoadedRealCc0ClipCount { get; private set; }

        private const int SampleRate = 44100;
        // 4 bars @ 100 BPM = 9.60s so all 3 adaptive music layers stay beat-locked
        private const float MusicLoopDuration = 9.60f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _isMuted = _persistedMuted;
            if (!_userVolLoaded)
            {
                _persistedMusicVol = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeyMusicVol, 1f));
                _persistedSfxVol = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefKeySfxVol, 1f));
                _userVolLoaded = true;
            }
            _musicUserVolume = _persistedMusicVol;
            _sfxUserVolume = _persistedSfxVol;
            AudioListener.volume = _isMuted ? 0f : 1f;

            EnsureAudioSources();
            TryLoadCc0ResourcesLibrary();
            TryLoadResourcesHeroClips();
            TryLoadResourcesPredatorClips();
            SyncLegacyAndHeroSwordClips();
            SyncLegacyAndPredatorWolfClips();
            EnsureProceduralFallbacks();
        }

        private void Start()
        {
            TryBindGameManager();
            StartAmbientAndMusicBeds();
        }

        private void Update()
        {
            UpdateAdaptiveMusicMix();
        }

        private void OnDestroy()
        {
            if (_boundGameManager != null)
            {
                _boundGameManager.OnGameStateChanged -= HandleGameStateChanged;
                _boundGameManager.OnCombatMusicStateChanged -= HandleCombatMusicStateChanged;
                _boundGameManager.OnRunEnded -= HandleRunEnded;
                _boundGameManager = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        // =====================================================================
        // Mute Control
        // =====================================================================

        public void ToggleMute()
        {
            SetMuted(!_isMuted);
        }

        public void SetMuted(bool muted)
        {
            _isMuted = muted;
            _persistedMuted = muted;
            AudioListener.volume = _isMuted ? 0f : 1f;
            OnMuteChanged?.Invoke(_isMuted);
        }

        /// <summary>
        /// Sets user-adjustable music volume slider (0..1), persisted via PlayerPrefs.
        /// </summary>
        public void SetMusicUserVolume(float normalized)
        {
            float clamped = Mathf.Clamp01(normalized);
            if (Mathf.Abs(_musicUserVolume - clamped) < 0.0005f)
                return;

            _musicUserVolume = clamped;
            _persistedMusicVol = clamped;
            PlayerPrefs.SetFloat(PrefKeyMusicVol, clamped);
            PlayerPrefs.Save();

            if (_isMuted && clamped > 0.01f)
                SetMuted(false);

            ApplyLiveChannelVolumes();
            OnUserVolumesChanged?.Invoke(_musicUserVolume, _sfxUserVolume);
        }

        /// <summary>
        /// Sets user-adjustable SFX & ambient volume slider (0..1), persisted via PlayerPrefs.
        /// </summary>
        public void SetSfxUserVolume(float normalized)
        {
            float clamped = Mathf.Clamp01(normalized);
            if (Mathf.Abs(_sfxUserVolume - clamped) < 0.0005f)
                return;

            _sfxUserVolume = clamped;
            _persistedSfxVol = clamped;
            PlayerPrefs.SetFloat(PrefKeySfxVol, clamped);
            PlayerPrefs.Save();

            if (_isMuted && clamped > 0.01f)
                SetMuted(false);

            ApplyLiveChannelVolumes();
            OnUserVolumesChanged?.Invoke(_musicUserVolume, _sfxUserVolume);
        }

        private float EffectiveSfxVolume => Mathf.Clamp01(sfxVolume * _sfxUserVolume);

        private void ApplyLiveChannelVolumes()
        {
            if (_ambientSource != null)
                _ambientSource.volume = ambientVolume * _ambientWeight * _sfxUserVolume;
            if (_musicExploreSource != null)
                _musicExploreSource.volume = musicVolume * _exploreWeight * _musicUserVolume;
            if (_musicCombatSource != null)
                _musicCombatSource.volume = musicVolume * _combatWeight * _musicUserVolume;
            if (_musicBossSource != null)
                _musicBossSource.volume = musicVolume * _bossWeight * _musicUserVolume;
        }

        // =====================================================================
        // GameManager Binding & Adaptive Music Crossfades
        // =====================================================================

        private void TryBindGameManager()
        {
            if (_boundGameManager != null)
            {
                return;
            }

            _boundGameManager = GameManager.Instance != null
                ? GameManager.Instance
                : FindFirstObjectByType<GameManager>();

            if (_boundGameManager != null)
            {
                _boundGameManager.OnGameStateChanged += HandleGameStateChanged;
                _boundGameManager.OnCombatMusicStateChanged += HandleCombatMusicStateChanged;
                _boundGameManager.OnRunEnded += HandleRunEnded;
                _currentGameState = _boundGameManager.State;
            }
        }

        private void HandleGameStateChanged(GameState state)
        {
            _currentGameState = state;
            if (state == GameState.MainMenu || state == GameState.Victory || state == GameState.Defeat)
            {
                _inCombat = false;
                _isBossActive = false;
            }
        }

        private void HandleCombatMusicStateChanged(bool inCombat, bool isBossActive)
        {
            _inCombat = inCombat;
            _isBossActive = isBossActive;
        }

        private void HandleRunEnded(bool victory)
        {
            _inCombat = false;
            _isBossActive = false;

            if (victory)
            {
                PlayVictory();
            }
            else
            {
                PlayDefeat();
            }
        }

        private void UpdateAdaptiveMusicMix()
        {
            float targetExplore;
            float targetCombat;
            float targetBoss;
            float targetAmbient;

            switch (_currentGameState)
            {
                case GameState.MainMenu:
                    targetExplore = 0.78f;
                    targetCombat = 0f;
                    targetBoss = 0f;
                    targetAmbient = 0.85f;
                    break;

                case GameState.Victory:
                case GameState.Defeat:
                    targetExplore = 0.16f;
                    targetCombat = 0f;
                    targetBoss = 0f;
                    targetAmbient = 0.45f;
                    break;

                case GameState.Paused:
                case GameState.LoreReading:
                case GameState.InventoryOpen:
                    targetExplore = _isBossActive ? 0.28f : 0.42f;
                    targetCombat = _inCombat ? 0.25f : 0f;
                    targetBoss = _isBossActive ? 0.30f : 0f;
                    targetAmbient = 0.60f;
                    break;

                default: // GameState.Playing
                    if (_isBossActive)
                    {
                        targetExplore = 0.58f;
                        targetCombat = 0.82f;
                        targetBoss = 1.0f;
                        targetAmbient = 0.55f;
                    }
                    else if (_inCombat)
                    {
                        targetExplore = 0.82f;
                        targetCombat = 0.95f;
                        targetBoss = 0f;
                        targetAmbient = 0.72f;
                    }
                    else
                    {
                        targetExplore = 1.0f;
                        targetCombat = 0f;
                        targetBoss = 0f;
                        targetAmbient = 1.0f;
                    }
                    break;
            }

            float fadeRate = 1f / Mathf.Max(0.15f, musicCrossfadeDuration);
            float step = fadeRate * Time.unscaledDeltaTime;

            _exploreWeight = Mathf.MoveTowards(_exploreWeight, targetExplore, step);
            _combatWeight = Mathf.MoveTowards(_combatWeight, targetCombat, step);
            _bossWeight = Mathf.MoveTowards(_bossWeight, targetBoss, step);
            _ambientWeight = Mathf.MoveTowards(_ambientWeight, targetAmbient, step);

            ApplyLiveChannelVolumes();
        }

        private void EnsureAudioSources()
        {
            _ambientSource = CreateLoopSource("AmbientSource", ambientMixerGroup, ambientVolume);

            AudioMixerGroup musicGroup = MusicMixerGroup;
            _musicExploreSource = CreateLoopSource("MusicExploreSource", musicGroup, musicVolume * _exploreWeight);
            _musicCombatSource = CreateLoopSource("MusicCombatSource", musicGroup, 0f);
            _musicBossSource = CreateLoopSource("MusicBossSource", musicGroup, 0f);

            int count = Mathf.Clamp(sfxPoolSize, 4, 24);
            _sfxPool = new AudioSource[count];
            _sfxSourceBusyUntil = new float[count];
            for (int i = 0; i < count; i++)
            {
                GameObject sfxObj = new GameObject($"SFXSource_{i}");
                sfxObj.transform.SetParent(transform, false);
                AudioSource src = sfxObj.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                src.outputAudioMixerGroup = sfxMixerGroup;
                _sfxPool[i] = src;
                _sfxSourceBusyUntil[i] = -10f;
            }

            int spatialCount = Mathf.Clamp(spatialSfxPoolSize, 6, 20);
            _spatialSfxPool = new AudioSource[spatialCount];
            _spatialSourceCategory = new int[spatialCount];
            _spatialSourceEndTime = new float[spatialCount];
            _spatialSourcePriority = new int[spatialCount];

            for (int i = 0; i < spatialCount; i++)
            {
                GameObject spatialObj = new GameObject($"SpatialSFXSource_{i}");
                spatialObj.transform.SetParent(transform, false);
                AudioSource src = spatialObj.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = Mathf.Clamp(defaultSpatialBlend, 0.72f, 0.85f);
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = Mathf.Max(0.5f, defaultSpatialMinDistance);
                src.maxDistance = Mathf.Max(src.minDistance + 1f, defaultSpatialMaxDistance);
                src.dopplerLevel = 0f;
                src.spread = spatialSpreadDegrees;
                src.outputAudioMixerGroup = sfxMixerGroup;

                _spatialSfxPool[i] = src;
                _spatialSourceCategory[i] = -1;
                _spatialSourceEndTime[i] = -10f;
                _spatialSourcePriority[i] = 256;
            }

            int catCount = (int)PredatorSfxCategory.Count;
            _categoryLastPlayTime = new float[catCount];
            _categoryLastClipIndex = new int[catCount];
            for (int i = 0; i < catCount; i++)
            {
                _categoryLastPlayTime[i] = -100f;
                _categoryLastClipIndex[i] = -1;
            }
        }

        private AudioSource CreateLoopSource(string objName, AudioMixerGroup mixerGroup, float initialVolume)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = initialVolume;
            src.outputAudioMixerGroup = mixerGroup;
            return src;
        }

        private void StartAmbientAndMusicBeds()
        {
            if (_ambientSource != null && ambientForestLoop != null)
            {
                _ambientSource.clip = ambientForestLoop;
                _ambientSource.volume = ambientVolume * _ambientWeight * _sfxUserVolume;
                if (!_ambientSource.isPlaying)
                {
                    _ambientSource.Play();
                }
            }

            // Start all 3 adaptive music stems on the exact same DSP timestamp so rhythms stay phase-locked
            double startDsp = AudioSettings.dspTime + 0.05;
            StartScheduledLoop(_musicExploreSource, musicExploreClip, musicVolume * _exploreWeight * _musicUserVolume, startDsp);
            StartScheduledLoop(_musicCombatSource, musicCombatClip, 0f, startDsp);
            StartScheduledLoop(_musicBossSource, musicBossClip, 0f, startDsp);
        }

        private static void StartScheduledLoop(AudioSource src, AudioClip clip, float volume, double dspStart)
        {
            if (src == null || clip == null)
            {
                return;
            }

            src.clip = clip;
            src.volume = volume;
            if (!src.isPlaying)
            {
                src.PlayScheduled(dspStart);
            }
        }

        // =====================================================================
        // Public Playback Contract
        // =====================================================================

        public void PlaySwordSwing(int comboStep = 1, bool isSkill = false)
        {
            if (isSkill)
            {
                PlayKutSkillSwing();
                return;
            }

            int step = Mathf.Clamp(comboStep, 1, 3);
            AudioClip[] whooshClips = HasAnyClip(greatSwordWhooshClips) ? greatSwordWhooshClips : swordSwingClips;

            // Single clean weighty blade air-cleave per swing (no noisy multi-clip mud or chime spam).
            if (step == 1)
            {
                PlayOneShotClip(whooshClips, 0.76f, 0.96f, 1.03f, ref _lastHeroWhooshClipIdx);
            }
            else if (step == 2)
            {
                PlayOneShotClip(whooshClips, 0.80f, 1.06f, 1.13f, ref _lastHeroWhooshClipIdx);
            }
            else
            {
                PlayOneShotClip(whooshClips, 0.88f, 0.82f, 0.89f, ref _lastHeroWhooshClipIdx);
            }
        }

        public void PlayKutSkillSwing()
        {
            if (HasAnyClip(_kutSkillClips))
            {
                PlayRandomClip(_kutSkillClips, 0.88f, 0.96f, 1.04f);
                return;
            }

            AudioClip[] whooshClips = HasAnyClip(greatSwordWhooshClips) ? greatSwordWhooshClips : swordSwingClips;
            PlayOneShotClip(whooshClips, 0.90f, 0.78f, 0.84f, ref _lastHeroWhooshClipIdx);
            PlayFinisherResonanceInternal(isKutSkill: true, volumeScale: 0.62f);
        }

        public void PlaySwordHit(int comboStep = 1, bool isSkill = false)
        {
            PlayHitImpact(comboStep, isSkill);
        }

        public void PlayHitImpact(int comboStep = 1, bool isKutSkill = false)
        {
            int step = Mathf.Clamp(comboStep, 1, 3);
            AudioClip[] impactClips = HasAnyClip(swordHitClips)
                ? swordHitClips
                : (HasAnyClip(greatSwordFleshThumpClips) ? greatSwordFleshThumpClips : greatSwordMetalBiteClips);

            // Single crisp, weighty ("tok") kinetic hit — plus deep Orhun drum resonance on combo finisher / Kut skill.
            if (isKutSkill || step >= 3)
            {
                PlayOneShotClip(impactClips, 0.90f, 0.86f, 0.94f, ref _lastHeroThumpClipIdx);
                PlayFinisherResonance(isKutSkill);
            }
            else if (step == 2)
            {
                PlayOneShotClip(impactClips, 0.84f, 1.03f, 1.10f, ref _lastHeroThumpClipIdx);
            }
            else
            {
                PlayOneShotClip(impactClips, 0.80f, 0.95f, 1.02f, ref _lastHeroThumpClipIdx);
            }
        }

        public void PlayFinisherResonance(bool isKutSkill = false)
        {
            PlayFinisherResonanceInternal(isKutSkill, isKutSkill ? 0.66f : 0.58f);
        }

        private void PlayFinisherResonanceInternal(bool isKutSkill, float volumeScale)
        {
            float now = Time.unscaledTime;
            if (now - _lastFinisherResonanceTime < 0.08f)
            {
                return;
            }

            _lastFinisherResonanceTime = now;
            float minPitch = isKutSkill ? 0.94f : 0.97f;
            float maxPitch = isKutSkill ? 1.00f : 1.04f;
            PlayOneShotClip(finisherRuneResonanceClips, volumeScale, minPitch, maxPitch, ref _lastHeroResonanceClipIdx);
        }

        public void PlayDash()
        {
            PlayRandomClip(dashClips, 0.62f, 0.95f, 1.07f);
        }

        public void PlayFootstep()
        {
            if (Time.unscaledTime - _lastFootstepTime < 0.14f)
            {
                return;
            }

            _lastFootstepTime = Time.unscaledTime;
            PlayRandomClip(footstepClips, 0.22f, 0.90f, 1.10f);
        }

        public void PlayPlayerHurt()
        {
            PlayRandomClip(playerHurtClips, 0.85f, 0.92f, 1.06f);
        }

        public void PlayJackalHowl(bool isAlpha = false)
        {
            AudioClip[] clips = HasAnyClip(alphaHowlCommandClips) ? alphaHowlCommandClips : jackalHowlClips;
            if (isAlpha)
            {
                PlayRandomClip(clips, 0.92f, 0.72f, 0.80f);
            }
            else
            {
                PlayRandomClip(clips, 0.72f, 0.94f, 1.08f);
            }
        }

        public void PlayJackalHurt()
        {
            AudioClip[] clips = HasAnyClip(wolfHitYelpClips) ? wolfHitYelpClips : jackalHurtClips;
            PlayRandomClip(clips, 0.74f, 0.90f, 1.12f);
        }

        public void PlayJackalDeath(bool isAlpha = false)
        {
            AudioClip[] clips = HasAnyClip(wolfDeathWhimperClips) ? wolfDeathWhimperClips : jackalDeathClips;
            if (isAlpha)
            {
                PlayRandomClip(clips, 0.95f, 0.68f, 0.76f);
            }
            else
            {
                PlayRandomClip(clips, 0.78f, 0.90f, 1.08f);
            }
        }

        public void PlayBossShockwave()
        {
            PlayRandomClip(bossShockwaveClips, 0.96f, 0.95f, 1.05f);
        }

        public void PlayBossShockwave(Vector3 worldPos)
        {
            TryPlaySpatialClip(
                bossShockwaveClips,
                worldPos,
                volumeScale: 0.98f,
                minPitch: 0.92f,
                maxPitch: 1.04f,
                spatialBlend: 0.72f,
                minDist: Mathf.Max(5.5f, defaultSpatialMinDistance),
                maxDist: Mathf.Max(34f, defaultSpatialMaxDistance),
                priority: 60,
                category: PredatorSfxCategory.BossShockwave,
                cooldownSec: 0.35f,
                maxConcurrent: 1);
        }

        // =====================================================================
        // 3D Spatial Pooled & Throttled Predator SFX Contract (Faz 6B)
        // =====================================================================

        public void PlayWolfGrowlWarn(Vector3 worldPos, bool isAlpha = false)
        {
            float blend = Mathf.Clamp(defaultSpatialBlend, 0.72f, 0.85f);
            TryPlaySpatialClip(
                wolfGrowlWarnClips,
                worldPos,
                volumeScale: isAlpha ? 0.90f : 0.76f,
                minPitch: isAlpha ? 0.72f : 0.90f,
                maxPitch: isAlpha ? 0.82f : 1.12f,
                spatialBlend: blend,
                minDist: defaultSpatialMinDistance,
                maxDist: defaultSpatialMaxDistance,
                priority: 96,
                category: PredatorSfxCategory.GrowlWarn,
                cooldownSec: 0.85f,
                maxConcurrent: 2);
        }

        public void PlayWolfSnarlTelegraph(Vector3 worldPos, bool isAlpha = false)
        {
            // Highest combat mix priority (64): primary diegetic replacement for floor arrows
            TryPlaySpatialClip(
                wolfSnarlTelegraphClips,
                worldPos,
                volumeScale: isAlpha ? 1.0f : 0.90f,
                minPitch: isAlpha ? 0.74f : 0.92f,
                maxPitch: isAlpha ? 0.84f : 1.12f,
                spatialBlend: 0.72f,
                minDist: Mathf.Max(4.2f, defaultSpatialMinDistance),
                maxDist: defaultSpatialMaxDistance,
                priority: 64,
                category: PredatorSfxCategory.SnarlTelegraph,
                cooldownSec: 0.18f,
                maxConcurrent: 2);
        }

        public void PlayWolfBiteSnap(Vector3 worldPos, bool isAlpha = false)
        {
            TryPlaySpatialClip(
                wolfBiteSnapClips,
                worldPos,
                volumeScale: isAlpha ? 0.96f : 0.86f,
                minPitch: isAlpha ? 0.78f : 0.90f,
                maxPitch: isAlpha ? 0.88f : 1.12f,
                spatialBlend: 0.74f,
                minDist: defaultSpatialMinDistance,
                maxDist: Mathf.Min(24f, defaultSpatialMaxDistance),
                priority: 76,
                category: PredatorSfxCategory.BiteSnap,
                cooldownSec: 0.10f,
                maxConcurrent: 3);
        }

        public void PlayWolfPounceWhoosh(Vector3 worldPos, bool isAlpha = false)
        {
            float blend = Mathf.Clamp(defaultSpatialBlend, 0.72f, 0.85f);
            TryPlaySpatialClip(
                wolfPounceWhooshClips,
                worldPos,
                volumeScale: isAlpha ? 0.86f : 0.74f,
                minPitch: isAlpha ? 0.78f : 0.90f,
                maxPitch: isAlpha ? 0.86f : 1.12f,
                spatialBlend: blend,
                minDist: defaultSpatialMinDistance,
                maxDist: Mathf.Min(24f, defaultSpatialMaxDistance),
                priority: 104,
                category: PredatorSfxCategory.PounceWhoosh,
                cooldownSec: 0.15f,
                maxConcurrent: 2);
        }

        public void PlayWolfHitYelp(Vector3 worldPos, bool isAlpha = false)
        {
            AudioClip[] clips = HasAnyClip(wolfHitYelpClips) ? wolfHitYelpClips : jackalHurtClips;
            TryPlaySpatialClip(
                clips,
                worldPos,
                volumeScale: isAlpha ? 0.92f : 0.80f,
                minPitch: isAlpha ? 0.70f : 0.90f,
                maxPitch: isAlpha ? 0.80f : 1.12f,
                spatialBlend: 0.74f,
                minDist: defaultSpatialMinDistance,
                maxDist: defaultSpatialMaxDistance,
                priority: 84,
                category: PredatorSfxCategory.HitYelp,
                cooldownSec: 0.12f,
                maxConcurrent: 2);
        }

        public void PlayWolfDeathWhimper(Vector3 worldPos, bool isAlpha = false)
        {
            AudioClip[] clips = HasAnyClip(wolfDeathWhimperClips) ? wolfDeathWhimperClips : jackalDeathClips;
            TryPlaySpatialClip(
                clips,
                worldPos,
                volumeScale: isAlpha ? 0.98f : 0.84f,
                minPitch: isAlpha ? 0.68f : 0.90f,
                maxPitch: isAlpha ? 0.76f : 1.08f,
                spatialBlend: 0.76f,
                minDist: Mathf.Max(4.0f, defaultSpatialMinDistance),
                maxDist: defaultSpatialMaxDistance,
                priority: 88,
                category: PredatorSfxCategory.DeathWhimper,
                cooldownSec: 0.20f,
                maxConcurrent: 2);
        }

        public void PlayAlphaHowlCommand(Vector3 worldPos, bool isAlpha = true)
        {
            AudioClip[] clips = HasAnyClip(alphaHowlCommandClips) ? alphaHowlCommandClips : jackalHowlClips;
            TryPlaySpatialClip(
                clips,
                worldPos,
                volumeScale: isAlpha ? 0.98f : 0.82f,
                minPitch: isAlpha ? 0.72f : 0.92f,
                maxPitch: isAlpha ? 0.80f : 1.08f,
                spatialBlend: isAlpha ? 0.72f : 0.80f,
                minDist: isAlpha ? 6.0f : 5.0f,
                maxDist: isAlpha ? 36f : 32f,
                priority: 68,
                category: PredatorSfxCategory.AlphaHowlCommand,
                cooldownSec: 2.50f,
                maxConcurrent: 1);
        }

        public void PlayWolfPawFootstep(Vector3 worldPos, bool isAlpha = false, bool isSkid = false)
        {
            float baseVol = isSkid ? 0.42f : 0.28f;
            float vol = isAlpha ? baseVol + 0.08f : baseVol;
            float minP = isAlpha ? 0.76f : (isSkid ? 0.84f : 0.90f);
            float maxP = isAlpha ? 0.86f : (isSkid ? 1.00f : 1.12f);

            TryPlaySpatialClip(
                wolfPawDirtClips,
                worldPos,
                volumeScale: vol,
                minPitch: minP,
                maxPitch: maxP,
                spatialBlend: 0.85f,
                minDist: 2.5f,
                maxDist: 18f,
                priority: isSkid ? 128 : 160,
                category: PredatorSfxCategory.PawDirt,
                cooldownSec: isSkid ? 0.12f : 0.14f,
                maxConcurrent: 3);
        }

        public bool PlayDistantAmbientHowl(
            Vector3 worldPos,
            float volumeScale,
            float minPitch,
            float maxPitch,
            float spatialBlend,
            float minDist,
            float maxDist)
        {
            if (_isBossActive)
            {
                return false;
            }

            // Never overlap a distant ambient howl with a recent combat/Alpha command howl
            float now = Time.unscaledTime;
            if (_categoryLastPlayTime != null &&
                now - _categoryLastPlayTime[(int)PredatorSfxCategory.AlphaHowlCommand] < 4.0f)
            {
                return false;
            }

            AudioClip[] clips = HasAnyClip(alphaHowlCommandClips) ? alphaHowlCommandClips : jackalHowlClips;
            AudioMixerGroup group = ambientMixerGroup != null ? ambientMixerGroup : sfxMixerGroup;

            return TryPlaySpatialClip(
                clips,
                worldPos,
                volumeScale: volumeScale,
                minPitch: minPitch,
                maxPitch: maxPitch,
                spatialBlend: Mathf.Clamp(spatialBlend, 0.72f, 0.95f),
                minDist: Mathf.Max(6f, minDist),
                maxDist: Mathf.Max(minDist + 8f, maxDist),
                priority: 140,
                category: PredatorSfxCategory.DistantAmbientHowl,
                cooldownSec: 5.0f,
                maxConcurrent: 1,
                overrideGroup: group);
        }

        public void PlayShrineBlessing()
        {
            PlayRandomClip(shrineBlessingClips, 0.86f, 0.98f, 1.03f);
        }

        public void PlayTrapTrigger()
        {
            PlayRandomClip(trapTriggerClips, 0.86f, 0.93f, 1.07f);
        }

        public void PlayLootPickup()
        {
            PlayRandomClip(lootPickupClips, 0.76f, 0.96f, 1.08f);
        }

        public void PlayPotionDrink()
        {
            PlayRandomClip(potionDrinkClips, 0.82f, 0.97f, 1.04f);
        }

        public void PlayLoreOpen()
        {
            PlayRandomClip(loreOpenClips, 0.58f, 0.96f, 1.03f);
        }

        public void PlayUIHover()
        {
            float now = Time.unscaledTime;
            if (now - _lastUiHoverTime < 0.055f)
                return;

            _lastUiHoverTime = now;
            if (HasAnyClip(_uiHoverClips))
                PlayRandomClip(_uiHoverClips, 0.28f, 0.97f, 1.04f);
        }

        public void PlayUIClick()
        {
            PlayRandomClip(uiClickClips, 0.48f, 0.97f, 1.04f);
        }

        public void PlayOneShotExternal(AudioClip clip, float volumeScale = 0.85f, float pitch = 1.0f)
        {
            if (clip == null || _sfxPool == null || _sfxPool.Length == 0)
                return;

            float now = Time.unscaledTime;
            int slot = AcquireOneShotSfxSourceSlot(now);
            AudioSource source = _sfxPool[slot];
            float clampedPitch = Mathf.Clamp(pitch, 0.5f, 1.6f);

            source.volume = 1f;
            source.pitch = clampedPitch;
            source.PlayOneShot(clip, Mathf.Clamp01(volumeScale * EffectiveSfxVolume));

            if (_sfxSourceBusyUntil != null && slot >= 0 && slot < _sfxSourceBusyUntil.Length)
            {
                _sfxSourceBusyUntil[slot] = now + (clip.length / Mathf.Max(0.25f, clampedPitch));
            }
        }

        public void PlayWeaponEquip()
        {
            if (HasAnyClip(_weaponEquipClips))
                PlayRandomClip(_weaponEquipClips, 0.78f, 0.96f, 1.04f);
            else
                PlayRandomClip(swordSwingClips, 0.68f, 1.08f, 1.16f);
        }

        public void PlayRuneDecodeStart()
        {
            if (HasAnyClip(_runeChimeClips))
                PlayRandomClip(_runeChimeClips, 0.62f, 0.96f, 1.04f);
            else
                PlayLoreOpen();
        }

        public void PlayRuneDecodeTick()
        {
            float now = Time.unscaledTime;
            if (now - _lastRuneDecodeTickTime < 0.095f)
                return;

            _lastRuneDecodeTickTime = now;
            if (HasAnyClip(_runeTickClips))
                PlayRandomClip(_runeTickClips, 0.22f, 0.94f, 1.12f);
            else if (HasAnyClip(uiClickClips))
                PlayRandomClip(uiClickClips, 0.14f, 1.25f, 1.40f);
        }

        public void PlayMemoryAwakening()
        {
            PlayWeaponEquip();
            if (HasAnyClip(_memoryAwakeningClips))
                PlayRandomClip(_memoryAwakeningClips, 0.82f, 0.98f, 1.02f);
            else if (HasAnyClip(_runeChimeClips))
                PlayRandomClip(_runeChimeClips, 0.74f, 0.92f, 1.00f);
            else
                PlayShrineBlessing();
        }

        public void PlayVictory()
        {
            if (Time.unscaledTime - _lastVictoryTime < 0.5f)
            {
                return;
            }

            _lastVictoryTime = Time.unscaledTime;
            PlayRandomClip(victoryClips, 0.90f, 1.0f, 1.0f);
        }

        public void PlayDefeat()
        {
            if (Time.unscaledTime - _lastDefeatTime < 0.5f)
            {
                return;
            }

            _lastDefeatTime = Time.unscaledTime;
            PlayRandomClip(defeatClips, 0.88f, 1.0f, 1.0f);
        }

        public AudioClip GetHowlClip()
        {
            AudioClip clip = PickValidClip(alphaHowlCommandClips);
            return clip != null ? clip : PickValidClip(jackalHowlClips);
        }

        // =====================================================================
        // Internal Pool Playback (2D + 3D Spatial Throttled Pool)
        // =====================================================================

        private bool TryPlaySpatialClip(
            AudioClip[] clips,
            Vector3 worldPos,
            float volumeScale,
            float minPitch,
            float maxPitch,
            float spatialBlend,
            float minDist,
            float maxDist,
            int priority,
            PredatorSfxCategory category,
            float cooldownSec,
            int maxConcurrent,
            AudioMixerGroup overrideGroup = null)
        {
            if (_spatialSfxPool == null || _spatialSfxPool.Length == 0 || clips == null || clips.Length == 0)
            {
                return false;
            }

            int catIdx = (int)category;
            float now = Time.unscaledTime;

            if (now - _categoryLastPlayTime[catIdx] < cooldownSec)
            {
                return false;
            }

            int activeInCategory = 0;
            for (int i = 0; i < _spatialSfxPool.Length; i++)
            {
                if (_spatialSourceCategory[i] == catIdx &&
                    _spatialSfxPool[i].isPlaying &&
                    now < _spatialSourceEndTime[i])
                {
                    activeInCategory++;
                    if (activeInCategory >= maxConcurrent)
                    {
                        return false;
                    }
                }
            }

            AudioClip clip = PickValidClipNoRepeat(clips, catIdx);
            if (clip == null)
            {
                return false;
            }

            int slot = AcquireSpatialSourceSlot(priority, now);
            if (slot < 0)
            {
                return false;
            }

            AudioSource source = _spatialSfxPool[slot];
            float chosenPitch = UnityEngine.Random.Range(minPitch, maxPitch);

            source.transform.position = worldPos;
            source.spatialBlend = Mathf.Clamp(spatialBlend, 0.65f, 1f);
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = Mathf.Max(0.5f, minDist);
            source.maxDistance = Mathf.Max(source.minDistance + 1f, maxDist);
            source.dopplerLevel = 0f;
            source.spread = spatialSpreadDegrees;
            source.priority = Mathf.Clamp(priority, 0, 256);
            source.outputAudioMixerGroup = overrideGroup != null ? overrideGroup : sfxMixerGroup;
            source.clip = clip;
            source.volume = Mathf.Clamp01(volumeScale * EffectiveSfxVolume);
            source.pitch = chosenPitch;
            source.Play();

            _categoryLastPlayTime[catIdx] = now;
            _spatialSourceCategory[slot] = catIdx;
            _spatialSourcePriority[slot] = source.priority;
            _spatialSourceEndTime[slot] = now + (clip.length / Mathf.Max(0.25f, chosenPitch));
            return true;
        }

        private int AcquireSpatialSourceSlot(int requestedPriority, float now)
        {
            int len = _spatialSfxPool.Length;

            // Pass 1: find an idle spatial source
            for (int i = 0; i < len; i++)
            {
                int idx = (_nextSpatialPoolIndex + i) % len;
                if (!_spatialSfxPool[idx].isPlaying || now >= _spatialSourceEndTime[idx])
                {
                    _nextSpatialPoolIndex = (idx + 1) % len;
                    return idx;
                }
            }

            // Pass 2: steal only the lowest-priority (highest numeric priority value) oldest source
            int stealIdx = -1;
            int worstPriority = requestedPriority;
            float earliestEnd = float.MaxValue;

            for (int i = 0; i < len; i++)
            {
                int p = _spatialSourcePriority[i];
                if (p > worstPriority || (p == worstPriority && _spatialSourceEndTime[i] < earliestEnd))
                {
                    worstPriority = p;
                    earliestEnd = _spatialSourceEndTime[i];
                    stealIdx = i;
                }
            }

            if (stealIdx >= 0)
            {
                _nextSpatialPoolIndex = (stealIdx + 1) % len;
            }

            return stealIdx;
        }

        private AudioClip PickValidClipNoRepeat(AudioClip[] clips, int categoryIndex)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int validCount = 0;
            int lastSingleIdx = -1;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    validCount++;
                    lastSingleIdx = i;
                }
            }

            if (validCount == 0)
            {
                return null;
            }

            if (validCount == 1)
            {
                _categoryLastClipIndex[categoryIndex] = lastSingleIdx;
                return clips[lastSingleIdx];
            }

            int lastIdx = _categoryLastClipIndex[categoryIndex];
            bool canExcludeLast = lastIdx >= 0 && lastIdx < clips.Length && clips[lastIdx] != null;
            int poolCount = canExcludeLast ? validCount - 1 : validCount;
            int target = UnityEngine.Random.Range(0, poolCount);

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null || (canExcludeLast && i == lastIdx))
                {
                    continue;
                }

                if (target == 0)
                {
                    _categoryLastClipIndex[categoryIndex] = i;
                    return clips[i];
                }

                target--;
            }

            return PickValidClip(clips);
        }

        private void TryLoadResourcesHeroClips()
        {
            AudioClip[] loaded = Resources.LoadAll<AudioClip>("Audio/SFX/Hero");
            if (loaded == null || loaded.Length == 0)
            {
                return;
            }

            AssignClipsByPrefix(loaded, "Hero_GreatSword_Whoosh", ref greatSwordWhooshClips);
            AssignClipsByPrefix(loaded, "Hero_GreatSword_Edge", ref greatSwordEdgeWhistleClips);
            AssignClipsByPrefix(loaded, "Hero_GreatSword_Shimmer", ref greatSwordFinisherShimmerClips);
            AssignClipsByPrefix(loaded, "Hero_GreatSword_Bite", ref greatSwordMetalBiteClips);
            AssignClipsByPrefix(loaded, "Hero_GreatSword_Thump", ref greatSwordFleshThumpClips);
            AssignClipsByPrefix(loaded, "Hero_Finisher_Resonance", ref finisherRuneResonanceClips);
            AssignClipsByPrefix(loaded, "Sword_Swing", ref swordSwingClips);
            AssignClipsByPrefix(loaded, "Sword_Hit", ref swordHitClips);
        }

        private void SyncLegacyAndHeroSwordClips()
        {
            if (!HasAnyClip(greatSwordWhooshClips) && HasAnyClip(swordSwingClips))
            {
                greatSwordWhooshClips = swordSwingClips;
            }
            else if (!HasAnyClip(swordSwingClips) && HasAnyClip(greatSwordWhooshClips))
            {
                swordSwingClips = greatSwordWhooshClips;
            }

            if (!HasAnyClip(greatSwordMetalBiteClips) && HasAnyClip(swordHitClips))
            {
                greatSwordMetalBiteClips = swordHitClips;
            }
            else if (!HasAnyClip(swordHitClips) && HasAnyClip(greatSwordMetalBiteClips))
            {
                swordHitClips = greatSwordMetalBiteClips;
            }
        }

        private void TryLoadResourcesPredatorClips()
        {
            AudioClip[] loaded = Resources.LoadAll<AudioClip>("Audio/SFX/Wolf");
            if (loaded == null || loaded.Length == 0)
            {
                return;
            }

            AssignClipsByPrefix(loaded, "Wolf_Growl_Warn", ref wolfGrowlWarnClips);
            AssignClipsByPrefix(loaded, "Wolf_Snarl_Telegraph", ref wolfSnarlTelegraphClips);
            AssignClipsByPrefix(loaded, "Wolf_Bite_Snap", ref wolfBiteSnapClips);
            AssignClipsByPrefix(loaded, "Wolf_Pounce_Whoosh", ref wolfPounceWhooshClips);
            AssignClipsByPrefix(loaded, "Wolf_Hit_Yelp", ref wolfHitYelpClips);
            AssignClipsByPrefix(loaded, "Wolf_Death_Whimper", ref wolfDeathWhimperClips);
            AssignClipsByPrefix(loaded, "Alpha_Howl_Command", ref alphaHowlCommandClips);
            AssignClipsByPrefix(loaded, "Footstep_Paw_Dirt", ref wolfPawDirtClips);
        }

        private static void AssignClipsByPrefix(AudioClip[] allClips, string prefix, ref AudioClip[] targetSlot)
        {
            if (HasAnyClip(targetSlot))
            {
                return;
            }

            List<AudioClip> matches = null;
            for (int i = 0; i < allClips.Length; i++)
            {
                AudioClip clip = allClips[i];
                if (clip != null && clip.name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (matches == null)
                    {
                        matches = new List<AudioClip>(4);
                    }
                    matches.Add(clip);
                }
            }

            if (matches != null && matches.Count > 0)
            {
                targetSlot = matches.ToArray();
            }
        }

        private void TryLoadCc0ResourcesLibrary()
        {
            AudioClip[] sfxAll = Resources.LoadAll<AudioClip>("Audio/SFX");
            AudioClip[] ambAll = Resources.LoadAll<AudioClip>("Audio/Ambient");
            AudioClip[] musAll = Resources.LoadAll<AudioClip>("Audio/Music");
            LoadedRealCc0ClipCount =
                (sfxAll != null ? sfxAll.Length : 0) +
                (ambAll != null ? ambAll.Length : 0) +
                (musAll != null ? musAll.Length : 0);

            if (ambAll != null && ambAll.Length > 0 && ambientForestLoop == null)
            {
                AudioClip preferredAmb = FindClipByPrefix(ambAll, "amb_forest_night")
                    ?? FindClipByPrefix(ambAll, "amb_forest")
                    ?? ambAll[0];
                if (preferredAmb != null)
                    ambientForestLoop = preferredAmb;
            }

            if (musAll != null && musAll.Length > 0)
            {
                if (musicExploreClip == null)
                    musicExploreClip = FindClipByPrefix(musAll, "music_explore");
                if (musicCombatClip == null)
                    musicCombatClip = FindClipByPrefix(musAll, "music_combat");
                if (musicBossClip == null)
                    musicBossClip = FindClipByPrefix(musAll, "music_boss");
            }

            if (sfxAll == null || sfxAll.Length == 0)
                return;

            // Hero combat & movement (clean single-intent clips, no mismatched layering)
            AssignMatchingClips(sfxAll, ref swordSwingClips, "sfx_sword_swing");
            AssignMatchingClips(sfxAll, ref greatSwordWhooshClips, "sfx_sword_swing");
            AssignMatchingClips(sfxAll, ref swordHitClips, "sfx_hit_impact");
            AssignMatchingClips(sfxAll, ref greatSwordFleshThumpClips, "sfx_hit_impact");
            AssignMatchingClips(sfxAll, ref greatSwordMetalBiteClips, "sfx_hit_impact");
            AssignMatchingClips(sfxAll, ref finisherRuneResonanceClips, "sfx_finisher_boom");
            AssignMatchingClips(sfxAll, ref _kutSkillClips, "sfx_kut_skill");

            AssignMatchingClips(sfxAll, ref dashClips, "sfx_dash");
            AssignMatchingClips(sfxAll, ref footstepClips, "sfx_step_");
            AssignMatchingClips(sfxAll, ref playerHurtClips, "sfx_player_hurt");

            // Predators & Boss (clean canine vocalizations, mono 3D spatialized)
            AssignMatchingClips(sfxAll, ref alphaHowlCommandClips, "sfx_wolf_howl");
            AssignMatchingClips(sfxAll, ref jackalHowlClips, "sfx_wolf_howl");
            AssignMatchingClips(sfxAll, ref wolfGrowlWarnClips, "sfx_wolf_growl");
            AssignMatchingClips(sfxAll, ref wolfSnarlTelegraphClips, "sfx_wolf_snarl");
            AssignMatchingClips(sfxAll, ref wolfBiteSnapClips, "sfx_wolf_bite");
            AssignMatchingClips(sfxAll, ref wolfPounceWhooshClips, "sfx_dash");
            AssignMatchingClips(sfxAll, ref wolfHitYelpClips, "sfx_wolf_hurt");
            AssignMatchingClips(sfxAll, ref jackalHurtClips, "sfx_wolf_hurt");
            AssignMatchingClips(sfxAll, ref wolfDeathWhimperClips, "sfx_wolf_die");
            AssignMatchingClips(sfxAll, ref jackalDeathClips, "sfx_wolf_die");
            AssignMatchingClips(sfxAll, ref wolfPawDirtClips, "sfx_step_dirt");

            // World, narrative, UI & stingers
            AssignMatchingClips(sfxAll, ref bossShockwaveClips, "sfx_finisher_boom");
            AssignMatchingClips(sfxAll, ref trapTriggerClips, "sfx_trap_snap");
            AssignMatchingClips(sfxAll, ref shrineBlessingClips, "sfx_memory_awakening");
            AssignMatchingClips(sfxAll, ref lootPickupClips, "sfx_pickup_item");
            AssignMatchingClips(sfxAll, ref potionDrinkClips, "sfx_potion_drink");
            AssignMatchingClips(sfxAll, ref loreOpenClips, "sfx_ui_lore_open");
            AssignMatchingClips(sfxAll, ref uiClickClips, "sfx_ui_click");
            AssignMatchingClips(sfxAll, ref _uiHoverClips, "sfx_ui_hover");

            AssignMatchingClips(sfxAll, ref _weaponEquipClips, "sfx_sword_equip");
            AssignMatchingClips(sfxAll, ref _runeChimeClips, "sfx_rune_chime");
            AssignMatchingClips(sfxAll, ref _runeTickClips, "sfx_rune_tick");
            AssignMatchingClips(sfxAll, ref _memoryAwakeningClips, "sfx_memory_awakening");
            AssignMatchingClips(sfxAll, ref victoryClips, "sfx_victory_stinger");
            AssignMatchingClips(sfxAll, ref defeatClips, "sfx_defeat_stinger");
        }

        private static void AssignMatchingClips(AudioClip[] pool, ref AudioClip[] targetSlot, string prefix)
        {
            if (HasAnyClip(targetSlot) || pool == null || pool.Length == 0 || string.IsNullOrEmpty(prefix))
                return;

            var matches = new System.Collections.Generic.List<AudioClip>();
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] != null && pool[i].name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                    matches.Add(pool[i]);
            }

            if (matches.Count > 0)
            {
                matches.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
                targetSlot = matches.ToArray();
            }
        }

        private static AudioClip FindClipByPrefix(AudioClip[] all, string prefix)
        {
            if (all == null)
                return null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }
            return null;
        }

        private void SyncLegacyAndPredatorWolfClips()
        {
            if (!HasAnyClip(alphaHowlCommandClips) && HasAnyClip(jackalHowlClips))
            {
                alphaHowlCommandClips = jackalHowlClips;
            }
            else if (!HasAnyClip(jackalHowlClips) && HasAnyClip(alphaHowlCommandClips))
            {
                jackalHowlClips = alphaHowlCommandClips;
            }

            if (!HasAnyClip(wolfHitYelpClips) && HasAnyClip(jackalHurtClips))
            {
                wolfHitYelpClips = jackalHurtClips;
            }
            else if (!HasAnyClip(jackalHurtClips) && HasAnyClip(wolfHitYelpClips))
            {
                jackalHurtClips = wolfHitYelpClips;
            }

            if (!HasAnyClip(wolfDeathWhimperClips) && HasAnyClip(jackalDeathClips))
            {
                wolfDeathWhimperClips = jackalDeathClips;
            }
            else if (!HasAnyClip(jackalDeathClips) && HasAnyClip(wolfDeathWhimperClips))
            {
                jackalDeathClips = wolfDeathWhimperClips;
            }
        }

        private void PlayOneShotClip(AudioClip[] clips, float volumeScale, float minPitch, float maxPitch, ref int lastClipIdx)
        {
            if (_sfxPool == null || _sfxPool.Length == 0)
            {
                return;
            }

            AudioClip clip = PickValidClipNoRepeatRef(clips, ref lastClipIdx);
            if (clip == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            int slot = AcquireOneShotSfxSourceSlot(now);
            AudioSource source = _sfxPool[slot];
            float chosenPitch = UnityEngine.Random.Range(minPitch, maxPitch);

            source.volume = 1f;
            source.pitch = chosenPitch;
            source.PlayOneShot(clip, Mathf.Clamp01(volumeScale * EffectiveSfxVolume));

            if (_sfxSourceBusyUntil != null && slot >= 0 && slot < _sfxSourceBusyUntil.Length)
            {
                _sfxSourceBusyUntil[slot] = now + (clip.length / Mathf.Max(0.25f, chosenPitch));
            }
        }

        private int AcquireOneShotSfxSourceSlot(float now)
        {
            int len = _sfxPool.Length;
            for (int i = 0; i < len; i++)
            {
                int idx = (_nextPoolIndex + i) % len;
                bool busy = _sfxSourceBusyUntil != null && now < _sfxSourceBusyUntil[idx];
                if (!_sfxPool[idx].isPlaying && !busy)
                {
                    _nextPoolIndex = (idx + 1) % len;
                    return idx;
                }
            }

            // Pick the soonest-to-finish slot so active transients are not pitch-shifted mid-attack
            int bestIdx = _nextPoolIndex;
            float earliestEnd = float.MaxValue;
            if (_sfxSourceBusyUntil != null)
            {
                for (int i = 0; i < len; i++)
                {
                    if (_sfxSourceBusyUntil[i] < earliestEnd)
                    {
                        earliestEnd = _sfxSourceBusyUntil[i];
                        bestIdx = i;
                    }
                }
            }

            _nextPoolIndex = (bestIdx + 1) % len;
            return bestIdx;
        }

        private static AudioClip PickValidClipNoRepeatRef(AudioClip[] clips, ref int lastIdx)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int validCount = 0;
            int lastSingleIdx = -1;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    validCount++;
                    lastSingleIdx = i;
                }
            }

            if (validCount == 0)
            {
                return null;
            }

            if (validCount == 1)
            {
                lastIdx = lastSingleIdx;
                return clips[lastSingleIdx];
            }

            bool canExcludeLast = lastIdx >= 0 && lastIdx < clips.Length && clips[lastIdx] != null;
            int poolCount = canExcludeLast ? validCount - 1 : validCount;
            int target = UnityEngine.Random.Range(0, poolCount);

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null || (canExcludeLast && i == lastIdx))
                {
                    continue;
                }

                if (target == 0)
                {
                    lastIdx = i;
                    return clips[i];
                }

                target--;
            }

            return PickValidClip(clips);
        }

        private void PlayRandomClip(AudioClip[] clips, float volumeScale, float minPitch, float maxPitch)
        {
            AudioClip clip = PickValidClip(clips);
            if (clip == null || _sfxPool == null || _sfxPool.Length == 0)
            {
                return;
            }

            float now = Time.unscaledTime;
            int slot = AcquireOneShotSfxSourceSlot(now);
            AudioSource source = _sfxPool[slot];
            float chosenPitch = UnityEngine.Random.Range(minPitch, maxPitch);

            source.volume = 1f;
            source.pitch = chosenPitch;
            source.PlayOneShot(clip, Mathf.Clamp01(volumeScale * EffectiveSfxVolume));

            if (_sfxSourceBusyUntil != null && slot >= 0 && slot < _sfxSourceBusyUntil.Length)
            {
                _sfxSourceBusyUntil[slot] = now + (clip.length / Mathf.Max(0.25f, chosenPitch));
            }
        }

        private static AudioClip PickValidClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int validCount = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    validCount++;
                }
            }

            if (validCount == 0)
            {
                return null;
            }

            int target = UnityEngine.Random.Range(0, validCount);
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    if (target == 0)
                    {
                        return clips[i];
                    }

                    target--;
                }
            }

            return null;
        }

        private static bool HasAnyClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                {
                    return true;
                }
            }

            return false;
        }

        // =====================================================================
        // 44.1 kHz Procedural Turkish Dark-Folk Soundtrack & SFX Synth
        // =====================================================================

        private void EnsureProceduralFallbacks()
        {
            if (ambientForestLoop == null)
            {
                ambientForestLoop = CreateAmbientForestLoop(8.0f);
            }

            if (musicExploreClip == null)
            {
                musicExploreClip = CreateMusicExploreLoop(MusicLoopDuration);
            }

            if (musicCombatClip == null)
            {
                musicCombatClip = CreateMusicCombatLoop(MusicLoopDuration);
            }

            if (musicBossClip == null)
            {
                musicBossClip = CreateMusicBossLoop(MusicLoopDuration);
            }

            if (!HasAnyClip(greatSwordWhooshClips))
            {
                greatSwordWhooshClips = new[]
                {
                    CreateGreatSwordWhooshClip("Proc_GreatSword_Whoosh_A", 0.30f, 760f, 220f, 11),
                    CreateGreatSwordWhooshClip("Proc_GreatSword_Whoosh_B", 0.28f, 800f, 240f, 29),
                    CreateGreatSwordWhooshClip("Proc_GreatSword_Whoosh_C", 0.32f, 710f, 205f, 37)
                };
            }

            if (!HasAnyClip(greatSwordEdgeWhistleClips))
            {
                greatSwordEdgeWhistleClips = new[]
                {
                    CreateGreatSwordEdgeWhistleClip("Proc_GreatSword_Edge_A", 0.24f, 5200f, 3250f, 43),
                    CreateGreatSwordEdgeWhistleClip("Proc_GreatSword_Edge_B", 0.22f, 5650f, 3550f, 59)
                };
            }

            if (!HasAnyClip(greatSwordFinisherShimmerClips))
            {
                greatSwordFinisherShimmerClips = new[]
                {
                    CreateGreatSwordShimmerClip("Proc_GreatSword_Shimmer_A", 0.26f, 1680f, 71),
                    CreateGreatSwordShimmerClip("Proc_GreatSword_Shimmer_B", 0.24f, 1810f, 83)
                };
            }

            if (!HasAnyClip(greatSwordMetalBiteClips))
            {
                greatSwordMetalBiteClips = new[]
                {
                    CreateGreatSwordMetalBiteClip("Proc_GreatSword_Bite_A", 0.16f, 1340f, 41),
                    CreateGreatSwordMetalBiteClip("Proc_GreatSword_Bite_B", 0.15f, 1480f, 53),
                    CreateGreatSwordMetalBiteClip("Proc_GreatSword_Bite_C", 0.17f, 1240f, 61)
                };
            }

            if (!HasAnyClip(greatSwordFleshThumpClips))
            {
                greatSwordFleshThumpClips = new[]
                {
                    CreateGreatSwordFleshThumpClip("Proc_GreatSword_Thump_A", 0.22f, 212f, 114f, 89),
                    CreateGreatSwordFleshThumpClip("Proc_GreatSword_Thump_B", 0.20f, 220f, 122f, 97),
                    CreateGreatSwordFleshThumpClip("Proc_GreatSword_Thump_C", 0.23f, 198f, 110f, 107)
                };
            }

            if (!HasAnyClip(finisherRuneResonanceClips))
            {
                finisherRuneResonanceClips = new[]
                {
                    CreateFinisherRuneResonanceClip("Proc_Finisher_Resonance_A", 0.30f, 108f, 73.42f, 113),
                    CreateFinisherRuneResonanceClip("Proc_Finisher_Resonance_B", 0.32f, 104f, 73.42f, 127)
                };
            }

            // Keep legacy sword clip arrays synchronized with Great Sword layered fallbacks
            SyncLegacyAndHeroSwordClips();

            if (!HasAnyClip(dashClips))
            {
                dashClips = new[]
                {
                    CreateDashClip("Proc_Dash_A", 0.25f, 67),
                    CreateDashClip("Proc_Dash_B", 0.23f, 79)
                };
            }

            if (!HasAnyClip(footstepClips))
            {
                footstepClips = new[]
                {
                    CreateFootstepClip("Proc_Footstep_A", 0.11f, 105f, 101),
                    CreateFootstepClip("Proc_Footstep_B", 0.10f, 118f, 131),
                    CreateFootstepClip("Proc_Footstep_C", 0.11f, 95f, 157)
                };
            }

            if (!HasAnyClip(playerHurtClips))
            {
                playerHurtClips = new[]
                {
                    CreatePlayerHurtClip("Proc_PlayerHurt_A", 0.28f, 165f, 211),
                    CreatePlayerHurtClip("Proc_PlayerHurt_B", 0.26f, 148f, 227)
                };
            }

            if (!HasAnyClip(wolfGrowlWarnClips))
            {
                wolfGrowlWarnClips = new[]
                {
                    CreateWolfGrowlWarnClip("Proc_Wolf_Growl_Warn_A", 0.72f, 88f, 28f, 3101),
                    CreateWolfGrowlWarnClip("Proc_Wolf_Growl_Warn_B", 0.80f, 82f, 33f, 3119),
                    CreateWolfGrowlWarnClip("Proc_Wolf_Growl_Warn_C", 0.66f, 96f, 30f, 3137)
                };
            }

            if (!HasAnyClip(wolfSnarlTelegraphClips))
            {
                wolfSnarlTelegraphClips = new[]
                {
                    CreateWolfSnarlTelegraphClip("Proc_Wolf_Snarl_Telegraph_A", 0.36f, 140f, 295f, 3203),
                    CreateWolfSnarlTelegraphClip("Proc_Wolf_Snarl_Telegraph_B", 0.40f, 130f, 275f, 3221),
                    CreateWolfSnarlTelegraphClip("Proc_Wolf_Snarl_Telegraph_C", 0.34f, 152f, 315f, 3251)
                };
            }

            if (!HasAnyClip(wolfBiteSnapClips))
            {
                wolfBiteSnapClips = new[]
                {
                    CreateWolfBiteSnapClip("Proc_Wolf_Bite_Snap_A", 0.17f, 1720f, 3301),
                    CreateWolfBiteSnapClip("Proc_Wolf_Bite_Snap_B", 0.19f, 1580f, 3323),
                    CreateWolfBiteSnapClip("Proc_Wolf_Bite_Snap_C", 0.16f, 1840f, 3347)
                };
            }

            if (!HasAnyClip(wolfPounceWhooshClips))
            {
                wolfPounceWhooshClips = new[]
                {
                    CreateWolfPounceWhooshClip("Proc_Wolf_Pounce_Whoosh_A", 0.28f, 3407),
                    CreateWolfPounceWhooshClip("Proc_Wolf_Pounce_Whoosh_B", 0.25f, 3433)
                };
            }

            if (!HasAnyClip(wolfHitYelpClips))
            {
                wolfHitYelpClips = new[]
                {
                    CreateWolfHitYelpClip("Proc_Wolf_Hit_Yelp_A", 0.22f, 445f, 190f, 401),
                    CreateWolfHitYelpClip("Proc_Wolf_Hit_Yelp_B", 0.20f, 485f, 210f, 419),
                    CreateWolfHitYelpClip("Proc_Wolf_Hit_Yelp_C", 0.24f, 415f, 175f, 439)
                };
            }

            if (!HasAnyClip(wolfDeathWhimperClips))
            {
                wolfDeathWhimperClips = new[]
                {
                    CreateWolfDeathWhimperClip("Proc_Wolf_Death_Whimper_A", 0.64f, 265f, 82f, 503),
                    CreateWolfDeathWhimperClip("Proc_Wolf_Death_Whimper_B", 0.58f, 245f, 76f, 521)
                };
            }

            if (!HasAnyClip(alphaHowlCommandClips))
            {
                alphaHowlCommandClips = new[]
                {
                    CreateAlphaHowlCommandClip("Proc_Alpha_Howl_Command_A", 1.95f, 205f, 425f, 307),
                    CreateAlphaHowlCommandClip("Proc_Alpha_Howl_Command_B", 2.15f, 192f, 398f, 331)
                };
            }

            if (!HasAnyClip(wolfPawDirtClips))
            {
                wolfPawDirtClips = new[]
                {
                    CreateWolfPawDirtClip("Proc_Footstep_Paw_Dirt_A", 0.12f, 112f, 3511),
                    CreateWolfPawDirtClip("Proc_Footstep_Paw_Dirt_B", 0.11f, 124f, 3529),
                    CreateWolfPawDirtClip("Proc_Footstep_Paw_Dirt_C", 0.13f, 102f, 3547),
                    CreateWolfPawDirtClip("Proc_Footstep_Paw_Dirt_D", 0.11f, 118f, 3571)
                };
            }

            // Keep legacy arrays synchronized so any legacy caller benefits from upgraded organic clips
            SyncLegacyAndPredatorWolfClips();

            if (!HasAnyClip(bossShockwaveClips))
            {
                bossShockwaveClips = new[]
                {
                    CreateBossShockwaveClip("Proc_BossShockwave_A", 0.95f, 563)
                };
            }

            if (!HasAnyClip(trapTriggerClips))
            {
                trapTriggerClips = new[]
                {
                    CreateTrapTriggerClip("Proc_TrapTrigger_A", 0.34f, 601),
                    CreateTrapTriggerClip("Proc_TrapTrigger_B", 0.32f, 617)
                };
            }

            if (!HasAnyClip(shrineBlessingClips))
            {
                shrineBlessingClips = new[]
                {
                    CreateShrineBlessingClip("Proc_ShrineBlessing_A", 1.35f)
                };
            }

            if (!HasAnyClip(lootPickupClips))
            {
                lootPickupClips = new[]
                {
                    CreateLootPickupClip("Proc_LootPickup_A", 0.34f, 587.33f, 880f),
                    CreateLootPickupClip("Proc_LootPickup_B", 0.34f, 659.25f, 987.77f)
                };
            }

            if (!HasAnyClip(potionDrinkClips))
            {
                potionDrinkClips = new[]
                {
                    CreatePotionDrinkClip("Proc_PotionDrink_A", 0.48f, 709)
                };
            }

            if (!HasAnyClip(loreOpenClips))
            {
                loreOpenClips = new[]
                {
                    CreateLoreOpenClip("Proc_LoreOpen_A", 0.80f, 809)
                };
            }

            if (!HasAnyClip(uiClickClips))
            {
                uiClickClips = new[]
                {
                    CreateUIClickClip("Proc_UIClick_A", 0.065f, 420f, 907),
                    CreateUIClickClip("Proc_UIClick_B", 0.065f, 465f, 919)
                };
            }

            if (!HasAnyClip(victoryClips))
            {
                victoryClips = new[]
                {
                    CreateVictoryClip("Proc_Victory", 2.25f)
                };
            }

            if (!HasAnyClip(defeatClips))
            {
                defeatClips = new[]
                {
                    CreateDefeatClip("Proc_Defeat", 1.85f)
                };
            }
        }

        private static AudioClip BuildClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float SoftClip(float x)
        {
            return (float)Math.Tanh(x);
        }

        private static void SmoothLoopEdge(float[] samples, int edgeSamples)
        {
            int count = samples.Length;
            int edge = Mathf.Min(edgeSamples, count / 16);
            for (int i = 0; i < edge; i++)
            {
                float blend = (float)i / edge;
                int tail = count - edge + i;
                samples[i] = Mathf.Lerp(samples[tail], samples[i], blend);
            }
        }

        // ---------------------------------------------------------------------
        // Layer 0: 44.1 kHz Smooth Forest Night Wind Bed
        // ---------------------------------------------------------------------

        private static AudioClip CreateAmbientForestLoop(float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] rawNoise = new float[count];
            System.Random rng = new System.Random(1337);

            float b0 = 0f, b1 = 0f, b2 = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                b0 = 0.998f * b0 + white * 0.022f;
                b1 = 0.986f * b1 + white * 0.042f;
                b2 = 0.920f * b2 + white * 0.028f;
                rawNoise[i] = b0 * 0.95f + b1 * 0.42f + b2 * 0.16f;
            }

            int fadeLen = Mathf.Min(count / 8, SampleRate);
            float[] loopedNoise = new float[count];
            Array.Copy(rawNoise, loopedNoise, count);
            for (int i = 0; i < fadeLen; i++)
            {
                float t = (float)i / fadeLen;
                float a = Mathf.Cos(t * Mathf.PI * 0.5f);
                float b = Mathf.Sin(t * Mathf.PI * 0.5f);
                loopedNoise[i] = rawNoise[i] * b + rawNoise[count - fadeLen + i] * a;
            }

            float[] samples = new float[count];
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float phaseLoop = 2f * Mathf.PI * (t / duration);

                float gust = 0.56f
                    + 0.25f * Mathf.Sin(phaseLoop)
                    + 0.13f * Mathf.Sin(phaseLoop * 2f + 1.1f)
                    + 0.06f * Mathf.Sin(phaseLoop * 3f + 2.3f);

                // Smooth 2-pole low-pass for silky wind at 44.1 kHz
                float cutoffAlpha = Mathf.Lerp(0.018f, 0.058f, Mathf.Clamp01(gust));
                lp1 += (loopedNoise[i] - lp1) * cutoffAlpha;
                lp2 += (lp1 - lp2) * (cutoffAlpha * 0.85f);
                float wind = lp2 * (1.75f * gust);

                float rustleEnv = 0.5f + 0.5f * Mathf.Sin(phaseLoop * 2f - 0.7f);
                float rustle = (lp1 - lp2) * 0.14f * rustleEnv;

                samples[i] = SoftClip((wind + rustle) * 0.92f) * 0.68f;
            }

            SmoothLoopEdge(samples, 512);
            return BuildClip("Proc_AmbientForestLoop", samples);
        }

        // ---------------------------------------------------------------------
        // Music Layer 1: Exploration / Main Menu (Kopuz/Dombra + Breathy Ney)
        // ---------------------------------------------------------------------

        private static AudioClip CreateMusicExploreLoop(float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] mix = new float[count];
            System.Random rng = new System.Random(2025);

            // D Minor Pentatonic (D3, F3, G3, A3, C4) — 32 eighth-notes across 4 bars (100 BPM)
            const float D3 = 146.83f;
            const float F3 = 174.61f;
            const float G3 = 196.00f;
            const float A3 = 220.00f;
            const float C4 = 261.63f;

            float[] melody =
            {
                // Bar 1
                D3, A3, F3, A3, G3, A3, F3, D3,
                // Bar 2
                D3, A3, C4, A3, G3, F3, G3, A3,
                // Bar 3
                D3, F3, G3, A3, C4, A3, G3, F3,
                // Bar 4
                D3, A3, G3, F3, D3, 0f, A3, G3
            };

            float eighthDur = duration / melody.Length; // 0.30s per eighth-note

            // 1) Synthesize plucked Kopuz / Dombra ostinato with wrap-around decay
            for (int step = 0; step < melody.Length; step++)
            {
                float freq = melody[step];
                if (freq <= 0f)
                {
                    continue;
                }

                int startIdx = Mathf.RoundToInt(step * eighthDur * SampleRate);
                bool isAccent = (step % 8 == 0) || (step % 8 == 4);
                float amp = isAccent ? 0.25f : 0.17f;
                float noteDur = isAccent ? 0.82f : 0.52f;
                int noteSamples = Mathf.RoundToInt(noteDur * SampleRate);

                // Warm lute/kopuz pluck: fundamental + damped 2nd/3rd/4th harmonics + soft wooden body click
                for (int n = 0; n < noteSamples; n++)
                {
                    float t = (float)n / SampleRate;
                    float attack = Mathf.Clamp01(t / 0.006f);
                    float env1 = Mathf.Exp(-t * (isAccent ? 3.8f : 5.5f));
                    float env2 = Mathf.Exp(-t * 9.5f);
                    float env3 = Mathf.Exp(-t * 17.0f);

                    float w = 2f * Mathf.PI * freq * t;
                    float pluck =
                        Mathf.Sin(w) * 0.62f * env1 +
                        Mathf.Sin(w * 2f) * 0.26f * env2 +
                        Mathf.Sin(w * 3f) * 0.10f * env3 +
                        Mathf.Sin(w * 4f) * 0.04f * env3;

                    // Open-string D3 sympathetic resonance on accented beats
                    if (isAccent && step % 8 == 0)
                    {
                        pluck += Mathf.Sin(2f * Mathf.PI * D3 * t) * 0.18f * Mathf.Exp(-t * 3.2f);
                    }

                    // Soft wooden pick transient
                    float pickEnv = Mathf.Exp(-t * 110f);
                    float pick = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.08f * pickEnv;

                    int idx = (startIdx + n) % count;
                    mix[idx] += (pluck + pick) * attack * amp;
                }
            }

            // 2) Add warm integer-cycle Steppe Drone + Breathy Ney phrases (Bars 2 & 4)
            float droneD2 = Mathf.Round(73.42f * duration) / duration;
            float droneA2 = Mathf.Round(110.00f * duration) / duration;
            float droneD3 = Mathf.Round(146.83f * duration) / duration;

            float breathLp = 0f;
            float outLp1 = 0f;
            float outLp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float loopPhase = 2f * Mathf.PI * (t / duration);

                float swell = 0.68f + 0.32f * Mathf.Sin(loopPhase - 0.6f);
                float drone =
                    Mathf.Sin(2f * Mathf.PI * droneD2 * t) * 0.13f * swell +
                    Mathf.Sin(2f * Mathf.PI * droneA2 * t) * 0.08f * (0.6f + 0.4f * Mathf.Sin(loopPhase * 2f + 0.9f)) +
                    Mathf.Sin(2f * Mathf.PI * droneD3 * t) * 0.035f * swell;

                // Soft breathy Ney reed flute phrase: A4 in bar 2, F4 -> D4 lament in bar 4
                float ney = 0f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                breathLp += (white - breathLp) * 0.09f;

                if (t >= 2.40f && t < 4.65f)
                {
                    float nt = (t - 2.40f) / 2.25f;
                    float env = Mathf.Sin(nt * Mathf.PI);
                    env = env * env;
                    float vib = 1f + 0.009f * Mathf.Sin(2f * Mathf.PI * 4.8f * t);
                    float f = 440.00f * vib;
                    ney = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.72f +
                           Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.14f +
                           breathLp * 0.24f) * env * 0.125f;
                }
                else if (t >= 7.20f && t < 9.45f)
                {
                    float nt = (t - 7.20f) / 2.25f;
                    float env = Mathf.Sin(nt * Mathf.PI);
                    env = env * env;
                    float glide = Mathf.SmoothStep(349.23f, 293.66f, Mathf.Clamp01((nt - 0.40f) / 0.35f));
                    float vib = 1f + 0.009f * Mathf.Sin(2f * Mathf.PI * 4.6f * t);
                    float f = glide * vib;
                    ney = (Mathf.Sin(2f * Mathf.PI * f * t) * 0.72f +
                           Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.14f +
                           breathLp * 0.24f) * env * 0.12f;
                }

                // Master warm smoothing filter (eliminates any digital harshness)
                float raw = mix[i] + drone + ney;
                outLp1 += (raw - outLp1) * 0.32f;
                outLp2 += (outLp1 - outLp2) * 0.42f;
                mix[i] = SoftClip(outLp2 * 1.15f) * 0.74f;
            }

            SmoothLoopEdge(mix, 512);
            return BuildClip("Proc_MusicExplore", mix);
        }

        // ---------------------------------------------------------------------
        // Music Layer 2: Combat (Shaman Frame-Drum Davul / Bendir Pulse)
        // ---------------------------------------------------------------------

        private static AudioClip CreateMusicCombatLoop(float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] mix = new float[count];
            System.Random rng = new System.Random(3031);

            // 16 beats across 4 bars (32 eighth-note grid slots)
            // 1 = Deep Davul DUM, 2 = Bendir TEK, 3 = Soft Low Ghost Hit
            int[] pattern =
            {
                // Bar 1: DUM . tek . DUM tek DUM .
                1, 0, 2, 0, 1, 2, 1, 0,
                // Bar 2: DUM . tek 3 DUM . tek 2
                1, 0, 2, 3, 1, 0, 2, 2,
                // Bar 3: DUM . tek . DUM tek DUM 3
                1, 0, 2, 0, 1, 2, 1, 3,
                // Bar 4: DUM . tek 2 DUM 3 DUM tek
                1, 0, 2, 2, 1, 3, 1, 2
            };

            float eighthDur = duration / pattern.Length;

            for (int step = 0; step < pattern.Length; step++)
            {
                int hit = pattern[step];
                if (hit == 0)
                {
                    continue;
                }

                int startIdx = Mathf.RoundToInt(step * eighthDur * SampleRate);

                if (hit == 1 || hit == 3)
                {
                    // Deep Shaman Frame-Drum (Davul) DUM
                    float gain = hit == 1 ? ((step % 8 == 0) ? 0.55f : 0.42f) : 0.24f;
                    int hitSamples = Mathf.RoundToInt(0.32f * SampleRate);
                    float phase = 0f;
                    float lp = 0f;

                    for (int n = 0; n < hitSamples; n++)
                    {
                        float t = (float)n / SampleRate;
                        float attack = Mathf.Clamp01(t / 0.005f);
                        float freq = Mathf.Lerp(102f, 52f, Mathf.Pow(Mathf.Clamp01(t / 0.14f), 0.55f));
                        phase += 2f * Mathf.PI * freq / SampleRate;

                        float membrane = Mathf.Sin(phase) * Mathf.Exp(-t * 8.5f);
                        float overtone = Mathf.Sin(phase * 1.58f) * 0.18f * Mathf.Exp(-t * 18f);

                        float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                        lp += (white - lp) * 0.14f;
                        float mallet = lp * Mathf.Exp(-t * 42f) * 0.35f;

                        int idx = (startIdx + n) % count;
                        mix[idx] += (membrane + overtone + mallet) * attack * gain;
                    }
                }
                else if (hit == 2)
                {
                    // Crisp Bendir Rim TEK
                    int hitSamples = Mathf.RoundToInt(0.11f * SampleRate);
                    float lp = 0f;
                    for (int n = 0; n < hitSamples; n++)
                    {
                        float t = (float)n / SampleRate;
                        float attack = Mathf.Clamp01(t / 0.002f);
                        float env = Mathf.Exp(-t * 36f);

                        float rim =
                            Mathf.Sin(2f * Mathf.PI * 390f * t) * 0.45f +
                            Mathf.Sin(2f * Mathf.PI * 760f * t) * 0.28f;

                        float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                        lp += (white - lp) * 0.26f;
                        float slap = lp * Mathf.Exp(-t * 55f) * 0.55f;

                        int idx = (startIdx + n) % count;
                        mix[idx] += (rim + slap) * attack * env * 0.26f;
                    }
                }
            }

            // Subtle dark tension sub-pulse in D2 (keeps combat glued to D minor)
            float pulseD2 = Mathf.Round(73.42f * duration) / duration;
            float lpOut = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float beatPhase = (t / eighthDur) * Mathf.PI;
                float pulseEnv = 0.4f + 0.6f * Mathf.Pow(Mathf.Abs(Mathf.Sin(beatPhase)), 1.6f);
                float bass = Mathf.Sin(2f * Mathf.PI * pulseD2 * t) * 0.12f * pulseEnv;

                float raw = mix[i] + bass;
                lpOut += (raw - lpOut) * 0.36f;
                mix[i] = SoftClip(lpOut * 1.15f) * 0.78f;
            }

            SmoothLoopEdge(mix, 512);
            return BuildClip("Proc_MusicCombat", mix);
        }

        // ---------------------------------------------------------------------
        // Music Layer 3: Boss (Urgent War-Davul Gallop + Low Brassy War-Horn)
        // ---------------------------------------------------------------------

        private static AudioClip CreateMusicBossLoop(float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] mix = new float[count];
            System.Random rng = new System.Random(4049);

            // Faster 16th-note gallop percussion (64 slots across 4 bars)
            int[] gallop =
            {
                // Repeating 16-slot heroic war gallop per bar
                1, 0, 2, 2, 1, 0, 2, 1, 1, 0, 2, 2, 1, 2, 1, 2
            };

            float sixteenthDur = duration / 64f; // 0.15s
            for (int slot = 0; slot < 64; slot++)
            {
                int hit = gallop[slot % gallop.Length];
                if (hit == 0)
                {
                    continue;
                }

                int startIdx = Mathf.RoundToInt(slot * sixteenthDur * SampleRate);
                if (hit == 1)
                {
                    bool barDownbeat = (slot % 16 == 0);
                    float gain = barDownbeat ? 0.56f : 0.34f;
                    int hitSamples = Mathf.RoundToInt(0.24f * SampleRate);
                    float phase = 0f;
                    float lp = 0f;

                    for (int n = 0; n < hitSamples; n++)
                    {
                        float t = (float)n / SampleRate;
                        float attack = Mathf.Clamp01(t / 0.004f);
                        float freq = Mathf.Lerp(118f, 48f, Mathf.Pow(Mathf.Clamp01(t / 0.12f), 0.5f));
                        phase += 2f * Mathf.PI * freq / SampleRate;

                        float drum = Mathf.Sin(phase) * Mathf.Exp(-t * 10.5f);
                        float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                        lp += (white - lp) * 0.16f;

                        int idx = (startIdx + n) % count;
                        mix[idx] += (drum + lp * Mathf.Exp(-t * 48f) * 0.35f) * attack * gain;
                    }
                }
                else
                {
                    int hitSamples = Mathf.RoundToInt(0.08f * SampleRate);
                    float lp = 0f;
                    for (int n = 0; n < hitSamples; n++)
                    {
                        float t = (float)n / SampleRate;
                        float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 44f);
                        float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                        lp += (white - lp) * 0.28f;
                        float rim = Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.35f + lp * 0.50f;
                        int idx = (startIdx + n) % count;
                        mix[idx] += rim * env * 0.22f;
                    }
                }
            }

            // Low Brassy War-Horn Swells (Bar 1-2: D2+A2 fifth, Bar 3: F2+C3 dark lift, Bar 4: E2->D2 menacing resolve)
            float hornLp1 = 0f;
            float hornLp2 = 0f;
            float hornPhase1 = 0f;
            float hornPhase2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;

                float baseFreq;
                float hornEnv;
                if (t < 4.50f)
                {
                    float u = t / 4.50f;
                    baseFreq = 73.42f; // D2 war-horn
                    hornEnv = Mathf.Sin(u * Mathf.PI);
                    hornEnv = Mathf.Pow(Mathf.Clamp01(hornEnv), 0.75f);
                }
                else if (t < 7.20f)
                {
                    float u = (t - 4.50f) / 2.70f;
                    baseFreq = 87.31f; // F2 dark tension
                    hornEnv = Mathf.Sin(u * Mathf.PI);
                    hornEnv = Mathf.Pow(Mathf.Clamp01(hornEnv), 0.8f);
                }
                else
                {
                    float u = (t - 7.20f) / 2.40f;
                    baseFreq = Mathf.Lerp(82.41f, 73.42f, Mathf.SmoothStep(0f, 1f, u)); // E2 -> D2 resolve
                    hornEnv = Mathf.Sin(u * Mathf.PI);
                    hornEnv = Mathf.Pow(Mathf.Clamp01(hornEnv), 0.85f);
                }

                hornPhase1 += 2f * Mathf.PI * baseFreq / SampleRate;
                hornPhase2 += 2f * Mathf.PI * (baseFreq * 1.5f) / SampleRate; // Power-fifth war-horn

                // Warm brassy harmonic stack shaped by dynamic smooth low-pass filter
                float brass =
                    Mathf.Sin(hornPhase1) * 0.45f +
                    Mathf.Sin(hornPhase1 * 2f) * 0.34f +
                    Mathf.Sin(hornPhase1 * 3f) * 0.22f +
                    Mathf.Sin(hornPhase1 * 4f) * 0.14f +
                    Mathf.Sin(hornPhase1 * 5f) * 0.08f +
                    Mathf.Sin(hornPhase2) * 0.24f +
                    Mathf.Sin(hornPhase2 * 2f) * 0.14f;

                float filterAlpha = Mathf.Lerp(0.03f, 0.14f, hornEnv);
                hornLp1 += (brass - hornLp1) * filterAlpha;
                hornLp2 += (hornLp1 - hornLp2) * (filterAlpha * 0.9f);

                float hornSample = hornLp2 * hornEnv * 0.48f;
                mix[i] = SoftClip((mix[i] + hornSample) * 1.12f) * 0.78f;
            }

            SmoothLoopEdge(mix, 512);
            return BuildClip("Proc_MusicBoss", mix);
        }

        // ---------------------------------------------------------------------
        // Crisp 44.1 kHz Combat, Boss, Shrine & UI SFX
        // ---------------------------------------------------------------------

        // ---------------------------------------------------------------------
        // Layer 1-3 Great Sword Steel & Orhun Resonance Synth (44.1 kHz, NaN-Safe)
        // ---------------------------------------------------------------------

        private static AudioClip CreateGreatSwordWhooshClip(string name, float duration, float peakFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp1 = 0f;
            float lp2 = 0f;
            float hp = 0f;
            float bodyPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float norm = Mathf.Clamp01((float)i / count);
                float envSin = Mathf.Clamp01(Mathf.Sin(Mathf.Pow(norm, 0.58f) * Mathf.PI));
                float env = envSin * Mathf.Exp(-norm * 1.85f);

                // Heavy two-handed air displacement band-pass sweeping 200-800 Hz
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoffHz = Mathf.Lerp(peakFreq, endFreq, Mathf.Pow(norm, 0.62f));
                float lpAlpha = Mathf.Clamp(2f * Mathf.PI * cutoffHz / SampleRate, 0.025f, 0.14f);
                float hpAlpha = Mathf.Clamp(2f * Mathf.PI * 195f / SampleRate, 0.015f, 0.045f);

                lp1 += (white - lp1) * lpAlpha;
                lp2 += (lp1 - lp2) * (lpAlpha * 0.92f);
                hp += (lp2 - hp) * hpAlpha;
                float heavyWhoosh = (lp2 - hp) * 2.65f;

                // Subtle low blade-body air pressure wave for Great Sword mass
                float bodyHz = Mathf.Lerp(175f, 92f, Mathf.Pow(norm, 0.55f));
                bodyPhase += 2f * Mathf.PI * bodyHz / SampleRate;
                float bladeMass = Mathf.Sin(bodyPhase) * 0.18f;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.12f);
                samples[i] = SoftClip((heavyWhoosh + bladeMass) * env * 1.18f) * 0.80f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateGreatSwordEdgeWhistleClip(string name, float duration, float startFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lpLow = 0f;
            float lpHigh = 0f;
            float edgePhase = 0f;
            float harmonicPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float norm = Mathf.Clamp01((float)i / count);
                float whipCurve = Mathf.Clamp01(Mathf.Sin(Mathf.Pow(norm, 0.72f) * Mathf.PI));
                float env = whipCurve * Mathf.Exp(-norm * 2.35f);

                // Crisp high-band air shear isolated in 3-6 kHz
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpLow += (white - lpLow) * 0.34f;
                float highAir = white - lpLow;
                lpHigh += (highAir - lpHigh) * 0.62f;

                float edgeHz = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(norm, 0.65f));
                edgePhase += 2f * Mathf.PI * edgeHz / SampleRate;
                harmonicPhase += 2f * Mathf.PI * (edgeHz * 1.18f) / SampleRate;
                float whistle = (Mathf.Sin(edgePhase) * 0.16f + Mathf.Sin(harmonicPhase) * 0.08f) * whipCurve;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.14f);
                samples[i] = SoftClip((lpHigh * 0.78f + whistle) * env * 1.05f) * 0.62f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateGreatSwordShimmerClip(string name, float duration, float baseFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = Mathf.Clamp01((float)i / count);
                float attack = Mathf.Clamp01(t / 0.004f);

                // Forged-steel metallic sheen overtones for Attack3 cleave & Kut Darbesi
                float p1 = Mathf.Sin(2f * Mathf.PI * baseFreq * t) * 0.40f * Mathf.Exp(-t * 16f);
                float p2 = Mathf.Sin(2f * Mathf.PI * (baseFreq * 1.62f) * t) * 0.28f * Mathf.Exp(-t * 21f);
                float p3 = Mathf.Sin(2f * Mathf.PI * (baseFreq * 2.48f) * t) * 0.16f * Mathf.Exp(-t * 28f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.38f;
                float steelBrush = (white - lp) * Mathf.Exp(-t * 34f) * 0.30f;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.18f);
                samples[i] = SoftClip((p1 + p2 + p3 + steelBrush) * attack * 1.05f) * 0.72f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateGreatSwordMetalBiteClip(string name, float duration, float steelFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lpLow = 0f;
            float lpMid = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = Mathf.Clamp01((float)i / count);
                float attack = Mathf.Clamp01(t / 0.0012f);

                // First 25ms razor metallic bite/slice transient
                float biteEnv = Mathf.Exp(-t * 88f);
                float ringEnv = Mathf.Exp(-t * 28f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpLow += (white - lpLow) * 0.28f;
                float highSlice = white - lpLow;
                lpMid += (white - lpMid) * 0.52f;

                float sliceTransient = (highSlice * 0.85f + lpMid * 0.35f) * biteEnv;

                // Forged steel bite partials (sharp 25ms attack + short metallic edge ring)
                float steelBite =
                    Mathf.Sin(2f * Mathf.PI * steelFreq * t) * 0.42f * ringEnv +
                    Mathf.Sin(2f * Mathf.PI * (steelFreq * 1.84f) * t) * 0.32f * biteEnv +
                    Mathf.Sin(2f * Mathf.PI * (steelFreq * 2.86f) * t) * 0.20f * biteEnv;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.16f);
                samples[i] = SoftClip((sliceTransient + steelBite) * attack * 1.18f) * 0.82f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateGreatSwordFleshThumpClip(string name, float duration, float startFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float bodyPhase = 0f;
            float subPhase = 0f;
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = Mathf.Clamp01((float)i / count);
                float attack = Mathf.Clamp01(t / 0.0025f);

                // Weighty low-mid flesh/fur impact thump (110-220 Hz)
                float thumpFreq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(norm, 0.42f));
                bodyPhase += 2f * Mathf.PI * thumpFreq / SampleRate;
                float thump = Mathf.Sin(bodyPhase) * Mathf.Exp(-t * 17.5f) * 0.92f;

                // Supportive warm chest punch
                float subFreq = Mathf.Lerp(116f, 74f, Mathf.Pow(norm, 0.50f));
                subPhase += 2f * Mathf.PI * subFreq / SampleRate;
                float chest = Mathf.Sin(subPhase) * Mathf.Exp(-t * 14f) * 0.32f;

                // Organic muffled fur/leather impact crunch
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 += (white - lp1) * 0.16f;
                lp2 += (lp1 - lp2) * 0.14f;
                float furImpact = lp2 * Mathf.Exp(-t * 42f) * 1.25f;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.15f);
                samples[i] = SoftClip((thump + chest + furImpact) * attack * 1.18f) * 0.84f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateFinisherRuneResonanceClip(string name, float duration, float startFreq, float settleFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float drumPhase = 0f;
            float lp = 0f;

            // Tuned to D minor (D2 = 73.42 Hz, A2 = 110.00 Hz) to blend organically with the dark-folk score
            const float orhunFifthHz = 110.00f;
            const float orhunOctaveHz = 146.83f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = Mathf.Clamp01((float)i / count);
                float attack = Mathf.Clamp01(t / 0.006f);

                // Deep shaman war-drum membrane (108 Hz -> 73.42 Hz, ~0.25s tail)
                float drumFreq = Mathf.Lerp(startFreq, settleFreq, Mathf.Pow(Mathf.Clamp01(t / 0.09f), 0.50f));
                drumPhase += 2f * Mathf.PI * drumFreq / SampleRate;
                float warDrum = Mathf.Sin(drumPhase) * Mathf.Exp(-t * 8.4f) * 0.78f;

                // Subtle Orhun bronze-stone fifth resonance (70-110 Hz core + warm 2nd partial)
                float runeEnv = Mathf.Exp(-t * 9.8f);
                float runeTone =
                    (Mathf.Sin(2f * Mathf.PI * orhunFifthHz * t) * 0.28f +
                     Mathf.Sin(2f * Mathf.PI * orhunOctaveHz * t) * 0.11f * Mathf.Exp(-t * 5.0f)) * runeEnv;

                // Soft leather war-mallet strike
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.12f;
                float mallet = lp * Mathf.Exp(-t * 50f) * 0.34f;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.20f);
                samples[i] = SoftClip((warDrum + runeTone + mallet) * attack * 1.05f) * 0.76f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateBossShockwaveClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float subPhase = 0f;
            float roarPhase = 0f;
            float lp1 = 0f;
            float lp2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float attack = Mathf.Clamp01(t / 0.008f);

                // Massive chest-rattling sub-bass slam
                float subFreq = Mathf.Lerp(130f, 34f, Mathf.Pow(norm, 0.38f));
                subPhase += 2f * Mathf.PI * subFreq / SampleRate;
                float slam = Mathf.Sin(subPhase) * Mathf.Exp(-t * 3.6f) * 1.10f;

                // Dark guttural howl resonance underneath the impact
                float roarFreq = Mathf.Lerp(210f, 78f, Mathf.Pow(norm, 0.6f));
                roarPhase += 2f * Mathf.PI * roarFreq / SampleRate;
                float roar = (Mathf.Sin(roarPhase) * 0.55f + Mathf.Sin(roarPhase * 2f) * 0.24f)
                    * Mathf.Exp(-t * 4.8f) * 0.55f;

                // Filtered earth/stone rumble burst
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float alpha = Mathf.Lerp(0.22f, 0.04f, norm);
                lp1 += (white - lp1) * alpha;
                lp2 += (lp1 - lp2) * (alpha * 0.85f);
                float rumble = lp2 * Mathf.Exp(-t * 5.2f) * 1.45f;

                float tailFade = Mathf.Clamp01((1f - norm) / 0.15f);
                samples[i] = SoftClip((slam + roar + rumble) * attack * 1.25f) * 0.88f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateShrineBlessingClip(string name, float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];

            // Warm bronze Turkic pentatonic chime: D4 -> A4 -> D5 -> F5
            float[] freqs = { 293.66f, 440.00f, 587.33f, 698.46f };
            float[] starts = { 0.00f, 0.11f, 0.23f, 0.36f };
            float[] gains = { 0.34f, 0.30f, 0.32f, 0.28f };

            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float masterFade = Mathf.Clamp01((1f - norm) / 0.24f);

                // Warm resonant hearth/anvil hum
                float humEnv = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 2.1f);
                float mix = (Mathf.Sin(2f * Mathf.PI * 146.83f * t) * 0.28f +
                             Mathf.Sin(2f * Mathf.PI * 220.00f * t) * 0.16f) * humEnv;

                for (int n = 0; n < freqs.Length; n++)
                {
                    float nt = t - starts[n];
                    if (nt <= 0f)
                    {
                        continue;
                    }

                    float env = Mathf.Clamp01(nt / 0.012f) * Mathf.Exp(-nt * 3.1f);
                    float f = freqs[n];
                    // Warm bronze bell partials
                    float chime =
                        Mathf.Sin(2f * Mathf.PI * f * nt) * 0.66f +
                        Mathf.Sin(2f * Mathf.PI * f * 2f * nt) * 0.22f * Mathf.Exp(-nt * 3.5f) +
                        Mathf.Sin(2f * Mathf.PI * f * 2.98f * nt) * 0.09f * Mathf.Exp(-nt * 6.0f);

                    mix += chime * env * gains[n];
                }

                lp += (mix - lp) * 0.45f;
                samples[i] = SoftClip(lp * 1.10f) * 0.80f * masterFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateDashClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;
            float hp = 0f;
            float subPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                float env = Mathf.Sin(Mathf.Pow(norm, 0.65f) * Mathf.PI) * Mathf.Exp(-norm * 1.8f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float sweep = Mathf.Sin(norm * Mathf.PI);
                float alpha = Mathf.Lerp(0.06f, 0.26f, sweep);
                lp += (white - lp) * alpha;
                hp += (lp - hp) * 0.04f;
                float air = (lp - hp) * 1.85f;

                float subFreq = Mathf.Lerp(115f, 58f, norm);
                subPhase += 2f * Mathf.PI * subFreq / SampleRate;
                float puff = Mathf.Sin(subPhase) * Mathf.Exp(-t * 15f) * 0.45f;

                samples[i] = SoftClip((air * env + puff) * 1.05f) * 0.72f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateFootstepClip(string name, float duration, float baseFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-norm * 6.5f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.14f;

                float freq = Mathf.Lerp(baseFreq, 48f, norm);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float thump = Mathf.Sin(phase) * 0.52f;
                float grit = lp * 0.72f;

                samples[i] = SoftClip((thump + grit) * env) * 0.58f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreatePlayerHurtClip(string name, float duration, float startFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phaseA = 0f;
            float phaseB = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float attack = Mathf.Clamp01(t / 0.006f);

                float fA = Mathf.Lerp(startFreq, 60f, Mathf.Pow(norm, 0.55f));
                float fB = Mathf.Lerp(startFreq * 1.41f, 88f, norm);
                phaseA += 2f * Mathf.PI * fA / SampleRate;
                phaseB += 2f * Mathf.PI * fB / SampleRate;

                float body = (Mathf.Sin(phaseA) * 0.85f + Mathf.Sin(phaseB) * 0.32f) * Mathf.Exp(-t * 11f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.22f;
                float grit = lp * Mathf.Exp(-t * 22f) * 0.65f;

                samples[i] = SoftClip((body + grit) * attack * 1.25f) * 0.84f;
            }

            return BuildClip(name, samples);
        }

        private static float StepBandpass(float input, float cutoffHz, float damping, ref float low, ref float band)
        {
            float f = Mathf.Clamp(2f * Mathf.Sin(Mathf.PI * Mathf.Clamp(cutoffHz, 30f, SampleRate * 0.22f) / SampleRate), 0.005f, 0.85f);
            float high = input - low - damping * band;
            band += f * high;
            low += f * band;
            return band;
        }

        private static float GlottalPulse(float phase)
        {
            // Asymmetric vocal-fold waveform (richer, breathier, less electronic than pure sine)
            float s1 = Mathf.Sin(phase);
            float s2 = Mathf.Sin(phase * 2f + 0.35f);
            float s3 = Mathf.Sin(phase * 3f + 0.70f);
            float s4 = Mathf.Sin(phase * 4f + 1.10f);
            float shaped = s1 * 0.54f + s2 * 0.28f + s3 * 0.14f + s4 * 0.07f;
            return shaped > 0f ? shaped * 1.15f : shaped * 0.72f;
        }

        private static AudioClip CreateWolfGrowlWarnClip(string name, float duration, float baseFreq, float raspHz, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float subPhase = 0f;
            float driftPhase = 0f;
            float bp1Low = 0f, bp1Band = 0f;
            float bp2Low = 0f, bp2Band = 0f;
            float breathLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                float attack = Mathf.Clamp01(norm / 0.14f);
                float release = Mathf.Clamp01((1f - norm) / 0.26f);
                float env = Mathf.Pow(Mathf.Clamp01(attack * release), 0.75f);

                // Irregular organic pitch contour + low laryngeal flutter rasp
                driftPhase += 2f * Mathf.PI * 3.4f / SampleRate;
                float pitchContour = 1f + 0.06f * Mathf.Sin(norm * Mathf.PI) + 0.025f * Mathf.Sin(driftPhase);
                float freq = baseFreq * pitchContour;

                phase += 2f * Mathf.PI * freq / SampleRate;
                subPhase += 2f * Mathf.PI * (freq * 0.5f) / SampleRate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float raspLfo = 0.62f + 0.38f * Mathf.Sin(2f * Mathf.PI * raspHz * t + 0.4f * Mathf.Sin(2f * Mathf.PI * 6.5f * t));

                float vocalRaw = (GlottalPulse(phase) * 0.72f + Mathf.Sin(subPhase) * 0.34f + white * 0.38f) * raspLfo;
                float chestFormant = StepBandpass(vocalRaw, 260f + 45f * Mathf.Sin(norm * Mathf.PI), 0.52f, ref bp1Low, ref bp1Band);
                float throatRasp = StepBandpass(vocalRaw + white * 0.30f, 640f + 120f * raspLfo, 0.58f, ref bp2Low, ref bp2Band);

                breathLp += (white - breathLp) * 0.08f;
                float mix = chestFormant * 1.15f + throatRasp * 0.62f + breathLp * 0.24f;
                samples[i] = SoftClip(mix * env * 1.45f) * 0.78f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfSnarlTelegraphClip(string name, float duration, float startFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float bpLow1 = 0f, bpBand1 = 0f;
            float bpLow2 = 0f, bpBand2 = 0f;
            float hissLow = 0f, hissBand = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                // Sharp rising anticipation curve that cuts through combat mix
                float attack = Mathf.Clamp01(t / 0.022f);
                float release = Mathf.Clamp01((1f - norm) / 0.20f);
                float riseBoost = 0.72f + 0.42f * Mathf.Pow(Mathf.Clamp01(norm), 0.65f);
                float env = attack * release * riseBoost;

                float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(Mathf.Clamp01(norm), 0.72f));
                float rattle = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(36f, 54f, norm) * t);
                phase += 2f * Mathf.PI * freq / SampleRate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Harsh glottal excitation + noisy snarl breath
                float excitation = (GlottalPulse(phase) * 0.78f + white * 0.55f) * rattle;

                float f1 = StepBandpass(excitation, Mathf.Lerp(420f, 680f, norm), 0.45f, ref bpLow1, ref bpBand1);
                float f2 = StepBandpass(excitation + white * 0.35f, Mathf.Lerp(920f, 1620f, norm), 0.42f, ref bpLow2, ref bpBand2);
                float noseHiss = StepBandpass(white, Mathf.Lerp(2100f, 3200f, norm), 0.65f, ref hissLow, ref hissBand) * 0.42f;

                float mix = f1 * 0.95f + f2 * 0.92f + noseHiss;
                samples[i] = SoftClip(mix * env * 1.55f) * 0.84f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfBiteSnapClip(string name, float duration, float enamelHz, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float thumpPhase = 0f;
            float clickLow1 = 0f, clickBand1 = 0f;
            float clickLow2 = 0f, clickBand2 = 0f;
            float whipLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Brief 10ms jaw-whip air swoosh right before teeth collide
                float whipEnv = t < 0.022f ? Mathf.Clamp01(Mathf.Sin((t / 0.022f) * Mathf.PI)) : 0f;
                whipLp += (white - whipLp) * 0.24f;
                float whip = whipLp * whipEnv * 0.42f;

                // Main enamel clack + meaty jaw snap at t = 0.012s
                float ct = t - 0.012f;
                float clack = 0f;
                float punch = 0f;
                if (ct >= 0f)
                {
                    float sharpEnv = Mathf.Clamp01(ct / 0.0015f) * Mathf.Exp(-ct * 78f);
                    float c1 = StepBandpass(white, enamelHz, 0.22f, ref clickLow1, ref clickBand1);
                    float c2 = StepBandpass(white, enamelHz * 1.82f, 0.26f, ref clickLow2, ref clickBand2);
                    clack = (c1 * 1.25f + c2 * 0.95f) * sharpEnv;

                    float punchFreq = Mathf.Lerp(155f, 52f, Mathf.Clamp01(ct / 0.065f));
                    thumpPhase += 2f * Mathf.PI * punchFreq / SampleRate;
                    punch = (Mathf.Sin(thumpPhase) * 0.72f + whipLp * 0.58f) * Mathf.Exp(-ct * 26f);
                }

                float tailFade = Mathf.Clamp01((1f - norm) / 0.14f);
                samples[i] = SoftClip((whip + clack * 1.65f + punch * 1.15f) * 1.30f) * 0.86f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfPounceWhooshClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float windLow = 0f, windBand = 0f;
            float gritLow = 0f, gritBand = 0f;
            float pushPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Fur/air rush arc
                float windEnv = Mathf.Clamp01(Mathf.Sin(Mathf.Pow(Mathf.Clamp01(norm), 0.72f) * Mathf.PI)) * Mathf.Exp(-norm * 1.4f);
                float windCutoff = Mathf.Lerp(320f, 940f, Mathf.Clamp01(Mathf.Sin(norm * Mathf.PI)));
                float wind = StepBandpass(white, windCutoff, 0.58f, ref windLow, ref windBand) * windEnv * 1.35f;

                // Initial dirt kick-off scuff + muscle spring thump
                float kickEnv = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 24f);
                float grit = StepBandpass(white, 1350f, 0.65f, ref gritLow, ref gritBand) * kickEnv * 0.72f;

                float pushFreq = Mathf.Lerp(102f, 46f, norm);
                pushPhase += 2f * Mathf.PI * pushFreq / SampleRate;
                float push = Mathf.Sin(pushPhase) * Mathf.Exp(-t * 18f) * 0.48f;

                samples[i] = SoftClip((wind + grit + push) * 1.18f) * 0.76f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfHitYelpClip(string name, float duration, float startFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float thudPhase = 0f;
            float f1Low = 0f, f1Band = 0f;
            float f2Low = 0f, f2Band = 0f;
            float breathLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                float env = Mathf.Clamp01(t / 0.009f) * Mathf.Exp(-norm * 4.2f);
                float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(Mathf.Clamp01(norm), 0.52f));
                phase += 2f * Mathf.PI * freq / SampleRate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Non-electronic breathy animal bark/yelp via formant bandpass filters
                float vocal = GlottalPulse(phase) * 0.65f + white * 0.48f;
                float f1 = StepBandpass(vocal, Mathf.Lerp(680f, 380f, norm), 0.44f, ref f1Low, ref f1Band);
                float f2 = StepBandpass(vocal, Mathf.Lerp(1450f, 820f, norm), 0.48f, ref f2Low, ref f2Band);

                // Fur/body impact thud at start
                float thudFreq = Mathf.Lerp(142f, 58f, norm);
                thudPhase += 2f * Mathf.PI * thudFreq / SampleRate;
                float thud = Mathf.Sin(thudPhase) * Mathf.Exp(-t * 28f) * 0.52f;

                breathLp += (white - breathLp) * 0.16f;
                float mix = (f1 * 0.95f + f2 * 0.55f + breathLp * 0.34f) * env + thud;
                samples[i] = SoftClip(mix * 1.35f) * 0.80f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfDeathWhimperClip(string name, float duration, float startFreq, float endFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float thudPhase = 0f;
            float f1Low = 0f, f1Band = 0f;
            float breathLp = 0f;
            float leafLow = 0f, leafBand = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Dying breath & fading guttural whimper
                float vocalEnv = Mathf.Clamp01(t / 0.028f) * Mathf.Pow(Mathf.Clamp01(1f - norm), 1.45f);
                float freq = Mathf.Lerp(startFreq, endFreq, Mathf.Pow(Mathf.Clamp01(norm), 0.62f));
                freq *= 1f + 0.022f * Mathf.Sin(2f * Mathf.PI * 7.5f * t);
                phase += 2f * Mathf.PI * freq / SampleRate;

                float vocalRaw = GlottalPulse(phase) * 0.58f + white * 0.52f;
                float throat = StepBandpass(vocalRaw, Mathf.Lerp(430f, 195f, norm), 0.50f, ref f1Low, ref f1Band);
                breathLp += (white - breathLp) * 0.10f;
                float groan = (throat * 0.92f + breathLp * 0.42f) * vocalEnv;

                // Organic body collapse thud onto forest dirt at t = 0.30s
                float fallT = t - 0.30f;
                float collapse = 0f;
                if (fallT >= 0f)
                {
                    float fallEnv = Mathf.Clamp01(fallT / 0.014f) * Mathf.Exp(-fallT * 14f);
                    float thudF = Mathf.Lerp(86f, 34f, Mathf.Clamp01(fallT / 0.18f));
                    thudPhase += 2f * Mathf.PI * thudF / SampleRate;
                    float dirtRustle = StepBandpass(white, 920f, 0.72f, ref leafLow, ref leafBand) * Mathf.Exp(-fallT * 11f) * 0.36f;
                    collapse = (Mathf.Sin(thudPhase) * 0.58f + dirtRustle) * fallEnv;
                }

                float tailFade = Mathf.Clamp01((1f - norm) / 0.12f);
                samples[i] = SoftClip((groan + collapse) * 1.25f) * 0.80f * tailFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateAlphaHowlCommandClip(string name, float duration, float lowFreq, float peakFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] dry = new float[count];
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float chestPhase = 0f;
            float f1Low = 0f, f1Band = 0f;
            float f2Low = 0f, f2Band = 0f;
            float breathLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                // Natural wolf howl contour: chest rise -> held resonant call -> trailing fall
                float pitchCurve;
                if (norm < 0.24f)
                {
                    float u = norm / 0.24f;
                    pitchCurve = u * u * (3f - 2f * u);
                }
                else if (norm < 0.66f)
                {
                    float u = (norm - 0.24f) / 0.42f;
                    pitchCurve = 1f - 0.09f * u;
                }
                else
                {
                    float u = (norm - 0.66f) / 0.34f;
                    pitchCurve = Mathf.Lerp(0.91f, 0.0f, u * u);
                }

                float vibrato = 1f + 0.015f * Mathf.Sin(2f * Mathf.PI * 4.8f * t) * Mathf.Clamp01(norm * 2.2f);
                float freq = Mathf.Lerp(lowFreq, peakFreq, pitchCurve) * vibrato;

                phase += 2f * Mathf.PI * freq / SampleRate;
                chestPhase += 2f * Mathf.PI * (freq * 0.5f) / SampleRate;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float glottal = GlottalPulse(phase) * 0.74f + white * 0.22f;

                // Dual moving vocal-tract formants (eliminates pure sine/theremin character)
                float f1 = StepBandpass(glottal, Mathf.Lerp(360f, 560f, pitchCurve), 0.36f, ref f1Low, ref f1Band);
                float f2 = StepBandpass(glottal, Mathf.Lerp(820f, 1220f, pitchCurve), 0.44f, ref f2Low, ref f2Band);
                float chest = Mathf.Sin(chestPhase) * 0.26f;

                breathLp += (white - breathLp) * 0.09f;
                float breath = breathLp * 0.22f;

                float attack = Mathf.Clamp01(norm / 0.14f);
                float release = Mathf.Clamp01((1f - norm) / 0.28f);
                float env = Mathf.Pow(Mathf.Clamp01(attack * release), 0.82f);

                dry[i] = (f1 * 0.96f + f2 * 0.42f + chest + breath) * env;
            }

            // Subtle woodland slap-echo tail baked cleanly into the mono clip
            int delaySamples = Mathf.RoundToInt(0.24f * SampleRate);
            float echoLp = 0f;
            for (int i = 0; i < count; i++)
            {
                float echo = 0f;
                if (i >= delaySamples)
                {
                    echoLp += (dry[i - delaySamples] - echoLp) * 0.18f;
                    echo = echoLp * 0.26f;
                }

                float norm = (float)i / count;
                float masterFade = Mathf.Clamp01((1f - norm) / 0.08f);
                samples[i] = SoftClip((dry[i] + echo) * 1.25f) * 0.78f * masterFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateWolfPawDirtClip(string name, float duration, float padFreq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float phase = 0f;
            float gritLow = 0f, gritBand = 0f;
            float leafLp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Soft paw-pad ground contact + granular dirt/leaf scuff
                float padEnv = Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * 44f);
                float freq = Mathf.Lerp(padFreq, 46f, norm);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float pad = Mathf.Sin(phase) * padEnv * 0.42f;

                float scuffEnv = Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-norm * 4.8f);
                float grit = StepBandpass(white, Mathf.Lerp(1650f, 820f, norm), 0.72f, ref gritLow, ref gritBand) * 0.74f;
                leafLp += (white - leafLp) * 0.18f;

                samples[i] = SoftClip((pad + (grit + leafLp * 0.45f) * scuffEnv) * 1.15f) * 0.56f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateTrapTriggerClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;
            float thudPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float attack = Mathf.Clamp01(t / 0.002f);

                float clankEnv = Mathf.Exp(-t * 22f);
                float clank = (Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.40f +
                               Mathf.Sin(2f * Mathf.PI * 1490f * t) * 0.32f +
                               Mathf.Sin(2f * Mathf.PI * 2380f * t) * 0.22f) * clankEnv;

                float thudFreq = Mathf.Lerp(175f, 55f, Mathf.Pow(norm, 0.4f));
                thudPhase += 2f * Mathf.PI * thudFreq / SampleRate;
                float thud = Mathf.Sin(thudPhase) * Mathf.Exp(-t * 16f) * 0.72f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.35f;
                float snap = lp * Mathf.Exp(-t * 45f) * 0.80f;

                samples[i] = SoftClip((clank + thud + snap) * attack * 1.15f) * 0.82f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateLootPickupClip(string name, float duration, float note1Freq, float note2Freq)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;

                float env1 = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 12f);
                float tone1 = (Mathf.Sin(2f * Mathf.PI * note1Freq * t) * 0.65f +
                               Mathf.Sin(2f * Mathf.PI * note1Freq * 2f * t) * 0.20f) * env1;

                float t2 = t - 0.085f;
                float tone2 = 0f;
                if (t2 > 0f)
                {
                    float env2 = Mathf.Clamp01(t2 / 0.008f) * Mathf.Exp(-t2 * 10.5f);
                    tone2 = (Mathf.Sin(2f * Mathf.PI * note2Freq * t2) * 0.68f +
                             Mathf.Sin(2f * Mathf.PI * note2Freq * 2f * t2) * 0.22f) * env2;
                }

                samples[i] = SoftClip((tone1 + tone2) * 0.85f) * 0.74f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreatePotionDrinkClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float gulpPhase = 0f;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;

                float gulp = 0f;
                if (t < 0.28f)
                {
                    float local = (t % 0.14f) / 0.14f;
                    float gEnv = Mathf.Sin(local * Mathf.PI) * Mathf.Exp(-local * 1.4f);
                    float gFreq = Mathf.Lerp(260f, 520f, local * local);
                    gulpPhase += 2f * Mathf.PI * gFreq / SampleRate;
                    gulp = Mathf.Sin(gulpPhase) * gEnv * 0.42f;
                }

                float healT = Mathf.Max(0f, t - 0.10f);
                float healEnv = Mathf.Clamp01(healT / 0.06f) * Mathf.Exp(-healT * 6.5f);
                float shimmer = (Mathf.Sin(2f * Mathf.PI * 587.33f * t) * 0.34f +
                                 Mathf.Sin(2f * Mathf.PI * 739.99f * t) * 0.24f +
                                 Mathf.Sin(2f * Mathf.PI * 880.00f * t) * 0.24f) * healEnv;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.12f;
                float liquid = lp * (t < 0.24f ? 0.18f : 0f);

                samples[i] = SoftClip((gulp + shimmer + liquid) * 0.95f) * 0.76f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateLoreOpenClip(string name, float duration, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;

                float env = Mathf.Clamp01(t / 0.05f) * Mathf.Pow(1f - norm, 1.4f);
                float stone =
                    Mathf.Sin(2f * Mathf.PI * 146.83f * t) * 0.42f +
                    Mathf.Sin(2f * Mathf.PI * 220.00f * t) * 0.28f;

                float chimeEnv = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 4.5f);
                float chime =
                    (Mathf.Sin(2f * Mathf.PI * 659.25f * t) * 0.24f +
                     Mathf.Sin(2f * Mathf.PI * 880.00f * t) * 0.18f +
                     Mathf.Sin(2f * Mathf.PI * 1318.51f * t) * 0.08f) * chimeEnv;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.08f;
                float air = lp * env * 0.22f;

                samples[i] = SoftClip((stone * env + chime + air) * 0.95f) * 0.76f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateUIClickClip(string name, float duration, float freq, int seed)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];
            System.Random rng = new System.Random(seed);

            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 58f);

                float tap = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.55f +
                            Mathf.Sin(2f * Mathf.PI * (freq * 2.15f) * t) * 0.24f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (white - lp) * 0.25f;

                samples[i] = SoftClip((tap + lp * 0.28f) * env) * 0.65f;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateVictoryClip(string name, float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];

            float[] noteFreqs = { 293.66f, 440.00f, 587.33f, 698.46f, 880.00f };
            float[] noteStarts = { 0.00f, 0.16f, 0.34f, 0.52f, 0.62f };
            float[] noteAmps = { 0.34f, 0.30f, 0.32f, 0.26f, 0.24f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float masterFade = Mathf.Clamp01((1f - norm) / 0.22f);

                float bassEnv = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.15f);
                float mix = (Mathf.Sin(2f * Mathf.PI * 146.83f * t) * 0.34f +
                             Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.14f) * bassEnv;

                for (int n = 0; n < noteFreqs.Length; n++)
                {
                    float nt = t - noteStarts[n];
                    if (nt <= 0f)
                    {
                        continue;
                    }

                    float env = Mathf.Clamp01(nt / 0.025f) * Mathf.Exp(-nt * 1.9f);
                    float f = noteFreqs[n];
                    float tone =
                        Mathf.Sin(2f * Mathf.PI * f * nt) * 0.70f +
                        Mathf.Sin(2f * Mathf.PI * f * 2f * nt) * 0.22f +
                        Mathf.Sin(2f * Mathf.PI * f * 3f * nt) * 0.08f;

                    mix += tone * env * noteAmps[n];
                }

                samples[i] = SoftClip(mix * 1.05f) * 0.80f * masterFade;
            }

            return BuildClip(name, samples);
        }

        private static AudioClip CreateDefeatClip(string name, float duration)
        {
            int count = Mathf.RoundToInt(duration * SampleRate);
            float[] samples = new float[count];

            float[] noteFreqs = { 349.23f, 329.63f, 293.66f, 220.00f };
            float[] noteStarts = { 0.00f, 0.28f, 0.56f, 0.88f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float norm = (float)i / count;
                float masterFade = Mathf.Clamp01((1f - norm) / 0.25f);

                float droneEnv = Mathf.Clamp01(t / 0.12f) * Mathf.Exp(-t * 1.25f);
                float mix = (Mathf.Sin(2f * Mathf.PI * 73.42f * t) * 0.36f +
                             Mathf.Sin(2f * Mathf.PI * 110.00f * t) * 0.20f) * droneEnv;

                for (int n = 0; n < noteFreqs.Length; n++)
                {
                    float nt = t - noteStarts[n];
                    if (nt <= 0f)
                    {
                        continue;
                    }

                    float env = Mathf.Clamp01(nt / 0.04f) * Mathf.Exp(-nt * 2.4f);
                    float f = noteFreqs[n];
                    float tone =
                        Mathf.Sin(2f * Mathf.PI * f * nt) * 0.72f +
                        Mathf.Sin(2f * Mathf.PI * f * 2f * nt) * 0.16f;

                    mix += tone * env * 0.28f;
                }

                samples[i] = SoftClip(mix * 1.05f) * 0.78f * masterFade;
            }

            return BuildClip(name, samples);
        }
    }
}
