using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Services;

/// <summary>
/// Kompatibilitaets-Zugriff auf <c>BaseItem.LockedFields</c>.
/// </summary>
/// <remarks>
/// Das Feld ist in Jellyfin zwischen Releases zwischen <c>Episode</c> und <c>BaseItem</c>
/// gewandert und hat dabei seinen deklarierten Typ gewechselt
/// (<c>List&lt;T&gt;</c> vs. <c>IReadOnlyList&lt;T&gt;</c>). Zusaetzlich hat der Enum-Typ
/// seinen Namespace mehrfach gewechselt. Der Zugriff laeuft deshalb vollstaendig
/// reflektionsbasiert ueber Feldnamen als Zeichenketten - dadurch bleibt das Plugin
/// unabhaengig von diesen Verschiebungen kompilierbar.
/// </remarks>
internal static class LockedFieldsAccessor
{
    private static readonly PropertyInfo? Property = typeof(BaseItem).GetProperty(
        "LockedFields",
        BindingFlags.Public | BindingFlags.Instance);

    private static readonly Type? ElementType = ResolveElementType();

    /// <summary>
    /// Gets a value indicating whether das Feld auf diesem Server verfuegbar ist.
    /// </summary>
    public static bool IsAvailable => Property is not null && ElementType is not null;

    /// <summary>
    /// Liest die aktuell gesetzten Feldsperren als Namen.
    /// </summary>
    /// <param name="item">Das Item.</param>
    /// <returns>Die Feldsperren.</returns>
    public static IReadOnlyList<string> Get(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (Property?.GetValue(item) is not IEnumerable values)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>();
        foreach (var value in values)
        {
            if (value is not null)
            {
                result.Add(value.ToString() ?? string.Empty);
            }
        }

        return result.Where(v => v.Length > 0).ToList();
    }

    /// <summary>
    /// Setzt die Feldsperren anhand ihrer Namen.
    /// </summary>
    /// <param name="item">Das Item.</param>
    /// <param name="fieldNames">Die Namen der zu sperrenden Felder.</param>
    /// <returns><c>true</c>, wenn die Sperren gesetzt werden konnten.</returns>
    public static bool Set(BaseItem item, IEnumerable<string> fieldNames)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(fieldNames);

        var property = Property;
        var elementType = ElementType;

        if (property is null || elementType is null)
        {
            return false;
        }

        var converted = new List<object>();
        foreach (var name in fieldNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Enum.TryParse(elementType, name, ignoreCase: true, out var parsed) && parsed is not null)
            {
                converted.Add(parsed);
            }
        }

        var typedList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
        foreach (var value in converted)
        {
            typedList.Add(value);
        }

        if (property.CanWrite)
        {
            property.SetValue(item, typedList);
            return true;
        }

        if (property.GetValue(item) is IList existing)
        {
            existing.Clear();
            foreach (var value in converted)
            {
                existing.Add(value);
            }

            return true;
        }

        return false;
    }

    private static Type? ResolveElementType()
    {
        var propertyType = Property?.PropertyType;
        if (propertyType is null)
        {
            return null;
        }

        if (propertyType.IsArray)
        {
            return propertyType.GetElementType();
        }

        if (propertyType.IsGenericType && propertyType.GetGenericArguments().Length == 1)
        {
            return propertyType.GetGenericArguments()[0];
        }

        var enumerableInterface = propertyType
            .GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return enumerableInterface?.GetGenericArguments()[0];
    }
}
