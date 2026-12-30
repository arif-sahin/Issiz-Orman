using System.Collections.Generic;
using IssizOrman.Audio;
using IssizOrman.Core;
using UnityEngine;

namespace IssizOrman.World
{
    public class PathTrap : MonoBehaviour
    {
        private enum TrapState
        {
            Armed,
            Telegraphing,
            Triggered,
            Cooldown
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Damage & Debuff")]
        [SerializeField] private int damage = 15;
        [SerializeField] private float slowMultiplier = 0.6f;
        [SerializeField] private float slowDuration = 1.5f;
        [SerializeField] private float damageRadius = 1.25f;

        [Header("Timing")]
        [SerializeField] private float telegraphDuration = 0.25f;
        [SerializeField] private float spikeUpDuration = 0.55f;
        [SerializeField] private float cooldownDuration = 4.0f;

        [Header("Visuals")]
        [SerializeField] private Renderer trapPlateRenderer;
        [SerializeField] private Transform spikesVisual;
        [SerializeField] private float spikesRetractedY = -0.35f;
        [SerializeField] private float spikesExtendedY = 0.16f;
        [SerializeField] private Color idleColor = new Color(0.32f, 0.28f, 0.24f, 1f);
        [SerializeField] private Color telegraphColor = new Color(1f, 0.28f, 0.05f, 1f);
        [SerializeField] private Color cooldownColor = new Color(0.16f, 0.16f, 0.18f, 1f);

        private TrapState _state = TrapState.Armed;
        private float _stateTimer;
        private MaterialPropertyBlock _mpb;

        private readonly Collider[] _overlapBuffer = new Collider[32];
        private readonly HashSet<IDamageable> _damagedThisActivation = new HashSet<IDamageable>();
        private readonly HashSet<ISlowable> _slowedThisActivation = new HashSet<ISlowable>();

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            GpuResidentOptOut.Exclude(trapPlateRenderer);

            Collider col = GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            SetPlateVisual(idleColor, Color.black);
            SetSpikesY(spikesRetractedY);
        }

        private void OnTriggerEnter(Collider other)
        {
            TryArmTrigger(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryArmTrigger(other);
        }

        private void Update()
        {
            if (_state == TrapState.Armed)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                return;
            }

            _stateTimer -= Time.deltaTime;

            switch (_state)
            {
                case TrapState.Telegraphing:
                    if (_stateTimer <= 0f)
                    {
                        ExecuteTrapSnap();
                    }
                    break;

                case TrapState.Triggered:
                    if (_stateTimer <= 0f)
                    {
                        EnterCooldown();
                    }
                    break;

                case TrapState.Cooldown:
                    if (_stateTimer <= 0f)
                    {
                        ResetToArmed();
                    }
                    break;
            }
        }

        private void TryArmTrigger(Collider other)
        {
            if (_state != TrapState.Armed || other == null)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                return;
            }

            if (other.GetComponentInParent<HealthComponent>() == null)
            {
                return;
            }

            _state = TrapState.Telegraphing;
            _stateTimer = telegraphDuration;
            SetPlateVisual(telegraphColor, telegraphColor * 1.6f);
            AudioManager.Instance?.PlayTrapTrigger();
        }

        private void ExecuteTrapSnap()
        {
            _state = TrapState.Triggered;
            _stateTimer = spikeUpDuration;
            SetSpikesY(spikesExtendedY);
            SetPlateVisual(telegraphColor, telegraphColor * 0.8f);

            _damagedThisActivation.Clear();
            _slowedThisActivation.Clear();

            int count = Physics.OverlapSphereNonAlloc(
                transform.position,
                damageRadius,
                _overlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);
            bool hitPlayer = false;

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                {
                    continue;
                }

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null && _damagedThisActivation.Add(damageable))
                {
                    Vector3 pushDir = col.transform.position - transform.position;
                    pushDir.y = 0f;
                    if (pushDir.sqrMagnitude < 0.001f)
                    {
                        pushDir = Vector3.up;
                    }

                    bool dealt = damageable.TakeDamage(damage, pushDir.normalized, gameObject);
                    if (dealt && col.CompareTag("Player"))
                    {
                        hitPlayer = true;
                    }
                }

                ISlowable slowable = col.GetComponentInParent<ISlowable>();
                if (slowable != null && _slowedThisActivation.Add(slowable))
                {
                    slowable.ApplySlow(slowMultiplier, slowDuration);
                }
            }

            if (hitPlayer)
            {
                CameraFollow3D.Instance?.Shake(0.2f, 0.12f);
            }
        }

        private void EnterCooldown()
        {
            _state = TrapState.Cooldown;
            _stateTimer = cooldownDuration;
            SetSpikesY(spikesRetractedY);
            SetPlateVisual(cooldownColor, Color.black);
        }

        private void ResetToArmed()
        {
            _state = TrapState.Armed;
            _stateTimer = 0f;
            SetSpikesY(spikesRetractedY);
            SetPlateVisual(idleColor, Color.black);
        }

        private void SetSpikesY(float localY)
        {
            if (spikesVisual == null)
            {
                return;
            }

            Vector3 pos = spikesVisual.localPosition;
            pos.y = localY;
            spikesVisual.localPosition = pos;
        }

        private void SetPlateVisual(Color baseColor, Color emissionColor)
        {
            if (trapPlateRenderer == null)
            {
                return;
            }

            trapPlateRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, baseColor);
            _mpb.SetColor(ColorId, baseColor);
            _mpb.SetColor(EmissionColorId, emissionColor);
            trapPlateRenderer.SetPropertyBlock(_mpb);
        }
    }
}
