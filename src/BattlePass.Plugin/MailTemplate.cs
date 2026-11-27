using System;
using System.Globalization;

namespace DornBattlePass
{
    public static class MailTemplate
    {
        public const string DefaultEnglish = "Reward for level {level} of the {track} track";
        public const string DefaultPortuguese = "Recompensa do nível {level} da trilha {track}";

        public static string Format(string template, int level, string track)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            return template.Replace("{level}", level.ToString(CultureInfo.InvariantCulture))
                           .Replace("{track}", track ?? "");
        }
    }
}
