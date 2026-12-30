using System;
using UnityEngine;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Centralized Zero-GC ambient life controller for living woodland atmosphere.
    /// Drives distance-culled wind waves on foliage (ferns, grass, bushes, saplings)
    /// and organic Perlin flicker on warm campfires and torches in a single Update loop.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestAmbientLife : MonoBehaviour
    {
        [Serializable]
        public struct FoliageEntry
        {
            public Transform target;
            public Quaternion baseLocalRotation;
            public float amplitudeDeg;
            public float speedScale;
            public float phaseOffset;
        }

        [Serializable]
        public struct FireLightEntry
        {
            public Light targetLight;
            public Vector3 baseLocalPosition;
            public float baseIntensity;
            public float flickerAmplitude;
            public float phaseOffset;
        }

        [Header("Wind Sway (Distance-Culled, Zero-GC)")]
        [SerializeField] private float globalWindSpeed = 1.35f;
        [SerializeField] private float swayActiveRadius = 38f;
        [SerializeField] private float windWaveSpatialScale = 0.14f;
        [SerializeField] private FoliageEntry[] foliageEntries = Array.Empty<FoliageEntry>();

        [Header("Firelight Organic Flicker")]
        [SerializeField] private float flickerSpeed = 5.4f;
        [SerializeField] private float fireActiveRadius = 46f;
        [SerializeField] private FireLightEntry[] fireLightEntries = Array.Empty<FireLightEntry>();

        private Transform _cameraTransform;
        private float _nextCameraResolveTime;

        public void SetEntries(FoliageEntry[] foliage, FireLightEntry[] fireLights)
        {
            foliageEntries = foliage ?? Array.Empty<FoliageEntry>();
            fireLightEntries = fireLights ?? Array.Empty<FireLightEntry>();
        }

        private void Awake()
        {
            ResolveCamera();
        }

        private void Update()
        {
            Transform camTf = ResolveCamera();
            Vector3 camPos = camTf != null ? camTf.position : Vector3.zero;
            float t = Time.time;

            UpdateFoliageSway(camPos, t);
            UpdateFireLights(camPos, t);
        }

        private Transform ResolveCamera()
        {
            if (_cameraTransform != null)
            {
                return _cameraTransform;
            }

            if (Time.unscaledTime < _nextCameraResolveTime)
            {
                return null;
            }

            _nextCameraResolveTime = Time.unscaledTime + 1.0f;
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                _cameraTransform = mainCam.transform;
            }

            return _cameraTransform;
        }

        private void UpdateFoliageSway(Vector3 camPos, float t)
        {
            if (foliageEntries == null || foliageEntries.Length == 0)
            {
                return;
            }

            float radiusSqr = swayActiveRadius * swayActiveRadius;
            bool hasCam = _cameraTransform != null;

            for (int i = 0; i < foliageEntries.Length; i++)
            {
                Transform tf = foliageEntries[i].target;
                if (tf == null || !tf.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 pos = tf.position;
                if (hasCam)
                {
                    float dx = pos.x - camPos.x;
                    float dz = pos.z - camPos.z;
                    if (dx * dx + dz * dz > radiusSqr)
                    {
                        continue;
                    }
                }

                float wave = t * globalWindSpeed * foliageEntries[i].speedScale
                           + (pos.x + pos.z) * windWaveSpatialScale
                           + foliageEntries[i].phaseOffset;

                float gust = 0.72f + 0.28f * Mathf.Sin(t * 0.43f + pos.z * 0.05f);
                float amp = foliageEntries[i].amplitudeDeg * gust;
                float pitch = Mathf.Sin(wave) * amp;
                float roll = Mathf.Cos(wave * 0.83f + 0.9f) * (amp * 0.65f);

                tf.localRotation = foliageEntries[i].baseLocalRotation * Quaternion.Euler(pitch, 0f, roll);
            }
        }

        private void UpdateFireLights(Vector3 camPos, float t)
        {
            if (fireLightEntries == null || fireLightEntries.Length == 0)
            {
                return;
            }

            float radiusSqr = fireActiveRadius * fireActiveRadius;
            bool hasCam = _cameraTransform != null;

            for (int i = 0; i < fireLightEntries.Length; i++)
            {
                Light l = fireLightEntries[i].targetLight;
                if (l == null || !l.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Transform tf = l.transform;
                if (hasCam)
                {
                    Vector3 pos = tf.position;
                    float dx = pos.x - camPos.x;
                    float dz = pos.z - camPos.z;
                    if (dx * dx + dz * dz > radiusSqr)
                    {
                        continue;
                    }
                }

                float sampleX = t * flickerSpeed + fireLightEntries[i].phaseOffset;
                float n1 = Mathf.PerlinNoise(sampleX, fireLightEntries[i].phaseOffset * 0.37f) * 2f - 1f;
                float n2 = Mathf.Sin(sampleX * 1.9f + 0.6f) * 0.35f;
                float delta = (n1 * 0.75f + n2 * 0.25f) * fireLightEntries[i].flickerAmplitude;

                l.intensity = Mathf.Max(0.25f, fireLightEntries[i].baseIntensity + delta);

                Vector3 basePos = fireLightEntries[i].baseLocalPosition;
                tf.localPosition = new Vector3(
                    basePos.x + n1 * 0.045f,
                    basePos.y + n2 * 0.05f,
                    basePos.z - n1 * 0.035f);
            }
        }
    }
}
