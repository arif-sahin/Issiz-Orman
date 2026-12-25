using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;
using UnityEngine;

namespace IssizOrman.World
{
    /// <summary>
    /// One-time campfire rest shrine that fully heals Alp, flares the warm hearth light,
    /// and plays a soothing blessing chime.
    /// </summary>
    public class CampfireShrine : MonoBehaviour, IInteractable
    {
        [Header("Visuals")]
        [SerializeField] private Light campfireLight;
        [SerializeField] private ParticleSystem healParticles;
        [SerializeField] private float flickerAmplitude = 0.22f;
        [SerializeField] private float flickerSpeed = 4.2f;
        [SerializeField] private float restLightBoost = 2.2f;
        [SerializeField] private float restBoostDuration = 2.0f;

        [Header("Persistence & Feedback")]
        [SerializeField] private string shrineId;
        [SerializeField] private string usedToast = "Ocak ateşi yaralarını sardı — Can Doldu & İlerleme Kaydedildi!";
        [SerializeField] private string usedToastEn = "The hearth mends your wounds — Health Full & Progress Saved!";

        private bool _used;
        private float _baseIntensity = 2.8f;
        private float _boostTimer;
        private float _noiseSeed;

        public bool IsUsed => _used;
        public string PersistenceId => !string.IsNullOrWhiteSpace(shrineId) ? shrineId : gameObject.name;

        public string InteractPrompt => LocalizationService.Pick(
            "[E] Ocak Başında Dinlen (Şifa & Kayıt)",
            "[E] Rest at Hearth (Full Heal & Save)");

        public bool CanInteract =>
            !_used && (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);

        private void Awake()
        {
            _noiseSeed = (transform.position.x * 0.73f + transform.position.z * 1.19f) % 100f;

            if (campfireLight == null)
            {
                campfireLight = GetComponentInChildren<Light>();
            }

            if (campfireLight != null)
            {
                _baseIntensity = campfireLight.intensity;
            }
        }

        private void Update()
        {
            if (campfireLight == null)
            {
                return;
            }

            float flicker = (Mathf.PerlinNoise(_noiseSeed, Time.time * flickerSpeed) - 0.5f) * 2f * flickerAmplitude;
            float boost = 0f;

            if (_boostTimer > 0f)
            {
                _boostTimer = Mathf.Max(0f, _boostTimer - Time.deltaTime);
                float normalized = restBoostDuration > 0.01f ? _boostTimer / restBoostDuration : 0f;
                boost = restLightBoost * Mathf.Sin(normalized * Mathf.PI);
            }

            campfireLight.intensity = Mathf.Max(0.4f, _baseIntensity + flicker + boost);
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract)
            {
                return;
            }

            HealthComponent health = interactor != null ? interactor.GetComponentInParent<HealthComponent>() : null;
            if (health == null && GameManager.Instance != null)
            {
                health = GameManager.Instance.PlayerHealth;
            }

            if (health != null)
            {
                health.Heal(health.MaxHealth);
            }

            _used = true;
            _boostTimer = restBoostDuration;

            if (healParticles != null)
            {
                healParticles.Play();
            }

            AudioManager.Instance?.PlayShrineBlessing();
            GameManager.Instance?.ShowToast(LocalizationService.Pick(usedToast, usedToastEn));

            Transform playerTf = interactor != null ? interactor.transform : GameManager.Instance?.PlayerTransform;
            Vector3 checkpointPos = playerTf != null ? playerTf.position : transform.position;
            float checkpointYaw = playerTf != null ? playerTf.eulerAngles.y : transform.eulerAngles.y;
            SaveManager.Instance?.RecordCampfireRestAndSave(PersistenceId, checkpointPos, checkpointYaw);
        }

        public void RestoreUsedSilent()
        {
            _used = true;
            _boostTimer = 0f;
        }
    }
}
