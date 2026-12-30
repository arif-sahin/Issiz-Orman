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
        [Tooltip("Layers considered camera occluders (defaults to Layer 9: Obstacle | Layer 13: MediumProp).")]
        public LayerMask occluderLayers = (1 << 9) | (1 << 13);

        [Tooltip("Ensures Layer 13 (MediumProp) is automatically included at runtime even on existing serialized scenes saved with only Obstacle.")]
        [SerializeField] private bool includeMediumPropLayer = true;

        [Tooltip("Also checks cached Renderer world bounds on occluderLayers so high tree canopies without leaf colliders still clear cleanly.")]
        public bool useCanopyBoundsFallback = true;

        [Tooltip("Minimum top height above target feet (Y) required for bounds-only occluders to be hidden (spares low ruins, walls, and stone pillars).")]
        public float minBoundsHeightAboveTarget = 4.2f;

        [Tooltip("Hard floor height above target feet (Y) for any occluder (colliders & bounds) so ruins, walls, pillars, logs, rocks, and barricades never vanish.")]
        public float minOccluderTopHeightAboveTarget = 4.2f;

        [Tooltip("When true, only tall trees/canopies can be hidden; stone ruins, pillars, walls, totems, rocks, and altars stay permanently solid.")]
        public bool onlyHideTreesAndTallCanopies = true;

        [Tooltip("Brief grace period before restoring a cleared renderer to prevent edge-of-canopy flickering.")]
        public float restoreDelay = 0.10f;

        private const float MaxCompactPropPlanarExtent = 14f;
        private const float MaxUnlayeredParentPlanarExtent = 5.0f;
        private const float MaxSiblingCenterSpreadXZ = 2.2f;
        private const int MaxSiblingRenderersPerProp = 12;
        private const int MaxUnlayeredSiblingRenderers = 4;

        private static readonly int OcclusionFadeId = Shader.PropertyToID("_OcclusionFade");

        [Header("Dither Fade (Solid Trunk + Ghost Canopy)")]
        [Tooltip("Fade-in speed (1/sec) for trees using StylizedTreeOcclusionDither shader.")]
        public float ditherFadeInSpeed = 9.0f;

        [Tooltip("Fade-out recovery speed (1/sec) when a tree clears the camera sightline.")]
        public float ditherFadeOutSpeed = 5.5f;

        private struct HiddenRendererState
        {
            public bool OriginalEnabled;
            public bool UsesDitherShader;
            public float CurrentFade;
            public float LastHitTime;
        }

        private struct CachedOccluder
        {
            public Transform GroupRoot;
            public Renderer[] Renderers;
            public Bounds WorldBounds;
        }

        private readonly Dictionary<Renderer, HiddenRendererState> _hiddenRenderers = new Dictionary<Renderer, HiddenRendererState>(64);
        private readonly Dictionary<Renderer, Renderer[]> _siblingGroupCache = new Dictionary<Renderer, Renderer[]>(256);
        private readonly HashSet<Renderer> _hitThisFrame = new HashSet<Renderer>();
        private readonly List<Renderer> _activeKeys = new List<Renderer>(64);
        private readonly List<Renderer> _toRestore = new List<Renderer>(32);
        private readonly List<CachedOccluder> _cachedOccluders = new List<CachedOccluder>(256);
        private MaterialPropertyBlock _mpb;

        private readonly RaycastHit[] _sphereCastBuffer = new RaycastHit[48];
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private readonly List<Renderer> _tempRendererList = new List<Renderer>(16);
        private readonly List<Renderer> _tempSiblingList = new List<Renderer>(24);
        private readonly List<Renderer> _tempProbeList = new List<Renderer>(32);

        private CameraFollow3D _cameraFollow;

        /// <summary>Number of renderers currently hidden by this fader.</summary>
        public int HiddenRendererCount => _hiddenRenderers.Count;

        /// <summary>Number of static occluder groups cached for canopy-bounds fallback checks.</summary>
        public int CachedOccluderCount => _cachedOccluders.Count;

        private void Awake()
        {
            _cameraFollow = GetComponent<CameraFollow3D>();
            EnsureConfiguredLayers();
        }

        private void Start()
        {
            EnsureConfiguredLayers();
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

        private void EnsureConfiguredLayers()
        {
            if (!includeMediumPropLayer)
                return;

            int mediumPropLayer = LayerMask.NameToLayer("MediumProp");
            if (mediumPropLayer >= 0)
            {
                occluderLayers = occluderLayers.value | (1 << mediumPropLayer);
            }
        }

        /// <summary>
        /// Refreshes the cached list of occluder groups (single trees/props and their LOD/sibling renderers)
        /// and their static world bounds on <see cref="occluderLayers"/> for canopy-bounds fallback checks.
        /// </summary>
        public void RefreshOccluderCache()
        {
            EnsureConfiguredLayers();

            if (_hiddenRenderers.Count > 0)
            {
                RestoreAllImmediate();
            }

            _cachedOccluders.Clear();
            _siblingGroupCache.Clear();
            Renderer[] allRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (!IsEligibleOccluderRenderer(r) || !r.enabled)
                    continue;

                if (_siblingGroupCache.ContainsKey(r))
                    continue;

                if (!IsTransformInMask(r.transform, occluderLayers))
                    continue;

                // Guardrail #13: Never hide destructible gameplay targets/barricades so combat targets stay readable.
                if (r.GetComponentInParent<IDamageable>() != null)
                    continue;

                if (!ResolveOccluderGroup(r, _tempSiblingList, out Transform groupRoot, out Bounds worldBounds))
                    continue;

                // Skip degenerate tiny meshes and giant flat terrain/ground planes.
                if (worldBounds.size.sqrMagnitude <= 0.0025f)
                    continue;
                if (worldBounds.size.x > 60f && worldBounds.size.z > 60f && worldBounds.size.y < 3f)
                    continue;

                // Never cache stone architecture (pillars, ruin walls, rocks, totems, altars) as disappearing occluders.
                if (onlyHideTreesAndTallCanopies && !IsTreeOrTallCanopy(groupRoot, worldBounds))
                    continue;

                Renderer[] groupRenderers = _tempSiblingList.ToArray();
                for (int j = 0; j < groupRenderers.Length; j++)
                {
                    Renderer sibling = groupRenderers[j];
                    if (sibling != null && !_siblingGroupCache.ContainsKey(sibling))
                    {
                        _siblingGroupCache[sibling] = groupRenderers;
                    }
                }

                _cachedOccluders.Add(new CachedOccluder
                {
                    GroupRoot = groupRoot,
                    Renderers = groupRenderers,
                    WorldBounds = worldBounds
                });
            }
        }

        /// <summary>
        /// Collects all sibling renderers belonging to the same compact occluder tree/prop root
        /// (via an enclosing <see cref="LODGroup"/> or compact immediate prefab root, never a scene group container)
        /// so hiding one LOD or mesh hides the whole occluding tree cleanly without partial trunk/canopy artifacts.
        /// </summary>
        public void CollectSiblingRenderers(Renderer sourceRenderer, List<Renderer> results)
        {
            if (results == null)
                return;

            results.Clear();
            if (!IsEligibleOccluderRenderer(sourceRenderer))
                return;

            if (_siblingGroupCache.TryGetValue(sourceRenderer, out Renderer[] cachedSiblings) && cachedSiblings != null)
            {
                for (int i = 0; i < cachedSiblings.Length; i++)
                {
                    Renderer s = cachedSiblings[i];
                    if (IsEligibleOccluderRenderer(s))
                    {
                        results.Add(s);
                    }
                }
                return;
            }

            ResolveOccluderGroup(sourceRenderer, results, out _, out _);
        }

        /// <summary>
        /// Restores every currently hidden renderer back to its original enabled state immediately.
        /// </summary>
        public void RestoreAllImmediate()
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            foreach (KeyValuePair<Renderer, HiddenRendererState> kvp in _hiddenRenderers)
            {
                if (kvp.Key != null)
                {
                    if (kvp.Value.UsesDitherShader)
                    {
                        kvp.Key.GetPropertyBlock(_mpb);
                        _mpb.SetFloat(OcclusionFadeId, 0f);
                        kvp.Key.SetPropertyBlock(_mpb);
                    }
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

            // 3. Optional cached WorldBounds sightline & near-camera lens check (catches collider-less tree canopies).
            // Uses cached WorldBounds instead of live Renderer.bounds because disabling a renderer collapses its live bounds to zero.
            if (useCanopyBoundsFallback && _cachedOccluders.Count > 0)
            {
                Ray sightRay = new Ray(camPos, dir);
                float minTopY = target.position.y + Mathf.Max(minBoundsHeightAboveTarget, minOccluderTopHeightAboveTarget, onlyHideTreesAndTallCanopies ? 4.2f : 0f);
                float nearSq = nearCameraClearRadius * nearCameraClearRadius;
                Vector3 boundsExpandExtents = new Vector3(castRadius * 0.70f, castRadius * 0.60f, castRadius * 0.70f);

                for (int i = 0; i < _cachedOccluders.Count; i++)
                {
                    CachedOccluder cached = _cachedOccluders[i];
                    if (cached.GroupRoot == null || !cached.GroupRoot.gameObject.activeInHierarchy || cached.Renderers == null)
                        continue;

                    Bounds b = cached.WorldBounds;
                    if (b.max.y < minTopY)
                        continue;

                    // Strictly require the occluder center to lie on the CAMERA side of Alp (never hide landmarks behind/north of Alp!).
                    float alongCamToTarget = Vector3.Dot(b.center - focusPos, dir);
                    if (alongCamToTarget > -0.35f)
                        continue;

                    // Immediately clear tall foreground canopies intruding near the camera lens.
                    bool isOccluding = b.SqrDistance(camPos) <= nearSq;
                    if (!isOccluding)
                    {
                        Bounds expanded = b;
                        expanded.extents += boundsExpandExtents;
                        isOccluding = expanded.IntersectRay(sightRay, out float hitDist) && hitDist >= 0f && hitDist <= castDist;
                    }

                    if (!isOccluding)
                        continue;

                    Renderer[] groupRenderers = cached.Renderers;
                    for (int j = 0; j < groupRenderers.Length; j++)
                    {
                        Renderer r = groupRenderers[j];
                        if (r == null || !r.gameObject.activeInHierarchy)
                            continue;

                        if (!r.enabled && !_hiddenRenderers.ContainsKey(r))
                            continue;

                        _hitThisFrame.Add(r);
                    }
                }
            }

            float now = Time.unscaledTime;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // Register newly occluded renderers (or refresh timestamp for ongoing occluders).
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

                    bool supportsDither = SupportsDitherFade(r);
                    if (supportsDither)
                    {
                        // Guardrail #19: opt out of GPU Resident Drawer before applying MaterialPropertyBlock
                        GpuResidentOptOut.Exclude(r);
                    }

                    _hiddenRenderers[r] = new HiddenRendererState
                    {
                        OriginalEnabled = r.enabled,
                        UsesDitherShader = supportsDither,
                        CurrentFade = supportsDither ? 0.01f : 1f,
                        LastHitTime = now
                    };

                    if (!supportsDither)
                    {
                        r.enabled = false;
                    }
                }
            }

            // Smoothly update dithered canopy fades (solid trunk + ghost canopy!) & restore cleared renderers.
            _activeKeys.Clear();
            foreach (Renderer k in _hiddenRenderers.Keys)
                _activeKeys.Add(k);

            _toRestore.Clear();
            for (int i = 0; i < _activeKeys.Count; i++)
            {
                Renderer r = _activeKeys[i];
                if (r == null)
                {
                    _toRestore.Add(r);
                    continue;
                }

                HiddenRendererState state = _hiddenRenderers[r];
                bool isHit = _hitThisFrame.Contains(r);

                if (state.UsesDitherShader)
                {
                    float targetFade = (isHit || (now - state.LastHitTime) < restoreDelay) ? 1f : 0f;
                    float speed = targetFade > state.CurrentFade ? ditherFadeInSpeed : ditherFadeOutSpeed;
                    state.CurrentFade = Mathf.MoveTowards(state.CurrentFade, targetFade, speed * dt);
                    _hiddenRenderers[r] = state;

                    r.GetPropertyBlock(_mpb);
                    _mpb.SetFloat(OcclusionFadeId, state.CurrentFade);
                    r.SetPropertyBlock(_mpb);

                    if (!isHit && state.CurrentFade <= 0.001f)
                    {
                        _mpb.SetFloat(OcclusionFadeId, 0f);
                        r.SetPropertyBlock(_mpb);
                        _toRestore.Add(r);
                    }
                }
                else
                {
                    if (!isHit && (now - state.LastHitTime) >= restoreDelay)
                    {
                        r.enabled = state.OriginalEnabled;
                        _toRestore.Add(r);
                    }
                }
            }

            for (int i = 0; i < _toRestore.Count; i++)
            {
                _hiddenRenderers.Remove(_toRestore[i]);
            }
        }

        private static bool SupportsDitherFade(Renderer r)
        {
            if (r == null) return false;
            Material mat = r.sharedMaterial;
            return mat != null && mat.HasProperty(OcclusionFadeId);
        }

        private void CollectColliderRenderers(Collider col)
        {
            if (col == null)
                return;

            if (target != null && col.transform.IsChildOf(target))
                return;

            // Never hide low ground obstacles, stone ruins, pillars, walls, or boulders that don't tower over the hero.
            float effectiveMinHeight = Mathf.Max(minBoundsHeightAboveTarget, minOccluderTopHeightAboveTarget, onlyHideTreesAndTallCanopies ? 4.2f : 0f);
            float minTopY = target != null ? target.position.y + effectiveMinHeight : effectiveMinHeight;
            if (col.bounds.max.y < minTopY)
                return;

            if (onlyHideTreesAndTallCanopies && !IsTreeOrTallCanopy(col.transform, col.bounds))
                return;

            // Never hide anything sitting behind/north of Alp relative to the camera!
            if (target != null)
            {
                Vector3 focusPos = target.position + targetOffset;
                Vector3 camToFocusDir = (focusPos - transform.position).normalized;
                if (Vector3.Dot(col.bounds.center - focusPos, camToFocusDir) > -0.35f)
                    return;
            }

            // Never hide destructible gameplay barricades so combat targets stay readable.
            if (col.GetComponentInParent<IDamageable>() != null)
                return;

            _tempRendererList.Clear();
            col.GetComponentsInChildren(false, _tempRendererList);

            // If the hit collider is a trunk collider child without renderers directly under it,
            // check its enclosing LODGroup or compact immediate prop parent (never a scene group container).
            if (_tempRendererList.Count == 0)
            {
                LODGroup lodGroup = col.GetComponentInParent<LODGroup>();
                if (lodGroup != null && TryCollectCompactRootRenderers(lodGroup.transform, requireOccluderLayer: false, MaxCompactPropPlanarExtent, MaxSiblingRenderersPerProp, _tempRendererList, out _, enforceCoLocatedSpread: true))
                {
                    // Collected directly from enclosing compact LODGroup root.
                }
                else if (col.transform.parent != null && IsLayerInMask(col.transform.parent.gameObject.layer, occluderLayers))
                {
                    TryCollectCompactRootRenderers(
                        col.transform.parent,
                        requireOccluderLayer: false,
                        MaxUnlayeredParentPlanarExtent,
                        MaxUnlayeredSiblingRenderers,
                        _tempRendererList,
                        out _,
                        enforceCoLocatedSpread: true);
                }
            }

            for (int i = 0; i < _tempRendererList.Count; i++)
            {
                Renderer r = _tempRendererList[i];
                if (IsEligibleOccluderRenderer(r))
                {
                    AddRendererAndSiblingsToHitSet(r);
                }
            }
        }

        private void AddRendererAndSiblingsToHitSet(Renderer r)
        {
            if (r == null)
                return;

            if (_siblingGroupCache.TryGetValue(r, out Renderer[] cachedSiblings) && cachedSiblings != null)
            {
                for (int i = 0; i < cachedSiblings.Length; i++)
                {
                    Renderer sibling = cachedSiblings[i];
                    if (sibling == null || !sibling.gameObject.activeInHierarchy)
                        continue;

                    if (!sibling.enabled && !_hiddenRenderers.ContainsKey(sibling))
                        continue;

                    _hitThisFrame.Add(sibling);
                }
                return;
            }

            CollectSiblingRenderers(r, _tempSiblingList);
            if (_tempSiblingList.Count == 0)
            {
                _hitThisFrame.Add(r);
                return;
            }

            for (int i = 0; i < _tempSiblingList.Count; i++)
            {
                Renderer sibling = _tempSiblingList[i];
                if (sibling == null || !sibling.gameObject.activeInHierarchy)
                    continue;

                if (!sibling.enabled && !_hiddenRenderers.ContainsKey(sibling))
                    continue;

                _hitThisFrame.Add(sibling);
            }
        }

        private bool ResolveOccluderGroup(Renderer sourceRenderer, List<Renderer> results, out Transform groupRoot, out Bounds combinedBounds)
        {
            results.Clear();
            groupRoot = null;
            combinedBounds = default;

            if (!IsEligibleOccluderRenderer(sourceRenderer))
                return false;

            // 1. Prefer an enclosing LODGroup ONLY when its child renderers are co-located (a single tree/monument,
            //    NEVER a multi-prop folder like RoadsideRuins with a container LODGroup!).
            LODGroup lodGroup = sourceRenderer.GetComponentInParent<LODGroup>();
            if (lodGroup != null && TryCollectCompactRootRenderers(
                    lodGroup.transform,
                    requireOccluderLayer: false,
                    MaxCompactPropPlanarExtent,
                    MaxSiblingRenderersPerProp,
                    results,
                    out combinedBounds,
                    enforceCoLocatedSpread: true))
            {
                groupRoot = lodGroup.transform;
                return true;
            }

            // 2. Otherwise ONLY group an immediate parent if it is a single co-located multi-mesh prop
            //    (e.g., trunk + canopy sharing one pivot), NEVER a multi-prop scene folder like RoadsideRuins!
            Transform parent = sourceRenderer.transform.parent;
            if (parent != null && parent.GetComponentInChildren<LODGroup>() == null)
            {
                bool parentOnOccluderLayer = IsLayerInMask(parent.gameObject.layer, occluderLayers);
                if (parentOnOccluderLayer || parent.parent != null)
                {
                    if (TryCollectCompactRootRenderers(
                            parent,
                            requireOccluderLayer: !parentOnOccluderLayer,
                            MaxUnlayeredParentPlanarExtent,
                            MaxUnlayeredSiblingRenderers,
                            results,
                            out combinedBounds,
                            enforceCoLocatedSpread: true))
                    {
                        groupRoot = parent;
                        return true;
                    }
                }
            }

            // 3. Standalone occluder renderer.
            results.Clear();
            results.Add(sourceRenderer);
            groupRoot = sourceRenderer.transform;
            combinedBounds = sourceRenderer.enabled
                ? sourceRenderer.bounds
                : new Bounds(sourceRenderer.transform.position, Vector3.zero);
            return true;
        }

        private bool TryCollectCompactRootRenderers(
            Transform candidateRoot,
            bool requireOccluderLayer,
            float maxPlanarExtent,
            int maxRendererCount,
            List<Renderer> results,
            out Bounds combinedBounds,
            bool enforceCoLocatedSpread = false)
        {
            results.Clear();
            combinedBounds = default;

            if (candidateRoot == null)
                return false;

            if (target != null && (candidateRoot.IsChildOf(target) || target.IsChildOf(candidateRoot)))
                return false;

            // Never group across destructible targets, terrain, interactables, or lit shrines/campfires.
            if (candidateRoot.GetComponentInParent<IDamageable>() != null || candidateRoot.GetComponentInChildren<IDamageable>() != null)
                return false;
            if (candidateRoot.GetComponentInChildren<Terrain>() != null)
                return false;
            if (candidateRoot.GetComponent<LODGroup>() == null)
            {
                if (candidateRoot.GetComponentInChildren<IInteractable>() != null || candidateRoot.GetComponentInChildren<Light>() != null)
                    return false;
            }

            _tempProbeList.Clear();
            candidateRoot.GetComponentsInChildren(false, _tempProbeList);
            if (_tempProbeList.Count == 0 || _tempProbeList.Count > maxRendererCount)
                return false;

            bool hasBounds = false;
            Vector2 firstCenterXZ = Vector2.zero;
            float maxSpreadSq = MaxSiblingCenterSpreadXZ * MaxSiblingCenterSpreadXZ;
            for (int i = 0; i < _tempProbeList.Count; i++)
            {
                Renderer r = _tempProbeList[i];
                if (!IsEligibleOccluderRenderer(r))
                    continue;

                if (requireOccluderLayer && !IsTransformInMask(r.transform, occluderLayers))
                {
                    results.Clear();
                    return false;
                }

                Vector3 centerPos = (r.enabled && r.bounds.size.sqrMagnitude > 0.0001f)
                    ? r.bounds.center
                    : r.transform.position;

                if (enforceCoLocatedSpread)
                {
                    Vector2 cXZ = new Vector2(centerPos.x, centerPos.z);
                    if (!hasBounds)
                    {
                        firstCenterXZ = cXZ;
                    }
                    else if ((cXZ - firstCenterXZ).sqrMagnitude > maxSpreadSq)
                    {
                        // Children are separate world props spread apart (e.g. RoadsideRuins) — never group them!
                        results.Clear();
                        return false;
                    }
                }

                results.Add(r);

                // Guardrail #8: Disabled renderers collapse live bounds to (0,0,0); use transform position fallback if disabled.
                if (r.enabled && r.bounds.size.sqrMagnitude > 0.0001f)
                {
                    if (!hasBounds)
                    {
                        combinedBounds = r.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combinedBounds.Encapsulate(r.bounds);
                    }
                }
                else
                {
                    if (!hasBounds)
                    {
                        combinedBounds = new Bounds(r.transform.position, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combinedBounds.Encapsulate(r.transform.position);
                    }
                }
            }

            if (results.Count == 0 || !hasBounds)
                return false;

            float maxPlanar = Mathf.Max(combinedBounds.size.x, combinedBounds.size.z);
            if (maxPlanar >= maxPlanarExtent)
            {
                results.Clear();
                return false;
            }

            return true;
        }

        private static bool IsTreeOrTallCanopy(Transform tf, Bounds worldBounds)
        {
            Transform cur = tf;
            int depth = 0;
            bool matchedTree = false;
            while (cur != null && depth < 4)
            {
                string n = cur.name;
                if (ContainsIgnoreCase(n, "pillar") || ContainsIgnoreCase(n, "ruin") ||
                    ContainsIgnoreCase(n, "wall") || ContainsIgnoreCase(n, "totem") ||
                    ContainsIgnoreCase(n, "altar") || ContainsIgnoreCase(n, "rock") ||
                    ContainsIgnoreCase(n, "boulder") || ContainsIgnoreCase(n, "cairn") ||
                    ContainsIgnoreCase(n, "monolith") || ContainsIgnoreCase(n, "shrine") ||
                    ContainsIgnoreCase(n, "gate") || ContainsIgnoreCase(n, "arch") ||
                    ContainsIgnoreCase(n, "barricade") || ContainsIgnoreCase(n, "statue"))
                {
                    return false;
                }

                if (ContainsIgnoreCase(n, "pine") || ContainsIgnoreCase(n, "tree") ||
                    ContainsIgnoreCase(n, "oak") || ContainsIgnoreCase(n, "spruce") ||
                    ContainsIgnoreCase(n, "birch") || ContainsIgnoreCase(n, "canopy") ||
                    ContainsIgnoreCase(n, "woodland"))
                {
                    matchedTree = true;
                }

                cur = cur.parent;
                depth++;
            }

            return matchedTree && worldBounds.size.y >= 3.2f;
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return !string.IsNullOrEmpty(haystack) &&
                   haystack.IndexOf(needle, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool IsEligibleOccluderRenderer(Renderer r)
        {
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                return false;

            if (target != null && r.transform.IsChildOf(target))
                return false;

            return true;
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
            for (int depth = 0; depth < 6 && current != null; depth++)
            {
                if (IsLayerInMask(current.gameObject.layer, mask))
                    return true;
                current = current.parent;
            }
            return false;
        }
    }
}
