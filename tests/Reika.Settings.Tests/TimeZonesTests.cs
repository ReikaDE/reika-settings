// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Reika.Settings.Files;

namespace Reika.Settings.Tests;

/// <summary>The list of time zones and its search.</summary>
public sealed class TimeZonesTests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("reika-zones-").FullName;

    static readonly DateTime Winter = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    static readonly DateTime Summer = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);

    static readonly string[] Ids = ["America/New_York", "America/Los_Angeles", "America/St_Johns", "Asia/Tokyo", "Asia/Kathmandu", "Indian/Reunion", "Europe/Berlin", "Japan", "US/Eastern", "UTC", "Nowhere/Unknown"];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    Dictionary<string, string> Table()
    {
        File.WriteAllText(Path.Combine(_folder, "zone.tab"),
            "# A comment\nUS\t+404251-0740023\tAmerica/New_York\tEastern (most areas)\nUS\t+340308-1181434\tAmerica/Los_Angeles\tPacific\n"
            + "CA\t+4734-05243\tAmerica/St_Johns\tNewfoundland\nJP\t+353916+1394441\tAsia/Tokyo\nNP\t+2743+08519\tAsia/Kathmandu\n"
            + "RE\t-2052+05528\tIndian/Reunion\nDE\t+5230+01322\tEurope/Berlin\tmost of Germany\n");
        return TimeZones.Countries(_folder);
    }

    IReadOnlyList<ZoneChoice> Choices(string current = "Asia/Tokyo", string language = "en-US", DateTime? utc = null) =>
        TimeZones.Choices(Ids, Table(), current, CultureInfo.GetCultureInfo(language), utc ?? Winter);

    [Fact]
    public void ThePlacesAreByCityWithoutOldNames()
    {
        Assert.Equal(["Berlin", "Kathmandu", "Los Angeles", "New York", "Reunion", "St Johns", "Tokyo", "UTC"], Choices().Select(c => c.City));
        // The one in effect is there, whatever its name.
        Assert.Contains(Choices(current: "US/Eastern"), c => c.Id == "US/Eastern");
        // Without the table: everything the computer knows.
        Assert.Contains(TimeZones.Choices(Ids, TimeZones.Countries(Path.Combine(_folder, "none")), "UTC", CultureInfo.InvariantCulture, Winter), c => c.Id == "Japan");
    }

    [Fact]
    public void TheDifferenceIsTheOneNow()
    {
        string Offset(string id, DateTime utc) => Choices(utc: utc).Single(c => c.Id == id).OffsetText;
        Assert.Equal("UTC\u221205:00", Offset("America/New_York", Winter));
        Assert.Equal("UTC\u221204:00", Offset("America/New_York", Summer));
        Assert.Equal("UTC\u221203:30", Offset("America/St_Johns", Winter));
        Assert.Equal("UTC+05:45", Offset("Asia/Kathmandu", Winter));
        Assert.Equal("UTC+00:00", Offset("UTC", Winter));
    }

    [Theory]
    [InlineData("tok", "Asia/Tokyo")]
    [InlineData("los ang", "America/Los_Angeles")]
    [InlineData("america/new_york", "America/New_York")]
    [InlineData("réunion", "Indian/Reunion")]
    [InlineData("日本", "Asia/Tokyo")]
    [InlineData("japan", "Asia/Tokyo")]
    [InlineData("+05:45", "Asia/Kathmandu")]
    public void SearchFindsCitiesCountriesAndIds(string typed, string id) =>
        Assert.Equal(id, TimeZones.Search(Choices(language: "ja-JP"), typed)[0].Id);

    [Fact]
    public void CountriesAreInTheAppsLanguage()
    {
        ZoneChoice Nepal(string language) => Choices(language: language).Single(c => c.Id == "Asia/Kathmandu");
        Assert.Equal(("Nepal", "Nepal"), (Nepal("en-US").Country, Nepal("en-US").EnglishCountry));
        Assert.Equal(("ネパール", "Nepal"), (Nepal("ja-JP").Country, Nepal("ja-JP").EnglishCountry));
    }

    [Fact]
    public void SearchPutsCitiesThatStartSoFirst()
    {
        // "Berlin" has a "be"; "UTC" and the United States a "u".
        Assert.Equal("UTC", TimeZones.Search(Choices(), "u")[0].City);
        Assert.Empty(TimeZones.Search(Choices(), "atlantis"));
        Assert.Equal(Choices().Count, TimeZones.Search(Choices(), "  ").Count);
    }
}
