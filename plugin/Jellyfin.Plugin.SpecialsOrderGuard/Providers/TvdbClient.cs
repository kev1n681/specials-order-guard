using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Util;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Providers;

/// <summary>
/// Client fuer die TVDB-API v4. Liefert Specials (Season 00) inklusive der
/// offiziellen <c>airsBeforeSeason</c>/<c>airsBeforeEpisode</c>/<c>airsAfterSeason</c>-Angaben.
/// </summary>
public sealed class TvdbClient
{
    private const string BaseUrl = "https://api4.thetvdb.com/v4";
    private const int MaxPages = 12;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly FileCacheStore _cache;
    private readonly HostRateLimiter _rateLimiter;
    private readonly ILogger<TvdbClient> _logger;

    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpires = DateTimeOffset.MinValue;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="TvdbClient"/>-Klasse.
    /// </summary>
    /// <param name="httpClientFactory">Die HttpClient-Factory.</param>
    /// <param name="cache">Der Cache.</param>
    /// <param name="rateLimiter">Der Rate-Limiter.</param>
    /// <param name="logger">Der Logger.</param>
    public TvdbClient(
        IHttpClientFactory httpClientFactory,
        FileCacheStore cache,
        HostRateLimiter rateLimiter,
        ILogger<TvdbClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    /// <summary>
    /// Prueft den API-Key durch einen Login-Versuch.
    /// </summary>
    /// <param name="apiKey">Der API-Key.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns><c>true</c>, wenn der Key gueltig ist.</returns>
    public async Task<bool> TestConnectionAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return false;
        }

