using System.CommandLine;
using RemedyOs.Hardware;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Drivers;

namespace RemedyOs.CLI;

public static partial class Program
{
    private static void AddDrivers(RootCommand root)
    {
        var check = new Option<bool>("--check") { Description = "Also ask Windows Update, NVIDIA and Intel. Installs nothing." };
        root.Add(Command("drivers", "Show the devices, their drivers and what is offered for them. Changes nothing.", (p, s) => DriversAsync(p, s, p.GetValue(check)), check));
    }

    private static async Task<int> DriversAsync(ParseResult parsed, RemedyOsSystem system, bool check)
    {
        var context = await DetectAsync(system);
        var (adapters, others) = await Task.Run(() => (system.Drivers.Read(), system.Drivers.ReadOthers()));
        IReadOnlyList<DisplayAdapter> all = [.. adapters, .. others];
        var (model, isLaptop) = (system.Drivers.ModelOf(context), system.Drivers.IsLaptop(context));
        var asking = check ? system.Drivers.Packages.SearchAsync(all, isLaptop, CancellationToken.None) : null;
        var search = check ? await Task.Run(system.Drivers.Updates.Search) : DriverSearch.None;
        var makers = asking is null ? new Dictionary<string, DriverSearch>() : await asking;
        var verdicts = DriverJudge.Judge([.. search.Offers, .. makers.Values.SelectMany(m => m.Offers)], all, system.Drivers.Look(context));
        if (parsed.GetValue(AsJson))
            return PrintJson(new
            {
                Adapters = adapters, Others = others, WindowsUpdate = new { search.Status, search.Text }, Makers = makers.ToDictionary(m => m.Key, m => new { m.Value.Status, m.Value.Text }),
                Offers = verdicts.Select(v => new { v.Offer, Version = v.Offer.Version?.ToString(), v.Fit, v.Reason, Affected = v.Affected.Select(a => a.Id) }),
            });
        if (system.Drivers.IsPretend) Console.WriteLine("  These chips and offers are made up for the sandbox.");
        foreach (var a in adapters)
        {
            Console.WriteLine($"\n  {a.Name} ({a.Kind}, {(a.Problem == 0 ? a.State.ToString() : $"{a.State}, code {a.Problem}")})");
            Console.WriteLine($"    Driver    {a.Provider} {a.Version}{(a.MakersVersion is { } own && own != a.Version ? $" ({a.Provider} calls it {own})" : "")}{(a.Date is { } d ? $" from {d:d}" : "")}, {a.Inf}{(a.Signer is { } signer ? $", signed by {signer}" : "")}");
            if (a.VendorId.Length > 0) Console.WriteLine($"    Device    vendor {a.VendorId}, chip {a.DeviceId}, model {a.SubsystemId}");
            if (a.Screens.Count > 0) Console.WriteLine($"    Screens   {string.Join(", ", a.Screens)}");
            if (DriverRoutes.For(a, model, isLaptop) is { } route) Console.WriteLine($"    PC maker  {route.Url}");
        }
        Console.WriteLine("\n  Other devices with a driver of their own:");
        foreach (var d in others.Where(d => d.Problem == DisplayAdapters.NoDriver || d.Provider.Length > 0 && !d.Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine($"    {(d.Class.Length > 0 ? d.Class : "?"),-14} {d.Name}: {(d.Problem == DisplayAdapters.NoDriver ? "no driver" : $"{d.Provider} {d.Version}")}");
        Console.WriteLine($"\n  Windows Update: {(search.Status == SourceStatus.Offer && verdicts.Count == 0 ? "has drivers, but none for a device of this PC that needs one." : search.Status == SourceStatus.Offer ? "" : search.Text)}{(check ? "" : " Add --check to ask it.")}");
        foreach (var (maker, answer) in makers) Console.WriteLine($"  {maker}: {(answer.Offers.Count > 0 ? string.Join(", ", answer.Offers.Select(o => o.Title)) : answer.Text)}");
        foreach (var v in verdicts) Console.WriteLine($"    {v.Offer.Title}\n      {v.Fit}: {v.Reason}");
        return Ok;
    }
}
