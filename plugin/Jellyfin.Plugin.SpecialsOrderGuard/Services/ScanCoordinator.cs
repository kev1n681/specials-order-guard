using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Aktueller Zustand eines Scans fuer die Statusabfrage der UI.
/// </summary>
public sealed class ScanStatus
{
    /// <summary>Gets or sets a value indicating whether gerade ein Scan laeuft.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Gets or sets der Fortschritt in Prozent.</summary>
    public double Progress { get; set; }

    /// <summary>Gets or sets der aktuelle Schritt.</summary>
    public string? Step { get; set; }

    /// <summary>Gets or sets der Startzeitpunkt.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets der Endzeitpunkt.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Gets or sets die Fehlermeldung.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets a value indicating whether der laufende Scan auch anwendet.</summary>
    public bool AppliesChanges { get; set; }

    /// <summary>Gets or sets der letzte Anwendungshinweis.</summary>
    public string? LastMessage { get; set; }
}

/// <summary>
/// Startet Scans im Hintergrund und stellt Status sowie letzten Bericht bereit.
/// </summary>
public sealed class ScanCoordinator : IDisposable
{
    private readonly object _sync = new();
    private readonly SpecialsOrderGuardEngine _engine;
    private readonly ILogger<ScanCoordinator> _logger;

    private CancellationTokenSource? _cancellation;
    private Task? _current;
    private ScanReport? _report;
    private ApplyResult? _lastApplyResult;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="ScanCoordinator"/>-Klasse.
    /// </summary>
    /// <param name="engine">Die Engine.</param>
    /// <param name="logger">Der Logger.</param>
    public ScanCoordinator(SpecialsOrderGuardEngine engine, ILogger<ScanCoordinator> logger)
    {
        _engine = engine;
        _logger = logger;
        _report = engine.LoadLastReport();
    }

    /// <summary>
    /// Gets der aktuelle Status.
    /// </summary>
    public ScanStatus Status { get; } = new();

    /// <summary>
    /// Gets das Ergebnis des letzten Anwendens.
    /// </summary>
    public ApplyResult? LastApplyResult
    {
        get
        {
            lock (_sync)
            {
                return _lastApplyResult;
            }
        }
    }

    /// <summary>
    /// Liefert den letzten Bericht.
    /// </summary>
    /// <returns>Der Bericht oder <c>null</c>.</returns>
    public ScanReport? GetReport()
    {
        lock (_sync)
        {
            return _report;
        }
    }

    /// <summary>
    /// Startet einen Scan im Hintergrund.
    /// </summary>
    /// <param name="apply">Ob anschliessend angewendet werden soll.</param>
    /// <param name="force">Erzwingt das Anwenden trotz DryRun.</param>
    /// <param name="seriesIds">Optionale Einschraenkung auf Serien.</param>
    /// <param name="error">Fehlermeldung, falls der Start nicht moeglich war.</param>
    /// <returns><c>true</c>, wenn der Scan gestartet wurde.</returns>
    public bool Start(
        bool apply,
        bool force,
        IReadOnlyCollection<string>? seriesIds,
        out string? error)
    {
        lock (_sync)
        {
            if (Status.IsRunning)
            {
                error = "Es laeuft bereits ein Scan.";
                return false;
            }

            _cancellation?.Dispose();
            _cancellation = new CancellationTokenSource();

            Status.IsRunning = true;
            Status.Progress = 0d;
            Status.Step = "Startet \u2026";
            Status.Error = null;
            Status.StartedAt = DateTimeOffset.UtcNow;
            Status.FinishedAt = null;
            Status.AppliesChanges = apply;
            Status.LastMessage = null;

            var token = _cancellation.Token;
            _current = Task.Run(() => RunAsync(apply, force, seriesIds, token), CancellationToken.None);

            error = null;
            return true;
        }
    }

    /// <summary>
    /// Fuehrt einen Scan synchron aus (fuer den Scheduled Task).
    /// </summary>
    /// <param name="apply">Ob angewendet werden soll.</param>
    /// <param name="force">Erzwingt das Anwenden trotz DryRun.</param>
    /// <param name="progress">Fortschritt.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <returns>Der Bericht.</returns>
    public async Task<ScanReport> RunBlockingAsync(
        bool apply,
        bool force,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var report = await _engine
            .AnalyzeAsync(null, dryRun: !apply, progress, cancellationToken)
            .ConfigureAwait(false);

        lock (_sync)
        {
            _report = report;
        }

        if (apply)
        {
            var applyResult = await _engine.ApplyAsync(report, force, cancellationToken).ConfigureAwait(false);

            lock (_sync)
            {
                _lastApplyResult = applyResult;
            }
        }

        return report;
    }

    /// <summary>
    /// Bricht einen laufenden Scan ab.
    /// </summary>
    public void Cancel()
    {
        lock (_sync)
        {
            if (!Status.IsRunning)
            {
                return;
            }

            _cancellation?.Cancel();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cancellation?.Dispose();
    }

    private async Task RunAsync(
        bool apply,
        bool force,
        IReadOnlyCollection<string>? seriesIds,
        CancellationToken cancellationToken)
    {
        var progress = new Progress<ScanProgress>(p =>
        {
            Status.Progress = Math.Round(p.Percent, 1);
            Status.Step = p.Message;
        });

        try
        {
            var report = await _engine
                .AnalyzeAsync(seriesIds, dryRun: !apply, progress, cancellationToken)
                .ConfigureAwait(false);

            lock (_sync)
            {
                _report = report;
            }

            if (apply)
            {
                Status.Step = "Schreibe Werte \u2026";
                var applyResult = await _engine.ApplyAsync(report, force, cancellationToken).ConfigureAwait(false);

                lock (_sync)
                {
                    _lastApplyResult = applyResult;
                }

                Status.LastMessage = string.Join(" ", applyResult.Messages);
            }
            else
            {
                Status.LastMessage = $"Analyse abgeschlossen: {report.Summary.SpecialsPlanned} Specials geplant, " +
                                     $"{report.Summary.IssueCount} Befunde.";
            }
        }
        catch (OperationCanceledException)
        {
            Status.Error = "Der Scan wurde abgebrochen.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Scan fehlgeschlagen.");
            Status.Error = ex.Message;
        }
        finally
        {
            Status.IsRunning = false;
            Status.FinishedAt = DateTimeOffset.UtcNow;
            Status.Progress = 100d;
            Status.Step = null;
        }
    }
}
