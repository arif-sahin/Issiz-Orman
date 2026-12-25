using System;
using System.Collections.Generic;
using UnityEngine;
using IssizOrman.Audio;
using IssizOrman.Core;
using IssizOrman.Data;

namespace IssizOrman.Player
{
    /// <summary>
    /// Tracks collected LootItemSO items (Healing Potions, Jackal Fangs, Sacred Relic),
    /// handles drinking healing potions, and supports Çakal Dişi (Jackal Fang) shrine exchanges.
    /// </summary>
    public class PlayerInventory : MonoBehaviour
    {
        [Header("Optional Starting Stock")]
        public LootItemSO defaultPotionItem;
        public int startingPotions = 0;

        private readonly Dictionary<LootItemSO, int> _itemCounts = new Dictionary<LootItemSO, int>();
        private readonly List<LootItemSO> _scratchKeys = new List<LootItemSO>(8);

        private HealthComponent _health;
        private LootItemSO _runtimeFallbackPotion;
        private LootItemSO _runtimeFallbackFang;
        private LootItemSO _runtimeFallbackRelic;
        private bool _subscribedToGameManager;

        public IReadOnlyDictionary<LootItemSO, int> ItemCounts => _itemCounts;

        public int PotionCount => GetCountByType(LootItemType.HealingPotion);
        public int FangCount => GetCountByType(LootItemType.JackalFang);
        public bool HasRelic => GetCountByType(LootItemType.SacredRelic) > 0;
        public int TotalFangsSpent { get; private set; }

        public event Action OnInventoryChanged;

        private void Awake()
        {
            _health = GetComponent<HealthComponent>();
            SeedStartingStock();
        }

        private void OnEnable()
        {
            TrySubscribeGameManager();
        }

        private void Start()
        {
            TrySubscribeGameManager();
            OnInventoryChanged?.Invoke();
        }

        private void OnDisable()
        {
            if (_subscribedToGameManager && GameManager.Instance != null)
            {
                GameManager.Instance.OnItemCollected -= HandleItemCollected;
                GameManager.Instance.OnRunStarted -= HandleRunStarted;
            }
            _subscribedToGameManager = false;
        }

        private void OnDestroy()
        {
            if (_runtimeFallbackPotion != null)
            {
                Destroy(_runtimeFallbackPotion);
                _runtimeFallbackPotion = null;
            }

            if (_runtimeFallbackFang != null)
            {
                Destroy(_runtimeFallbackFang);
                _runtimeFallbackFang = null;
            }

            if (_runtimeFallbackRelic != null)
            {
                Destroy(_runtimeFallbackRelic);
                _runtimeFallbackRelic = null;
            }
        }

        public void AddItem(LootItemSO item, int amount = 1)
        {
            if (item == null || amount <= 0)
                return;

            if (_itemCounts.TryGetValue(item, out int existing))
                _itemCounts[item] = existing + amount;
            else
                _itemCounts[item] = amount;

            OnInventoryChanged?.Invoke();
        }

        /// <summary>
        /// Returns true if the player currently holds at least <paramref name="amount"/> Jackal Fangs.
        /// </summary>
        public bool HasFangs(int amount)
        {
            return amount <= 0 || FangCount >= amount;
        }

