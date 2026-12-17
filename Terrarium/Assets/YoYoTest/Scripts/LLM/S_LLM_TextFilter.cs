using System;
using System.Text.RegularExpressions;

// 把 LLM 回的文字清理一下，再拿去显示。
internal static class S_LLM_TextFilter
{
    // 模型有时会补一句 "Word count: 15"，也会直接在句尾加 "(15 words)"。
    private static readonly Regex CountMetadata = new Regex(
        @"[\[(][^()\[\]\r\n]{1,28}\b(?:words|characters|chars|tokens)\s*[\])]|" +
        @"\b(?:(?:the\s+)?(?:(?:current|final|total)\s+)?(?:word|character|char|token)[\s-]*(?:counts?|limits?)\b|" +
        @"(?:words|characters|chars|tokens)\s*[:=]\s*\d+|this (?:sentence|line|narration|response) (?:has|contains|is)\b|" +
        @"(?:(?:it (?:has|contains|is)|that(?: is|['’]s)|under|within|at most|exactly|only|total\s*(?:of|:))\s*)?" +
        @"\d+\s*[-–]?\s*(?:words?|characters?|chars?|tokens?)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BareCount = new Regex(
        @"^(?:[\w-]+\s+){0,2}(?:words|characters|chars|tokens)[.!]?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SentenceBreak = new Regex(@"(?<=[.!?])\s+");

    public static string Clean(string raw, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        // 一行一行找，拿第一句能用的旁白。
        foreach (string line in raw.Split('\r', '\n'))
        {
            foreach (string sentence in SentenceBreak.Split(line))
            {
                string text = sentence.Trim().Trim('"', '“', '”', '\'', '「', '」').Trim();
                Match metadata = CountMetadata.Match(text);
                if (metadata.Success)
                {
                    // 字数跟正文在同一行时，只删后半段，别把正文也丢了。
                    text = text.Substring(0, metadata.Index).TrimEnd(' ', '\t', '(', '[', '{', ':', ';', ',', '-', '–', '—', '*', '"');
                }

                bool hasLetters = Regex.IsMatch(text, @"\p{L}");
                bool onlyCount = BareCount.IsMatch(text);
                bool onlyLabelLeft = metadata.Success && !text.Contains(" ");
                if (!hasLetters || onlyCount || onlyLabelLeft)
                {
                    continue;
                }

                text = text.Replace('<', '(').Replace('>', ')');
                return LimitLength(text, maxChars);
            }
        }

        return string.Empty;
    }

    public static string LimitLength(string text, int maxChars)
    {
        int limit = Math.Max(8, maxChars);
        if (text.Length <= limit)
        {
            return text;
        }

        // 先留 3 个字符给 "..."，尽量从空格处截断。
        int end = text.LastIndexOf(' ', limit - 3);
        if (end <= 0)
        {
            end = limit - 3;
        }
        return text.Substring(0, end).TrimEnd() + "...";
    }

    public static bool MentionsPlant(string text, string species)
    {
        // SweetWoodruff 和 "sweet woodruff" 都算同一个名字。
        const string separator = @"[^\p{L}\p{Nd}]";
        string name = Regex.Replace(species, separator, string.Empty);
        if (name.Length == 0)
        {
            return false;
        }

        string lineWithoutSpaces = Regex.Replace(text, separator, string.Empty);
        return lineWithoutSpaces.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
