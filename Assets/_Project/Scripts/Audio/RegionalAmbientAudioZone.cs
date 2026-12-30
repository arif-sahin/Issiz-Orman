using UnityEngine;

namespace IssizOrman.Audio
{
    public enum RegionalAmbientKind
    {
        CampfireCrackle,
        RuinWindGust,
        ForestNightBird
    }

    /// <summary>
    /// Localized 3D spatial ambient audio pocket (campfire crackle, ruined gorge wind,
    /// or sparse distant raven/owl calls). Uses shared cached procedural clips so it has
    /// zero external asset dependencies and syncs cleanly with AudioManager SFX/Mute sliders.
    /// </summary>
    [DisallowMultipleComponent]
    public class RegionalAmbientAudioZone : MonoBehaviour
    {
        [SerializeField] private RegionalAmbientKind kind = RegionalAmbientKind.CampfireCrackle;
        [Range(0.05f, 0.85f)] [SerializeField] private float baseVolume = 0.28f;
        [SerializeField] private float minDistance = 2.5f;
        [SerializeField] private float maxDistance = 22f;
        [SerializeField] private Vector2 birdCallInterval = new Vector2(11f, 23f);

        private static AudioClip s_crackleClip;
        private static AudioClip s_windClip;
        private static AudioClip s_birdClip;

        private AudioSource _source;
        private float _nextBirdTime;
        private bool _subscribed;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            if (_source == null)
                _source = gameObject.AddComponent<AudioSource>();

            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Logarithmic;
            _source.minDistance = Mathf.Max(0.5f, minDistance);
            _source.maxDistance = Mathf.Max(minDistance + 2f, maxDistance);
            _source.dopplerLevel = 0f;
            _source.playOnAwake = false;

            if (kind == RegionalAmbientKind.ForestNightBird)
            {
                _source.loop = false;
                _source.clip = GetOrCreateBirdClip();
                _nextBirdTime = Time.time + Random.Range(4f, birdCallInterval.y * 0.75f);
            }
            else
            {
                _source.loop = true;
                _source.clip = kind == RegionalAmbientKind.CampfireCrackle
                    ? GetOrCreateCrackleClip()
                    : GetOrCreateWindClip();
            }
        }

        private void OnEnable()
        {
            TryBindAudioManager();
            RefreshVolume();

            if (_source != null && kind != RegionalAmbientKind.ForestNightBird && _source.clip != null)
            {
                _source.time = Random.Range(0f, Mathf.Max(0.1f, _source.clip.length - 0.1f));
                _source.Play();
            }
        }

        private void OnDisable()
        {
            UnbindAudioManager();
            if (_source != null && _source.isPlaying)
                _source.Stop();
        }

        private void Update()
        {
            if (!_subscribed)
                TryBindAudioManager();

            if (kind != RegionalAmbientKind.ForestNightBird || _source == null)
                return;

            if (Time.time < _nextBirdTime)
                return;

            _nextBirdTime = Time.time + Random.Range(birdCallInterval.x, birdCallInterval.y);
            RefreshVolume();
            if (_source.volume > 0.002f && _source.clip != null)
            {
                _source.pitch = Random.Range(0.86f, 1.14f);
                _source.PlayOneShot(_source.clip, 1f);
            }
        }

        private void TryBindAudioManager()
        {
            AudioManager am = AudioManager.Instance;
            if (am == null || _subscribed)
                return;

            am.OnMuteChanged += HandleMuteChanged;
            am.OnUserVolumesChanged += HandleVolumesChanged;
            _subscribed = true;
            RefreshVolume();
        }

        private void UnbindAudioManager()
        {
            if (!_subscribed)
                return;

            AudioManager am = AudioManager.Instance;
            if (am != null)
            {
                am.OnMuteChanged -= HandleMuteChanged;
                am.OnUserVolumesChanged -= HandleVolumesChanged;
            }
            _subscribed = false;
        }

        private void HandleMuteChanged(bool _) => RefreshVolume();
        private void HandleVolumesChanged(float _, float __) => RefreshVolume();

        private void RefreshVolume()
        {
            if (_source == null)
                return;

            AudioManager am = AudioManager.Instance;
            if (am != null)
            {
                _source.volume = am.IsMuted ? 0f : Mathf.Clamp01(baseVolume * am.SfxUserVolume);
            }
            else
            {
                _source.volume = baseVolume;
            }
        }

