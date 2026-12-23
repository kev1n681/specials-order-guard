using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Ordnet erwartete Provider-Specials den lokal vorhandenen Dateien zu.
/// Reihenfolge der Strategien: Provider-Episoden-ID, Titelaehnlichkeit,
/// Ausstrahlungsdatum (+/- 3 Tage), dann greedy nach Index.
/// </summary>
public static class ProviderMatcher
{
    private const double TitleThreshold = 0.75d;

    /// <summary>
    /// Fuehrt das Matching durch und schreibt die Ergebnisse in die Analyse.
    /// </summary>
    /// <param name="analysis">Die Serienanalyse.</param>
    public static void Match(SeriesAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        foreach (var expected in analysis.ExpectedSpecials)
        {
            expected.MatchedSpecialId = null;
        }

        foreach (var special in analysis.Specials)
        {
            special.MatchedToExpected = false;
        }

        var unmatchedLocals = analysis.Specials.Where(s => !s.IsIgnored).ToList();

        // 1) Treffer ueber die Provider-Episoden-ID (TVDB oder TMDB).
        foreach (var expected in analysis.ExpectedSpecials)
        {
            if (expected.ProviderEpisodeId is null)
            {
                continue;
            }

            var local = unmatchedLocals.FirstOrDefault(s => HasProviderId(s, expected.ProviderEpisodeId!));

            if (local is not null)
            {
                Link(expected, local);
                unmatchedLocals.Remove(local);
            }
        }

        // 2) Treffer ueber Titelaehnlichkeit.
        foreach (var expected in analysis.ExpectedSpecials.Where(e => e.MatchedSpecialId is null))
        {
            var best = unmatchedLocals
                .Select(local => (Local: local, Score: Similarity(expected.Title, local.Title)))
                .Where(pair => pair.Score >= TitleThreshold)
                .OrderByDescending(pair => pair.Score)
                .ThenBy(pair => pair.Local.Title, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (best.Local is not null)
            {
                Link(expected, best.Local);
                unmatchedLocals.Remove(best.Local);
            }
        }

        // 3) Treffer ueber das Ausstrahlungsdatum (+/- 3 Tage).
        foreach (var expected in analysis.ExpectedSpecials.Where(e => e.MatchedSpecialId is null && e.Aired is not null))
        {
            var local = unmatchedLocals
                .Where(l => l.PremiereDate is not null)
                .Select(l => (Local: l, Delta: Math.Abs((l.PremiereDate!.Value.Date - expected.Aired!.Value.Date).TotalDays)))
                .Where(pair => pair.Delta <= 3d)
                .OrderBy(pair => pair.Delta)
                .ThenBy(pair => pair.Local.Title, StringComparer.OrdinalIgnoreCase)
                .Select(pair => pair.Local)
                .FirstOrDefault();

            if (local is not null)
            {
                Link(expected, local);
                unmatchedLocals.Remove(local);
            }
        }

        // 4) Greedy nach Episodenindex.
        foreach (var expected in analysis.ExpectedSpecials
                     .Where(e => e.MatchedSpecialId is null && e.ProviderEpisodeIndex is not null)
                     .OrderBy(e => e.ProviderEpisodeIndex))
        {
            var local = unmatchedLocals
                .OrderBy(l => Math.Abs((l.ExistingIndexNumber ?? int.MaxValue) - expected.ProviderEpisodeIndex!.Value))
                .ThenBy(l => l.Title, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (local is not null)
            {
                Link(expected, local);
                unmatchedLocals.Remove(local);
            }
        }
    }

    /// <summary>
    /// Berechnet die Aehnlichkeit zweier Titel (0..1).
    /// </summary>
    /// <param name="left">Erster Titel.</param>
    /// <param name="right">Zweiter Titel.</param>
    /// <returns>Der Aehnlichkeitswert.</returns>
    public static double Similarity(string? left, string? right)
    {
        var a = Normalize(left);
        var b = Normalize(right);

        if (a.Length == 0 || b.Length == 0)
        {
            return 0d;
        }

        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return 1d;
        }

        if (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal))
        {
            return 0.9d;
        }

        var distance = Levenshtein(a, b);
        var longest = Math.Max(a.Length, b.Length);
        return 1d - (distance / (double)longest);
    }

    /// <summary>
    /// Normalisiert einen Titel fuer den Vergleich.
    /// </summary>
    /// <param name="title">Der Titel.</param>
    /// <returns>Der normalisierte Titel.</returns>
    public static string Normalize(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(title!.Length);
        foreach (var ch in title)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLower(ch, CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Berechnet die Levenshtein-Distanz zweier Zeichenketten.
    /// </summary>
    /// <param name="left">Erste Zeichenkette.</param>
    /// <param name="right">Zweite Zeichenkette.</param>
    /// <returns>Die Distanz.</returns>
    public static int Levenshtein(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];

        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            Array.Copy(current, previous, current.Length);
        }

        return previous[right.Length];
    }

    private static bool HasProviderId(SpecialCandidate candidate, string providerEpisodeId)
    {
        if (candidate.ProviderIds.TryGetValue("Tvdb", out var tvdbId)
            && string.Equals(tvdbId, providerEpisodeId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return candidate.ProviderIds.TryGetValue("Tmdb", out var tmdbId)
               && string.Equals(tmdbId, providerEpisodeId, StringComparison.OrdinalIgnoreCase);
    }

    private static void Link(ExpectedSpecial expected, SpecialCandidate local)
    {
        expected.MatchedSpecialId = local.Id;
        local.MatchedToExpected = true;
        local.ProviderEpisodeIndex = expected.ProviderEpisodeIndex ?? local.ProviderEpisodeIndex;
        local.ProviderSource ??= expected.Source;

        if (local.ExpectedRuntimeTicks is null && expected.RuntimeMinutes is int minutes && minutes > 0)
        {
            local.ExpectedRuntimeTicks = TimeSpan.FromMinutes(minutes).Ticks;
        }

        if (string.IsNullOrWhiteSpace(local.ExpectedOverview))
        {
            local.ExpectedOverview = expected.Overview;
        }

        if (local.ProviderPlacement is null && expected.Placement is { IsUsable: true })
        {
            local.ProviderPlacement = expected.Placement;
            local.ProviderSource = expected.Source;
        }
    }
}
