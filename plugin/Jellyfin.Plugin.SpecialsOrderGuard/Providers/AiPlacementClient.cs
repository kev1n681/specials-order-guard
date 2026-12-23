using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Util;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Providers;

/// <summary>
/// Client fuer OpenAI-kompatible Endpoints (/chat/completions). Wird nur aufgerufen,
/// wenn TVDB und TMDB keine eindeutige Position liefern.
/// </summary>
public sealed class AiPlacementClient
{
    private const string SystemPrompt =
        "Du bist ein Assistent fuer Jellyfin-Mediatheken. Du entscheidest, an welcher Stelle " +
        "der Wiedergabereihenfolge eine Special-Folge (Season 00 / OVA / Bonusfolge) eingeordnet werden muss. " +
        "Antworte ausschliesslich mit einem JSON-Objekt in genau diesem Schema: " +
        "{\"targetType\":\"before_episode|after_episode|after_season|unknown\",\"season\":<ganze Zahl>,\"episode\":<ganze Zahl oder null>,\"confidence\":<0..1>,\"reasoning\":\"<kurze Begruendung>\"}. " +
        "Wenn du unsicher bist, setze targetType auf \"unknown\" und confidence unter 0.5. Keine Erklaerungen ausserhalb des JSON.";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AiPlacementClient> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="AiPlacementClient"/>-Klasse.
    /// </summary>
    /// <param name="httpClientFactory">Die HttpClient-Factory.</param>
    /// <param name="logger">Der Logger.</param>
    public AiPlacementClient(IHttpClientFactory httpClientFactory, ILogger<AiPlacementClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// Prueft die Erreichbarkeit des Endpoints mit einer Minimalanfrage.
    /// </summary>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns><c>true</c>, wenn der Endpoint antwortet.</returns>
    public async Task<bool> TestConnectionAsync(PluginConfiguration configuration, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.AiBaseUrl))
        {
            return false;
        }

