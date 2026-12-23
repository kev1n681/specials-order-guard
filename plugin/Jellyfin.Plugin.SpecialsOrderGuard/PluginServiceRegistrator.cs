using System;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Jellyfin.Plugin.SpecialsOrderGuard.Providers;
using Jellyfin.Plugin.SpecialsOrderGuard.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SpecialsOrderGuard;

/// <summary>
/// Registriert alle Plugin-Dienste im Jellyfin-DI-Container.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        ArgumentNullException.ThrowIfNull(serviceCollection);
        ArgumentNullException.ThrowIfNull(applicationHost);

        serviceCollection.AddHttpClient();

        serviceCollection.AddSingleton(_ => new FileCacheStore(RequireDataFolder(plugin => plugin.CacheFolderPath)));

        serviceCollection.AddSingleton(_ => new HostRateLimiter(
            Plugin.Instance?.Configuration.ApiMinRequestIntervalMs ?? 350));

        serviceCollection.AddSingleton(_ => new SnapshotService(
            RequireDataFolder(plugin => plugin.SnapshotFolderPath),
            () => Plugin.Instance?.Configuration.MaxSnapshotCount ?? 20));

        serviceCollection.AddSingleton<TvdbClient>();
        serviceCollection.AddSingleton<TmdbClient>();
        serviceCollection.AddSingleton<AiPlacementClient>();
        serviceCollection.AddSingleton<LocalContentAnalyzer>();
        serviceCollection.AddSingleton<NfoWriter>();
        serviceCollection.AddSingleton<SeriesScanner>();
        serviceCollection.AddSingleton<PlacementResolver>();
        serviceCollection.AddSingleton<SpecialsOrderGuardApplier>();
        serviceCollection.AddSingleton<SpecialsOrderGuardEngine>();
        serviceCollection.AddSingleton<ScanCoordinator>();
        serviceCollection.AddSingleton<RollbackService>();

        serviceCollection.AddHostedService<LibraryUpdateWatcher>();
    }

    private static string RequireDataFolder(Func<Plugin, string> selector)
    {
        var plugin = Plugin.Instance
                     ?? throw new InvalidOperationException("Die Plugin-Instanz ist noch nicht initialisiert.");

        return selector(plugin);
    }
}
