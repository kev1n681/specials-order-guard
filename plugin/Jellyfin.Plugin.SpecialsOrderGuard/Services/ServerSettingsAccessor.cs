using System;
using System.Linq;
using System.Reflection;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Kompatibilitaets-Zugriff auf die Server-Konfiguration.
/// </summary>
/// <remarks>
/// In Jellyfin 12 gibt es <c>IServerConfigurationManager.GetConfiguration()</c> ohne
/// Parameter nicht mehr; die Konfiguration wird dort ueber einen Schluessel bezogen.
/// Welche Form ein Server anbietet, wird zur Laufzeit ueber Reflexion ermittelt - dadurch
/// bleibt das Plugin gegen beide Varianten kompilierbar.
/// </remarks>
internal static class ServerSettingsAccessor
{
    private const string SettingName = "DisplaySpecialsWithinSeasons";

    private static readonly string[] ConfigurationKeys = { "system", "server", "config" };

    /// <summary>
    /// Aktiviert <c>DisplaySpecialsWithinSeasons</c>, sofern die Einstellung erreichbar ist.
    /// </summary>
    /// <param name="configurationManager">Der Konfigurationsmanager des Servers.</param>
    /// <param name="logger">Der Logger.</param>
    /// <returns><c>true</c>, wenn die Einstellung aktiviert wurde.</returns>
    public static bool TryEnableDisplaySpecialsWithinSeasons(
        IServerConfigurationManager configurationManager,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(configurationManager);
        ArgumentNullException.ThrowIfNull(logger);

        var configuration = FindServerConfiguration(configurationManager);
        if (configuration is null)
        {
            logger.LogWarning(
                "Server-Konfiguration ist auf diesem Server nicht lesbar - {Setting} bleibt unveraendert.",
                SettingName);
            return false;
        }

        if (configuration.DisplaySpecialsWithinSeasons)
        {
            return false;
        }

        configuration.DisplaySpecialsWithinSeasons = true;
        configurationManager.SaveConfiguration();
        return true;
    }

    private static ServerConfiguration? FindServerConfiguration(IServerConfigurationManager configurationManager)
    {
        var type = configurationManager.GetType();

        // Variante A: eine Eigenschaft liefert die Konfiguration direkt.
        var property = type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(p => p.GetIndexParameters().Length == 0
                                 && typeof(ServerConfiguration).IsAssignableFrom(p.PropertyType));

        if (property?.GetValue(configurationManager) is ServerConfiguration fromProperty)
        {
            return fromProperty;
        }

        // Generische Varianten (GetConfiguration<T>(...)) koennen nicht spaet gebunden
        // aufgerufen werden und werden darum ausgelassen.
        var getConfigurationMethods = type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == "GetConfiguration" && !m.IsGenericMethodDefinition)
            .ToList();

        // Variante B: parameterloses GetConfiguration() (aeltere Releases).
        var parameterless = getConfigurationMethods.FirstOrDefault(m => m.GetParameters().Length == 0);
        if (parameterless?.Invoke(configurationManager, null) is ServerConfiguration fromParameterless)
        {
            return fromParameterless;
        }

        // Variante C: schluesselbasiertes GetConfiguration(string) (Jellyfin 12).
        var keyed = getConfigurationMethods.FirstOrDefault(m =>
            m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string));

        if (keyed is null)
        {
            return null;
        }

        foreach (var key in ConfigurationKeys)
        {
            try
            {
                if (keyed.Invoke(configurationManager, new object?[] { key }) is ServerConfiguration fromKey)
                {
                    return fromKey;
                }
            }
            catch (TargetInvocationException)
            {
                // Schluessel auf diesem Server unbekannt - naechsten Kandidaten probieren.
            }
        }

        return null;
    }
}
