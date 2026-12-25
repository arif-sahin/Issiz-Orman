using System;
using UnityEngine;

namespace IssizOrman.Core
{
    public class HealthComponent : MonoBehaviour, IDamageable
    {
        [SerializeField] private int maxHealth = 100;
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.35f, 0.35f, 1f);
        [SerializeField] private float hitFlashDuration = 0.14f;

        private bool _initialized;

        public int MaxHealth => maxHealth;
        public int CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0;
        public bool IsInvulnerable { get; set; }
        public float DamageReduction { get; set; }
        public float NormalizedHealth => maxHealth > 0 ? (float)CurrentHealth / maxHealth : 0f;
        public Color HitFlashColor => hitFlashColor;
        public float HitFlashDuration => hitFlashDuration;

        public event Action<int, int> OnHealthChanged;
        public event Action<int, Vector3, GameObject> OnDamaged;
        public event Action OnDied;

        private void Awake()
        {
            if (!_initialized)
            {
                maxHealth = Mathf.Max(1, maxHealth);
                CurrentHealth = maxHealth;
                _initialized = true;
            }
        }

        public void ResetHealth(int newMaxHealth)
        {
            maxHealth = Mathf.Max(1, newMaxHealth);
            CurrentHealth = maxHealth;
            IsInvulnerable = false;
            _initialized = true;
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void RestoreHealth(int currentHealth, int newMaxHealth)
        {
            maxHealth = Mathf.Max(1, newMaxHealth);
            CurrentHealth = Mathf.Clamp(currentHealth, 1, maxHealth);
            IsInvulnerable = false;
            _initialized = true;
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void Heal(int amount)
        {
            if (amount <= 0 || IsDead)
            {
                return;
            }

            int previous = CurrentHealth;
            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
            if (CurrentHealth != previous)
            {
                OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
            }
        }

        public bool TakeDamage(int amount, Vector3 hitDirection, GameObject source)
        {
            if (!_initialized)
            {
                maxHealth = Mathf.Max(1, maxHealth);
                CurrentHealth = maxHealth;
                _initialized = true;
            }

            if (amount <= 0 || IsDead || IsInvulnerable)
            {
                return false;
            }

            int mitigated = DamageReduction > 0.001f
                ? Mathf.Max(1, Mathf.RoundToInt(amount * (1f - Mathf.Clamp(DamageReduction, 0f, 0.75f))))
                : amount;

            CurrentHealth = Mathf.Max(0, CurrentHealth - mitigated);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
            OnDamaged?.Invoke(mitigated, hitDirection, source);

            if (CurrentHealth <= 0)
            {
                OnDied?.Invoke();
            }

            return true;
        }
    }
}
