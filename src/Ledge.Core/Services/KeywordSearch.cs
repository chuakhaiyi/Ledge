namespace Ledge.Core.Services;

using System.Text.RegularExpressions;

public sealed record SearchDocument(string Id, string Text);
public sealed record SearchHit(string Id, double Score, string Excerpt, bool Literal = false);

/// <summary>Independent lexical baseline, also used when the optional inference worker is unavailable.</summary>
public static partial class KeywordSearch
{
    [GeneratedRegex("[a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    public static string[] Tokens(string text) => Words().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToArray();

    public static SearchHit[] Rank(IReadOnlyList<SearchDocument> notes, string query)
    {
        query = query.Trim().ToLowerInvariant();
        if (query.Length == 0 || notes.Count == 0) return [];
        var terms = Tokens(query).Distinct().ToArray();
        var counts = notes.Select(n => Tokens(n.Text).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count())).ToArray();
        var lengths = counts.Select(c => c.Values.Sum()).ToArray();
        var average = Math.Max(1, lengths.Average());
        var frequencies = terms.ToDictionary(t => t, t => counts.Count(c => c.ContainsKey(t)));
        var results = new List<SearchHit>();
        for (var i = 0; i < notes.Count; i++)
        {
            var literal = notes[i].Text.Contains(query, StringComparison.OrdinalIgnoreCase);
            double score = 0;
            foreach (var term in terms)
            {
                var tf = counts[i].GetValueOrDefault(term);
                if (tf == 0) continue;
                var idf = Math.Log(1 + (notes.Count - frequencies[term] + .5) / (frequencies[term] + .5));
                score += idf * tf * 2.2 / (tf + 1.2 * (.25 + .75 * lengths[i] / average));
            }
            if (score > 0 || literal) results.Add(new(notes[i].Id, score, Excerpt(notes[i].Text, query), literal));
        }
        return results.OrderByDescending(r => r.Literal).ThenByDescending(r => r.Score).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
    }

    public static SearchHit[] Fuse(IReadOnlyList<SearchHit> keyword, IReadOnlyList<SearchHit> semantic)
    {
        var scores = new Dictionary<string, double>();
        var hits = new Dictionary<string, SearchHit>();
        foreach (var ranked in new[] { semantic, keyword })
            for (var i = 0; i < Math.Min(50, ranked.Count); i++)
            {
                var hit = ranked[i];
                scores[hit.Id] = scores.GetValueOrDefault(hit.Id) + 1d / (60 + i + 1);
                // Prefer the actual semantic passage unless there is a literal match.
                if (!hits.ContainsKey(hit.Id) || hit.Literal) hits[hit.Id] = hit;
            }
        return hits.Values.OrderByDescending(h => h.Literal).ThenByDescending(h => scores[h.Id])
            .ThenBy(h => h.Id, StringComparer.Ordinal).Take(20).Select(h => h with { Score = scores[h.Id] }).ToArray();
    }

    public static string Excerpt(string text, string query = "")
    {
        var at = query.Length > 0 ? text.IndexOf(query, StringComparison.OrdinalIgnoreCase) : -1;
        if (at < 0) at = Tokens(query).Select(t => text.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = text.Length <= 220 ? 0 : Math.Max(0, at - 55);
        var minimum = Math.Max(0, start - 20);
        while (start > minimum && start < text.Length && !char.IsWhiteSpace(text[start - 1])) start--;
        var end = Math.Min(text.Length, start + 220);
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }
}
