using System;
using System.Collections.Generic;
using System.Text;

namespace Machitan.Start;

/// <summary>
/// How well an app's name fits what was typed, shared by Start's search and the bar's search
/// box, so both list results in the same order.
/// </summary>
internal static class SearchRank
{
    internal const int NoMatch = int.MaxValue;

    /// <summary>A one-typo match; two typos on a longer query is the next one; a plain substring the last.</summary>
    internal const int Typo1 = 3;
    internal const int Typo2 = 4;
    internal const int Substring = 5;

    /// <summary>A query prepared once for many names: its words and whether fuzzy matching applies.</summary>
    internal readonly struct Query
    {
        internal Query(string text, string[] words)
        {
            Text = text;
            Words = words;
        }

        internal readonly string Text;
        internal readonly string[] Words;
    }

    /// <summary>Works out a query's words once; rank many names with <see cref="Of(string, in Query)"/>.</summary>
    internal static Query Prepare(string query)
    {
        string text = query.Trim();
        // Under three letters a typo says too little to trust; exact and prefix matches still work.
        return new Query(text, text.Length >= 3 ? SplitWords(text) : Array.Empty<string>());
    }

    /// <summary>
    /// Best first: 0 the whole name, 1 the name starts with it, 2 a word in the name starts
    /// with it, 3 a one-typo match, 4 a two-typo match (longer queries only), 5 it is
    /// somewhere inside; NoMatch otherwise. So "WACUP" puts WACUP before Uninstall WACUP,
    /// and "chorme" still finds Chrome. Everything fits an empty search equally (0).
    /// </summary>
    internal static int Of(string name, string query)
    {
        return Of(name, Prepare(query));
    }

    internal static int Of(string name, in Query query)
    {
        string text = query.Text;
        if (text.Length == 0)
        {
            return 0;
        }

        if (name.Equals(text, StringComparison.CurrentCultureIgnoreCase))
        {
            return 0;
        }

        int at = name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase);
        if (at == 0)
        {
            return 1;
        }

        if (at > 0)
        {
            int scan = at;
            while (scan > 0)
            {
                if (!char.IsLetterOrDigit(name[scan - 1]))
                {
                    return 2;
                }

                scan = scan + 1 < name.Length ? name.IndexOf(text, scan + 1, StringComparison.CurrentCultureIgnoreCase) : -1;
            }
        }

        if (query.Words.Length > 0)
        {
            int fuzzy = FuzzyRank(name, in query);
            if (fuzzy != NoMatch)
            {
                return fuzzy;
            }
        }

        return at >= 0 ? Substring : NoMatch;
    }

    /// <summary>
    /// Typo tiers: each word of the query must be within edit distance of some word of the
    /// name (Damerau, so a swapped pair counts once), and the distances add up. One typo is
    /// rank 3; two are rank 4 and only from six letters, so a short query's one typo must be
    /// the whole difference and gibberish still matches nothing.
    /// </summary>
    private static int FuzzyRank(string name, in Query query)
    {
        string[] nameWords = WordsOf(name);
        if (nameWords.Length == 0)
        {
            return NoMatch;
        }

        int total = 0;
        foreach (string word in query.Words)
        {
            if (word.Length < 3)
            {
                return NoMatch;
            }

            int best = int.MaxValue;
            foreach (string candidate in nameWords)
            {
                int distance = Distance(word, candidate);
                if (distance < best)
                {
                    best = distance;
                    if (best == 0)
                    {
                        break;
                    }
                }
            }

            if (best > 2)
            {
                return NoMatch;
            }

            total += best;
        }

        if (total <= 1)
        {
            return Typo1;
        }

        return total <= 2 && query.Text.Length >= 6 ? Typo2 : NoMatch;
    }

    /// <summary>The name's lowercase words, split on anything that is not a letter or digit; cached, names repeat every keystroke.</summary>
    private static string[] WordsOf(string name)
    {
        lock (WordsGate)
        {
            if (WordsCache.TryGetValue(name, out string[]? words))
            {
                return words;
            }
        }

        string[] made = SplitWords(name);
        lock (WordsGate)
        {
            // Names are the catalog's, but a long session can still see new ones: keep the cache small.
            if (WordsCache.Count > 256)
            {
                WordsCache.Clear();
            }

            WordsCache[name] = made;
        }

        return made;
    }

    private static readonly object WordsGate = new();
    private static readonly Dictionary<string, string[]> WordsCache = new(StringComparer.OrdinalIgnoreCase);

    private static string[] SplitWords(string text)
    {
        string lower = text.ToLowerInvariant();
        var words = new List<string>();
        int start = -1;
        for (int i = 0; i <= lower.Length; i++)
        {
            bool letter = i < lower.Length && char.IsLetterOrDigit(lower[i]);
            if (letter && start < 0)
            {
                start = i;
            }
            else if (!letter && start >= 0)
            {
                words.Add(lower[start..i]);
                start = -1;
            }
        }

        return words.ToArray();
    }

    /// <summary>
    /// Damerau-Levenshtein distance (optimal string alignment: a swapped pair is one edit),
    /// with three rows so the transposition reaches back two. Answers above 2 early where the
    /// length gap already proves it; words longer than 64 characters are not fuzzy candidates.
    /// </summary>
    private static int Distance(string a, string b)
    {
        if (a.Length > b.Length)
        {
            (a, b) = (b, a);
        }

        int n = a.Length;
        int m = b.Length;
        if (m > 64 || m - n > 2)
        {
            return 3;
        }

        if (n == 0)
        {
            return m;
        }

        Span<int> beforePrevious = stackalloc int[m + 1];
        Span<int> previous = stackalloc int[m + 1];
        Span<int> current = stackalloc int[m + 1];
        for (int j = 0; j <= m; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= n; i++)
        {
            current[0] = i;
            char ca = a[i - 1];
            for (int j = 1; j <= m; j++)
            {
                int cost = ca == b[j - 1] ? 0 : 1;
                int best = Math.Min(previous[j] + 1, Math.Min(current[j - 1] + 1, previous[j - 1] + cost));
                if (i > 1 && j > 1 && ca == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    best = Math.Min(best, beforePrevious[j - 2] + 1);
                }

                current[j] = best;
            }

            Span<int> swap = beforePrevious;
            beforePrevious = previous;
            previous = current;
            current = swap;
        }

        return previous[m];
    }
}
