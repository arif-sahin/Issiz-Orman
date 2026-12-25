using UnityEngine;

namespace IssizOrman.Core
{
    public class HitStopManager : MonoBehaviour
    {
        public static HitStopManager Instance { get; private set; }

        private float _remainingUnscaledDuration;
        private float _savedTimeScale = 1f;

        public bool IsHitStopping { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDisable()
        {
            if (IsHitStopping)
            {
                CancelHitStop();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (!IsHitStopping)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                IsHitStopping = false;
                _remainingUnscaledDuration = 0f;
                return;
            }

            _remainingUnscaledDuration -= Time.unscaledDeltaTime;
            if (_remainingUnscaledDuration <= 0f)
            {
                IsHitStopping = false;
                _remainingUnscaledDuration = 0f;
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            }
        }

        public void TriggerHitStop(float durationSeconds, float timeScale = 0.05f)
        {
            if (durationSeconds <= 0f)
            {
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
            {
                return;
            }

            if (!IsHitStopping && Time.timeScale <= 0.001f)
            {
                return;
            }

            if (!IsHitStopping)
            {
                _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
                IsHitStopping = true;
            }

            _remainingUnscaledDuration = Mathf.Max(_remainingUnscaledDuration, durationSeconds);
            Time.timeScale = Mathf.Clamp(timeScale, 0.005f, 1f);
        }

        public void CancelHitStop()
        {
            if (!IsHitStopping)
            {
                return;
            }

            IsHitStopping = false;
            _remainingUnscaledDuration = 0f;

            if (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing)
            {
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            }
        }
    }
}
