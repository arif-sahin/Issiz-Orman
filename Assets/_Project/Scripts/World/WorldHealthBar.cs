using IssizOrman.Core;
using UnityEngine;

namespace IssizOrman.World
{
    public class WorldHealthBar : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private HealthComponent targetHealth;
        [SerializeField] private GameObject barRoot;
        [SerializeField] private Transform fillTransform;
        [SerializeField] private Renderer fillRenderer;
        [SerializeField] private bool hideWhenFull = true;
        [SerializeField] private bool hideWhenDead = true;
        [SerializeField] private Color fullColor = new Color(0.85f, 0.18f, 0.16f, 1f);
        [SerializeField] private Color lowColor = new Color(1f, 0.52f, 0.12f, 1f);

        private Vector3 _initialFillScale = Vector3.one;
        private Vector3 _initialFillLocalPos = Vector3.zero;
        private MaterialPropertyBlock _mpb;
        private Camera _cachedCamera;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(fillRenderer);

            if (targetHealth == null)
            {
                targetHealth = GetComponentInParent<HealthComponent>();
            }

            if (barRoot == null)
            {
                barRoot = gameObject;
            }

            if (fillTransform != null)
            {
                _initialFillScale = fillTransform.localScale;
                _initialFillLocalPos = fillTransform.localPosition;
            }
        }

        private void OnEnable()
        {
            _cachedCamera = Camera.main;
            if (targetHealth == null)
            {
                targetHealth = GetComponentInParent<HealthComponent>();
            }

            if (targetHealth != null)
            {
                targetHealth.OnHealthChanged += HandleHealthChanged;
                HandleHealthChanged(targetHealth.CurrentHealth, targetHealth.MaxHealth);
            }
        }

        private void Start()
        {
            if (targetHealth != null)
            {
                HandleHealthChanged(targetHealth.CurrentHealth, targetHealth.MaxHealth);
            }
        }

        private void OnDisable()
        {
            if (targetHealth != null)
            {
                targetHealth.OnHealthChanged -= HandleHealthChanged;
            }
        }

        private void LateUpdate()
        {
            if (_cachedCamera == null)
            {
                ResolveMainCamera();
            }

            if (_cachedCamera != null)
            {
                transform.rotation = _cachedCamera.transform.rotation;
            }
        }

        private void ResolveMainCamera()
        {
            _cachedCamera = Camera.main;
        }

        private void HandleHealthChanged(int current, int max)
        {
            float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

            bool shouldShow = true;
            if (hideWhenDead && current <= 0)
            {
                shouldShow = false;
            }
            else if (hideWhenFull && current >= max)
            {
                shouldShow = false;
            }

            if (barRoot != null && barRoot != gameObject)
            {
                barRoot.SetActive(shouldShow);
            }
            else if (fillRenderer != null)
            {
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                    {
                        renderers[i].enabled = shouldShow;
                    }
                }
            }

            if (fillTransform != null)
            {
                Vector3 scale = _initialFillScale;
                scale.x = _initialFillScale.x * ratio;
                fillTransform.localScale = scale;

                Vector3 pos = _initialFillLocalPos;
                pos.x = _initialFillLocalPos.x - (_initialFillScale.x - scale.x) * 0.5f;
                fillTransform.localPosition = pos;
            }

            if (fillRenderer != null)
            {
                if (_mpb == null)
                {
                    _mpb = new MaterialPropertyBlock();
                }

                Color barColor = Color.Lerp(lowColor, fullColor, ratio);
                fillRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, barColor);
                _mpb.SetColor(ColorId, barColor);
                fillRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
