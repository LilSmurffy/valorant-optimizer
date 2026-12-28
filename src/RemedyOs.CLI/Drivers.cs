using System.CommandLine;
using RemedyOs.Hardware;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Drivers;

namespace RemedyOs.CLI;

public static partial class Program
{
    private static void AddDrivers(RootCommand root)
    {
        var check = new Option<bool>("--check") { Description = "Also ask Windows Update. Installs nothing." };
        root.Add(Command("drivers", "Show the graphics chips, their drivers and where new ones officially come from. Changes nothing.", (p, s) => DriversAsync(p, s, p.GetValue(check)), check));
    }

    private static async Task<int> DriversAsync(ParseResult parsed, RemedyOsSystem system, bool check)
    {
        var context = await DetectAsync(system);
        var adapters = await Task.Run(system.Drivers.Read);
        var search = check ? await Task.Run(system.Drivers.Updates.Search) : DriverSearch.None;
        var verdicts = DriverJudge.Judge(search.Offers, adapters, system.Drivers.Look(context));
        var (model, isLaptop) = (system.Drivers.ModelOf(context), system.Drivers.IsLaptop(context));
        if (parsed.GetValue(AsJson))
            return PrintJson(new { Adapters = adapters, WindowsUpdate = new { search.Status, search.Text, Offers = verdicts.Select(v => new { v.Offer, Version = v.Offer.Version?.ToString(), v.Fit, v.Reason, Affected = v.Affected.Select(a => a.Id) }) }, Routes = adapters.ToDictionary(a => a.Id, a => DriverRoutes.For(a, model, isLaptop)) });
        if (system.Drivers.IsPretend) Console.WriteLine("  These chips and offers are made up for the sandbox.");
        foreach (var a in adapters)
        {
            Console.WriteLine($"\n  {a.Name} ({a.Kind}, {(a.Problem == 0 ? a.State.ToString() : $"{a.State}, code {a.Problem}")})");
            Console.WriteLine($"    Driver    {a.Provider} {a.Version}{(a.MakersVersion is { } makers && makers != a.Version ? $" ({a.Provider} calls it {makers})" : "")}{(a.Date is { } d ? $" from {d:d}" : "")}, {a.Inf}{(a.Signer is { } signer ? $", signed by {signer}" : "")}");
            if (a.VendorId.Length > 0) Console.WriteLine($"    Device    vendor {a.VendorId}, chip {a.DeviceId}, model {a.SubsystemId}");
            if (a.Screens.Count > 0) Console.WriteLine($"    Screens   {string.Join(", ", a.Screens)}");
            foreach (var route in DriverRoutes.For(a, model, isLaptop)) Console.WriteLine($"    {route.Source,-9} {route.Url}");
        }
        Console.WriteLine($"\n  Windows Update: {(search.Status == SourceStatus.Offer && verdicts.Count == 0 ? "has drivers for other devices, and none for the graphics." : search.Status == SourceStatus.Offer ? "" : search.Text)}{(check ? "" : " Add --check to ask it.")}");
        foreach (var v in verdicts) Console.WriteLine($"    {v.Offer.Title}\n      {v.Fit}: {v.Reason}");
        return Ok;
    }
}
