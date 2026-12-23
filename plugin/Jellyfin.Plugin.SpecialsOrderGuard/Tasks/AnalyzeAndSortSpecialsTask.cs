using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.SpecialsOrderGuard.Services;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Tasks;

/// <summary>
/// Scheduled Task: prueft und sortiert Specials automatisch.
/// </summary>
public sealed class AnalyzeAndSortSpecialsTask : IScheduledTask
{
    private readonly ScanCoordinator _coordinator;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="AnalyzeAndSortSpecialsTask"/>-Klasse.
    /// </summary>
    /// <param name="coordinator">Der Scan-Koordinator.</param>
    public AnalyzeAndSortSpecialsTask(ScanCoordinator coordinator)
    {
        _coordinator = coordinator;
    }

    /// <inheritdoc />
    public string Name => "Specials pruefen & sortieren";

    /// <inheritdoc />
    public string Key => "SpecialsOrderGuardAnalyzeAndSort";

    /// <inheritdoc />
    public string Description =>
        "Analysiert alle ausgewaehlten Serien auf Vollstaendigkeit ihrer Specials und sortiert sie " +
        "anschliessend an die korrekte Stelle der Wiedergabereihenfolge. Es wird nur geschrieben, " +
        "wenn der DryRun-Modus deaktiviert ist.";

    /// <inheritdoc />
    public string Category => "SpecialsOrderGuard";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
    {
        new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(12).Ticks
        }
    };

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);

        var configuration = Plugin.Instance?.Configuration;
        var apply = configuration is not null && configuration.AutoApply && !configuration.DryRun;

        var mapped = new Progress<ScanProgress>(p => progress.Report(Math.Clamp(p.Percent, 0d, 100d)));

        await _coordinator
            .RunBlockingAsync(apply, force: false, mapped, cancellationToken)
            .ConfigureAwait(false);

        progress.Report(100d);
    }
}
