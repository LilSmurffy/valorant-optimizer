using System.Globalization;
using System.Xml.Linq;

namespace RemedyOs.Management;

/// <param name="ToDesktop">Until the desktop appeared.</param>
/// <param name="Total">Until Windows had calmed down.</param>
public sealed record StartTime(DateTimeOffset Started, TimeSpan ToDesktop, TimeSpan Total);

/// <summary>How long Windows took to start, from its own diagnostics log. Only administrators may read it.</summary>
public static class StartTimes
{
    public static async Task<IReadOnlyList<StartTime>> ReadAsync(int count = 10)
    {
        return await WindowsLog.QueryAsync("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[(EventID=100)]]", count) is { } text ? Parse(text) : throw new UnauthorizedAccessException("Windows shows its start times only to administrators.");
    }

    public static IReadOnlyList<StartTime> Parse(string xml)
    {
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        var list = new List<StartTime>();
        foreach (var item in XDocument.Parse(xml).Descendants(ns + "Event"))
        {
            var data = item.Descendants(ns + "Data").Where(d => d.Attribute("Name") is not null).DistinctBy(d => d.Attribute("Name")!.Value).ToDictionary(d => d.Attribute("Name")!.Value, d => d.Value);
            if (data.TryGetValue("BootStartTime", out var at) && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, out var started)
                && data.TryGetValue("MainPathBootTime", out var main) && int.TryParse(main, CultureInfo.InvariantCulture, out var desktop)
                && data.TryGetValue("BootTime", out var all) && int.TryParse(all, CultureInfo.InvariantCulture, out var total))
                list.Add(new(started, TimeSpan.FromMilliseconds(desktop), TimeSpan.FromMilliseconds(total)));
        }
        return list;
    }
}
