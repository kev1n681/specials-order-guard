using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Eine fuer das Plugin relevante Bibliothek.
/// </summary>
/// <param name="Id">Die Item-ID des virtuellen Ordners.</param>
/// <param name="Name">Der Anzeigename.</param>
/// <param name="Locations">Die Ordnerpfade.</param>
public sealed record LibraryRef(string Id, string Name, IReadOnlyList<string> Locations);

/// <summary>
/// Ermittelt die auswaehlbaren Serien-Bibliotheken und wendet die Auswahlregeln an.
/// </summary>
public static class LibraryCatalog
{
    /// <summary>
    /// Liefert alle Serien-Bibliotheken des Servers.
    /// </summary>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <returns>Die Serien-Bibliotheken.</returns>
    public static IReadOnlyList<LibraryRef> GetTvLibraries(ILibraryManager libraryManager)
    {
        ArgumentNullException.ThrowIfNull(libraryManager);

        var result = new List<LibraryRef>();

        foreach (var folder in libraryManager.GetVirtualFolders())
        {
            // Die Enum-Schreibweise von CollectionType hat sich zwischen Jellyfin-Releases
            // geaendert; der Namensvergleich bleibt unabhaengig davon korrekt.
            var collectionType = folder.CollectionType?.ToString();
            if (!string.Equals(collectionType, "tvshows", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(folder.ItemId))
            {
                continue;
            }

            result.Add(new LibraryRef(
                folder.ItemId,
                folder.Name ?? folder.ItemId,
                (folder.Locations ?? Array.Empty<string>()).ToList()));
        }

        return result
            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Prueft, ob eine Bibliothek anhand der Auswahlkonfiguration bearbeitet werden soll.
    /// </summary>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="libraryId">Die Bibliotheks-ID.</param>
    /// <returns><c>true</c>, wenn die Bibliothek bearbeitet wird.</returns>
    public static bool IsLibrarySelected(PluginConfiguration configuration, string libraryId)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (configuration.SelectedLibraryIds is null || configuration.SelectedLibraryIds.Length == 0)
        {
            return true;
        }

        return configuration.SelectedLibraryIds.Any(id =>
            string.Equals(id, libraryId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Prueft die Allow-/Ausschlussregeln fuer eine Serie.
    /// </summary>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="series">Die Serie.</param>
    /// <param name="reason">Der Grund eines Ausschlusses.</param>
    /// <returns><c>true</c>, wenn die Serie bearbeitet wird.</returns>
    public static bool IsSeriesIncluded(PluginConfiguration configuration, Series series, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(series);

        reason = null;
        var seriesId = series.Id.ToString("N");

        if (configuration.AllowedSeriesIds is { Length: > 0 }
            && !configuration.AllowedSeriesIds.Any(id => MatchesId(id, seriesId)))
        {
            reason = "Serie ist nicht in der Allowlist enthalten.";
            return false;
        }

        if (configuration.ExcludedSeriesIds is { Length: > 0 }
            && configuration.ExcludedSeriesIds.Any(id => MatchesId(id, seriesId)))
        {
            reason = "Serie steht auf der Ausschlussliste.";
            return false;
        }

        if (configuration.ExcludedSeriesNames is { Length: > 0 })
        {
            var name = series.Name ?? string.Empty;
            foreach (var pattern in configuration.ExcludedSeriesNames)
            {
                if (!string.IsNullOrWhiteSpace(pattern)
                    && name.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                {
                    reason = $"Serienname enthaelt den Ausschlussbegriff \"{pattern}\".";
                    return false;
                }
            }
        }

        return true;
    }

    private static bool MatchesId(string configured, string seriesId)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        var normalized = configured.Replace("-", string.Empty, StringComparison.Ordinal);
        return string.Equals(normalized, seriesId, StringComparison.OrdinalIgnoreCase);
    }
}
