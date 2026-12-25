using UnityEngine;

namespace IssizOrman.Data
{
    public enum LootItemType
    {
        HealingPotion,
        JackalFang,
        SacredRelic
    }

    [CreateAssetMenu(fileName = "LootItem", menuName = "IssizOrman/Data/Loot Item")]
    public class LootItemSO : ScriptableObject
    {
        public string itemId;
        public string displayName;

        [TextArea(2, 5)]
        public string description;

        public LootItemType itemType = LootItemType.HealingPotion;
        public int healAmount = 35;
        public Color tintColor = Color.white;
    }
}
