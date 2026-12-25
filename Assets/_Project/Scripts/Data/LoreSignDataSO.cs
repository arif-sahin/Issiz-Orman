using UnityEngine;

namespace IssizOrman.Data
{
    public enum LoreSignType
    {
        Runestone,
        WoodenSign,
        RuinTablet,
        AncientAltar
    }

    [CreateAssetMenu(fileName = "LoreSignData", menuName = "IssizOrman/Data/Lore Sign Data")]
    public class LoreSignDataSO : ScriptableObject
    {
        public string signId;
        public string title;

        [TextArea(3, 10)]
        public string bodyText;

        public Color runeColor = new Color(0.25f, 0.85f, 0.9f, 1f);
        public LoreSignType signType = LoreSignType.Runestone;
    }
}
