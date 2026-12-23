using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Ergebnis der Namensanalyse eines Items.
/// </summary>
public sealed class EpisodeNamingInfo
{
    /// <summary>Gets or sets a value indicating whether der Name eine Special-Kennung enthaelt (OVA, OAD, Special ...).</summary>
    public bool HasSpecialMarker { get; set; }

    /// <summary>Gets or sets die gefundene Special-Kennung.</summary>
    public string? SpecialMarker { get; set; }

    /// <summary>Gets or sets a value indicating whether der Name ein eindeutiges SxxExx einer regulaeren Staffel nennt.</summary>
    public bool HasExplicitSeasonEpisode { get; set; }

    /// <summary>Gets or sets a value indicating whether das SxxExx einen Nachkommateil nennt (S01E04.5) und damit
    /// einen Platzierungshinweis fuer ein Special darstellt.</summary>
    public bool HasEpisodePart { get; set; }

    /// <summary>Gets or sets a value indicating whether der Name eine Episodenbezeichnung wie "Ep. 01" traegt.</summary>
    public bool HasEpisodeWordNumber { get; set; }

    /// <summary>Gets or sets a value indicating whether der Name nur eine schwache Episodenangabe
    /// traegt (z. B. "Teil 3" oder "Part 2").</summary>
    public bool HasPartWordNumber { get; set; }

    /// <summary>Gets or sets a value indicating whether der Name nur eine freie Nummer traegt (z. B. "Serie 05").</summary>
    public bool HasBareEpisodeNumber { get; set; }

    /// <summary>Gets or sets die gelesene Staffelnummer.</summary>
    public int? Season { get; set; }

    /// <summary>Gets or sets die gelesene Episodennummer.</summary>
    public int? Episode { get; set; }

    /// <summary>Gets or sets die Staffelnummer, die sich aus dem Ordnerpfad ergibt (Hinweis).</summary>
    public int? SeasonFromDirectory { get; set; }

    /// <summary>Gets a value indicating whether der Name wie eine regulaere Folge aussieht.</summary>
    public bool LooksLikeRegularEpisode =>
        HasExplicitSeasonEpisode || HasEpisodeWordNumber || HasPartWordNumber || HasBareEpisodeNumber;

    /// <summary>
    /// Liefert eine kurze Begruendung der Erkennung.
    /// </summary>
    /// <returns>Die Begruendung oder <c>null</c>.</returns>
    public string? Describe()
    {
        if (HasSpecialMarker)
        {
            return $"Name enthaelt die Special-Kennung \"{SpecialMarker}\"";
        }

        if (HasExplicitSeasonEpisode && Season is int season && Episode is int episode)
        {
            return HasEpisodePart
                ? $"Name nennt S{season:D2}E{episode:D2} mit Nachkommateil (Platzierungshinweis)"
                : $"Name nennt S{season:D2}E{episode:D2}";
        }

        if (HasEpisodeWordNumber && Episode is int ep)
        {
            return $"Name nennt Episode {ep:D2} ohne Staffel";
        }

        if (HasPartWordNumber && Episode is int partNumber)
        {
            return $"Name nennt nur Teil/Part {partNumber:D2} ohne Staffel";
        }

        if (HasBareEpisodeNumber && Episode is int bare)
        {
            return $"Name nennt nur die Nummer {bare:D2}";
        }

        return null;
    }
}

