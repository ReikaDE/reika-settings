// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace Reika.Settings.Files;

/// <summary>A time zone to choose.</summary>
/// <param name="Id">Its ID, such as <c>Asia/Tokyo</c>.</param>
/// <param name="City">The place in its ID, in English.</param>
/// <param name="Country">Its country in the app's language; empty if it has none.</param>
/// <param name="EnglishCountry">Its country in English, for search.</param>
/// <param name="Offset">Its difference from UTC now.</param>
sealed record ZoneChoice(string Id, string City, string Country, string EnglishCountry, TimeSpan Offset)
{
    public string OffsetText => TimeZones.Text(Offset);

    /// <summary>What a screen reader says of the row.</summary>
    public override string ToString() => Country.Length > 0 ? $"{City}, {Country}, {OffsetText}" : $"{City}, {OffsetText}";
}

/// <summary>
/// The time zones as places: the database's table (<c>zone.tab</c>) says
/// which country each belongs to. Old names of the same zones, which only
/// the system's list has, are left out.
/// </summary>
static class TimeZones
{
    /// <summary>The country codes by zone ID; empty without the table.</summary>
    public static Dictionary<string, string> Countries(string folder)
    {
        var countries = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var line in File.ReadLines(Path.Combine(folder, "zone.tab")))
            {
                // Code, coordinates, ID, and sometimes a comment.
                if (!line.StartsWith('#') && line.Split('\t') is [var code, _, var id, ..])
                    countries.TryAdd(id, code);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"time zones: {e.Message}");
        }
        return countries;
    }

    /// <summary>The place in an ID, as "Los Angeles".</summary>
    public static string City(string id) => id[(id.LastIndexOf('/') + 1)..].Replace('_', ' ');

    /// <summary>A difference from UTC as "UTC+09:00", with the minus sign of the guide.</summary>
    public static string Text(TimeSpan offset) =>
        string.Create(CultureInfo.InvariantCulture, $"UTC{(offset < TimeSpan.Zero ? '\u2212' : '+')}{offset.Duration():hh\\:mm}");

    /// <summary>The difference from UTC at a time; null for a zone this computer does not know.</summary>
    public static TimeSpan? Offset(string id, DateTime utc)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id).GetUtcOffset(utc);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>The choices by city, from the system's IDs. Slow (it reads every zone): not for the UI thread.</summary>
    /// <param name="ids">The IDs the system takes.</param>
    /// <param name="countries">The table (<see cref="Countries"/>).</param>
    /// <param name="current">The zone in effect, which is always there.</param>
    /// <param name="culture">The language of the countries.</param>
    /// <param name="utc">The time for the differences from UTC.</param>
    public static IReadOnlyList<ZoneChoice> Choices(IEnumerable<string> ids, IReadOnlyDictionary<string, string> countries, string current, CultureInfo culture, DateTime utc)
    {
        var names = new Dictionary<string, (string Name, string English)>(StringComparer.Ordinal);
        var choices = new List<ZoneChoice>();
        foreach (var id in ids.Append(current).Distinct(StringComparer.Ordinal))
        {
            var code = countries.GetValueOrDefault(id, "");
            if (id.Length == 0 || (countries.Count > 0 && code.Length == 0 && id != "UTC" && id != current) || Offset(id, utc) is not { } offset)
                continue;
            if (!names.TryGetValue(code, out var name))
                names[code] = name = (Name(code, culture), Name(code, CultureInfo.InvariantCulture));
            choices.Add(new ZoneChoice(id, City(id), name.Name, name.English, offset));
        }
        return [.. choices.OrderBy(c => c.City, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id, StringComparer.Ordinal)];
    }

    /// <summary>A country's name in a language; English for the invariant culture.</summary>
    static string Name(string code, CultureInfo culture)
    {
        if (code.Length == 0)
            return "";
        var language = culture.Name.Length == 0 ? "en" : culture.TwoLetterISOLanguageName;
        try
        {
            // .NET's "display name" of a country is in the country's own
            // language here; the native name for a language is in that one.
            return new RegionInfo($"{language}-{code}").NativeName;
        }
        catch (ArgumentException)
        {
            return code;
        }
    }

    /// <summary>The choices for what was typed: those whose city starts with it first.</summary>
    public static IReadOnlyList<ZoneChoice> Search(IReadOnlyList<ZoneChoice> choices, string typed)
    {
        var query = typed.Trim();
        if (query.Length == 0)
            return choices;
        var starts = choices.Where(c => Found(c.City, query) == 0).ToList();
        var contain = choices.Except(starts).Where(c => Found(c.City, query) > 0 || Found(c.Country, query) >= 0
            || Found(c.EnglishCountry, query) >= 0 || Found(c.Id.Replace('_', ' '), query.Replace('_', ' ')) >= 0 || Found(c.OffsetText, query) >= 0);
        return [.. starts, .. contain];
    }

    // Without accents and case: "reunion" finds Réunion.
    static int Found(string text, string query) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
}