        try
        {
            var client = CreateClient(configuration);
            var body = BuildRequest(configuration, "Antworte mit {\"targetType\":\"unknown\",\"season\":0,\"episode\":null,\"confidence\":0,\"reasoning\":\"test\"}.");

            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(BuildEndpoint(configuration), content, cancellationToken)
                .ConfigureAwait(false);

            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "KI-Endpoint nicht erreichbar.");
            return false;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "KI-Endpoint-Timeout.");
            return false;
        }
    }

    /// <summary>
    /// Fragt die KI nach der Position eines Specials.
    /// </summary>
    /// <param name="seriesName">Der Serienname.</param>
    /// <param name="candidate">Das Special.</param>
    /// <param name="regularEpisodes">Die regulaeren Episoden mit Ausstrahlungsdaten.</param>
    /// <param name="configuration">Die Konfiguration.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der Vorschlag oder <c>null</c>.</returns>
    public async Task<AiPlacementProposal?> ProposePlacementAsync(
        string seriesName,
        SpecialCandidate candidate,
        IReadOnlyDictionary<EpisodeSlot, DateTime?> regularEpisodes,
        PluginConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.AiBaseUrl) || string.IsNullOrWhiteSpace(configuration.AiModel))
        {
            return null;
        }

        try
        {
            var client = CreateClient(configuration);
            var body = BuildRequest(configuration, BuildUserPrompt(seriesName, candidate, regularEpisodes));

            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(BuildEndpoint(configuration), content, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("KI-Anfrage fehlgeschlagen: {Status}", response.StatusCode);
                return null;
            }

            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseProposal(raw);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "KI-Endpoint nicht erreichbar.");
            return null;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "KI-Endpoint-Timeout.");
            return null;
        }
    }

    /// <summary>
    /// Parst die Antwort eines OpenAI-kompatiblen Endpoints.
    /// </summary>
    /// <param name="raw">Die Rohantwort.</param>
    /// <returns>Der Vorschlag oder <c>null</c>.</returns>
    public static AiPlacementProposal? ParseProposal(string? raw)
    {
        using var envelope = JsonHelpers.TryParseLoose(raw);
        if (envelope is null)
        {
            return null;
        }

        string? messageContent = null;

        if (JsonHelpers.GetArray(envelope.RootElement, "choices") is { } choices)
        {
            foreach (var choice in choices.EnumerateArray())
            {
                if (JsonHelpers.GetObject(choice, "message") is { } message)
                {
                    messageContent = JsonHelpers.GetString(message, "content");
                }

                if (messageContent is not null)
                {
                    break;
                }
            }
        }

        var payload = messageContent ?? raw;
        using var proposal = JsonHelpers.TryParseLoose(payload);
        if (proposal is null)
        {
            return null;
        }

        var root = proposal.RootElement;
        var targetType = JsonHelpers.GetString(root, "targetType", "target_type", "type");
        var season = JsonHelpers.GetInt(root, "season", "seasonNumber");
        var episode = JsonHelpers.GetInt(root, "episode", "episodeNumber");
        var confidence = JsonHelpers.GetDouble(root, "confidence") ?? 0d;
        var reasoning = JsonHelpers.GetString(root, "reasoning", "reason");

        PlacementTarget? placement = targetType?.ToLowerInvariant() switch
        {
            "before_episode" => season is int s1 ? PlacementTarget.BeforeEpisode(s1, episode.GetValueOrDefault(1)) : null,
            "after_episode" => season is int s2 ? PlacementTarget.AfterEpisode(s2, episode.GetValueOrDefault(0)) : null,
            "after_season" => season is int s3 ? PlacementTarget.AfterSeason(s3) : null,
            _ => null
        };

        return new AiPlacementProposal
        {
            Placement = placement,
            Confidence = Math.Clamp(confidence, 0d, 1d),
            Reasoning = reasoning
        };
    }

    private static string BuildUserPrompt(
        string seriesName,
        SpecialCandidate candidate,
        IReadOnlyDictionary<EpisodeSlot, DateTime?> regularEpisodes)
    {
        var builder = new StringBuilder();
        builder.Append("Serie: ").Append(seriesName).Append('\n');
        builder.Append("Special-Titel: ").Append(candidate.Title).Append('\n');

        if (candidate.PremiereDate is DateTime premiere)
        {
            builder.Append("Ausstrahlung des Specials: ")
                .Append(premiere.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(candidate.Overview))
        {
            builder.Append("Inhalt des Specials: ").Append(Trim(candidate.Overview!, 600)).Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(candidate.SubtitleSnippet))
        {
            builder.Append("Untertitel-Auszug: ").Append(Trim(candidate.SubtitleSnippet!, 600)).Append('\n');
        }

        builder.Append("\nRegulaere Episoden (SxxExx, Ausstrahlung):\n");

        foreach (var entry in regularEpisodes
                     .Where(e => e.Key.Season > 0)
                     .OrderBy(e => e.Key.Season)
                     .ThenBy(e => e.Key.Episode)
                     .Take(400))
        {
            builder.Append("  ")
                .Append(entry.Key.ToString())
                .Append("  ")
                .Append(entry.Value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "unbekannt")
                .Append('\n');
        }

        builder.Append("\nWo muss dieses Special in die Wiedergabereihenfolge? Antworte nur mit JSON.");
        return builder.ToString();
    }

    private static string Trim(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private HttpClient CreateClient(PluginConfiguration configuration)
    {
        var client = _httpClientFactory.CreateClient("SpecialsOrderGuard");
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(configuration.AiTimeoutSeconds, 10, 900));

        if (!string.IsNullOrWhiteSpace(configuration.AiApiKey))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", configuration.AiApiKey);
        }

        return client;
    }

    private static string BuildEndpoint(PluginConfiguration configuration)
    {
        var baseUrl = configuration.AiBaseUrl.TrimEnd('/');
        return baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : baseUrl + "/chat/completions";
    }

    private static string BuildRequest(PluginConfiguration configuration, string userPrompt)
    {
        var payload = new Dictionary<string, object?>
        {
            ["model"] = configuration.AiModel,
            ["temperature"] = 0.1d,
            ["response_format"] = new Dictionary<string, object?> { ["type"] = "json_object" },
            ["messages"] = new List<Dictionary<string, object?>>
            {
                new() { ["role"] = "system", ["content"] = SystemPrompt },
                new() { ["role"] = "user", ["content"] = userPrompt }
            }
        };

        return JsonSerializer.Serialize(payload);
    }
}
