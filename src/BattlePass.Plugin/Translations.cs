using BepInEx.Configuration;
using UnityEngine;

namespace DornBattlePass
{
    public sealed partial class Plugin
    {
        private static ConfigEntry<string> language;

        private static string CurrentLanguage()
        {
            if (Application.isBatchMode) return language == null ? "English" : language.Value;
            return Localization.instance == null ? "English" : Localization.instance.GetSelectedLanguage();
        }

        internal static string Tr(string english, string portuguese)
        {
            return LanguageSelector.Select(CurrentLanguage(), english, portuguese);
        }
    }
}
