using System.CommandLine;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Optimization.Drivers;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.CLI;

public enum SyntheticTest { Cpu, Memory, Storage, Gpu }

public enum ListKind { Services, Tasks, Startup, Features, Apps, NewAccountApps, Programs, Network, Drives, Processes, StartTimes, Changed }

public static partial class Program
{
    private static void AddManagement(RootCommand root, Option<bool> yes, Option<bool> pointFirst)
    {
        var what = new Argument<ListKind>("what") { Description = "What to list." };
        var list = new Command("list", "Show services, tasks, startup apps, features, apps, network, drives and more. Changes nothing.") { what };
        list.SetAction((p, _) => ListAsync(p, new RemedyOsSystem(p.GetValue(Sandbox)), p.GetValue(what)));
        root.Add(list);

        var kind = new Option<ItemKind>("--kind") { Description = "Service, Task, Startup, Feature, Provisioned, Dns, PageFile, RegistryValue, RegistryKey, PowerSetting, PowerPlan, ActivePlan or BootOption.", Required = true };
        var target = new Option<string>("--target") { Description = "Which one, as 'list --json' shows it.", Required = true };
        var value = new Option<string?>("--value") { Description = "The new state, for example Manual or Disabled. Leave it out to remove a registry value." };
        root.Add(Command("set", "Change one service, task, startup app, feature, DNS or registry value. The original is saved first.", async (p, s) =>
        {
            var change = new ItemChange(p.GetValue(kind), p.GetValue(target)!, p.GetValue(value), p.GetValue(target)!);
            if (s.Manage.Items.Refuse(change) is { } why) throw new InvalidOperationException(why);
            if (!Confirm($"{change.Label}: {ItemEngine.Show(s.Manage.Items.Read(change.Id))} → {ItemEngine.Show(change.Value)}. Continue?", p.GetValue(yes))) { Console.WriteLine("Nothing was changed."); return Ok; }
            if (p.GetValue(pointFirst)) await RequireRestorePointAsync(s);
            return Report(p, await Coordinator(s).ApplyItemsAsync([change]));
        }, kind, target, value, yes, pointFirst));

        var output = new Option<DirectoryInfo?>("--folder") { Description = "Where to write it. Default: Documents\\RemedyOs." };
        var compare = new Option<FileInfo?>("--compare") { Description = "Show what is different from an earlier snapshot, instead of taking one." };
        var goBack = new Option<FileInfo?>("--restore") { Description = "Go back to an earlier snapshot. Shows the list first." };
        root.Add(Command("snapshot", "Save how services, tasks, startup apps, features, DNS, the page file and the registry values of tweaks are now.", (p, s) => p.GetValue(goBack) is { } file ? GoBackAsync(p, s, file, p.GetValue(yes), p.GetValue(pointFirst)) : SnapshotAsync(p, s, p.GetValue(output), p.GetValue(compare)), output, compare, goBack, yes, pointFirst));
        root.Add(Command("restore-point", "Ask Windows to make a restore point.", async (p, s) => Report(p, [await Coordinator(s).CreateRestorePointAsync()])));

        var check = new Option<RepairStep>("--step") { Required = true, Description = string.Join(" ", WindowsRepair.Steps.Select(s => $"{s.Step}: {s.Title}.")) };
        root.Add(Command("windows", "Let Windows check or repair its own files, with DISM and SFC. Asks for administrator rights.", (p, s) => RepairWindowsAsync(p, s, p.GetValue(check), p.GetValue(yes)), check, yes));

        var host = new Argument<string>("target") { Description = "A name or address, for example 1.1.1.1." };
        var ping = new Command("ping", "Measure delay, jitter and packet loss.") { host };
        ping.SetAction(async (p, cancel) =>
        {
            var name = p.GetValue(host)!;
            if (!NetworkTools.IsTarget(name)) throw new InvalidOperationException("This is not a name or address.");
            var r = await NetworkTools.PingAsync(name, 20, null, cancel);
            if (p.GetValue(AsJson)) return PrintJson(r);
            Console.WriteLine($"  {r.Target}: average {N(r.AverageMs, " ms", "0.0")}, from {N(r.MinimumMs, "", "0.0")} to {N(r.MaximumMs, " ms", "0.0")}, jitter {N(r.JitterMs, " ms", "0.0")}, lost {r.LossPercent:0} %");
            return Ok;
        });
        root.Add(ping);

        var process = new Option<string>("--process") { Description = "The program, without .exe.", Required = true };
        var length = new Option<int>("--seconds") { Description = "How long to measure.", DefaultValueFactory = _ => 30 };
        length.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 2 or > 1800) r.AddError("--seconds must be from 2 to 1800."); });
        root.Add(Command("frames", "Measure the real frame times of a running game.", async (p, _) =>
        {
            var report = await new FrameCapture(Environment.ProcessPath!).RecordAsync(p.GetValue(process)!, TimeSpan.FromSeconds(p.GetValue(length)), null, CancellationToken.None);
            if (report is null) throw new InvalidOperationException("The program showed no frames in that time.");
            if (p.GetValue(AsJson)) return PrintJson(report);
            Console.WriteLine($"  {report.Frames} frames in {report.Seconds:0.0} s ({report.Source})\n  Average {report.AverageFps:0.0} FPS, 1% low {report.OnePercentLow:0.0}, 0.1% low {report.PointOnePercentLow:0.0}\n  Middle frame {report.MedianMs:0.00} ms, slowest {report.SlowestMs:0.0} ms, {report.EvenPercent:0.0} % even");
            return Ok;
        }, process, length));
    }

    private static async Task<int> RepairWindowsAsync(ParseResult parsed, RemedyOsSystem system, RepairStep step, bool yes)
    {
        var info = WindowsRepair.Info(step);
        Console.WriteLine($"  {info.Title}. {info.Detail} It takes {info.Time}.");
        if (info.Changes && !Confirm("Start it?", yes)) { Console.WriteLine("Nothing was started."); return Ok; }
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        var last = -10.0;
        var result = await Coordinator(system).RepairWindowsAsync(step, new Percent(p => { if (p - last < 10 && p < 100 || p <= last) return; last = p; Console.WriteLine($"  {p:0} %"); }), stop.Token);
        if (parsed.GetValue(AsJson)) PrintJson(result);
        else Console.WriteLine($"  {result.Text}\n  Code 0x{result.Code:X} after {result.Seconds:0} s.{(result.Said.Length > 0 ? $" Windows says: {result.Said}" : "")}");
        return result.Outcome is RepairOutcome.Fine or RepairOutcome.Repaired ? Ok : Failed;
    }

    private sealed class Percent(Action<double> show) : IProgress<double> { public void Report(double value) => show(value); }

    private static void AddWorker(Command worker, Option<string[]> ids)
    {
        var request = new Option<FileInfo>("--request") { Required = true };
        var hash = new Option<string>("--sha256") { Required = true };
        worker.Add(Command("items", "", (p, s) => Task.FromResult(Report(p, ItemRequest.Load(p.GetValue(request)!.FullName, p.GetValue(hash)!).Run(s.Manage.Items))), request, hash));
        var pipe = new Option<string>("--channel") { Required = true };
        worker.Add(Command("batch", "", async (p, s) => { await ChangeCoordinator.RunBatchHelperAsync(s, BatchRequest.Load(p.GetValue(request)!.FullName, p.GetValue(hash)!), p.GetValue(pipe)!); return Ok; }, request, hash, pipe));
        worker.Add(Command("driver", "", async (p, s) => { await ChangeCoordinator.RunDriverHelperAsync(s, DriverJob.Load(p.GetValue(request)!.FullName, p.GetValue(hash)!), p.GetValue(pipe)!); return Ok; }, request, hash, pipe));
        worker.Add(Command("restore-point", "", (p, s) => Task.FromResult(Report(p, [s.CreateRestorePoint()]))));

        var startOver = new Option<bool>("--start-over");
        worker.Add(Command("repair", "", (p, s) => Task.FromResult(Report(p, [s.Engine.RepairRecord(SettingScope.Machine, p.GetValue(startOver))])), startOver));
        // Without a file: the backup that Valorant Optimizer left in the registry
        var file = new Option<FileInfo?>("--file");
        var fileHash = new Option<string?>("--sha256");
        worker.Add(Command("import", "", async (p, s) =>
        {
            var context = await s.DetectAsync();
            if (p.GetValue(file) is { } from) s.Import(RecoveryFile.Parse(ApprovedFile.Read(from.FullName, RecoveryFile.MaxBytes, p.GetValue(fileHash) ?? throw new InvalidOperationException("--sha256 is missing."))), context, SettingScope.Machine);
            else s.Engine.ImportLegacy(LegacyReader.ReadInstalled(s.Registry), context, SettingScope.Machine);
            return Ok;
        }, file, fileHash));
        var plan = new Option<FileInfo>("--file") { Required = true };
        worker.Add(Command("import-plan", "", async (p, s) => Report(p, [await s.ImportPlanAsync(ApprovedFile.Read(p.GetValue(plan)!.FullName, PowerPlanFile.MaxBytes, p.GetValue(hash)!))]), plan, hash));

        var game = new Option<string>("--game") { Required = true };
        var process = new Option<string>("--process") { Required = true };
        var stop = new Option<Guid>("--stop") { Required = true };
        worker.Add(Command("session", "", async (p, s) =>
        {
            await ChangeCoordinator.RunSessionHelperAsync(s, new(p.GetValue(game)!, p.GetValue(game)!, "", null, null), p.GetValue(process)!, p.GetValue(stop), Split(p.GetValue(ids)), new GameWatch());
            return Ok;
        }, game, process, stop, ids));

        // Updates of RemedyOS itself. The first is started by the window, and the others by a copy of this program that the first one or the window made
        var package = new Option<FileInfo>("--file") { Required = true };
        var isBack = new Option<bool>("--back");
        worker.Add(Command("update", "", async (p, _) => { await UpdateInstall.PrepareAsync(p.GetValue(package)!.FullName, p.GetValue(hash)!, p.GetValue(isBack)); return Ok; }, package, hash, isBack));
        worker.Add(Command("update-run", "", async (p, _) => { await UpdateInstall.RunAsync(p.GetValue(isBack)); return Ok; }, isBack));
        worker.Add(Command("update-tidy", "", async (_, _) => { await Task.Delay(3000); UpdateInstall.TidyUp(); return Ok; }));
        var (to, notes, start) = (new Option<DirectoryInfo>("--to") { Required = true }, new Option<DirectoryInfo>("--notes") { Required = true }, new Option<bool>("--start"));
        worker.Add(Command("update-folder", "", async (p, _) => { await UpdateInstall.RunPortableAsync(p.GetValue(package)!.FullName, p.GetValue(hash)!, p.GetValue(to)!.FullName, p.GetValue(notes)!.FullName, p.GetValue(start)); return Ok; }, package, hash, to, notes, start));

        var seconds = new Option<int>("--seconds") { Required = true };
        var channel = new Option<string>("--channel") { Required = true };
        var step = new Option<RepairStep>("--step") { Required = true };
        worker.Add(Command("repair-windows", "", async (p, s) => { await ChangeCoordinator.RunRepairHelperAsync(s, p.GetValue(step), p.GetValue(channel)!); return Ok; }, step, channel));
        worker.Add(Command("frames", "", async (p, _) => { await FrameCapture.RunHelperAsync(p.GetValue(process)!, TimeSpan.FromSeconds(p.GetValue(seconds)), p.GetValue(channel)!); return Ok; }, process, seconds, channel));
    }

    private static async Task<int> ListAsync(ParseResult parsed, RemedyOsSystem system, ListKind what)
    {
        var json = parsed.GetValue(AsJson);
        int Table<T>(IReadOnlyList<T> rows, Func<T, string> line)
        {
            if (json) return PrintJson(rows);
            foreach (var row in rows) Console.WriteLine("  " + line(row));
            if (rows.Count == 0) Console.WriteLine(what == ListKind.StartTimes ? "  Windows has not recorded any start times on this PC." : "  Nothing.");
            return Ok;
        }
        switch (what)
        {
            case ListKind.Services: return Table(ServiceHandler.List(), s => $"{(s.IsRunning ? "running" : ""),-8} {s.StartType,-20} {s.Name,-34} {s.DisplayName}{(s.Protected is null ? "" : "  [protected]")}");
            case ListKind.Tasks: return Table(TaskHandler.List(), t => $"{(t.IsEnabled ? "on" : "off"),-4} {t.Path}{(t.Protected is null ? "" : "  [protected]")}");
            case ListKind.Startup: return Table(system.Manage.Startup.List(), s => $"{(s.IsEnabled ? "on" : "off"),-4} {s.Name,-34} {s.Source}  ({s.Target})");
            case ListKind.Features: return Table(FeatureHandler.List(), f => $"{(f.IsEnabled ? "on" : "off"),-4} {f.Name,-44} {f.Title}{(f.Protected is null ? "" : "  [protected]")}");
            case ListKind.Apps: return Table(system.Manage.Apps.List(), a => $"{a.Name,-40} {a.Version,-18} {(a.Protected is null ? a.Suggestion is null ? "" : $"can go: {a.Suggestion}" : "[protected]")}");
            case ListKind.NewAccountApps: return Table(ProvisionedHandler.List().Select(p => new { p.FamilyName, p.Name }).ToList(), p => p.FamilyName);
            case ListKind.Programs: return Table(AppManager.Programs(), p => $"{p.Name,-50} {p.Version,-20} {p.Publisher}");
            case ListKind.Drives:
                var (volumes, drives, trim) = (StorageTools.Volumes(), StorageTools.Drives(), StorageTools.IsTrimOn());
                if (json) return PrintJson(new { volumes, drives, trim });
                foreach (var d in drives) Console.WriteLine($"  {d.Name}: {d.Kind}, {d.Bus}, {Gb(d.Bytes)}, {d.Health}{(d.TemperatureC is { } t ? $", {t:0} °C" : "")}{(d.WearPercent is { } w ? $", {w} % of its life used" : "")}{(d.Note is null ? "" : $". {d.Note}")}");
                foreach (var v in volumes) Console.WriteLine($"  {v.Letter} {v.Label}: {Gb(v.FreeBytes)} free of {Gb(v.TotalBytes)}");
                Console.WriteLine($"  TRIM is {(trim ? "on" : "off")}.");
                foreach (var a in StorageTools.Advice(volumes, drives, trim)) Console.WriteLine($"  - {a}");
                return Ok;
            case ListKind.Network:
                var adapters = NetworkTools.Adapters();
                if (json) return PrintJson(adapters);
                foreach (var a in adapters) Console.WriteLine($"  {a.Name,-26} {(a.IsUp ? $"{a.SpeedBitsPerSecond / 1e6:0} Mbit/s" : "not connected"),-16} {a.Device}\n    {(a.Wifi is { } w ? $"{w.Standard}, {w.Band}, signal {w.SignalPercent} %. " : a.WifiNote is null ? "" : a.WifiNote + " ")}DNS {system.Manage.Items.Read(new(ItemKind.Dns, DnsHandler.Target(a.Id, false)))}: {string.Join(", ", a.DnsServers)}");
                foreach (var a in NetworkTools.Advice(adapters)) Console.WriteLine($"  - {a.Title}. {a.Detail}");
                return Ok;
            case ListKind.Processes:
                var memory = MemoryTools.Read();
                Console.WriteLine($"  Promised to programs: {Gb(memory.Commit)} of {Gb(memory.CommitLimit)}. Page file: {PageFileHandler.Describe(system.Manage.Items.Read(new(ItemKind.PageFile, PageFileHandler.Target)))}");
                return Table([.. (await MemoryTools.TopAsync()).Take(20)], p => $"{p.Name,-34} {p.Count,4} {N(p.CpuPercent, " %", "0.0"),16} {p.PrivateBytes >> 20,8} MB");
            case ListKind.StartTimes: return Table(await StartTimes.ReadAsync(), s => $"{s.Started.ToLocalTime():yyyy-MM-dd HH:mm}  desktop after {s.ToDesktop.TotalSeconds:0.0} s, calm after {s.Total.TotalSeconds:0.0} s");
            default: WarnAboutRecords(system); return Table(system.Manage.Items.Changed(), c => $"{c.Id,-50} was {ItemEngine.Show(c.Original)}, is {ItemEngine.Show(c.Current)}");
        }
    }

    private static async Task<int> SnapshotAsync(ParseResult parsed, RemedyOsSystem system, DirectoryInfo? folder, FileInfo? compare)
    {
        if (compare is not null)
        {
            var (changes, missing) = Snapshot.Load(compare.FullName).Compare(system.Manage);
            if (parsed.GetValue(AsJson)) return PrintJson(changes.Select(c => new { c.Change.Kind, c.Change.Target, c.Change.Label, Then = c.Change.Value, c.Now }));
            foreach (var (change, now) in changes) Console.WriteLine($"  {change.Kind,-9} {change.Label}: was {ItemEngine.Show(change.Value)}, is {ItemEngine.Show(now)}");
            Console.WriteLine($"  {changes.Count} difference(s). {missing} entr{(missing == 1 ? "y is" : "ies are")} no longer there or protected.");
            return Ok;
        }
        var snapshot = await Task.Run(() => Snapshot.Take(system.Manage));
        Console.WriteLine($"  {snapshot.Items.Count} settings saved to {snapshot.Save(folder?.FullName ?? DefaultFolder)}");
        return Ok;
    }

    private static async Task<int> SyntheticAsync(ParseResult parsed, RemedyOsSystem system, SyntheticTest test)
    {
        var results = test switch
        {
            SyntheticTest.Cpu => await Synthetic.CpuAsync(TimeSpan.FromSeconds(2), CancellationToken.None),
            SyntheticTest.Memory => await Synthetic.MemoryAsync(CancellationToken.None),
            SyntheticTest.Storage => await Synthetic.StorageAsync(Path.GetTempPath(), CancellationToken.None),
            _ => await GpuCompute.RunAsync(CancellationToken.None),
        };
        if (parsed.GetValue(AsJson)) return PrintJson(results);
        foreach (var r in results) Console.WriteLine($"  {r.Name,-40} {r.Value,12:0.0} {r.Unit,-22} runs differ by {r.SpreadPercent:0.0} %");
        Console.WriteLine($"  Power plan: {system.RealPlanName}. Synthetic test: only compare it with itself, on this PC.");
        return Ok;
    }
}
