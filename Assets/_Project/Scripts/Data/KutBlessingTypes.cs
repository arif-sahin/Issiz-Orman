using UnityEngine;

namespace IssizOrman.Data
{
    /// <summary>
    /// Run-defining blessings offered at the ancient Kut Blessing Shrine (1-of-3 choice).
    /// </summary>
    public enum KutBlessingType
    {
        None = 0,
        BozkurtKeskinligi = 1,
        YelAdimi = 2,
        KutDarbesi = 3
    }

    /// <summary>
    /// Repeatable Jackal Fang (Çakal Dişi) shrine exchanges for run upgrades.
    /// </summary>
    public enum FangExchangeType
    {
        HealingPotion = 0,
        MaxHealthAndHeal = 1,
        SwordDamageBoost = 2
    }

    /// <summary>
    /// Display metadata for each Kut blessing card in the Orhun/Yenisey shrine modal.
    /// </summary>
    public readonly struct KutBlessingDefinition
    {
        public readonly KutBlessingType Type;
        public readonly string Title;
        public readonly string CategoryTag;
        public readonly string Description;
        public readonly string ToastMessage;
        public readonly Color AccentColor;

        public KutBlessingDefinition(
            KutBlessingType type,
            string title,
            string categoryTag,
            string description,
            string toastMessage,
            Color accentColor)
        {
            Type = type;
            Title = title;
            CategoryTag = categoryTag;
            Description = description;
            ToastMessage = toastMessage;
            AccentColor = accentColor;
        }
    }

    /// <summary>
    /// Display and cost metadata for repeatable Çakal Dişi shrine exchanges.
    /// </summary>
    public readonly struct FangExchangeDefinition
    {
        public readonly FangExchangeType Type;
        public readonly string Title;
        public readonly string EffectSummary;
        public readonly int FangCost;
        public readonly Color AccentColor;

        public FangExchangeDefinition(
            FangExchangeType type,
            string title,
            string effectSummary,
            int fangCost,
            Color accentColor)
        {
            Type = type;
            Title = title;
            EffectSummary = effectSummary;
            FangCost = fangCost;
            AccentColor = accentColor;
        }
    }

    /// <summary>
    /// Central catalog of Kut blessings and Çakal Dişi exchanges (single source of truth for Turkish copy & costs).
    /// </summary>
    public static class KutBlessingCatalog
    {
        public const float BozkurtDamageMultiplier = 1.35f;
        public const float BozkurtFinisherBonusMultiplier = 1.25f;

        public const float YelAdimiMoveSpeedMultiplier = 1.18f;
        public const float YelAdimiDashCooldownMultiplier = 0.68f;
        public const float YelAdimiPostDashDamageMultiplier = 1.25f;
        public const float YelAdimiPostDashDamageDuration = 2.2f;
        public const float YelAdimiPostDashEvasionDuration = 0.22f;

        public const int PotionExchangeCost = 2;
        public const int MaxHealthExchangeCost = 3;
        public const int MaxHealthExchangeBonus = 20;
        public const int DamageExchangeCost = 3;
        public const float DamageExchangeMultiplier = 1.15f;

        private static readonly Color EmberGold = new Color(0.851f, 0.608f, 0.263f, 1f);    // #D99B43
        private static readonly Color RuneTurquoise = new Color(0.310f, 0.659f, 0.627f, 1f); // #4FA8A0
        private static readonly Color CrimsonVital = new Color(0.788f, 0.231f, 0.196f, 1f);  // #C93B32

        public static KutBlessingDefinition GetBlessing(KutBlessingType type)
        {
            switch (type)
            {
                case KutBlessingType.BozkurtKeskinligi:
                    return new KutBlessingDefinition(
                        KutBlessingType.BozkurtKeskinligi,
                        "Bozkurt Keskinliği",
                        "PASİF LÜTUF",
                        "+%35 Kılıç Hasarı ve 3. kombo vuruşunda güçlendirilmiş bitirici darbe.",
                        "Bozkurt Keskinliği kılıcına işlendi (+%35 Hasar & Güçlü Bitirici)!",
                        EmberGold
                    );

                case KutBlessingType.YelAdimi:
                    return new KutBlessingDefinition(
                        KutBlessingType.YelAdimi,
                        "Yel Adımı",
                        "PASİF LÜTUF",
                        "+%18 Hareket Hızı, -%32 Atılma Bekleme ve atılma sonrası kısa kaçınma ile +%25 hasar.",
                        "Yel Adımı kuşanıldı (Hızlı Koşu, Kısa Atılma & Atılma Sonrası Güç)!",
                        RuneTurquoise
                    );

                case KutBlessingType.KutDarbesi:
                    return new KutBlessingDefinition(
                        KutBlessingType.KutDarbesi,
                        "Kut Darbesi",
                        "AKTİF YETENEK  [SAĞ TIK / F]",
                        "Önündeki düşmanlara ay-turkuazı şok dalgası savurur; geniş alan hasarı ve güçlü geri itme verir.",
                        "Kut Darbesi açıldı! Kullanmak için Sağ Tık veya [F] tuşuna bas.",
                        RuneTurquoise
                    );

                default:
                    return new KutBlessingDefinition(
                        KutBlessingType.None,
                        "Alınmadı",
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        EmberGold
                    );
            }
        }

        public static FangExchangeDefinition GetExchange(FangExchangeType type)
        {
            switch (type)
            {
                case FangExchangeType.HealingPotion:
                    return new FangExchangeDefinition(
                        FangExchangeType.HealingPotion,
                        "+1 Şifa İksiri",
                        "Çantana bir Şifa İksiri ekler (+35 Can)",
                        PotionExchangeCost,
                        RuneTurquoise
                    );

                case FangExchangeType.MaxHealthAndHeal:
                    return new FangExchangeDefinition(
                        FangExchangeType.MaxHealthAndHeal,
                        "+20 Maks. Can & Şifa",
                        "Azami canı +20 artırır ve canını tamamen yeniler",
                        MaxHealthExchangeCost,
                        CrimsonVital
                    );

                case FangExchangeType.SwordDamageBoost:
                    return new FangExchangeDefinition(
                        FangExchangeType.SwordDamageBoost,
                        "+%15 Kılıç Hasarı",
                        "Bu koşu boyunca tüm kılıç darbelerini güçlendirir",
                        DamageExchangeCost,
                        EmberGold
                    );

                default:
                    return new FangExchangeDefinition(
                        FangExchangeType.HealingPotion,
                        "+1 Şifa İksiri",
                        string.Empty,
                        PotionExchangeCost,
                        RuneTurquoise
                    );
            }
        }

        public static int GetExchangeCost(FangExchangeType type)
        {
            return GetExchange(type).FangCost;
        }
    }
}
