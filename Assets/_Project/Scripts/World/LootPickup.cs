using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;

namespace IssizOrman.World
{
    public class LootPickup : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private LootItemSO item;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Renderer glowRenderer;
        [SerializeField] private Light pointLight;
        [SerializeField] private float hoverHeight = 0.18f;
        [SerializeField] private float hoverSpeed = 2.6f;
        [SerializeField] private float spinSpeed = 85f;
        [SerializeField] private float magnetRadius = 2.4f;
        [SerializeField] private float magnetSpeed = 7.5f;
        [SerializeField] private float autoCollectRadius = 1.05f;
        [SerializeField] private float spawnGraceDelay = 0.45f;

        private bool _collected;
        private float _spawnAge;
        private Vector3 _initialVisualLocalPos;
        private MaterialPropertyBlock _mpb;
        private float _phaseOffset;

        public LootItemSO Item => item;

        public string InteractPrompt =>
            "[E] Al: " + (item != null && !string.IsNullOrEmpty(item.displayName) ? item.displayName : "Ganimet");

        public bool CanInteract =>
            !_collected && item != null &&
            (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(glowRenderer);
            _phaseOffset = Random.Range(0f, Mathf.PI * 2f);

            if (visualRoot != null)
            {
                _initialVisualLocalPos = visualRoot.localPosition;
            }

            ApplyItemTint();
        }

        private void Update()
        {
            if (_collected || Time.timeScale <= 0.001f)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                return;
            }

            _spawnAge += Time.deltaTime;
            AnimateVisual();
            if (_spawnAge >= spawnGraceDelay)
            {
                UpdateMagneticPull();
            }
        }

        public void Initialize(LootItemSO lootItem)
        {
            item = lootItem;
            ApplyItemTint();
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
            {
                return;
            }

            Collect();
        }

        private void AnimateVisual()
        {
            if (visualRoot == null)
            {
                return;
            }

            float offset = Mathf.Sin(Time.time * hoverSpeed + _phaseOffset) * hoverHeight;
            Vector3 pos = _initialVisualLocalPos;
            pos.y += offset;
            visualRoot.localPosition = pos;
            visualRoot.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        private void UpdateMagneticPull()
        {
            Transform player = GameManager.Instance != null ? GameManager.Instance.PlayerTransform : null;
            if (player == null)
            {
                return;
            }

            Vector3 delta = player.position - transform.position;
            delta.y = 0f;
            float distSq = delta.sqrMagnitude;

            if (distSq <= autoCollectRadius * autoCollectRadius)
            {
                Collect();
                return;
            }

            if (distSq <= magnetRadius * magnetRadius && distSq > 0.0001f)
            {
                Vector3 nextPos = transform.position + delta.normalized * (magnetSpeed * Time.deltaTime);
                Terrain activeTerrain = Terrain.activeTerrain;
                if (activeTerrain != null)
                {
                    float groundY = activeTerrain.SampleHeight(nextPos) + activeTerrain.transform.position.y;
                    nextPos.y = Mathf.Max(groundY + 0.12f, Mathf.Lerp(nextPos.y, player.position.y + 0.35f, Time.deltaTime * 6f));
                }
                transform.position = nextPos;
            }
        }

        private void Collect()
        {
            if (_collected)
            {
                return;
            }

            _collected = true;
            AudioManager.Instance?.PlayLootPickup();
            GameManager.Instance?.NotifyItemCollected(item);
            Destroy(gameObject);
        }

        private void ApplyItemTint()
        {
            if (item == null)
            {
                return;
            }

            if (pointLight != null)
            {
                pointLight.color = item.tintColor;
            }

            if (glowRenderer != null)
            {
                if (_mpb == null)
                {
                    _mpb = new MaterialPropertyBlock();
                }

                glowRenderer.GetPropertyBlock(_mpb);
                Color safeTint = new Color(
                    Mathf.Clamp(item.tintColor.r, 0f, 0.65f),
                    Mathf.Clamp(item.tintColor.g, 0f, 0.65f),
                    Mathf.Clamp(item.tintColor.b, 0f, 0.65f),
                    1f);
                _mpb.SetColor(BaseColorId, item.tintColor);
                _mpb.SetColor(ColorId, item.tintColor);
                _mpb.SetColor(EmissionColorId, safeTint);
                glowRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
