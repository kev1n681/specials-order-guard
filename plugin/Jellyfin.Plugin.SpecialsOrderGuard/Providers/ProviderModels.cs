using System;
using System.Collections.Generic;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Providers;

/// <summary>
/// Eine Episode aus Sicht eines externen Providers.
/// </summary>
public sealed class ProviderEpisode
{
    /// <summary>Gets or sets die Provider-Episoden-ID.</summary>
    public string? ProviderEpisodeId { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets das Overview.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets das Ausstrahlungsdatum.</summary>
    public DateTime? Aired { get; set; }

    /// <summary>Gets or sets die Laufzeit in Minuten.</summary>
    public int? RuntimeMinutes { get; set; }

    /// <summary>Gets or sets die Staffelnummer.</summary>
    public int? SeasonNumber { get; set; }

    /// <summary>Gets or sets die Episodennummer.</summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>Gets or sets die absolute Episodennummer.</summary>
    public int? AbsoluteNumber { get; set; }

    /// <summary>Gets or sets die Position "vor SxEy".</summary>
    public PlacementTarget? AirsBefore { get; set; }

    /// <summary>Gets or sets die Position "nach Episode SxEy".</summary>
    public PlacementTarget? AirsAfter { get; set; }

    /// <summary>
    /// Gets a value indicating whether eine explizite Position gesetzt ist.
    /// </summary>
    public bool HasExplicitPlacement => AirsBefore is { IsUsable: true } || AirsAfter is { IsUsable: true };
}

/// <summary>
/// Das komplette Serien-Datenpaket eines Providers.
/// </summary>
public sealed class ProviderSeriesData
{
    /// <summary>Gets or sets die Provider-Serien-ID.</summary>
    public string? ProviderSeriesId { get; set; }

    /// <summary>Gets or sets der Serienname.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets das Erstausstrahlungsjahr.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets die Quelle (TVDB/TMDB).</summary>
    public string Source { get; set; } = "TVDB";

    /// <summary>Gets die Specials (Season 00).</summary>
    public List<ProviderEpisode> Specials { get; } = new();

    /// <summary>Gets die regulaeren Episoden (Staffel &gt;= 1).</summary>
    public List<ProviderEpisode> Episodes { get; } = new();

    /// <summary>Gets die Episoden in absoluter Reihenfolge (falls verfuegbar).</summary>
    public List<ProviderEpisode> AbsoluteOrder { get; } = new();
}

/// <summary>
/// Ein KI-Vorschlag fuer die Position eines Specials.
/// </summary>
public sealed class AiPlacementProposal
{
    /// <summary>Gets or sets die vorgeschlagene Position.</summary>
    public PlacementTarget? Placement { get; set; }

    /// <summary>Gets or sets die Confidence.</summary>
    public double Confidence { get; set; }

    /// <summary>Gets or sets die Begruendung.</summary>
    public string? Reasoning { get; set; }

    /// <summary>Gets or sets a value indicating whether die Antwort ueberhaupt verwertbar war.</summary>
    public bool IsUsable => Placement is { IsUsable: true };
}
