using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace IssizOrman.Core
{
    /// <summary>
    /// Live 1-click / F2 toggle between crisp 3D Low-Poly and chunky 3D-Pixel rendering via URP renderScale + Point upscaling.
    /// Automatically restores original URP asset settings on exit so Editor assets are never left dirtied.
    /// </summary>
    public class PixelateToggle : MonoBehaviour
    {
        public static PixelateToggle Instance { get; private set; }

        [Header("Pixel Mode Settings")]
        public bool startInPixelMode = false;

        [Range(0.2f, 1f)]
        public float pixelRenderScale = 0.40f;

        [Tooltip("Allow pressing F2 during play to toggle 3D-Pixel mode.")]
        public bool enableF2Hotkey = true;

        public bool IsPixelMode { get; private set; }
        public event Action<bool> OnPixelModeChanged;

        private UniversalRenderPipelineAsset _urpAsset;
        private bool _hasSavedOriginals;
        private float _originalRenderScale = 1f;
        private UpscalingFilterSelection _originalUpscalingFilter = UpscalingFilterSelection.Auto;
        private int _originalMsaaSampleCount = 1;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            CacheActiveUrpAsset();
        }

        private void Start()
        {
            SetPixelMode(startInPixelMode);
        }

        private void Update()
        {
            if (!enableF2Hotkey)
                return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f2Key.wasPressedThisFrame)
            {
                TogglePixelMode();
            }
        }

        private void OnDisable()
        {
            RestoreOriginalSettings();
        }

        private void OnDestroy()
        {
            RestoreOriginalSettings();
            if (Instance == this)
                Instance = null;
        }

        private void OnApplicationQuit()
        {
            RestoreOriginalSettings();
        }

        public void TogglePixelMode()
        {
            SetPixelMode(!IsPixelMode);
        }

        public void SetPixelMode(bool enabled)
        {
            CacheActiveUrpAsset();
            IsPixelMode = enabled;

            if (_urpAsset != null)
            {
                if (enabled)
                {
                    _urpAsset.renderScale = Mathf.Clamp(pixelRenderScale, 0.2f, 1f);
                    _urpAsset.upscalingFilter = UpscalingFilterSelection.Point;
                    _urpAsset.msaaSampleCount = 1;
                }
                else if (_hasSavedOriginals)
                {
                    _urpAsset.renderScale = _originalRenderScale;
                    _urpAsset.upscalingFilter = _originalUpscalingFilter;
                    _urpAsset.msaaSampleCount = _originalMsaaSampleCount;
                }
            }

            OnPixelModeChanged?.Invoke(IsPixelMode);
        }

        private void CacheActiveUrpAsset()
        {
            UniversalRenderPipelineAsset activeAsset =
                QualitySettings.renderPipeline as UniversalRenderPipelineAsset ??
                GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;

            if (activeAsset == null)
                return;

            if (_urpAsset != activeAsset || !_hasSavedOriginals)
            {
                _urpAsset = activeAsset;
                _originalRenderScale = _urpAsset.renderScale;
                _originalUpscalingFilter = _urpAsset.upscalingFilter;
                _originalMsaaSampleCount = _urpAsset.msaaSampleCount;
                _hasSavedOriginals = true;
            }
        }

        private void RestoreOriginalSettings()
        {
            if (_urpAsset == null || !_hasSavedOriginals)
                return;

            _urpAsset.renderScale = _originalRenderScale;
            _urpAsset.upscalingFilter = _originalUpscalingFilter;
            _urpAsset.msaaSampleCount = _originalMsaaSampleCount;
        }
    }
}
