using System;
using UnityEngine;

namespace IssizOrman.Data
{
    public enum GameLanguage
    {
        Turkish = 0,
        English = 1
    }

    /// <summary>
    /// Lightweight bilingual (TR / EN) localization service persisted in PlayerPrefs (v2.0 D06 / D13).
    /// </summary>
    public static class LocalizationService
    {
        private const string PrefKey = "IssizOrman.Language";

        private static bool _initialized;
        private static GameLanguage _currentLanguage = GameLanguage.Turkish;

        public static event Action<GameLanguage> OnLanguageChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _initialized = false;
            _currentLanguage = GameLanguage.Turkish;
            OnLanguageChanged = null;
        }

        public static GameLanguage CurrentLanguage
        {
            get
            {
                EnsureInitialized();
                return _currentLanguage;
            }
        }

        public static bool IsEnglish => CurrentLanguage == GameLanguage.English;

        public static void SetLanguage(GameLanguage language)
        {
            EnsureInitialized();
            if (_currentLanguage == language)
                return;

            _currentLanguage = language;
            PlayerPrefs.SetInt(PrefKey, (int)_currentLanguage);
            PlayerPrefs.Save();
            OnLanguageChanged?.Invoke(_currentLanguage);
        }

        public static void ToggleLanguage()
        {
            SetLanguage(IsEnglish ? GameLanguage.Turkish : GameLanguage.English);
        }

        public static string Pick(string turkish, string english)
        {
            if (IsEnglish && !string.IsNullOrWhiteSpace(english))
                return english;
            return !string.IsNullOrWhiteSpace(turkish) ? turkish : (english ?? string.Empty);
        }

        private static void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            int saved = PlayerPrefs.GetInt(PrefKey, (int)GameLanguage.Turkish);
            _currentLanguage = saved == (int)GameLanguage.English ? GameLanguage.English : GameLanguage.Turkish;
        }
    }
}
