using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Util;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Providers;

/// <summary>
/// Client fuer die TMDB-API. Liefert Specials (Season 00) mit Ausstrahlungsdaten,
/// Laufzeiten und Inhaltsbeschreibungen sowie - falls vorhanden - die Episodengruppe
/// in absoluter Reihenfolge. TMDB kennt keine Airs-Before-Felder; die Position wird
/// aus der absoluten Reihenfolge bzw. dem Ausstrahlungsdatum abgeleitet.
/// </summary>
public sealed class TmdbClient
{
    private const string BaseUrl = "https://api.themoviedb.org/3";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly FileCacheStore _cache;
    private readonly HostRateLimiter _rateLimiter;
    private readonly ILogger<TmdbClient> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="TmdbClient"/>-Klasse.
    /// </summary>
    /// <param name="httpClientFactory">Die HttpClient-Factory.</param>
    /// <param name="cache">Der Cache.</param>
    /// <param name="rateLimiter">Der Rate-Limiter.</param>
    /// <param name="logger">Der Logger.</param>
    public TmdbClient(
        IHttpClientFactory httpClientFactory,
        FileCacheStore cache,
        HostRateLimiter rateLimiter,
        ILogger<TmdbClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    /// <summary>
    /// Prueft die Zugangsdaten mit einer Konfigurationsabfrage.
    /// </summary>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns><c>true</c>, wenn die Zugangsdaten funktionieren.</returns>
    public async Task<bool> TestConnectionAsync(PluginConfiguration configuration, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.TmdbApiKey))
        {
            return false;
        }

