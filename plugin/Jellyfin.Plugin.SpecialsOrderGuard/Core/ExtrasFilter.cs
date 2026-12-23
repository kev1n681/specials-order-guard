using System;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Filter fuer reine Zusatzinhalte (Trailer, Teaser, Recaps, Making-ofs), die bei der
/// Vollstaendigkeitspruefung nicht als fehlend gelten sollen.
/// </summary>
public sealed class ExtrasFilter
{
    private readonly Regex? _regex;

    /// <summary>
    /// Initialisiert eine neue Instanz der <see cref="ExtrasFilter"/>-Klasse.
    /// </summary>
    /// <param name="enabled">Ob der Filter aktiv ist.</param>
    /// <param name="pattern">Das Regex-Muster.</param>
    public ExtrasFilter(bool enabled, string? pattern)
    {
        if (!enabled || string.IsNullOrWhiteSpace(pattern))
        {
            return;
        }

        try
        {
            _regex = new Regex(
                pattern!,
                RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(2));
        }
        catch (ArgumentException)
        {
            _regex = null;
        }
    }

    /// <summary>
    /// Gets a value indicating whether der Filter aktiv ist.
    /// </summary>
    public bool IsEnabled => _regex is not null;

    /// <summary>
    /// Erzeugt einen deaktivierten Filter.
    /// </summary>
    /// <returns>Der deaktivierte Filter.</returns>
    public static ExtrasFilter Disabled() => new(false, null);

    /// <summary>
    /// Prueft, ob ein Titel als Extra gilt.
    /// </summary>
    /// <param name="title">Der Titel.</param>
    /// <returns><c>true</c>, wenn der Titel ein Extra ist.</returns>
    public bool IsExtra(string? title)
    {
        if (_regex is null || string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        try
        {
            return _regex.IsMatch(title!);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
