using System;
using System.Globalization;
using System.Text.Json;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Util;

/// <summary>
/// Tolerante Lesehilfen fuer <see cref="JsonElement"/>. Die externen APIs (TVDB v4, TMDB,
/// OpenAI-kompatible Endpoints) liefern je nach Endpoint/Version Zahlen als String, fehlende
/// Felder oder <c>null</c>. Diese Helfer normalisieren das, statt eine strikte
/// Deserialisierung mit POCOs zu erzwingen.
/// </summary>
public static class JsonHelpers
{
    /// <summary>
    /// Liest eine Eigenschaft unabhaengig von Gross-/Kleinschreibung.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <param name="value">Das Ergebnis.</param>
    /// <returns><c>true</c>, wenn eine passende Eigenschaft gefunden wurde.</returns>
    public static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        value = default;

        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var property in element.EnumerateObject())
        {
            foreach (var name in names)
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Liest eine Zeichenkette.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Der Wert oder <c>null</c>.</returns>
    public static string? GetString(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    /// <summary>
    /// Liest eine Ganzzahl.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Der Wert oder <c>null</c>.</returns>
    public static int? GetInt(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetInt32(out var number) ? number : (int?)Math.Round(value.GetDouble());
            case JsonValueKind.String:
                return int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Liest eine Zahl mit Nachkommastellen.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Der Wert oder <c>null</c>.</returns>
    public static double? GetDouble(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.GetDouble();
            case JsonValueKind.String:
                return double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Liest ein Datum (yyyy-MM-dd oder ISO-8601).
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Das Datum oder <c>null</c>.</returns>
    public static DateTime? GetDate(JsonElement element, params string[] names)
    {
        var raw = GetString(element, names);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (DateTime.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed;
        }

        return null;
    }

    /// <summary>
    /// Liest ein Unterobjekt.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Das Unterobjekt oder <c>null</c>.</returns>
    public static JsonElement? GetObject(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names) || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return value;
    }

    /// <summary>
    /// Liest ein Array.
    /// </summary>
    /// <param name="element">Das Element.</param>
    /// <param name="names">Die moeglichen Eigenschaftsnamen.</param>
    /// <returns>Das Array oder <c>null</c>.</returns>
    public static JsonElement? GetArray(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return value;
    }

    /// <summary>
    /// Versucht, aus einem Text ein JSON-Objekt zu extrahieren (entfernt Markdown-Fences
    /// und umgebenden Text).
    /// </summary>
    /// <param name="raw">Der Rohtext.</param>
    /// <returns>Das geparste Dokument oder <c>null</c>.</returns>
    public static JsonDocument? TryParseLoose(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var text = raw!.Trim();

        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = text.IndexOf('\n', StringComparison.Ordinal);
            if (firstNewline >= 0)
            {
                text = text[(firstNewline + 1)..];
            }

            var fence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (fence >= 0)
            {
                text = text[..fence];
            }

            text = text.Trim();
        }

        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');

        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(text[start..(end + 1)]);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
