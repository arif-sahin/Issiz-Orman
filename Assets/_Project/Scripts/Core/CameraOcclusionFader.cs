using System.Collections.Generic;
using UnityEngine;

namespace IssizOrman.Core
{
    /// <summary>
    /// Prevents trees, canopies, and ruin walls from blocking the 3/4 isometric camera's view of the player.
    /// Casts a SphereCast + near-camera OverlapSphere along the camera-to-player sightline (plus an optional
    /// cached world-bounds canopy fallback for trees whose leaves have no collider) and disables occluding
    /// renderers via <see cref="Renderer.enabled"/> so they vanish cleanly with zero ghost shadows and zero
    /// shader overhead. Static world bounds are cached in <see cref="RefreshOccluderCache"/> so disabling a
    /// renderer (whose live <see cref="Renderer.bounds"/> shrinks to zero) never triggers a hide/show flicker
    /// loop. Restores each renderer's original enabled state as soon as clear or on disable/destroy.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class CameraOcclusionFader : MonoBehaviour
    {
        [Header("Target & Sightline")]
        public Transform target;
        public Vector3 targetOffset = new Vector3(0f, 1.1f, 0f);
        public float castRadius = 0.9f;
        public float nearCameraClearRadius = 1.8f;

        [Tooltip("Stops occlusion checks slightly in front of the player so props behind Alp are not hidden.")]
        public float playerStopPadding = 0.85f;

        [Header("Occluder Filtering")]
        [Tooltip("Layers considered camera occluders (defaults to Layer 9: Obstacle).")]
        public LayerMask occluderLayers = 1 << 9;

        [Tooltip("Also checks cached Renderer world bounds on occluderLayers so high tree canopies without leaf colliders still clear cleanly.")]
        public bool useCanopyBoundsFallback = true;

        [Tooltip("Minimum top height above target feet (Y) required for bounds-only occluders to be hidden.")]
        public float minBoundsHeightAboveTarget = 2.0f;

        [Tooltip("Hard floor height above target feet (Y) for any occluder (colliders & bounds) so fallen logs, low boulders, and barricades never vanish.")]
        public float minOccluderTopHeightAboveTarget = 2.0f;

        [Tooltip("Brief grace period before restoring a cleared renderer to prevent edge-of-canopy flickering.")]
        public float restoreDelay = 0.10f;

        private struct HiddenRendererState
        {
            public bool OriginalEnabled;
            public float LastHitTime;
        }

        private struct CachedOccluder
        {
            public Renderer Renderer;
            public Bounds WorldBounds;
        }

        private readonly Dictionary<Renderer, HiddenRendererState> _hiddenRenderers = new Dictionary<Renderer, HiddenRendererState>(64);
        private readonly HashSet<Renderer> _hitThisFrame = new HashSet<Renderer>();
        private readonly List<Renderer> _toRestore = new List<Renderer>(32);
        private readonly List<CachedOccluder> _cachedOccluders = new List<CachedOccluder>(256);

        private readonly RaycastHit[] _sphereCastBuffer = new RaycastHit[48];
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private readonly List<Renderer> _tempRendererList = new List<Renderer>(16);

        private CameraFollow3D _cameraFollow;

        /// <summary>Number of renderers currently hidden by this fader.</summary>
        public int HiddenRendererCount => _hiddenRenderers.Count;

        /// <summary>Number of static occluder renderers cached for canopy-bounds fallback checks.</summary>
        public int CachedOccluderCount => _cachedOccluders.Count;

        private void Awake()
        {
            _cameraFollow = GetComponent<CameraFollow3D>();
        }

        private void Start()
        {
            TryResolveTarget();
            if (useCanopyBoundsFallback)
            {
                RefreshOccluderCache();
            }
        }

        private void OnDisable()
        {
            RestoreAllImmediate();
        }

        private void OnDestroy()
        {
            RestoreAllImmediate();
        }

        /// <summary>
        /// Refreshes the cached list of occluder Renderers and their static world bounds on occluderLayers
        /// for canopy-bounds fallback checks.
        /// </summary>
        public void RefreshOccluderCache()
        {
            if (_hiddenRenderers.Count > 0)
            {
                RestoreAllImmediate();
            }

            _cachedOccluders.Clear();
            Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                    continue;

                if (target != null && r.transform.IsChildOf(target))
                    continue;

                if (IsTransformInMask(r.transform, occluderLayers))
                {
                    Bounds worldBounds = r.bounds;
                    if (worldBounds.size.sqrMagnitude <= 0.0001f)
                        continue;

                    _cachedOccluders.Add(new CachedOccluder
                    {
                        Renderer = r,
                        WorldBounds = worldBounds
                    });
                }
            }
        }

