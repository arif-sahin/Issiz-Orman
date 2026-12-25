using UnityEngine;
using IssizOrman.Core;

namespace IssizOrman.Audio
{
    public class AmbientHowlEmitter : MonoBehaviour
    {
        [Header("3D Spatial Audio")]
        [Range(0.72f, 0.95f)] [SerializeField] private float spatialBlend = 0.82f;
        [SerializeField] private float minDistance = 8f;
        [SerializeField] private float maxDistance = 42f;
        [SerializeField] private float minSpawnRadius = 14f;
        [SerializeField] private float maxSpawnRadius = 26f;

        [Header("Timing")]
        [SerializeField] private float initialDelayMin = 6f;
        [SerializeField] private float initialDelayMax = 10f;
        [SerializeField] private float minInterval = 10f;
        [SerializeField] private float maxInterval = 18f;

        [Header("Distant Howl Feel")]
        [Range(0f, 1f)] [SerializeField] private float minVolume = 0.24f;
        [Range(0f, 1f)] [SerializeField] private float maxVolume = 0.38f;
        [SerializeField] private float minPitch = 0.82f;
        [SerializeField] private float maxPitch = 1.08f;

        private AudioSource _spatialSource;
        private float _timer;

        private void Awake()
        {
            _spatialSource = GetComponent<AudioSource>();
            if (_spatialSource == null)
            {
                _spatialSource = gameObject.AddComponent<AudioSource>();
            }

            ConfigureSpatialSource();
            _timer = Random.Range(initialDelayMin, initialDelayMax);
        }

        private void Start()
        {
            if (_spatialSource != null && AudioManager.Instance != null && _spatialSource.outputAudioMixerGroup == null)
            {
                _spatialSource.outputAudioMixerGroup = AudioManager.Instance.AmbientMixerGroup != null
                    ? AudioManager.Instance.AmbientMixerGroup
                    : AudioManager.Instance.SfxMixerGroup;
            }
        }

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing)
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            PlayDistantHowl(gm.PlayerTransform);
            _timer = Random.Range(minInterval, maxInterval);
        }

        private void ConfigureSpatialSource()
        {
            _spatialSource.playOnAwake = false;
            _spatialSource.loop = false;
            _spatialSource.spatialBlend = Mathf.Clamp(spatialBlend, 0.72f, 0.95f);
            _spatialSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _spatialSource.minDistance = minDistance;
            _spatialSource.maxDistance = maxDistance;
            _spatialSource.dopplerLevel = 0f;
            _spatialSource.spread = 35f;
        }

        private void PlayDistantHowl(Transform playerTransform)
        {
            AudioManager audioManager = AudioManager.Instance;
            if (audioManager == null)
            {
                return;
            }

            Vector3 origin = playerTransform != null ? playerTransform.position : Vector3.zero;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = Random.Range(minSpawnRadius, maxSpawnRadius);
            Vector3 howlPos = origin + new Vector3(Mathf.Cos(angle) * radius, 1.6f, Mathf.Sin(angle) * radius);
            transform.position = howlPos;

            float volume = Random.Range(minVolume, maxVolume);

            // Route through AudioManager's 3D spatial pooled & throttled howl channel so distant howls
            // never clash with Alpha command howls or combat pack audio.
            if (audioManager.PlayDistantAmbientHowl(howlPos, volume, minPitch, maxPitch, spatialBlend, minDistance, maxDistance))
            {
                return;
            }

            // If AudioManager explicitly throttled/suppressed the howl (e.g., active boss fight or recent Alpha howl),
            // do not force a duplicate playback on the fallback source.
        }
    }
}
