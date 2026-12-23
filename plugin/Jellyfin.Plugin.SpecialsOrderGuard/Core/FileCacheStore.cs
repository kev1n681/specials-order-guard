using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Einfacher dateibasierter Cache fuer Provider-Antworten mit TTL.
/// </summary>
public sealed class FileCacheStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private readonly string _rootPath;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="FileCacheStore"/>-Klasse.
    /// </summary>
    /// <param name="rootPath">Der Wurzelordner des Caches.</param>
    public FileCacheStore(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        _rootPath = rootPath;
        Directory.CreateDirectory(_rootPath);
    }

    /// <summary>
    /// Erzeugt einen stabilen Dateinamen fuer einen Cache-Schluessel.
    /// </summary>
    /// <param name="key">Der Cache-Schluessel.</param>
    /// <returns>Der Dateiname.</returns>
    public static string HashKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        var bytes = Encoding.UTF8.GetBytes(key);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Liest einen Cache-Eintrag, falls er noch gueltig ist.
    /// </summary>
    /// <param name="key">Der Cache-Schluessel.</param>
    /// <param name="ttl">Die Gueltigkeitsdauer.</param>
    /// <returns>Der Inhalt oder <c>null</c>.</returns>
    public string? TryGet(string key, TimeSpan ttl)
    {
        var path = GetPath(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var raw = File.ReadAllText(path, Encoding.UTF8);
            var entry = JsonSerializer.Deserialize<CacheEntry>(raw, JsonOptions);
            if (entry is null)
            {
                return null;
            }

            var age = DateTimeOffset.UtcNow - entry.CreatedAt;
            if (ttl > TimeSpan.Zero && age > ttl)
            {
                return null;
            }

            return entry.Payload;
        }
        catch (IOException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Schreibt einen Cache-Eintrag.
    /// </summary>
    /// <param name="key">Der Cache-Schluessel.</param>
    /// <param name="payload">Der Inhalt.</param>
    public void Set(string key, string payload)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(payload);

        try
        {
            var entry = new CacheEntry
            {
                CreatedAt = DateTimeOffset.UtcNow,
                Payload = payload
            };

            File.WriteAllText(GetPath(key), JsonSerializer.Serialize(entry, JsonOptions), Encoding.UTF8);
        }
        catch (IOException)
        {
            // Cache ist best-effort.
        }
        catch (UnauthorizedAccessException)
        {
            // Cache ist best-effort.
        }
    }

    /// <summary>
    /// Leert den kompletten Cache.
    /// </summary>
    /// <returns>Die Anzahl entfernter Dateien.</returns>
    public int Clear()
    {
        var count = 0;
        if (!Directory.Exists(_rootPath))
        {
            return count;
        }

        foreach (var file in Directory.EnumerateFiles(_rootPath, "*.json"))
        {
            try
            {
                File.Delete(file);
                count++;
            }
            catch (IOException)
            {
                // ignorieren
            }
            catch (UnauthorizedAccessException)
            {
                // ignorieren
            }
        }

        return count;
    }

    /// <summary>
    /// Erzeugt einen Cache-Schluessel aus Bestandteilen.
    /// </summary>
    /// <param name="parts">Die Bestandteile.</param>
    /// <returns>Der Schluessel.</returns>
    public static string BuildKey(params object?[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (builder.Length > 0)
            {
                builder.Append('|');
            }

            builder.Append(Convert.ToString(part, CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private string GetPath(string key) => Path.Combine(_rootPath, HashKey(key) + ".json");

    private sealed class CacheEntry
    {
        public DateTimeOffset CreatedAt { get; set; }

        public string Payload { get; set; } = string.Empty;
    }
}

/// <summary>
/// Einfacher Drossler, der ein Mindestintervall zwischen Aufrufen an denselben Host erzwingt.
/// </summary>
public sealed class HostRateLimiter
{
    private readonly object _sync = new();
    private readonly Dictionary<string, DateTimeOffset> _lastCall =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly int _minimumIntervalMs;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="HostRateLimiter"/>-Klasse.
    /// </summary>
    /// <param name="minimumIntervalMs">Mindestabstand in Millisekunden.</param>
    public HostRateLimiter(int minimumIntervalMs)
    {
        _minimumIntervalMs = Math.Max(0, minimumIntervalMs);
    }

    /// <summary>
    /// Wartet, bis der naechste Aufruf an den Host erlaubt ist.
    /// </summary>
    /// <param name="host">Der Hostname.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Ein Task, der abgeschlossen wird, sobald der Aufruf erlaubt ist.</returns>
    public async Task WaitAsync(string host, CancellationToken cancellationToken)
    {
        if (_minimumIntervalMs == 0)
        {
            return;
        }

        TimeSpan delay;
        lock (_sync)
        {
            var now = DateTimeOffset.UtcNow;
            if (_lastCall.TryGetValue(host, out var last))
            {
                var next = last.AddMilliseconds(_minimumIntervalMs);
                delay = next > now ? next - now : TimeSpan.Zero;
            }
            else
            {
                delay = TimeSpan.Zero;
            }

            _lastCall[host] = now.Add(delay);
        }

        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }
}
