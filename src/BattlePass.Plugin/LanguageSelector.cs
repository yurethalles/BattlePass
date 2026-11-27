using System;

namespace DornBattlePass
{
    public static class LanguageSelector
    {
        public static string Select(string language, string english, string portuguese)
        {
            return !string.IsNullOrEmpty(language) && language.StartsWith("Portuguese", StringComparison.OrdinalIgnoreCase)
                ? portuguese : english;
        }
    }
}
