using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Ergebnis der lokalen Datei- und Inhaltsanalyse eines Specials.
/// </summary>
public sealed class LocalAnalysisResult
{
    /// <summary>Gets or sets die gefundene Position.</summary>
    public PlacementTarget? Placement { get; set; }

    /// <summary>Gets or sets die Quelle der Position.</summary>
    public string? Source { get; set; }

    /// <summary>Gets or sets a value indicating whether die Position stark belastbar ist.</summary>
    public bool IsStrong { get; set; }

    /// <summary>Gets or sets die gefundene NFO-Datei.</summary>
    public string? NfoFile { get; set; }

    /// <summary>Gets or sets der Kurzauszug der Untertitel.</summary>
    public string? SubtitleSnippet { get; set; }

    /// <summary>Gets or sets der absolute Episodenindex (falls aus dem Dateinamen gelesen).</summary>
    public int? AbsoluteEpisodeNumber { get; set; }
}

/// <summary>
/// Analysiert lokale Begleitdateien eines Specials: Dateinamen, NFO-Tags und
/// den Anfang/das Ende externer Untertitel. Reine Dateisystem-Logik, damit sie
/// ohne Jellyfin-Server testbar ist.
/// </summary>
public sealed class LocalContentAnalyzer
{
    private static readonly Regex AfterEpisodeInName = new(
        @"[Ss](?<s>\d{1,2})[Ee](?<e>\d{1,3})[.\-_ ](?<part>\d{1,2})\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AfterEpisodeHint = new(
        @"\b(?:nach|after|zwischen|between)[ _\-]?[Ss](?<s>\d{1,2})[Ee](?<e>\d{1,3})\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AbsoluteNumberInName = new(
        @"^(?<n>\d{1,3})\b|[\s\-_](?<n>\d{1,3})[\s\-_]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] NfoAirsBeforeSeason = { "airsbefore_season", "airsbeforeseason", "airs_before_season" };
    private static readonly string[] NfoAirsBeforeEpisode = { "airsbefore_episode", "airsbeforeepisode", "airs_before_episode" };
    private static readonly string[] NfoAirsAfterSeason = { "airsafter_season", "airsafterseason", "airs_after_season" };

    private static readonly string[] SubtitleExtensions = { ".srt", ".ass", ".ssa", ".vtt" };

    /// <summary>
    /// Analysiert eine Mediendatei und ihre Begleitdateien.
    /// </summary>
    /// <param name="mediaPath">Der Pfad der Mediendatei.</param>
    /// <returns>Das Analyseergebnis.</returns>
    public LocalAnalysisResult Analyze(string? mediaPath)
    {
        var result = new LocalAnalysisResult();

        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            return result;
        }

        var path = mediaPath!;
        var directory = Path.GetDirectoryName(path);
        var fileName = Path.GetFileNameWithoutExtension(path);

        AnalyzeFileName(fileName, result);

        if (!string.IsNullOrEmpty(directory) && File.Exists(directory))
        {
            AnalyzeNfo(directory!, fileName, result);
            result.SubtitleSnippet = ReadSubtitleSnippet(directory!, fileName);
        }

        return result;
    }

