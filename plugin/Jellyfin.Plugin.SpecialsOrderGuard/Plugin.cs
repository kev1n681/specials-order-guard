using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SpecialsOrderGuard;

/// <summary>
/// Einstiegspunkt des Plugins. Haelt die Konfiguration, den Datenordner und die
/// eingebettete Konfigurationsseite.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Stabile Plugin-GUID. Muss mit <c>build.yaml</c> uebereinstimmen.
    /// </summary>
    public const string PluginGuid = "9f3b1e7a-6c24-4d5b-b0a1-2e8d4c7f5a19";

    /// <summary>
    /// Anzeigename des Plugins.
    /// </summary>
    public const string PluginName = "SpecialsOrderGuard";

    /// <summary>
    /// Vollqualifizierter Name der eingebetteten Konfigurationsseite.
    /// </summary>
    public const string ConfigPageResource = "Jellyfin.Plugin.SpecialsOrderGuard.Web.configPage.html";

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="Plugin"/>-Klasse.
    /// </summary>
    /// <param name="applicationPaths">Server-Pfade.</param>
    /// <param name="xmlSerializer">Serializer fuer die Konfigurationsdatei.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;

        // BasePlugin stellt bereits ein DataFolderPath bereit (Assembly-Name). Der eigene
        // Ordner nutzt bewusst den Anzeigenamen, damit er zur Konfigurationsseite passt.
        var dataFolder = Path.Combine(applicationPaths.PluginConfigurationsPath, PluginName);
        SnapshotFolderPath = Path.Combine(dataFolder, "snapshots");
        CacheFolderPath = Path.Combine(dataFolder, "cache");
        ReportFilePath = Path.Combine(dataFolder, "last-report.json");

        Directory.CreateDirectory(dataFolder);
        Directory.CreateDirectory(SnapshotFolderPath);
        Directory.CreateDirectory(CacheFolderPath);
    }

    /// <summary>
    /// Gets die laufende Plugin-Instanz.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => PluginName;

    /// <inheritdoc />
    public override Guid Id => Guid.Parse(PluginGuid);

    /// <inheritdoc />
    public override string Description =>
        "Analysiert Specials (Season 00 / OVAs / Bonusfolgen) auf Vollstaendigkeit und Integritaet und " +
        "sortiert sie anschliessend automatisch ueber Jellyfins native Airs-Before-/Airs-After-Positionierung " +
        "an die richtige Stelle der Wiedergabereihenfolge.";

    /// <summary>
    /// Gets der Ordner mit den JSON-Snapshots.
    /// </summary>
    public string SnapshotFolderPath { get; }

    /// <summary>
    /// Gets der Ordner mit dem HTTP-Cache der Provider-Antworten.
    /// </summary>
    public string CacheFolderPath { get; }

    /// <summary>
    /// Gets der Pfad des zuletzt erzeugten Reports.
    /// </summary>
    public string ReportFilePath { get; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = PluginName,
            EmbeddedResourcePath = ConfigPageResource,
            EnableInMainMenu = false
        };
    }
}
