using System.Text.RegularExpressions;

namespace MonkeMessaging {
    internal static class BadWords
    {
        private static readonly string[] BlockedParts = {
            "nigger", "nigga", "faggot", "retard", "tranny", "chink",
            "wetback", "pedophile", "hentai", "hitler", "fuck", "bitch",
            "cunt", "whore", "pussy", "penis", "vagina", "jizz", "blowjob", "killyourself"
        };

        private static readonly string[] BlockedWholeWords = {
            "fag", "kike", "spic", "coon", "dyke", "kys", "rape", "rapist",
            "pedo", "porn", "nazi", "shit", "slut", "cock", "dick", "cum"
        };

        private static readonly Regex PartRegex = new(string.Join("|", BlockedParts), RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex WholeWordRegex = new(@"\b(?:" + string.Join("|", BlockedWholeWords) + @")\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string Censor(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return "";
            string tmp = PartRegex.Replace(txt, "***");
            return WholeWordRegex.Replace(tmp, "***");
        }
    }
}