        var token = await GetTokenAsync(apiKey, forceRefresh: true, cancellationToken).ConfigureAwait(false);
        return !string.IsNullOrEmpty(token);
    }

    /// <summary>
    /// Laedt alle Episoden einer Serie.
    /// </summary>
    /// <param name="seriesId">Die TVDB-Serien-ID.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Seriendaten oder <c>null</c>.</returns>
    public async Task<ProviderSeriesData?> GetSeriesDataAsync(
        string seriesId,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(seriesId) || string.IsNullOrWhiteSpace(configuration.TvdbApiKey))
        {
            return null;
        }

        var ttl = TimeSpan.FromHours(Math.Max(1, configuration.CacheTtlHours));
        var result = new ProviderSeriesData { ProviderSeriesId = seriesId, Source = "TVDB" };
        var page = 0;
        var anyPage = false;

        while (page < MaxPages)
        {
            var cacheKey = FileCacheStore.BuildKey("tvdb", "episodes", seriesId, page, configuration.MetadataLanguage);
            string? json = _cache.TryGet(cacheKey, ttl);

            if (json is null)
            {
                json = await FetchPageAsync(seriesId, page, configuration, cancellationToken).ConfigureAwait(false);
                if (json is null)
                {
                    break;
                }

                _cache.Set(cacheKey, json);
            }

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!TryGetData(root, out var data))
            {
                break;
            }

            if (result.Name is null)
            {
                if (JsonHelpers.GetObject(data, "series") is { } series)
                {
                    result.Name = JsonHelpers.GetString(series, "name");
                    result.Year = JsonHelpers.GetInt(series, "year");
                }
            }

            var episodes = JsonHelpers.GetArray(data, "episodes");
            if (episodes is not { } episodeArray || episodeArray.GetArrayLength() == 0)
            {
                break;
            }

            anyPage = true;
            foreach (var episode in episodeArray.EnumerateArray())
            {
                ParseEpisode(episode, result);
            }

            var links = JsonHelpers.GetObject(root, "links");
            var next = links is { } linkElement ? JsonHelpers.GetString(linkElement, "next") : null;
            if (string.IsNullOrWhiteSpace(next))
            {
                break;
            }

            page++;
        }

        return anyPage ? result : null;
    }

    /// <summary>
    /// Sucht eine Serien-ID ueber den Namen.
    /// </summary>
    /// <param name="name">Der Serienname.</param>
    /// <param name="year">Das Jahr (optional).</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Die Serien-ID oder <c>null</c>.</returns>
    public async Task<string?> FindSeriesIdAsync(
        string name,
        int? year,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(configuration.TvdbApiKey))
        {
            return null;
        }

        var ttl = TimeSpan.FromHours(Math.Max(1, configuration.CacheTtlHours));
        var cacheKey = FileCacheStore.BuildKey("tvdb", "search", name, year);
        var json = _cache.TryGet(cacheKey, ttl);

        if (json is null)
        {
            var query = Uri.EscapeDataString(name);
            var url = $"{BaseUrl}/search?query={query}&type=series";
            json = await SendAsync(url, configuration, cancellationToken).ConfigureAwait(false);
            if (json is null)
            {
                return null;
            }

            _cache.Set(cacheKey, json);
        }

        using var document = JsonDocument.Parse(json);
        if (!TryGetData(document.RootElement, out var data))
        {
            return null;
        }

        string? fallback = null;

        foreach (var item in data.EnumerateArray())
        {
            if (!string.Equals(JsonHelpers.GetString(item, "type"), "series", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var id = JsonHelpers.GetString(item, "tvdb_id", "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            fallback ??= id;

            if (year is not null && JsonHelpers.GetInt(item, "year") == year)
            {
                return id;
            }
        }

        return fallback;
    }

    private static void ParseEpisode(JsonElement episode, ProviderSeriesData result)
    {
        var model = new ProviderEpisode
        {
            ProviderEpisodeId = JsonHelpers.GetString(episode, "id"),
            Name = JsonHelpers.GetString(episode, "name"),
            Overview = JsonHelpers.GetString(episode, "overview"),
            Aired = JsonHelpers.GetDate(episode, "aired"),
            RuntimeMinutes = JsonHelpers.GetInt(episode, "runtime"),
            SeasonNumber = JsonHelpers.GetInt(episode, "seasonNumber"),
            EpisodeNumber = JsonHelpers.GetInt(episode, "number", "episodeNumber"),
            AbsoluteNumber = JsonHelpers.GetInt(episode, "absoluteNumber")
        };

        var beforeSeason = JsonHelpers.GetInt(episode, "airsBeforeSeason");
        var beforeEpisode = JsonHelpers.GetInt(episode, "airsBeforeEpisode");
        var afterSeason = JsonHelpers.GetInt(episode, "airsAfterSeason");

        if (afterSeason is int after && after > 0)
        {
            model.AirsAfter = PlacementTarget.AfterSeason(after);
        }
        else if (beforeSeason is int season && season > 0)
        {
            model.AirsBefore = PlacementTarget.BeforeEpisode(season, beforeEpisode.GetValueOrDefault(1));
        }

        if (model.SeasonNumber == 0)
        {
            result.Specials.Add(model);
        }
        else if (model.SeasonNumber is > 0)
        {
            result.Episodes.Add(model);
        }

        if (model.AbsoluteNumber is > 0)
        {
            result.AbsoluteOrder.Add(model);
        }
    }

    private async Task<string?> FetchPageAsync(
        string seriesId,
        int page,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var url = $"{BaseUrl}/series/{seriesId}/episodes/default?page={page.ToString(CultureInfo.InvariantCulture)}&short=true";
        return await SendAsync(url, configuration, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> SendAsync(
        string url,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var token = await GetTokenAsync(configuration.TvdbApiKey, forceRefresh: false, cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        try
        {
            await _rateLimiter.WaitAsync("api4.thetvdb.com", cancellationToken).ConfigureAwait(false);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var client = _httpClientFactory.CreateClient("SpecialsOrderGuard");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("TVDB-Anfrage fehlgeschlagen: {Status} fuer {Url}", response.StatusCode, url);
                return null;
            }

            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "TVDB nicht erreichbar: {Url}", url);
            return null;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "TVDB-Timeout: {Url}", url);
            return null;
        }
    }

    private async Task<string?> GetTokenAsync(string apiKey, bool forceRefresh, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return null;
        }

        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!forceRefresh && _token is not null && DateTimeOffset.UtcNow < _tokenExpires)
            {
                return _token;
            }

            await _rateLimiter.WaitAsync("api4.thetvdb.com", cancellationToken).ConfigureAwait(false);

            var client = _httpClientFactory.CreateClient("SpecialsOrderGuard");
            using var response = await client
                .PostAsJsonAsync($"{BaseUrl}/login", new { apikey = apiKey }, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("TVDB-Login fehlgeschlagen: {Status}", response.StatusCode);
                _token = null;
                return null;
            }

            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(raw);

            if (!TryGetData(document.RootElement, out var data))
            {
                _token = null;
                return null;
            }

            _token = JsonHelpers.GetString(data, "token");
            _tokenExpires = DateTimeOffset.UtcNow.AddHours(23);
            return _token;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "TVDB-Login nicht erreichbar.");
            return null;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "TVDB-Login-Timeout.");
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "TVDB-Login-Antwort nicht lesbar.");
            return null;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static bool TryGetData(JsonElement root, out JsonElement data)
    {
        data = default;

        var status = JsonHelpers.GetString(root, "status");
        if (status is not null && !string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (JsonHelpers.TryGetProperty(root, out var value, "data"))
        {
            data = value;
            return true;
        }

        return false;
    }
}
