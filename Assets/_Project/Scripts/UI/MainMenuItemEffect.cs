using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IssizOrman.UI
{
    /// <summary>
    /// Frameless modern PC game menu item hover/focus/press effect:
    /// subtle translucent highlight wash, optional horizontal glide,
    /// and either a crisp turquoise diamond marker (V3 stylized) or thin vertical accent bar.
    /// Uses unscaled time and zero Update allocations.
    /// </summary>
    public class MainMenuItemEffect : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        ISelectHandler,
        IDeselectHandler
    {
        public RectTransform labelRect;
        public Text labelText;
        public TMP_Text tmpLabel;
        public Image hoverWashImage;
        public Image accentBarImage;

        public Color normalTextColor = new Color(0.624f, 0.659f, 0.698f, 1f);
        public Color hoverTextColor = new Color(0.961f, 0.937f, 0.878f, 1f);
        public Color pressedTextColor = new Color(0.86f, 0.74f, 0.52f, 1f);
        public Color accentColor = Color.white;
        public Color washColor = new Color(1f, 1f, 1f, 0.92f);

        public float restLabelOffsetX = 20f;
        public float hoverSlideX = 11f;
        public float pressedSlideX = 6f;
        public float restingAccentAlpha = 0f;
        public float transitionSpeed = 14f;
        public bool accentIsDiamond;
        public bool preserveLabelLayout;

        public Action OnHoverEntered;

        private bool _isHovered;
        private bool _isSelected;
        private bool _isPressed;
        private float _hoverWeight;
        private float _pressWeight;
        private Image _cachedRootImage;
        private bool _rootImageResolved;

        private bool IsHighlighted => _isHovered || _isSelected;

        private void OnEnable()
        {
            _isHovered = false;
            _isSelected = false;
            _isPressed = false;
            _hoverWeight = 0f;
            _pressWeight = 0f;
            ApplyVisualsImmediate();
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isSelected = false;
            _isPressed = false;
        }

        private void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            float step = 1f - Mathf.Exp(-transitionSpeed * dt);

            float targetHover = IsHighlighted ? 1f : 0f;
            float targetPress = _isPressed ? 1f : 0f;

            if (Mathf.Abs(_hoverWeight - targetHover) > 0.001f || Mathf.Abs(_pressWeight - targetPress) > 0.001f)
            {
                _hoverWeight = Mathf.Lerp(_hoverWeight, targetHover, step);
                _pressWeight = Mathf.Lerp(_pressWeight, targetPress, step);
                ApplyVisualsImmediate();
            }
        }

        /// <summary>
        /// Forces an immediate visual refresh (e.g. after switching primary/secondary styling).
        /// </summary>
        public void ApplyVisualsImmediate()
        {
            // Keep button background raycastable but completely frameless/transparent
            if (!_rootImageResolved)
            {
                _cachedRootImage = GetComponent<Image>();
                _rootImageResolved = true;
            }
            if (_cachedRootImage != null)
            {
                _cachedRootImage.sprite = null;
                _cachedRootImage.color = new Color(1f, 1f, 1f, 0f);
                _cachedRootImage.raycastTarget = true;
            }

            if (labelRect != null && !preserveLabelLayout)
            {
                float targetX = restLabelOffsetX + Mathf.Lerp(0f, hoverSlideX, _hoverWeight);
                if (_pressWeight > 0.001f)
                {
                    targetX = Mathf.Lerp(targetX, restLabelOffsetX + pressedSlideX, _pressWeight);
                }

                Vector2 pos = labelRect.anchoredPosition;
                pos.x = targetX;
                labelRect.anchoredPosition = pos;
            }

            Color textCol = Color.Lerp(normalTextColor, hoverTextColor, _hoverWeight);
            if (_pressWeight > 0.001f)
            {
                textCol = Color.Lerp(textCol, pressedTextColor, _pressWeight);
            }

            if (labelText != null)
            {
                labelText.color = textCol;
            }

            if (tmpLabel != null)
            {
                tmpLabel.color = textCol;
            }

            if (hoverWashImage != null)
            {
                Color wc = washColor;
                float boost = Mathf.Lerp(1f, 1.15f, _pressWeight);
                wc.a = Mathf.Clamp01(washColor.a * _hoverWeight * boost);
                hoverWashImage.color = wc;
            }

            if (accentBarImage != null)
            {
                Color ac = accentColor;
                ac.a = Mathf.Lerp(restingAccentAlpha, 1f, _hoverWeight);
                accentBarImage.color = ac;

                if (accentIsDiamond)
                {
                    float uniformScale = Mathf.Lerp(restingAccentAlpha > 0.01f ? 0.86f : 0.55f, 1f, _hoverWeight);
                    accentBarImage.rectTransform.localScale = new Vector3(uniformScale, uniformScale, 1f);
                }
                else
                {
                    float scaleY = Mathf.Lerp(restingAccentAlpha > 0.01f ? 0.68f : 0.25f, 1f, _hoverWeight);
                    accentBarImage.rectTransform.localScale = new Vector3(1f, scaleY, 1f);
                }
            }
        }

        /// <summary>
        /// Allows automated tests or UI focus flows to preview hover highlight cleanly.
        /// </summary>
        public void SetPreviewHover(bool hovered)
        {
            _isHovered = hovered;
            _hoverWeight = hovered ? 1f : 0f;
            _pressWeight = 0f;
            ApplyVisualsImmediate();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            bool wasHighlighted = IsHighlighted;
            _isHovered = true;
            if (!wasHighlighted && OnHoverEntered != null)
            {
                OnHoverEntered.Invoke();
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
        }

        public void OnSelect(BaseEventData eventData)
        {
            bool wasHighlighted = IsHighlighted;
            _isSelected = true;
            if (!wasHighlighted && OnHoverEntered != null)
            {
                OnHoverEntered.Invoke();
            }
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            _isPressed = false;
        }
    }
}
