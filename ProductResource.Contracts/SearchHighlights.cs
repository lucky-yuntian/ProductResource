using System.Text;

namespace ProductResource.Contracts;

public static class SearchHighlights
{
    // 返回原文中的合并区间，既支持多关键词，也避免格式化 OE 的分隔符导致高亮错位。
    public static IReadOnlyList<(int Start, int Length)> Find(string text, string query, bool compact = false)
    {
        var hits = new List<(int Start, int End)>();
        foreach (var term in query.Split(['/', '\\', ';', '；', '、', ',', '，', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var source = new StringBuilder();
            var positions = new List<int>();
            for (var i = 0; i < text.Length; i++)
            {
                foreach (var c in text[i].ToString().Normalize(NormalizationForm.FormKC))
                {
                    if (compact && IsSeparator(c)) continue;
                    source.Append(char.ToUpperInvariant(c));
                    positions.Add(i);
                }
            }
            var needle = new string(term.Normalize(NormalizationForm.FormKC).Where(c => !compact || !IsSeparator(c)).Select(char.ToUpperInvariant).ToArray());
            if (needle.Length == 0) continue;
            var normalized = source.ToString();
            for (var offset = 0; offset <= normalized.Length - needle.Length;)
            {
                var index = normalized.IndexOf(needle, offset, StringComparison.Ordinal);
                if (index < 0) break;
                hits.Add((positions[index], positions[index + needle.Length - 1] + 1));
                offset = index + needle.Length;
            }
        }
        var merged = new List<(int Start, int Length)>();
        foreach (var hit in hits.OrderBy(x => x.Start))
        {
            if (merged.Count > 0 && hit.Start <= merged[^1].Start + merged[^1].Length)
            {
                var last = merged[^1];
                merged[^1] = (last.Start, Math.Max(last.Start + last.Length, hit.End) - last.Start);
            }
            else merged.Add((hit.Start, hit.End - hit.Start));
        }
        return merged;
    }

    private static bool IsSeparator(char c) => char.IsWhiteSpace(c) || c is '-' or '‐' or '‑' or '‒' or '–' or '—' or '_' or '/' or '\\' or '.' or ',';
}
