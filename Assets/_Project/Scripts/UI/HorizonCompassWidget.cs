using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using IssizOrman.AI;
using IssizOrman.Core;
using IssizOrman.Data;
using IssizOrman.World;

namespace IssizOrman.UI
{
    /// <summary>
    /// Valheim / Skyrim-inspired minimal dark-fantasy horizon compass bar (top-center HUD).
    /// Displays localized cardinal bearings (K/D/G/B in TR, N/E/S/W in EN) and dynamically
    /// plots nearby world POIs (inscriptions, hearths, shrines, relics, boss, threshold gate).
    /// Zero Update allocations after discovery refresh.
    /// </summary>
    public class HorizonCompassWidget : MonoBehaviour
    {
        private struct PoiEntry
        {
            public Transform Target;
            public RectTransform MarkerRect;
            public Image MarkerImage;
            public Color BaseColor;
            public float MaxTrackDistance;
            public MonoBehaviour SourceBehaviour;
        }

        [Header("Compass Metrics")]
        public float barWidth = 480f;
        public float fieldOfViewDegrees = 170f;
        public float poiRefreshInterval = 1.5f;

        [Header("Styling")]
        public TMP_FontAsset labelFont;
        public Sprite solidSprite;
        public Sprite diamondSprite;
        public Sprite runestoneIcon;

        private RectTransform _trackRoot;
        private readonly TMP_Text[] _cardinalLabels = new TMP_Text[8];
        private readonly float[] _cardinalAngles = { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f };
        private readonly List<PoiEntry> _poiEntries = new List<PoiEntry>(16);

        private Transform _playerTransform;
        private Camera _mainCam;
        private float _poiRefreshTimer;
        private bool _initialized;

        public void Initialize(RectTransform trackRoot, TMP_FontAsset font, Sprite solid, Sprite runestone)
        {
            _trackRoot = trackRoot;
            labelFont = font;
            solidSprite = solid;
            runestoneIcon = runestone;
            _mainCam = Camera.main;

            BuildCardinalTicks();
            RefreshLocalizedCardinals();
            RefreshScenePois();
            _initialized = true;
        }

        private void Start()
        {
            if (_mainCam == null)
                _mainCam = Camera.main;
        }

        private void OnEnable()
        {
            LocalizationService.OnLanguageChanged += HandleLanguageChanged;
        }

        private void OnDisable()
        {
            LocalizationService.OnLanguageChanged -= HandleLanguageChanged;
        }

        private void HandleLanguageChanged(GameLanguage _)
        {
            RefreshLocalizedCardinals();
        }

        private void Update()
        {
            if (!_initialized || _trackRoot == null)
                return;

            if (_playerTransform == null)
            {
                if (GameManager.Instance != null && GameManager.Instance.PlayerTransform != null)
                    _playerTransform = GameManager.Instance.PlayerTransform;
            }

            float headingDeg = ResolveHeadingDegrees();
            float halfWidth = barWidth * 0.5f;
            float halfFov = Mathf.Max(30f, fieldOfViewDegrees * 0.5f);

            // Position cardinal letters along horizon strip
            for (int i = 0; i < _cardinalLabels.Length; i++)
            {
                TMP_Text lbl = _cardinalLabels[i];
                if (lbl == null) continue;

                float delta = Mathf.DeltaAngle(headingDeg, _cardinalAngles[i]);
                float norm = delta / halfFov;
                bool visible = Mathf.Abs(norm) <= 1.02f;
                if (lbl.gameObject.activeSelf != visible)
                    lbl.gameObject.SetActive(visible);

                if (visible)
                {
                    lbl.rectTransform.anchoredPosition = new Vector2(norm * halfWidth, 10f);
                    float edgeT = Mathf.Clamp01((Mathf.Abs(norm) - 0.68f) / 0.34f);
                    float edgeFade = 1f - edgeT * edgeT * (3f - 2f * edgeT);
                    bool isPrimary = (i % 2 == 0);
                    Color c = isPrimary
                        ? new Color(0.92f, 0.88f, 0.78f, edgeFade * 0.94f)
                        : new Color(0.62f, 0.66f, 0.70f, edgeFade * 0.65f);
                    lbl.color = c;
                }
            }

            // Periodic POI refresh so newly placed/collected relics stay accurate
            _poiRefreshTimer -= Time.unscaledDeltaTime;
            if (_poiRefreshTimer <= 0f)
            {
                _poiRefreshTimer = Mathf.Max(0.5f, poiRefreshInterval);
                RefreshScenePois();
            }

            if (_playerTransform == null)
                return;

            Vector3 origin = _playerTransform.position;
            for (int i = 0; i < _poiEntries.Count; i++)
            {
                PoiEntry entry = _poiEntries[i];
                if (entry.MarkerRect == null || entry.Target == null || !entry.Target.gameObject.activeInHierarchy)
                {
                    if (entry.MarkerRect != null && entry.MarkerRect.gameObject.activeSelf)
                        entry.MarkerRect.gameObject.SetActive(false);
                    continue;
                }

                // Hide collected relics or defeated bosses automatically
                if (entry.SourceBehaviour is WeaponRelicPickup pickup && pickup.IsCollected)
                {
                    entry.MarkerRect.gameObject.SetActive(false);
                    continue;
                }
                if (entry.SourceBehaviour is CampfireShrine camp && camp.IsUsed)
                {
                    entry.MarkerRect.gameObject.SetActive(false);
                    continue;
                }
                if (entry.SourceBehaviour is JackalAI jackal && jackal.IsDead)
                {
                    entry.MarkerRect.gameObject.SetActive(false);
                    continue;
                }

                Vector3 toPoi = entry.Target.position - origin;
                toPoi.y = 0f;
                float dist = toPoi.magnitude;
                if (dist > entry.MaxTrackDistance || dist < 1.8f)
                {
                    if (entry.MarkerRect.gameObject.activeSelf)
                        entry.MarkerRect.gameObject.SetActive(false);
                    continue;
                }

                float bearing = Mathf.Atan2(toPoi.x, toPoi.z) * Mathf.Rad2Deg;
                float delta = Mathf.DeltaAngle(headingDeg, bearing);
                float norm = Mathf.Clamp(delta / halfFov, -1f, 1f);
                float edgeFade = 1f - Mathf.SmoothStep(0.75f, 1.0f, Mathf.Abs(delta / halfFov));
                float distScale = Mathf.Lerp(1.08f, 0.72f, Mathf.Clamp01(dist / entry.MaxTrackDistance));

                if (!entry.MarkerRect.gameObject.activeSelf)
                    entry.MarkerRect.gameObject.SetActive(true);

                entry.MarkerRect.anchoredPosition = new Vector2(norm * halfWidth, 16f);
                entry.MarkerRect.localScale = Vector3.one * distScale;

                Color col = entry.BaseColor;
                col.a = Mathf.Clamp01(edgeFade * 0.96f);
                entry.MarkerImage.color = col;
            }
        }

