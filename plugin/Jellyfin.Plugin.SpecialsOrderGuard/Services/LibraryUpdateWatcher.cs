using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Optionaler Hook: startet nach Library-Aenderungen (entprellt) automatisch einen Scan.
/// </summary>
public sealed class LibraryUpdateWatcher : IHostedService, IDisposable
{
    private readonly ILibraryManager _libraryManager;
    private readonly ScanCoordinator _coordinator;
    private readonly ILogger<LibraryUpdateWatcher> _logger;

    private Timer? _timer;
    private bool _disposed;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="LibraryUpdateWatcher"/>-Klasse.
    /// </summary>
    /// <param name="libraryManager">Der Library-Manager.</param>
    /// <param name="coordinator">Der Scan-Koordinator.</param>
    /// <param name="logger">Der Logger.</param>
    public LibraryUpdateWatcher(
        ILibraryManager libraryManager,
        ScanCoordinator coordinator,
        ILogger<LibraryUpdateWatcher> logger)
    {
        _libraryManager = libraryManager;
        _coordinator = coordinator;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded += OnItemChanged;
        _libraryManager.ItemUpdated += OnItemChanged;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded -= OnItemChanged;
        _libraryManager.ItemUpdated -= OnItemChanged;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer?.Dispose();
    }

    private void OnItemChanged(object? sender, ItemChangeEventArgs e)
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null || !configuration.AutoScanAfterLibraryUpdate)
        {
            return;
        }

        var debounce = TimeSpan.FromMinutes(Math.Clamp(configuration.AutoScanDebounceMinutes, 1, 240));

        try
        {
            _timer ??= new Timer(_ => RunScan(), null, Timeout.Infinite, Timeout.Infinite);
            _timer.Change(debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Shutdown laeuft bereits.
        }
    }

    private void RunScan()
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null || !configuration.AutoScanAfterLibraryUpdate)
        {
            return;
        }

        if (_coordinator.Status.IsRunning)
        {
            _logger.LogInformation("Automatischer Scan uebersprungen - es laeuft bereits einer.");
            return;
        }

        var apply = configuration.AutoApply && !configuration.DryRun;

        if (_coordinator.Start(apply, force: false, seriesIds: null, out var error))
        {
            _logger.LogInformation(
                "Automatischer Scan nach Library-Aenderung gestartet (anwenden: {Apply}).",
                apply);
        }
        else if (error is not null)
        {
            _logger.LogWarning("Automatischer Scan nicht gestartet: {Error}", error);
        }
    }
}
