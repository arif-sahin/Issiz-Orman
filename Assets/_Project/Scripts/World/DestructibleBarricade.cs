using System.Collections;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;
using UnityEngine.AI;

namespace IssizOrman.World
{
    /// <summary>
    /// Wooden/ruin barricade that dynamically carves the NavMesh until smashed by sword strikes.
    /// Once destroyed, uncarves the NavMesh so both Alp and flanking wolves can route through!
    /// </summary>
    [RequireComponent(typeof(NavMeshObstacle))]
    public class DestructibleBarricade : MonoBehaviour, IDamageable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Durability & Persistence")]
        [SerializeField] private string barricadeId;
        [SerializeField] private int maxHits = 2;
        [SerializeField] private string destroyToastMessage = "Barikat yıkıldı — yeni geçit açıldı!";
        [SerializeField] private string destroyToastMessageEn = "Barricade shattered — new passage opened!";

        [Header("Visuals & Feedback")]
        [SerializeField] private GameObject intactVisualRoot;
        [SerializeField] private GameObject debrisVisualRoot;
        [SerializeField] private float hitShakeDuration = 0.16f;
        [SerializeField] private float hitShakeMagnitude = 0.12f;
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.72f, 0.35f, 1f);
        [SerializeField] private float hitFlashDuration = 0.14f;
        [SerializeField] private int proceduralDebrisCount = 6;
        [SerializeField] private Color debrisColor = new Color(0.36f, 0.24f, 0.15f, 1f);

        private NavMeshObstacle _navObstacle;
        private Collider[] _colliders;
        private Renderer[] _intactRenderers;
        private MaterialPropertyBlock _mpb;

        private Vector3 _restPosition;
        private int _remainingHits;
        private bool _isDestroyed;
        private Coroutine _hitFeedbackRoutine;

        public int MaxHits => maxHits;
        public int RemainingHits => _remainingHits;
        public bool IsDestroyed => _isDestroyed;
        public string PersistenceId => !string.IsNullOrWhiteSpace(barricadeId) ? barricadeId : gameObject.name;

        private void Reset()
        {
            NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
            if (obstacle != null)
            {
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;
            }
        }

        private void Awake()
        {
            _navObstacle = GetComponent<NavMeshObstacle>();
            if (_navObstacle != null)
            {
                _navObstacle.carving = true;
                _navObstacle.carveOnlyStationary = true;
            }

            _colliders = GetComponentsInChildren<Collider>(true);
            _intactRenderers = intactVisualRoot != null
                ? intactVisualRoot.GetComponentsInChildren<Renderer>(true)
                : GetComponentsInChildren<Renderer>(true);

            for (int i = 0; i < _intactRenderers.Length; i++)
            {
                GpuResidentOptOut.Exclude(_intactRenderers[i]);
            }

            _mpb = new MaterialPropertyBlock();
            _restPosition = transform.position;
            _remainingHits = Mathf.Max(1, maxHits);

            if (debrisVisualRoot != null)
            {
                debrisVisualRoot.SetActive(false);
            }
        }

        public bool TakeDamage(int amount, Vector3 hitDirection, GameObject source)
        {
            if (_isDestroyed || amount <= 0)
            {
                return false;
            }

            // Only player sword strikes (or untagged test damage) break barricades.
            if (source != null && !source.CompareTag("Player"))
            {
                return false;
            }

            _remainingHits--;
            AudioManager.Instance?.PlaySwordHit();

            if (_remainingHits <= 0)
            {
                DestroyBarricade(hitDirection);
            }
            else
            {
                CameraFollow3D.Instance?.Shake(0.14f, 0.1f);
                if (_hitFeedbackRoutine != null)
                {
                    StopCoroutine(_hitFeedbackRoutine);
                }

                _hitFeedbackRoutine = StartCoroutine(HitFeedbackRoutine());
            }

            return true;
        }

        private void DestroyBarricade(Vector3 hitDirection)
        {
            _isDestroyed = true;

            if (_hitFeedbackRoutine != null)
            {
                StopCoroutine(_hitFeedbackRoutine);
                _hitFeedbackRoutine = null;
                transform.position = _restPosition;
            }

            // Dynamically uncarve the NavMesh so Player and flanking NavMesh wolves discover the opening.
            if (_navObstacle != null)
            {
                _navObstacle.carving = false;
                _navObstacle.enabled = false;
            }

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                    {
                        _colliders[i].enabled = false;
                    }
                }
            }

            if (intactVisualRoot != null)
            {
                intactVisualRoot.SetActive(false);
            }
            else if (_intactRenderers != null)
            {
                for (int i = 0; i < _intactRenderers.Length; i++)
                {
                    if (_intactRenderers[i] != null)
                    {
                        _intactRenderers[i].enabled = false;
                    }
                }
            }

            if (debrisVisualRoot != null)
            {
                debrisVisualRoot.SetActive(true);
            }

            AudioManager.Instance?.PlayTrapTrigger();
            CameraFollow3D.Instance?.Shake(0.24f, 0.16f);

            string toast = LocalizationService.Pick(destroyToastMessage, destroyToastMessageEn);
            if (!string.IsNullOrEmpty(toast))
            {
                GameManager.Instance?.ShowToast(toast);
            }

            StartCoroutine(SpawnDebrisBurstRoutine(hitDirection));
            SaveManager.Instance?.RecordBarricadeBrokenAndSave(PersistenceId);
        }

        /// <summary>
        /// Silently restores a previously shattered barricade/shortcut from JSON save without SFX/shake.
        /// </summary>
        public void RestoreDestroyedSilent()
        {
            _isDestroyed = true;
            _remainingHits = 0;

            if (_navObstacle != null)
            {
                _navObstacle.carving = false;
                _navObstacle.enabled = false;
            }

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                        _colliders[i].enabled = false;
                }
            }

            if (intactVisualRoot != null)
            {
                intactVisualRoot.SetActive(false);
            }
            else if (_intactRenderers != null)
            {
                for (int i = 0; i < _intactRenderers.Length; i++)
                {
                    if (_intactRenderers[i] != null)
                        _intactRenderers[i].enabled = false;
                }
            }

            if (debrisVisualRoot != null)
            {
                debrisVisualRoot.SetActive(true);
            }
        }

        private IEnumerator HitFeedbackRoutine()
        {
            ApplyHitFlash(true);

            float elapsed = 0f;
            float duration = Mathf.Max(hitShakeDuration, hitFlashDuration);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;

                if (elapsed <= hitShakeDuration)
                {
                    float damping = 1f - (elapsed / hitShakeDuration);
                    Vector3 offset = new Vector3(
                        Random.Range(-1f, 1f) * hitShakeMagnitude * damping,
                        0f,
                        Random.Range(-1f, 1f) * hitShakeMagnitude * damping);
                    transform.position = _restPosition + offset;
                }
                else
                {
                    transform.position = _restPosition;
                }

                if (elapsed >= hitFlashDuration)
                {
                    ApplyHitFlash(false);
                }

                yield return null;
            }

            transform.position = _restPosition;
            ApplyHitFlash(false);
            _hitFeedbackRoutine = null;
        }

        private void ApplyHitFlash(bool active)
        {
            if (_intactRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _intactRenderers.Length; i++)
            {
                Renderer r = _intactRenderers[i];
                if (r == null)
                {
                    continue;
                }

                if (active)
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(EmissionColorId, hitFlashColor * 1.4f);
                    r.SetPropertyBlock(_mpb);
                }
                else
                {
                    r.SetPropertyBlock(null);
                }
            }
        }

        private IEnumerator SpawnDebrisBurstRoutine(Vector3 hitDirection)
        {
            int count = Mathf.Clamp(proceduralDebrisCount, 3, 12);
            Transform[] pieces = new Transform[count];
            Vector3[] velocities = new Vector3[count];
            Vector3[] angularVels = new Vector3[count];

            Vector3 baseDir = hitDirection;
            baseDir.y = 0f;
            if (baseDir.sqrMagnitude < 0.01f)
            {
                baseDir = transform.forward;
            }
            else
            {
                baseDir.Normalize();
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material debrisMat = urpLit != null ? new Material(urpLit) : null;
            if (debrisMat != null)
            {
                debrisMat.SetColor(BaseColorId, debrisColor);
                debrisMat.SetColor(ColorId, debrisColor);
            }

            for (int i = 0; i < count; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = $"BarricadeSplinter_{i}";
                Collider chunkCol = chunk.GetComponent<Collider>();
                if (chunkCol != null)
                {
                    Destroy(chunkCol);
                }

                Renderer rend = chunk.GetComponent<Renderer>();
                if (rend != null && debrisMat != null)
                {
                    rend.sharedMaterial = debrisMat;
                }

                Vector3 spawnPos = _restPosition + new Vector3(
                    Random.Range(-0.9f, 0.9f),
                    Random.Range(0.35f, 1.15f),
                    Random.Range(-0.4f, 0.4f));
                chunk.transform.position = spawnPos;
                chunk.transform.rotation = Random.rotation;
                chunk.transform.localScale = new Vector3(
                    Random.Range(0.18f, 0.48f),
                    Random.Range(0.12f, 0.26f),
                    Random.Range(0.35f, 0.85f));

                pieces[i] = chunk.transform;
                Vector3 spread = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
                velocities[i] = (baseDir * Random.Range(2.4f, 4.8f)) + spread * 1.8f + Vector3.up * Random.Range(2.2f, 4.5f);
                angularVels[i] = Random.insideUnitSphere * 340f;
            }

            float elapsed = 0f;
            const float lifetime = 1.4f;

            while (elapsed < lifetime)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float fadeT = Mathf.Clamp01((elapsed - 0.8f) / 0.6f);

                for (int i = 0; i < count; i++)
                {
                    Transform piece = pieces[i];
                    if (piece == null)
                    {
                        continue;
                    }

                    velocities[i].y -= 13.5f * dt;
                    Vector3 nextPos = piece.position + velocities[i] * dt;
                    if (nextPos.y < _restPosition.y + 0.08f)
                    {
                        nextPos.y = _restPosition.y + 0.08f;
                        velocities[i].y = -velocities[i].y * 0.25f;
                        velocities[i].x *= 0.72f;
                        velocities[i].z *= 0.72f;
                    }

                    piece.position = nextPos;
                    piece.Rotate(angularVels[i] * dt, Space.World);

                    if (fadeT > 0f)
                    {
                        piece.localScale = Vector3.Lerp(piece.localScale, Vector3.zero, fadeT * 0.22f);
                    }
                }

                yield return null;
            }

            for (int i = 0; i < count; i++)
            {
                if (pieces[i] != null)
                {
                    Destroy(pieces[i].gameObject);
                }
            }

            if (debrisMat != null)
            {
                Destroy(debrisMat);
            }
        }
    }
}
