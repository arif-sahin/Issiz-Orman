using System;
using UnityEngine;

namespace IssizOrman.Data
{
    public enum WeaponCategory
    {
        Unarmed = 0,
        OneHandedSword = 1,
        TwoHandedSword = 2,
        Axe = 3,
        Spear = 4
    }

    [Serializable]
    public struct WeaponComboStepSpec
    {
        public int baseDamage;
        public float rangeBonus;
        public float arcDegrees;
        [Tooltip("+1 = right-to-left sweep, -1 = left-to-right backhand sweep.")]
        public float sweepSign;
        public float lungeDistance;
        public float lungeDuration;
        public float hitStopDuration;
        public float knockbackScale;
        public float deferredKnockbackDistance;

        [Header("Fallback Timings (seconds, when clip lacks AnimationEvents)")]
        public float fallbackSwingStart;
        public float fallbackHitImpact;
        public float fallbackSwingEnd;
        public float fallbackComboCancel;
        public float maxSafetyDuration;
    }

    /// <summary>
    /// Modular data-driven weapon definition (v2.0 D07).
    /// Supports Unarmed awakening -> 1H Sword -> future 1H + Shield / Axe / Spear
    /// using full-body AnimatorOverrideController swaps (no Layer 1 upper-body mask).
    /// </summary>
    [CreateAssetMenu(fileName = "Weapon_New", menuName = "Issiz Orman/Weapon Definition")]
    public class WeaponDefinition : ScriptableObject
    {
        [Header("Identity & Localization")]
        public string weaponId = "weapon_unarmed";
        public string displayNameTr = "Silahsız";
        public string displayNameEn = "Unarmed";
        public WeaponCategory category = WeaponCategory.Unarmed;
        public bool isArmed;
        public bool allowOffHandShield;

        [Header("Visual Mounting (Right Hand Socket)")]
        public GameObject weaponModelPrefab;
        public Vector3 handLocalPosition = Vector3.zero;
        public Vector3 handLocalEuler = Vector3.zero;
        public Vector3 handLocalScale = Vector3.one;
        public Vector3 swordBaseLocalOffset = new Vector3(0f, 0.12f, 0f);
        public Vector3 swordTipLocalOffset = new Vector3(0f, 1.04f, 0.04f);

        [Header("Full-Body Animation Override")]
        public AnimatorOverrideController animatorOverrideController;
        [Range(0.5f, 2.0f)]
        public float attackSpeedScale = 1f;

        [Header("Base Combat Stats")]
        public int baseDamage = 24;
        public float baseRange = 2.65f;
        public float closeGraceRadius = 0.85f;
        public float comboResetWindow = 0.62f;
        public WeaponComboStepSpec[] comboSteps;

        [Header("Slash VFX (Bloom-Safe RGB <= 0.65, Alpha <= 0.45)")]
        public bool hasSlashVfx = true;
        public Color slashArcColor = new Color(0.54f, 0.60f, 0.64f, 0.42f);
        public Color finisherSlashColor = new Color(0.64f, 0.44f, 0.22f, 0.44f);

        [Header("Audio Overrides (CC0 Clips)")]
        public AudioClip[] swingClips;
        public AudioClip[] hitClips;
        public AudioClip equipClip;

        public string GetLocalizedName(bool english)
        {
            if (english && !string.IsNullOrWhiteSpace(displayNameEn))
                return displayNameEn;
            return !string.IsNullOrWhiteSpace(displayNameTr) ? displayNameTr : weaponId;
        }
    }
}
