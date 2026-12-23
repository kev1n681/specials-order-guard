using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Exportiert einen Scanbericht als CSV (Semikolon-getrennt, UTF-8 mit BOM fuer Excel).
/// </summary>
public static class ReportCsvExporter
{
    private const string Header =
        "Serie;Bibliothek;Status;Episode;Titel;Position;AirsBeforeSeason;AirsBeforeEpisode;AirsAfterSeason;" +
        "IndexNumber;SortName;Quelle;Confidence;Aktion;Befunde";

    /// <summary>
    /// Erzeugt den CSV-Inhalt.
    /// </summary>
    /// <param name="report">Der Scanbericht.</param>
    /// <returns>Der CSV-Inhalt.</returns>
    public static string Build(ScanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var builder = new StringBuilder();
        builder.Append('\uFEFF');
        builder.AppendLine(Header);

        foreach (var series in report.Series)
        {
            var issueSummary = string.Join(
                " | ",
                series.Issues
                    .Where(i => i.IsBlocking || string.Equals(i.Severity, nameof(IssueSeverity.Error), StringComparison.Ordinal))
                    .Select(i => $"{i.Code}: {i.Message}"));

            if (series.Specials.Count == 0)
            {
                AppendRow(builder, series, null, issueSummary);
                continue;
            }

            foreach (var special in series.Specials)
            {
                AppendRow(builder, series, special, issueSummary);
            }
        }

        return builder.ToString();
    }

    private static void AppendRow(
        StringBuilder builder,
        SeriesReport series,
        SpecialReportEntry? special,
        string issueSummary)
    {
        var fields = new[]
        {
            series.SeriesName,
            series.LibraryName ?? string.Empty,
            series.StatusLabel,
            special?.SeasonEpisode ?? string.Empty,
            special?.Title ?? string.Empty,
            special?.Position ?? string.Empty,
            Number(special?.AirsBeforeSeasonNumber),
            Number(special?.AirsBeforeEpisodeNumber),
            Number(special?.AirsAfterSeasonNumber),
            Number(special?.PlannedIndexNumber),
            special?.PlannedSortName ?? string.Empty,
            special?.SourceLabel ?? string.Empty,
            special?.Confidence?.ToString("F2", CultureInfo.InvariantCulture) ?? string.Empty,
            SpecialAction(special),
            issueSummary
        };

        builder.AppendLine(string.Join(';', fields.Select(Escape)));
    }

    private static string SpecialAction(SpecialReportEntry? special)
    {
        if (special is null)
        {
            return string.Empty;
        }

        return special.Action;
    }

    private static string Number(int? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Contains(';', StringComparison.Ordinal)
            || text.Contains('"', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal)
            || text.Contains('\r', StringComparison.Ordinal))
        {
            return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return text;
    }
}