        var url = BuildUrl("/configuration", configuration, null);
        var json = await SendAsync(url, configuration, cancellationToken).ConfigureAwait(false);
        return json is not null;
    }

    /// <summary>
    /// Laedt die Seriendaten inklusive Season 00.
    /// </summary>
    /// <param name="tmdbId">Die TMDB-Serien-ID.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Seriendaten oder <c>null</c>.</returns>
    public async Task<ProviderSeriesData?> GetSeriesDataAsync(
        string tmdbId,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tmdbId) || string.IsNullOrWhiteSpace(configuration.TmdbApiKey))
        {
            return null;
        }

        var language = string.IsNullOrWhiteSpace(configuration.MetadataLanguage) ? "en-US" : configuration.MetadataLanguage;
        var result = new ProviderSeriesData { ProviderSeriesId = tmdbId, Source = "TMDB" };

        var detailJson = await GetJsonAsync(
            BuildUrl($"/tv/{tmdbId}", configuration, $"language={Uri.EscapeDataString(language)}"),
            "tv-detail",
            tmdbId,
            language,
            configuration,
            cancellationToken).ConfigureAwait(false);

        if (detailJson is null)
        {
            return null;
        }

        using (var detail = JsonDocument.Parse(detailJson))
        {
            result.Name = JsonHelpers.GetString(detail.RootElement, "name");
            var firstAir = JsonHelpers.GetDate(detail.RootElement, "first_air_date");
            result.Year = firstAir?.Year;

            if (JsonHelpers.GetArray(detail.RootElement, "seasons") is { } seasons)
            {
                foreach (var season in seasons.EnumerateArray())
                {
                    if (JsonHelpers.GetInt(season, "season_number") != 0)
                    {
                        continue;
                    }

                    var seasonNumber = 0;
                    await LoadSeasonAsync(tmdbId, seasonNumber, language, configuration, result, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }

        await LoadAbsoluteOrderAsync(tmdbId, language, configuration, result, cancellationToken).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// Sucht eine Serien-ID ueber den Namen.
    /// </summary>
    /// <param name="name">Der Serienname.</param>
    /// <param name="year">Das Jahr (optional).</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die TMDB-ID oder <c>null</c>.</returns>
    public async Task<string?> FindSeriesIdAsync(
        string name,
        int? year,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(configuration.TmdbApiKey))
        {
            return null;
        }

        var query = $"query={Uri.EscapeDataString(name)}";
        if (year is not null)
        {
            query += $"&first_air_date_year={year.Value.ToString(CultureInfo.InvariantCulture)}";
        }

        var json = await GetJsonAsync(
            BuildUrl("/search/tv", configuration, query),
            "search",
            name,
            year?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            configuration,
            cancellationToken).ConfigureAwait(false);

        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        var results = JsonHelpers.GetArray(document.RootElement, "results");
        if (results is not { } array || array.GetArrayLength() == 0)
        {
            return null;
        }

        var first = array.EnumerateArray().First();
        return JsonHelpers.GetInt(first, "id")?.ToString(CultureInfo.InvariantCulture);
    }

    private async Task LoadSeasonAsync(
        string tmdbId,
        int seasonNumber,
        string language,
        PluginConfiguration configuration,
        ProviderSeriesData result,
        CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(
            BuildUrl(
                $"/tv/{tmdbId}/season/{seasonNumber.ToString(CultureInfo.InvariantCulture)}",
                configuration,
                $"language={Uri.EscapeDataString(language)}"),
            "season",
            tmdbId,
            seasonNumber.ToString(CultureInfo.InvariantCulture),
            language,
            configuration,
            cancellationToken).ConfigureAwait(false);

        if (json is null)
        {
            return;
        }

        using var document = JsonDocument.Parse(json);
        if (JsonHelpers.GetArray(document.RootElement, "episodes") is not { } episodes)
        {
            return;
        }

        foreach (var episode in episodes.EnumerateArray())
        {
            var model = new ProviderEpisode
            {
                ProviderEpisodeId = JsonHelpers.GetInt(episode, "id")?.ToString(CultureInfo.InvariantCulture),
                Name = JsonHelpers.GetString(episode, "name"),
                Overview = JsonHelpers.GetString(episode, "overview"),
                Aired = JsonHelpers.GetDate(episode, "air_date"),
                RuntimeMinutes = JsonHelpers.GetInt(episode, "runtime"),
                SeasonNumber = JsonHelpers.GetInt(episode, "season_number") ?? seasonNumber,
                EpisodeNumber = JsonHelpers.GetInt(episode, "episode_number")
            };

            result.Specials.Add(model);
        }
    }

    private async Task LoadAbsoluteOrderAsync(
        string tmdbId,
        string language,
        PluginConfiguration configuration,
        ProviderSeriesData result,
        CancellationToken cancellationToken)
    {
        var groupsJson = await GetJsonAsync(
            BuildUrl($"/tv/{tmdbId}/episode_groups", configuration, null),
            "episode-groups",
            tmdbId,
            string.Empty,
            configuration,
            cancellationToken).ConfigureAwait(false);

        if (groupsJson is null)
        {
            return;
        }

        string? absoluteGroupId = null;

        using (var groups = JsonDocument.Parse(groupsJson))
        {
            if (JsonHelpers.GetArray(groups.RootElement, "results") is { } results)
            {
                foreach (var group in results.EnumerateArray())
                {
                    if (JsonHelpers.GetInt(group, "type") == 2)
                    {
                        absoluteGroupId = JsonHelpers.GetInt(group, "id")?.ToString(CultureInfo.InvariantCulture);
                        break;
                    }
                }
            }
        }

        if (absoluteGroupId is null)
        {
            return;
        }

        var groupJson = await GetJsonAsync(
            BuildUrl(
                $"/tv/{tmdbId}/episode_group/{absoluteGroupId}",
                configuration,
                $"language={Uri.EscapeDataString(language)}"),
            "episode-group",
            tmdbId,
            absoluteGroupId,
            configuration,
            cancellationToken).ConfigureAwait(false);

        if (groupJson is null)
        {
            return;
        }

        using var document = JsonDocument.Parse(groupJson);
        if (JsonHelpers.GetArray(document.RootElement, "groups") is not { } groupArray)
        {
            return;
        }

        foreach (var group in groupArray.EnumerateArray())
        {
            if (JsonHelpers.GetArray(group, "episodes") is not { } episodes)
            {
                continue;
            }

            foreach (var episode in episodes.EnumerateArray())
            {
                result.AbsoluteOrder.Add(new ProviderEpisode
                {
                    ProviderEpisodeId = JsonHelpers.GetInt(episode, "id")?.ToString(CultureInfo.InvariantCulture),
                    Name = JsonHelpers.GetString(episode, "name"),
                    Overview = JsonHelpers.GetString(episode, "overview"),
                    Aired = JsonHelpers.GetDate(episode, "air_date"),
                    RuntimeMinutes = JsonHelpers.GetInt(episode, "runtime"),
                    SeasonNumber = JsonHelpers.GetInt(episode, "season_number"),
                    EpisodeNumber = JsonHelpers.GetInt(episode, "episode_number"),
                    AbsoluteNumber = JsonHelpers.GetInt(episode, "order")
                });
            }
        }
    }

    private async Task<string?> GetJsonAsync(
        string url,
        string kind,
        string key,
        string variant,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var ttl = TimeSpan.FromHours(Math.Max(1, configuration.CacheTtlHours));
        var cacheKey = FileCacheStore.BuildKey("tmdb", kind, key, variant);
        var cached = _cache.TryGet(cacheKey, ttl);

        if (cached is not null)
        {
            return cached;
        }

        var json = await SendAsync(url, configuration, cancellationToken).ConfigureAwait(false);
        if (json is not null)
        {
            _cache.Set(cacheKey, json);
        }

        return json;
    }

    private async Task<string?> SendAsync(
        string url,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        try
        {
            await _rateLimiter.WaitAsync("api.themoviedb.org", cancellationToken).ConfigureAwait(false);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);

            if (configuration.TmdbUseBearerToken)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuration.TmdbApiKey);
            }

            var client = _httpClientFactory.CreateClient("SpecialsOrderGuard");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("TMDB-Anfrage fehlgeschlagen: {Status} fuer {Url}", response.StatusCode, url);
                return null;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "TMDB nicht erreichbar: {Url}", url);
            return null;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "TMDB-Timeout: {Url}", url);
            return null;
        }
    }

    private static string BuildUrl(string path, PluginConfiguration configuration, string? query)
    {
        var parts = new System.Collections.Generic.List<string>();
        if (!configuration.TmdbUseBearerToken)
        {
            parts.Add("api_key=" + Uri.EscapeDataString(configuration.TmdbApiKey));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            parts.Add(query!);
        }

        var url = BaseUrl + path;
        return parts.Count == 0 ? url : url + "?" + string.Join('&', parts);
    }
}