        /// <summary>
        /// Spends <paramref name="amount"/> Jackal Fangs from inventory. Returns false if insufficient.
        /// </summary>
        public bool TrySpendFangs(int amount)
        {
            if (amount <= 0)
                return true;

            if (FangCount < amount)
                return false;

            _scratchKeys.Clear();
            foreach (KeyValuePair<LootItemSO, int> kvp in _itemCounts)
            {
                if (kvp.Key != null && kvp.Key.itemType == LootItemType.JackalFang && kvp.Value > 0)
                {
                    _scratchKeys.Add(kvp.Key);
                }
            }

            int remainingToSpend = amount;
            for (int i = 0; i < _scratchKeys.Count && remainingToSpend > 0; i++)
            {
                LootItemSO key = _scratchKeys[i];
                int current = _itemCounts[key];
                int take = Mathf.Min(current, remainingToSpend);
                int left = current - take;
                remainingToSpend -= take;

                if (left <= 0)
                    _itemCounts.Remove(key);
                else
                    _itemCounts[key] = left;
            }

            _scratchKeys.Clear();
            TotalFangsSpent += amount;
            OnInventoryChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Grants <paramref name="amount"/> Healing Potions using defaultPotionItem, an existing potion asset,
        /// or a clean runtime fallback so shrine exchanges never fail.
        /// </summary>
        public bool AddHealingPotion(int amount = 1)
        {
            if (amount <= 0)
                return false;

            LootItemSO potion = ResolvePotionTemplate();
            if (potion == null)
                return false;

            AddItem(potion, amount);
            return true;
        }

        /// <summary>
        /// Atomically spends Jackal Fangs in exchange for Healing Potion(s).
        /// </summary>
        public bool TryExchangeFangsForPotion(int fangCost = KutBlessingCatalog.PotionExchangeCost, int potionAmount = 1)
        {
            if (fangCost <= 0 || potionAmount <= 0 || !HasFangs(fangCost))
                return false;

            if (!TrySpendFangs(fangCost))
                return false;

            return AddHealingPotion(potionAmount);
        }

        /// <summary>
        /// Resets inventory state cleanly for a new run.
        /// </summary>
        public void ResetRunInventory()
        {
            _itemCounts.Clear();
            TotalFangsSpent = 0;
            SeedStartingStock();
            OnInventoryChanged?.Invoke();
        }

        /// <summary>
        /// Restores saved inventory counts cleanly after loading a JSON save snapshot.
        /// </summary>
        public void RestoreFromSave(int potions, int fangs, int spentFangs, bool hasRelic)
        {
            _itemCounts.Clear();
            TotalFangsSpent = Mathf.Max(0, spentFangs);

            if (potions > 0)
            {
                LootItemSO potion = ResolvePotionTemplate();
                if (potion != null)
                    _itemCounts[potion] = potions;
            }

            if (fangs > 0)
            {
                LootItemSO fang = ResolveFangTemplate();
                if (fang != null)
                    _itemCounts[fang] = fangs;
            }

            if (hasRelic)
            {
                LootItemSO relic = ResolveRelicTemplate();
                if (relic != null)
                    _itemCounts[relic] = 1;
            }

            OnInventoryChanged?.Invoke();
        }

        /// <summary>
        /// Attempts to drink one Healing Potion to restore health.
        /// Returns true if a potion was consumed and healed the player.
        /// </summary>
        public bool TryUseHealingPotion()
        {
            if (_health == null)
                _health = GetComponent<HealthComponent>();

            if (_health == null || _health.IsDead)
                return false;

            LootItemSO potion = FindFirstItemOfType(LootItemType.HealingPotion);
            if (potion == null)
            {
                GameManager.Instance?.ShowToast(LocalizationService.Pick("Şifa iksirin yok!", "No healing potions left!"));
                return false;
            }

            if (_health.CurrentHealth >= _health.MaxHealth)
            {
                GameManager.Instance?.ShowToast(LocalizationService.Pick("Canın zaten dolu!", "Health is already full!"));
                return false;
            }

            int remaining = _itemCounts[potion] - 1;
            if (remaining <= 0)
                _itemCounts.Remove(potion);
            else
                _itemCounts[potion] = remaining;

            int healAmount = potion.healAmount > 0 ? potion.healAmount : 35;
            _health.Heal(healAmount);

            AudioManager.Instance?.PlayPotionDrink();
            GameManager.Instance?.ShowToast(LocalizationService.Pick(
                $"Şifa İksiri içildi (+{healAmount} Can)",
                $"Drank Healing Potion (+{healAmount} HP)"));
            OnInventoryChanged?.Invoke();
            return true;
        }

        private void SeedStartingStock()
        {
            if (defaultPotionItem != null && startingPotions > 0)
            {
                _itemCounts[defaultPotionItem] = startingPotions;
            }
        }

        private LootItemSO ResolvePotionTemplate()
        {
            if (defaultPotionItem != null)
                return defaultPotionItem;

            LootItemSO existing = FindFirstItemOfType(LootItemType.HealingPotion);
            if (existing != null)
                return existing;

            if (_runtimeFallbackPotion == null)
            {
                _runtimeFallbackPotion = ScriptableObject.CreateInstance<LootItemSO>();
                _runtimeFallbackPotion.name = "Item_HealingPotion_Runtime";
                _runtimeFallbackPotion.itemId = "healing_potion";
                _runtimeFallbackPotion.displayName = "Şifa İksiri";
                _runtimeFallbackPotion.description = "Can yenileyen kadim bozkır iksiri.";
                _runtimeFallbackPotion.itemType = LootItemType.HealingPotion;
                _runtimeFallbackPotion.healAmount = 35;
                _runtimeFallbackPotion.tintColor = new Color(0.85f, 0.28f, 0.25f, 1f);
            }

            return _runtimeFallbackPotion;
        }

        private LootItemSO ResolveFangTemplate()
        {
            LootItemSO existing = FindFirstItemOfType(LootItemType.JackalFang);
            if (existing != null)
                return existing;

            if (_runtimeFallbackFang == null)
            {
                _runtimeFallbackFang = ScriptableObject.CreateInstance<LootItemSO>();
                _runtimeFallbackFang.name = "Item_JackalFang_Runtime";
                _runtimeFallbackFang.itemId = "jackal_fang";
                _runtimeFallbackFang.displayName = "Çakal Dişi";
                _runtimeFallbackFang.description = "Kut Sunağı'nda takas edilebilen çakal dişi.";
                _runtimeFallbackFang.itemType = LootItemType.JackalFang;
                _runtimeFallbackFang.tintColor = new Color(0.88f, 0.84f, 0.72f, 1f);
            }

            return _runtimeFallbackFang;
        }

        private LootItemSO ResolveRelicTemplate()
        {
            LootItemSO existing = FindFirstItemOfType(LootItemType.SacredRelic);
            if (existing != null)
                return existing;

            if (_runtimeFallbackRelic == null)
            {
                _runtimeFallbackRelic = ScriptableObject.CreateInstance<LootItemSO>();
                _runtimeFallbackRelic.name = "Item_SacredRelic_Runtime";
                _runtimeFallbackRelic.itemId = "sacred_relic";
                _runtimeFallbackRelic.displayName = "Kutlu Damga";
                _runtimeFallbackRelic.description = "Kadim Sunağı uyandıran kutlu mühür.";
                _runtimeFallbackRelic.itemType = LootItemType.SacredRelic;
                _runtimeFallbackRelic.tintColor = new Color(0.85f, 0.62f, 0.25f, 1f);
            }

            return _runtimeFallbackRelic;
        }

        private void TrySubscribeGameManager()
        {
            if (_subscribedToGameManager || GameManager.Instance == null)
                return;

            GameManager.Instance.OnItemCollected += HandleItemCollected;
            GameManager.Instance.OnRunStarted += HandleRunStarted;
            _subscribedToGameManager = true;
        }

        private void HandleItemCollected(LootItemSO item)
        {
            AddItem(item, 1);
        }

        private void HandleRunStarted()
        {
            ResetRunInventory();
        }

        private int GetCountByType(LootItemType type)
        {
            int total = 0;
            foreach (KeyValuePair<LootItemSO, int> kvp in _itemCounts)
            {
                if (kvp.Key != null && kvp.Key.itemType == type && kvp.Value > 0)
                    total += kvp.Value;
            }
            return total;
        }

        private LootItemSO FindFirstItemOfType(LootItemType type)
        {
            foreach (KeyValuePair<LootItemSO, int> kvp in _itemCounts)
            {
                if (kvp.Key != null && kvp.Key.itemType == type && kvp.Value > 0)
                    return kvp.Key;
            }
            return null;
        }
    }
}