        /// <summary>
        /// Restores every currently hidden renderer back to its original enabled state immediately.
        /// </summary>
        public void RestoreAllImmediate()
        {
            foreach (KeyValuePair<Renderer, HiddenRendererState> kvp in _hiddenRenderers)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.enabled = kvp.Value.OriginalEnabled;
                }
            }
            _hiddenRenderers.Clear();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                TryResolveTarget();
                if (target == null)
                    return;
            }

            Vector3 camPos = transform.position;
            Vector3 focusPos = target.position + targetOffset;
            Vector3 toFocus = focusPos - camPos;
            float fullDist = toFocus.magnitude;
            if (fullDist <= 0.25f)
                return;

            Vector3 dir = toFocus / fullDist;
            float castDist = Mathf.Max(0.1f, fullDist - playerStopPadding);

            _hitThisFrame.Clear();

            // 1. Physics SphereCast along camera -> player sightline.
            int castHits = Physics.SphereCastNonAlloc(
                camPos,
                castRadius,
                dir,
                _sphereCastBuffer,
                castDist,
                occluderLayers,
                QueryTriggerInteraction.Collide
            );

            for (int i = 0; i < castHits; i++)
            {
                CollectColliderRenderers(_sphereCastBuffer[i].collider);
            }

            // 2. OverlapSphere right around the camera lens (catches canopies enclosing the near plane).
            int overlapHits = Physics.OverlapSphereNonAlloc(
                camPos,
                nearCameraClearRadius,
                _overlapBuffer,
                occluderLayers,
                QueryTriggerInteraction.Collide
            );

            for (int i = 0; i < overlapHits; i++)
            {
                CollectColliderRenderers(_overlapBuffer[i]);
            }

            // 3. Optional cached WorldBounds sightline check (catches wide tree canopies whose leaves have no collider).
            // Uses cached WorldBounds instead of live Renderer.bounds because disabling a renderer collapses its live bounds to zero.
            if (useCanopyBoundsFallback && _cachedOccluders.Count > 0)
            {
                Ray sightRay = new Ray(camPos, dir);
                float minTopY = target.position.y + Mathf.Max(minBoundsHeightAboveTarget, minOccluderTopHeightAboveTarget);
                float expandAmount = castRadius * 1.15f;

                for (int i = 0; i < _cachedOccluders.Count; i++)
                {
                    CachedOccluder cached = _cachedOccluders[i];
                    Renderer r = cached.Renderer;
                    if (r == null || !r.gameObject.activeInHierarchy)
                        continue;

                    if (!r.enabled && !_hiddenRenderers.ContainsKey(r))
                        continue;

                    Bounds b = cached.WorldBounds;
                    if (b.max.y < minTopY)
                        continue;

                    if (r.GetComponentInParent<IDamageable>() != null)
                        continue;

                    b.Expand(expandAmount);
                    if (b.IntersectRay(sightRay, out float hitDist) && hitDist >= 0f && hitDist <= castDist)
                    {
                        _hitThisFrame.Add(r);
                    }
                }
            }

            float now = Time.unscaledTime;

            // Hide newly occluded renderers (or refresh timestamp for ongoing occluders).
            foreach (Renderer r in _hitThisFrame)
            {
                if (r == null)
                    continue;

                if (_hiddenRenderers.TryGetValue(r, out HiddenRendererState state))
                {
                    state.LastHitTime = now;
                    _hiddenRenderers[r] = state;
                }
                else
                {
                    if (!r.enabled)
                        continue;

                    _hiddenRenderers[r] = new HiddenRendererState
                    {
                        OriginalEnabled = r.enabled,
                        LastHitTime = now
                    };
                    r.enabled = false;
                }
            }

            // Restore renderers that have cleared the sightline past restoreDelay.
            _toRestore.Clear();
            foreach (KeyValuePair<Renderer, HiddenRendererState> kvp in _hiddenRenderers)
            {
                Renderer r = kvp.Key;
                if (r == null)
                {
                    _toRestore.Add(r);
                    continue;
                }

                if (!_hitThisFrame.Contains(r) && (now - kvp.Value.LastHitTime) >= restoreDelay)
                {
                    r.enabled = kvp.Value.OriginalEnabled;
                    _toRestore.Add(r);
                }
            }

            for (int i = 0; i < _toRestore.Count; i++)
            {
                _hiddenRenderers.Remove(_toRestore[i]);
            }
        }

        private void CollectColliderRenderers(Collider col)
        {
            if (col == null)
                return;

            if (target != null && col.transform.IsChildOf(target))
                return;

            // Never hide low ground obstacles (fallen logs, low rocks, barricades) that don't tower over the hero.
            float effectiveMinHeight = Mathf.Max(minBoundsHeightAboveTarget, minOccluderTopHeightAboveTarget);
            float minTopY = target != null ? target.position.y + effectiveMinHeight : effectiveMinHeight;
            if (col.bounds.max.y < minTopY)
                return;

            // Never hide destructible gameplay barricades so combat targets stay readable.
            if (col.GetComponentInParent<IDamageable>() != null)
                return;

            _tempRendererList.Clear();
            col.GetComponentsInChildren(false, _tempRendererList);

            // If the hit collider is a trunk collider child without renderers directly under it,
            // check its immediate prop parent (when on occluderLayers and small enough to be a single tree/prop).
            if (_tempRendererList.Count == 0 && col.transform.parent != null)
            {
                Transform parent = col.transform.parent;
                if (IsLayerInMask(parent.gameObject.layer, occluderLayers))
                {
                    parent.GetComponentsInChildren(false, _tempRendererList);
                    if (_tempRendererList.Count > 16)
                    {
                        // Guard against accidentally hiding a large environment container.
                        _tempRendererList.Clear();
                    }
                }
            }

            for (int i = 0; i < _tempRendererList.Count; i++)
            {
                Renderer r = _tempRendererList[i];
                if (r != null && !(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer))
                {
                    _hitThisFrame.Add(r);
                }
            }
        }

        private void TryResolveTarget()
        {
            if (target != null)
                return;

            if (_cameraFollow != null && _cameraFollow.target != null)
            {
                target = _cameraFollow.target;
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.PlayerTransform != null)
            {
                target = GameManager.Instance.PlayerTransform;
                return;
            }

            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
                target = playerObj.transform;
        }

        private static bool IsLayerInMask(int layer, LayerMask mask)
        {
            return (mask.value & (1 << layer)) != 0;
        }

        private static bool IsTransformInMask(Transform tr, LayerMask mask)
        {
            Transform current = tr;
            for (int depth = 0; depth < 3 && current != null; depth++)
            {
                if (IsLayerInMask(current.gameObject.layer, mask))
                    return true;
                current = current.parent;
            }
            return false;
        }
    }
}
