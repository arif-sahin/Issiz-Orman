using System;
using UnityEngine;
using IssizOrman.Core;

namespace IssizOrman.Player
{
    /// <summary>
    /// Detects the nearest available IInteractable around the player using Physics.OverlapSphereNonAlloc
    /// and invokes interaction on demand.
    /// </summary>
    public class PlayerInteractor : MonoBehaviour
    {
        [Header("Interaction Scan")]
        public float interactRange = 2.8f;
        public LayerMask interactableLayerMask = ~0;
        public float scanInterval = 0.08f;
        public Vector3 scanOffset = new Vector3(0f, 0.8f, 0f);

        public IInteractable CurrentTarget { get; private set; }
        public event Action<IInteractable> OnTargetChanged;

        private readonly Collider[] _overlapBuffer = new Collider[48];
        private float _scanTimer;

        private void Update()
        {
            if (Time.timeScale <= 0.001f || (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing))
            {
                SetTarget(null);
                return;
            }

            _scanTimer -= Time.deltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = Mathf.Max(0.02f, scanInterval);
                ScanForNearestInteractable();
            }
        }

        /// <summary>
        /// Interacts with the current nearest interactable if available.
        /// </summary>
        public void TryInteract()
        {
            if (GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            ScanForNearestInteractable();

            if (CurrentTarget != null && CurrentTarget.CanInteract)
            {
                CurrentTarget.Interact(gameObject);
                ScanForNearestInteractable();
            }
        }

        private void ScanForNearestInteractable()
        {
            Vector3 origin = transform.position + scanOffset;
            int hitCount = Physics.OverlapSphereNonAlloc(
                origin,
                interactRange,
                _overlapBuffer,
                interactableLayerMask,
                QueryTriggerInteraction.Collide
            );

            IInteractable nearest = null;
            float nearestSqrDist = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                    continue;

                IInteractable interactable = col.GetComponentInParent<IInteractable>();
                if (interactable == null || !interactable.CanInteract)
                    continue;

                Vector3 closest = (col is MeshCollider mc && !mc.convex)
                    ? col.bounds.ClosestPoint(origin)
                    : col.ClosestPoint(origin);
                Vector3 delta = closest - transform.position;
                delta.y = 0f;
                float sqrDist = delta.sqrMagnitude;

                if (sqrDist < nearestSqrDist)
                {
                    nearestSqrDist = sqrDist;
                    nearest = interactable;
                }
            }

            SetTarget(nearest);
        }

        private void SetTarget(IInteractable nextTarget)
        {
            if (ReferenceEquals(CurrentTarget, nextTarget))
                return;

            CurrentTarget = nextTarget;
            OnTargetChanged?.Invoke(CurrentTarget);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.25f, 0.9f, 0.95f, 0.55f);
            Gizmos.DrawWireSphere(transform.position + scanOffset, interactRange);
        }
    }
}