    /// <summary>
    /// Liest eine Position aus dem Dateinamen.
    /// </summary>
    /// <param name="fileNameWithoutExtension">Der Dateiname ohne Endung.</param>
    /// <param name="result">Das zu fuellende Ergebnis.</param>
    public static void AnalyzeFileName(string fileNameWithoutExtension, LocalAnalysisResult result)
    {
        ArgumentNullException.ThrowIfNull(fileNameWithoutExtension);
        ArgumentNullException.ThrowIfNull(result);

        var match = AfterEpisodeInName.Match(fileNameWithoutExtension);
        if (match.Success
            && int.TryParse(match.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season)
            && int.TryParse(match.Groups["e"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var episode)
            && season > 0)
        {
            result.Placement = PlacementTarget.AfterEpisode(season, episode);
            result.Source = $"Dateiname (S{season:D2}E{episode:D2}.x)";
            result.IsStrong = true;
            return;
        }

        var hint = AfterEpisodeHint.Match(fileNameWithoutExtension);
        if (hint.Success
            && int.TryParse(hint.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hintSeason)
            && int.TryParse(hint.Groups["e"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hintEpisode)
            && hintSeason > 0)
        {
            result.Placement = PlacementTarget.AfterEpisode(hintSeason, hintEpisode);
            result.Source = "Dateiname (Hinweis)";
            result.IsStrong = true;
            return;
        }

        var absolute = AbsoluteNumberInName.Match(fileNameWithoutExtension);
        if (absolute.Success
            && int.TryParse(absolute.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            && number > 0)
        {
            result.AbsoluteEpisodeNumber = number;
            result.Source = "Dateiname (absolute Nummer)";
        }
    }

    /// <summary>
    /// Liest Airs-Tags aus einer NFO-Datei.
    /// </summary>
    /// <param name="directory">Der Ordner.</param>
    /// <param name="fileNameWithoutExtension">Der Basisname der Mediendatei.</param>
    /// <param name="result">Das zu fuellende Ergebnis.</param>
    public static void AnalyzeNfo(string directory, string fileNameWithoutExtension, LocalAnalysisResult result)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(fileNameWithoutExtension);
        ArgumentNullException.ThrowIfNull(result);

        var nfoPath = Path.Combine(directory, fileNameWithoutExtension + ".nfo");
        if (!File.Exists(nfoPath))
        {
            return;
        }

        result.NfoFile = nfoPath;

        try
        {
            var document = XDocument.Load(nfoPath);
            var root = document.Root;
            if (root is null)
            {
                return;
            }

            var beforeSeason = FindInt(root, NfoAirsBeforeSeason);
            var beforeEpisode = FindInt(root, NfoAirsBeforeEpisode);
            var afterSeason = FindInt(root, NfoAirsAfterSeason);

            if (afterSeason is int after && after > 0)
            {
                result.Placement = PlacementTarget.AfterSeason(after);
                result.Source = "NFO (airsafter_season)";
                result.IsStrong = true;
                return;
            }

            if (beforeSeason is int season && beforeEpisode is int episode && season > 0 && episode > 0)
            {
                result.Placement = PlacementTarget.BeforeEpisode(season, episode);
                result.Source = "NFO (airsbefore_season/episode)";
                result.IsStrong = true;
            }
        }
        catch (System.Xml.XmlException)
        {
            // Unlesbare NFO ignorieren.
        }
        catch (IOException)
        {
            // Unlesbare NFO ignorieren.
        }
        catch (UnauthorizedAccessException)
        {
            // Unlesbare NFO ignorieren.
        }
    }

    /// <summary>
    /// Liest den Anfang und das Ende der ersten passenden Untertiteldatei.
    /// </summary>
    /// <param name="directory">Der Ordner.</param>
    /// <param name="fileNameWithoutExtension">Der Basisname der Mediendatei.</param>
    /// <param name="maxLinesPerBlock">Maximale Anzahl Zeilen pro Block.</param>
    /// <returns>Der Auszug oder <c>null</c>.</returns>
    public static string? ReadSubtitleSnippet(string directory, string fileNameWithoutExtension, int maxLinesPerBlock = 40)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(fileNameWithoutExtension);

        string? subtitlePath = null;

        foreach (var extension in SubtitleExtensions)
        {
            var candidate = Path.Combine(directory, fileNameWithoutExtension + extension);
            if (File.Exists(candidate))
            {
                subtitlePath = candidate;
                break;
            }
        }

        if (subtitlePath is null)
        {
            foreach (var extension in SubtitleExtensions)
            {
                var candidates = Directory.EnumerateFiles(directory, "*" + extension).ToList();
                subtitlePath = candidates.FirstOrDefault(c =>
                    Path.GetFileNameWithoutExtension(c)
                        .StartsWith(fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase));
                if (subtitlePath is not null)
                {
                    break;
                }
            }
        }

        if (subtitlePath is null)
        {
            return null;
        }

        try
        {
            var lines = File.ReadLines(subtitlePath, Encoding.UTF8)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !IsTimingLine(l))
                .ToList();

            if (lines.Count == 0)
            {
                return null;
            }

            var head = lines.Take(maxLinesPerBlock);
            var tail = lines.Count > maxLinesPerBlock
                ? lines.Skip(Math.Max(0, lines.Count - maxLinesPerBlock / 2))
                : Enumerable.Empty<string>();

            var builder = new StringBuilder();
            builder.Append(string.Join(' ', head));
            if (tail.Any())
            {
                builder.Append(" \u2026 ");
                builder.Append(string.Join(' ', tail));
            }

            var text = builder.ToString();
            return text.Length > 1200 ? text[..1200] : text;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsTimingLine(string line)
    {
        return line.Contains("-->", StringComparison.Ordinal)
               || line.StartsWith("WEBVTT", StringComparison.OrdinalIgnoreCase)
               || (line.Length > 0 && line.All(char.IsDigit));
    }

    private static int? FindInt(XElement root, IEnumerable<string> names)
    {
        foreach (var element in root.Elements())
        {
            if (names.Any(n => string.Equals(n, element.Name.LocalName, StringComparison.OrdinalIgnoreCase)))
            {
                if (int.TryParse(element.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                {
                    return value;
                }
            }
        }

        return null;
    }
}
