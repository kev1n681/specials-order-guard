using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Schreibt die Airs-Werte optional in die begleitende .nfo-Datei, damit sie einen
/// Metadata-Refresh des Servers ueberleben.
/// </summary>
public sealed class NfoWriter
{
    private readonly ILogger<NfoWriter> _logger;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="NfoWriter"/>-Klasse.
    /// </summary>
    /// <param name="logger">Der Logger.</param>
    public NfoWriter(ILogger<NfoWriter> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Schreibt die Position in die NFO-Datei zur Mediendatei.
    /// </summary>
    /// <param name="mediaPath">Der Pfad der Mediendatei.</param>
    /// <param name="placement">Die zu schreibende Position.</param>
    /// <returns><c>true</c>, wenn geschrieben wurde.</returns>
    public bool TryWrite(string? mediaPath, ResolvedPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);

        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            return false;
        }

        try
        {
            var directory = Path.GetDirectoryName(mediaPath);
            if (string.IsNullOrEmpty(directory))
            {
                return false;
            }

            var nfoPath = Path.Combine(directory!, Path.GetFileNameWithoutExtension(mediaPath!) + ".nfo");

            XDocument document;
            if (File.Exists(nfoPath))
            {
                document = XDocument.Load(nfoPath);

                // XDocument.Root ist nicht zuweisbar; ein Dokument ohne Wurzel wird ergaenzt.
                if (document.Root is null)
                {
                    document.Add(new XElement("episodedetails"));
                }
            }
            else
            {
                document = new XDocument(new XElement("episodedetails"));
            }

            var root = document.Root!;
            SetOrRemove(root, "airsbefore_season", placement.AirsBeforeSeasonNumber);
            SetOrRemove(root, "airsbefore_episode", placement.AirsBeforeEpisodeNumber);
            SetOrRemove(root, "airsafter_season", placement.AirsAfterSeasonNumber);

            File.WriteAllText(
                nfoPath,
                document.ToString(SaveOptions.None),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            return true;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "NFO konnte nicht geschrieben werden: {Path}", mediaPath);
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex, "NFO nicht beschreibbar: {Path}", mediaPath);
            return false;
        }
        catch (System.Xml.XmlException ex)
        {
            _logger.LogWarning(ex, "NFO nicht lesbar: {Path}", mediaPath);
            return false;
        }
    }

    private static void SetOrRemove(XElement root, string name, int? value)
    {
        var existing = root.Element(name);
        if (existing is not null)
        {
            existing.Remove();
        }

        if (value is int number && number > 0)
        {
            root.Add(new XElement(name, number.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
