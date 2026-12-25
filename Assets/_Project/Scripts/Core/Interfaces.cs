using UnityEngine;

namespace IssizOrman.Core
{
    public interface IDamageable
    {
        bool TakeDamage(int amount, Vector3 hitDirection, GameObject source);
    }

    public interface ISlowable
    {
        void ApplySlow(float speedMultiplier, float duration);
    }

    public interface IInteractable
    {
        string InteractPrompt { get; }
        bool CanInteract { get; }
        void Interact(GameObject interactor);
    }
}