        private float ResolveHeadingDegrees()
        {
            // Camera yaw drives top-down / 3/4 horizon orientation smoothly (0 = North +Z)
            if (_mainCam != null)
            {
                Vector3 fwd = _mainCam.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f)
                    return Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            }

            return 0f;
        }

        private void BuildCardinalTicks()
        {
            for (int i = 0; i < _cardinalLabels.Length; i++)
            {
                bool isPrimary = (i % 2 == 0);
                GameObject go = new GameObject($"Cardinal_{i}");
                go.transform.SetParent(_trackRoot, false);
                RectTransform rt = go.AddComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(36f, 24f);

                TextMeshProUGUI txt = go.AddComponent<TextMeshProUGUI>();
                if (labelFont != null) txt.font = labelFont;
                txt.fontSize = isPrimary ? 15f : 11f;
                txt.fontStyle = isPrimary ? FontStyles.Bold : FontStyles.Normal;
                txt.alignment = TextAlignmentOptions.Center;
                txt.raycastTarget = false;
                txt.textWrappingMode = TextWrappingModes.NoWrap;
                _cardinalLabels[i] = txt;
            }
        }

        private void RefreshLocalizedCardinals()
        {
            bool en = LocalizationService.IsEnglish;
            string[] tr = { "K", "·", "D", "·", "G", "·", "B", "·" };
            string[] enArr = { "N", "·", "E", "·", "S", "·", "W", "·" };
            string[] src = en ? enArr : tr;

            for (int i = 0; i < _cardinalLabels.Length && i < src.Length; i++)
            {
                if (_cardinalLabels[i] != null)
                    _cardinalLabels[i].text = src[i];
            }
        }

        public void RefreshScenePois()
        {
            if (_trackRoot == null)
                return;

            // Clear old marker GOs cleanly
            for (int i = 0; i < _poiEntries.Count; i++)
            {
                if (_poiEntries[i].MarkerRect != null)
                    Destroy(_poiEntries[i].MarkerRect.gameObject);
            }
            _poiEntries.Clear();

            AddPois(FindObjectsByType<WeaponRelicPickup>(FindObjectsSortMode.None), new Color(0.52f, 0.86f, 0.84f, 1f), 55f, 11f, useIcon: false);
            AddPois(FindObjectsByType<LoreSign>(FindObjectsSortMode.None), new Color(0.45f, 0.78f, 0.76f, 1f), 75f, 13f, useIcon: true);
            AddPois(FindObjectsByType<CampfireShrine>(FindObjectsSortMode.None), new Color(0.92f, 0.62f, 0.28f, 1f), 80f, 11f, useIcon: false);
            AddPois(FindObjectsByType<KutBlessingShrine>(FindObjectsSortMode.None), new Color(0.88f, 0.72f, 0.34f, 1f), 90f, 12f, useIcon: false);
            AddPois(FindObjectsByType<RuinAltar>(FindObjectsSortMode.None), new Color(0.95f, 0.78f, 0.36f, 1f), 140f, 14f, useIcon: false);

            var enemies = FindObjectsByType<JackalAI>(FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].IsAlpha && !enemies[i].IsDead)
                    AddSinglePoi(enemies[i], new Color(0.86f, 0.28f, 0.24f, 1f), 110f, 13f, useIcon: false);
            }
        }

        private void AddPois<T>(T[] list, Color color, float maxDist, float size, bool useIcon) where T : MonoBehaviour
        {
            if (list == null) return;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null)
                    AddSinglePoi(list[i], color, maxDist, size, useIcon);
            }
        }

        private void AddSinglePoi(MonoBehaviour src, Color color, float maxDist, float size, bool useIcon)
        {
            GameObject go = new GameObject($"POI_{src.name}");
            go.transform.SetParent(_trackRoot, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            if (!useIcon)
                rt.localRotation = Quaternion.Euler(0f, 0f, 45f); // crisp forged diamond pip

            Image img = go.AddComponent<Image>();
            img.sprite = useIcon && runestoneIcon != null ? runestoneIcon : solidSprite;
            img.preserveAspect = true;
            img.color = color;
            img.raycastTarget = false;

            _poiEntries.Add(new PoiEntry
            {
                Target = src.transform,
                MarkerRect = rt,
                MarkerImage = img,
                BaseColor = color,
                MaxTrackDistance = maxDist,
                SourceBehaviour = src
            });
        }
    }
}