        private static AudioClip GetOrCreateCrackleClip()
        {
            if (s_crackleClip != null) return s_crackleClip;

            const int sampleRate = 22050;
            const int length = sampleRate * 4;
            float[] data = new float[length];
            System.Random rng = new System.Random(104729);

            float lp = 0f;
            float crackleEnv = 0f;
            for (int i = 0; i < length; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Warm low hearth rumble
                lp = lp * 0.965f + white * 0.035f;

                // Sparse wood ember pops
                if (rng.NextDouble() < 0.0018)
                    crackleEnv = (float)(0.45 + rng.NextDouble() * 0.55);
                crackleEnv *= 0.972f;
                float pop = white * crackleEnv * 0.42f;

                // Seamless loop fade at edges
                float edge = LoopFade(i, length, 512);
                data[i] = Mathf.Clamp((lp * 1.45f + pop) * edge, -0.9f, 0.9f);
            }

            s_crackleClip = AudioClip.Create("Amb_CampfireCrackle_Proc", length, 1, sampleRate, false);
            s_crackleClip.SetData(data, 0);
            return s_crackleClip;
        }

        private static AudioClip GetOrCreateWindClip()
        {
            if (s_windClip != null) return s_windClip;

            const int sampleRate = 22050;
            const int length = sampleRate * 6;
            float[] data = new float[length];
            System.Random rng = new System.Random(30817);

            float lp1 = 0f;
            float lp2 = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)sampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Band-shaped cold wind bed
                lp1 = lp1 * 0.988f + white * 0.012f;
                lp2 = lp2 * 0.920f + lp1 * 0.080f;

                // Slow gust swell + subtle stone-arch resonance
                float swell = 0.52f + 0.48f * Mathf.Sin(t * Mathf.PI * 2f / 6f);
                float whistle = Mathf.Sin(t * Mathf.PI * 2f * (210f + 28f * Mathf.Sin(t * Mathf.PI * 2f / 6f))) * 0.045f * swell;
                float edge = LoopFade(i, length, 1024);
                data[i] = Mathf.Clamp((lp2 * 4.2f * swell + whistle) * edge, -0.85f, 0.85f);
            }

            s_windClip = AudioClip.Create("Amb_RuinWindGust_Proc", length, 1, sampleRate, false);
            s_windClip.SetData(data, 0);
            return s_windClip;
        }

        private static AudioClip GetOrCreateBirdClip()
        {
            if (s_birdClip != null) return s_birdClip;

            const int sampleRate = 22050;
            const int length = (int)(sampleRate * 1.15f);
            float[] data = new float[length];
            System.Random rng = new System.Random(77311);

            // Two-syllable distant forest owl / raven dusk call
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)sampleRate;
                float s = 0f;

                if (t < 0.34f)
                {
                    float u = t / 0.34f;
                    float env = Mathf.Sin(u * Mathf.PI);
                    float freq = Mathf.Lerp(430f, 365f, u);
                    s = (Mathf.Sin(t * Mathf.PI * 2f * freq) + 0.22f * Mathf.Sin(t * Mathf.PI * 2f * freq * 2f)) * env * 0.36f;
                }
                else if (t > 0.48f && t < 1.02f)
                {
                    float u = (t - 0.48f) / 0.54f;
                    float env = Mathf.Sin(u * Mathf.PI);
                    float freq = Mathf.Lerp(375f, 315f, u);
                    float breath = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.03f;
                    s = (Mathf.Sin(t * Mathf.PI * 2f * freq) + 0.18f * Mathf.Sin(t * Mathf.PI * 2f * freq * 2f) + breath) * env * 0.42f;
                }

                data[i] = Mathf.Clamp(s, -0.8f, 0.8f);
            }

            s_birdClip = AudioClip.Create("Amb_NightOwlRaven_Proc", length, 1, sampleRate, false);
            s_birdClip.SetData(data, 0);
            return s_birdClip;
        }

        private static float LoopFade(int i, int length, int fadeSamples)
        {
            if (i < fadeSamples) return i / (float)fadeSamples;
            if (i > length - fadeSamples) return (length - i) / (float)fadeSamples;
            return 1f;
        }
    }
}