/// <summary>
/// Entscheidet anhand von Dateiname, Titel und Ordnerstruktur, ob ein Jellyfin-Item wie ein
/// Special oder wie eine regulaere Episodenfolge aussieht. Reine Textlogik ohne Jellyfin-Bezug,
/// damit sie isoliert testbar ist. Hintergrund: Jellyfin kann Staffel/Episode nicht immer lesen;
/// solche Items landen ohne Staffelnummer bzw. in Season 00 und wurden bisher faelschlich als
/// Specials behandelt.
/// </summary>
public static class EpisodeNamingAnalyzer
{
    private static readonly Regex SeasonEpisodePattern = new(
        @"[Ss](?<s>\d{1,2})[Ee](?<e>\d{1,3})(?:\.(?<part>\d{1,3}))?(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CrossEpisodePattern = new(
        @"(?:^|[\s\-_\.\(\[])(?<s>\d{1,2})[xX](?<e>\d{1,3})(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SpecialMarkerPattern = new(
        @"\b(?:ova|oad|ona|oav|omake|special|specials|spezial|extras?|bonus|recap|rueckblick|" +
        @"picture\s*dramas?|ncop|nced|opening|ending|movie|film|sp)\b|\bsp\s*0*\d{1,2}\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex EpisodeWordPattern = new(
        @"\b(?:ep|epi|epis|episode|folge)\s*[\.\-_ ]?\s*0*(?<n>\d{1,3})(?!\d)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PartWordPattern = new(
        @"\b(?:teil|part|kapitel|chapter)\s*[\.\-_ ]?\s*0*(?<n>\d{1,3})(?!\d)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BareNumberPattern = new(
        @"(?:^|[\s\(\[_])0*(?<n>\d{1,3})(?=$|[\s\)\]_])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SeasonFolderPattern = new(
        @"(?:^|[\s\-_\.\(])(?:season|staffel|s)[\s\-_\.]?0*(?<s>\d{1,2})(?=$|[\s\-_\.\)])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SeparatorPattern = new(
        @"[\.\-_]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Analysiert Dateiname, Titel und Ordner eines Items.
    /// </summary>
    /// <param name="fileNameWithoutExtension">Der Dateiname ohne Endung.</param>
    /// <param name="title">Der Jellyfin-Titel der Episode.</param>
    /// <param name="directory">Der Ordner der Datei (optional).</param>
    /// <returns>Das Analyseergebnis.</returns>
    public static EpisodeNamingInfo Analyze(string? fileNameWithoutExtension, string? title, string? directory = null)
    {
        var info = new EpisodeNamingInfo();

        var raw = ((fileNameWithoutExtension ?? string.Empty) + " " + (title ?? string.Empty)).Trim();
        if (raw.Length == 0)
        {
            return info;
        }

        var spaced = SeparatorPattern.Replace(raw, " ");

        var marker = SpecialMarkerPattern.Match(spaced);
        if (marker.Success)
        {
            info.HasSpecialMarker = true;
            info.SpecialMarker = marker.Value.Trim().ToUpperInvariant();
        }

        var seasonEpisode = SeasonEpisodePattern.Match(raw);
        if (seasonEpisode.Success
            && int.TryParse(seasonEpisode.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season)
            && int.TryParse(seasonEpisode.Groups["e"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var episode))
        {
            info.Season = season;
            info.Episode = episode;

            var partText = seasonEpisode.Groups["part"].Value;
            info.HasEpisodePart = partText.Length > 0
                                  && int.TryParse(partText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var part)
                                  && part is > 0 and <= 20;

            // Ein Nachkommateil (S01E04.5) ist ein bewusster Platzierungshinweis fuer ein
            // Special und deshalb kein Beweis fuer eine regulaere Folge.
            info.HasExplicitSeasonEpisode = season >= 1 && !info.HasEpisodePart;
        }

        if (!info.HasExplicitSeasonEpisode)
        {
            // Aeltere Schreibweise "1x05".
            var cross = CrossEpisodePattern.Match(raw);
            if (cross.Success
                && int.TryParse(cross.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var crossSeason)
                && int.TryParse(cross.Groups["e"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var crossEpisode)
                && crossSeason >= 1)
            {
                info.Season = crossSeason;
                info.Episode = crossEpisode;
                info.HasExplicitSeasonEpisode = true;
            }
        }

        if (!info.HasExplicitSeasonEpisode)
        {
            var word = EpisodeWordPattern.Match(spaced);
            if (word.Success
                && int.TryParse(word.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                && number > 0)
            {
                info.HasEpisodeWordNumber = true;
                info.Episode ??= number;
            }
            else
            {
                // "Teil 2" bzw. "Part 2" ist ein schwacher Hinweis: bei mehrteiligen
                // Specials genauso ueblich wie bei regulaeren Folgen.
                var part = PartWordPattern.Match(spaced);
                if (part.Success
                    && int.TryParse(part.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var partNumber)
                    && partNumber > 0)
                {
                    info.HasPartWordNumber = true;
                    info.Episode ??= partNumber;
                }
            }
        }

        if (!info.HasExplicitSeasonEpisode && !info.HasEpisodeWordNumber && !info.HasPartWordNumber && !info.HasSpecialMarker)
        {
            var bare = BareNumberPattern.Match(spaced);
            if (bare.Success
                && int.TryParse(bare.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                && number is > 0 and <= 999)
            {
                info.HasBareEpisodeNumber = true;
                info.Episode ??= number;
            }
        }

        info.SeasonFromDirectory = GuessSeasonFromDirectory(directory);

        return info;
    }

    /// <summary>
    /// Entscheidet, ob ein Item ohne regulaere Staffel-/Episodenzuordnung als Special gilt.
    /// </summary>
    /// <param name="naming">Die Namensanalyse.</param>
    /// <param name="seasonZero">Ob das Item in Season 00 liegt.</param>
    /// <returns><c>true</c>, wenn das Item wie ein Special aussieht.</returns>
    public static bool IsSpecialCandidate(EpisodeNamingInfo naming, bool seasonZero)
    {
        ArgumentNullException.ThrowIfNull(naming);

        // Eine ausdrueckliche Special-Kennung (OVA/OAD/Special/...) gewinnt immer.
        if (naming.HasSpecialMarker)
        {
            return true;
        }

        // Eindeutiges SxxExx einer regulaeren Staffel bzw. "Ep. 12" - kein Special.
        if (naming.HasExplicitSeasonEpisode || naming.HasEpisodeWordNumber)
        {
            return false;
        }

        // Schwache Hinweise ("Teil 2", freie Nummer) reichen ausserhalb von Season 00 fuer
        // die Annahme einer regulaeren Folge; innerhalb von Season 00 bleibt es ein Special.
        if (!seasonZero && (naming.HasPartWordNumber || naming.HasBareEpisodeNumber))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Liest eine Staffelnummer aus dem Ordnerpfad (z. B. "Season 2" oder "S01").
    /// </summary>
    /// <param name="directory">Der Ordnerpfad.</param>
    /// <returns>Die Staffelnummer oder <c>null</c>.</returns>
    public static int? GuessSeasonFromDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        foreach (var segment in directory!.Split('\\', '/'))
        {
            var match = SeasonFolderPattern.Match(segment);
            if (match.Success
                && int.TryParse(match.Groups["s"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season)
                && season > 0)
            {
                return season;
            }
        }

        return null;
    }
}
