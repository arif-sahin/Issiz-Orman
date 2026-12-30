using UnityEngine;
using UnityEngine.Rendering;

namespace IssizOrman.Core
{
    /// <summary>
    /// Studio-grade per-layer distance culling (STUDIO_RPG_DEVELOPMENT_KNOWHOW §3.2).
    /// Eliminates small details, traps, enemies, and medium props cleanly inside exponential fog
    /// while keeping terrain and monumental horizon silhouettes visible out to FarClipPlane.
    /// Uses planar per-layer distances on URP (keeping Unity 6.3 zero-warning) and enables
    /// spherical distance culling automatically when running on the Built-in Render Pipeline.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class CameraLayerCulling : MonoBehaviour
    {
        [Header("Per-Layer Cull Distances (0 = Camera FarClipPlane)")]
        [SerializeField] private float smallDetailDistance = 55f;
        [SerializeField] private float trapDistance = 68f;
        [SerializeField] private float enemyDistance = 90f;
        [SerializeField] private float interactableDistance = 100f;
        [SerializeField] private float mediumPropDistance = 120f;

        [Header("Fog Horizon Continuity")]
        [SerializeField] private bool syncSolidBackgroundWithFog = true;

        private Camera _camera;
        private readonly float[] _cullDistances = new float[32];

        private void Awake()
        {
            ApplyCullingSettings();
        }

        private void OnEnable()
        {
            ApplyCullingSettings();
        }

        public void ApplyCullingSettings()
        {
            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }

            if (_camera == null)
            {
                return;
            }

            float maxAllowed = Mathf.Max(30f, _camera.farClipPlane - 2f);
            for (int i = 0; i < 32; i++)
            {
                _cullDistances[i] = 0f;
            }

            AssignLayerDistance("SmallDetail", smallDetailDistance, maxAllowed);
            AssignLayerDistance("Trap", trapDistance, maxAllowed);
            AssignLayerDistance("Enemy", enemyDistance, maxAllowed);
            AssignLayerDistance("Interactable", interactableDistance, maxAllowed);
            AssignLayerDistance("MediumProp", mediumPropDistance, maxAllowed);

            _camera.layerCullDistances = _cullDistances;
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                _camera.layerCullSpherical = true;
            }

            if (syncSolidBackgroundWithFog &&
                RenderSettings.fog &&
                _camera.clearFlags == CameraClearFlags.SolidColor)
            {
                _camera.backgroundColor = RenderSettings.fogColor;
            }
        }

        private void AssignLayerDistance(string layerName, float requestedDistance, float maxAllowed)
        {
            if (requestedDistance <= 0.01f)
            {
                return;
            }

            int layerIndex = LayerMask.NameToLayer(layerName);
            if (layerIndex >= 0 && layerIndex < 32)
            {
                _cullDistances[layerIndex] = Mathf.Min(requestedDistance, maxAllowed);
            }
        }
    }
}
