using UnityEngine;

namespace IssizOrman.Data
{
    public enum OffHandCategory
    {
        None = 0,
        Shield = 1,
        Torch = 2,
        Talisman = 3
    }

    /// <summary>
    /// Modular left-hand (Hand_L / OffHandSocket) equipment definition (v2.0 D07).
    /// Enables equipping nomadic round shields (Kalkan), torches, or talismans alongside 1H weapons.
    /// </summary>
    [CreateAssetMenu(fileName = "OffHand_New", menuName = "Issiz Orman/Off-Hand Definition")]
    public class OffHandDefinition : ScriptableObject
    {
        [Header("Identity & Localization")]
        public string offHandId = "offhand_kalkan";
        public string displayNameTr = "Kadim Kalkan";
        public string displayNameEn = "Ancient Shield";
        public OffHandCategory category = OffHandCategory.Shield;

        [Header("Visual Mounting (Left Hand Socket)")]
        public GameObject offHandModelPrefab;
        public Vector3 handLocalPosition = new Vector3(0.02f, 0.05f, 0.06f);
        public Vector3 handLocalEuler = new Vector3(0f, 90f, 90f);
        public Vector3 handLocalScale = Vector3.one;

        [Header("Gameplay Modifiers")]
        [Range(0f, 0.65f)]
        public float passiveDamageReduction = 0.15f;

        [Header("Optional Animation Override & Audio")]
        public AnimatorOverrideController optionalAnimatorOverride;
        public AudioClip equipClip;

        public string GetLocalizedName(bool english)
        {
            if (english && !string.IsNullOrWhiteSpace(displayNameEn))
                return displayNameEn;
            return !string.IsNullOrWhiteSpace(displayNameTr) ? displayNameTr : offHandId;
        }
    }
}
