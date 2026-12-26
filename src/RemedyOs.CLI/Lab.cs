using System.CommandLine;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Optimization;

namespace RemedyOs.CLI;

public static partial class Program
{
    private static void AddLab(RootCommand root, Option<DirectoryInfo?> folder)
    {
        var tests = Lab.Tests(Environment.ProcessPath!);
        var lab = new Command("lab", "Measure this PC before and after a change, several rounds each, and compare. Synthetic, not game FPS.");
        var name = new Option<string>("--name") { Description = "What to call the snapshot, for example \"Before\".", Required = true };
        name.Validators.Add(r => { if (BenchmarkSnapshot.FindProblem(r.GetValueOrDefault<string>() ?? "") is { } problem) r.AddError($"--name: {problem}"); });
        var rounds = new Option<int>("--rounds") { Description = "How often each test runs. With one round, a change cannot be told from chance.", DefaultValueFactory = _ => 3 };
        rounds.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 1 or > 10) r.AddError("--rounds must be from 1 to 10."); });
        var which = new Option<string[]>("--test") { Description = $"Only these: {string.Join(", ", tests.Select(t => t.Id))}. Default: all except {string.Join(", ", tests.Where(t => t.IsHeavy).Select(t => t.Id))}.", AllowMultipleArgumentsPerToken = true };
        which.Validators.Add(r => { foreach (var id in Split(r.GetValueOrDefault<string[]>())) if (!tests.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))) r.AddError($"There is no test '{id}'."); });
        lab.Add(Command("take", "Take a snapshot.", async (p, s) =>
        {
            var chosen = Split(p.GetValue(which)) is { Length: > 0 } some ? tests.Where(t => some.Contains(t.Id, StringComparer.OrdinalIgnoreCase)).ToList() : [.. tests.Where(t => !t.IsHeavy)];
            var json = p.GetValue(AsJson);
            if (!json) Console.WriteLine($"  Takes about {Lab.Duration(chosen, p.GetValue(rounds)).TotalMinutes:0.#} minutes. Leave the PC alone meanwhile.");
            var context = await DetectAsync(s);
            var (snapshot, problems) = await Lab.TakeAsync(p.GetValue(name)!, chosen, p.GetValue(rounds), Lab.Conditions(context.Hardware, s.RealPlanName), json ? null : new Progress<string>(t => Console.WriteLine($"  {t}")), CancellationToken.None);
            foreach (var problem in problems) Console.Error.WriteLine($"  {problem}");
            if (snapshot.Values.Count == 0) return Failed;
            StoreOf(s).Add(snapshot);
            if (json) return PrintJson(snapshot);
            foreach (var v in snapshot.Values) Console.WriteLine($"  {v.Test + ", " + v.Name,-44} {v.Median,12:0.##} {v.Unit,-9} from {v.Lowest:0.##} to {v.Highest:0.##}");
            Console.WriteLine($"  Saved as \"{snapshot.Name}\" ({snapshot.Id}).");
            return Ok;
        }, name, rounds, which));
        lab.Add(Command("list", "Show the snapshots.", (p, s) =>
        {
            var all = StoreOf(s).Load();
            if (p.GetValue(AsJson)) return Task.FromResult(PrintJson(all));
            foreach (var x in all) Console.WriteLine($"  {x.Id}  {x.Time.ToLocalTime():g}  {x.Name}  ({x.Rounds} rounds, {x.Values.Count} values, plan {x.Conditions.PowerPlan}, {(x.Conditions.OnBattery ? "on battery" : "plugged in")})");
            if (all.Count == 0) Console.WriteLine("  None yet. Take one with: remedyos-cli lab take --name Before");
            return Task.FromResult(Ok);
        }));
        var before = new Option<string?>("--before") { Description = "Name or id. Default: the last but one." };
        var after = new Option<string?>("--after") { Description = "Name or id. Default: the last one." };
        lab.Add(Command("compare", "Say what really changed between two snapshots.", (p, s) =>
        {
            var all = StoreOf(s).Load();
            BenchmarkSnapshot Find(string? text, int fromEnd) => text is null ? all.Count >= fromEnd ? all[^fromEnd] : throw new InvalidOperationException("Take two snapshots first.")
                : all.LastOrDefault(x => x.Id == text || x.Name.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException($"There is no snapshot '{text}'. 'remedyos-cli lab list' shows them.");
            var result = SnapshotComparison.Of(Find(p.GetValue(before), 2), Find(p.GetValue(after), 1));
            if (p.GetValue(AsJson)) return Task.FromResult(PrintJson(new { Before = result.Before.Name, After = result.After.Name, result.Summary, result.Warnings, result.Changes }));
            Console.WriteLine($"  {result.Before.Name}  →  {result.After.Name}");
            foreach (var c in result.Changes)
                Console.WriteLine($"  {(c.Verdict switch { ChangeVerdict.Better => "BETTER", ChangeVerdict.Worse => "WORSE", ChangeVerdict.TooFewRounds => "?", _ => "same" }),-7} {c.Before.Test + ", " + c.Before.Name,-44} {c.Before.Median,12:0.##} → {c.After.Median,12:0.##} {c.Before.Unit,-9} {c.ChangePercent:+0.0;-0.0;0.0} % (chance: {c.NoisePercent:0.#} %)");
            foreach (var w in result.Warnings) Console.WriteLine($"  Note: {w}");
            Console.WriteLine($"  {result.Summary}");
            return Task.FromResult(Ok);
        }, before, after));
        lab.Add(Command("export", "Write all snapshots and measured games as JSON and CSV.", (p, s) =>
        {
            var target = Target(p.GetValue(folder));
            var (snapshots, games) = (StoreOf(s).Load(), new GameRuns(SettingsStore.FolderFor(s.IsSandbox)).Load());
            Directory.CreateDirectory(target);
            var file = Path.Combine(target, $"benchmarks-{DateTime.Now:yyyyMMdd-HHmmss}");
            File.WriteAllText(file + ".json", BenchmarkExport.ToJson(snapshots, games));
            File.WriteAllText(file + ".csv", BenchmarkExport.ToCsv(snapshots, games), new System.Text.UTF8Encoding(true));
            Console.WriteLine($"  {file}.json\n  {file}.csv");
            return Task.FromResult(Ok);
        }, folder));
        root.Add(lab);

        root.Add(Command("problems", "Show crashes, errors and slow starts that Windows recorded. Changes nothing.", async (p, _) =>
        {
            var r = await Troubles.ReadAsync();
            if (p.GetValue(AsJson)) return PrintJson(r);
            if (r.Problems is null) Console.WriteLine("  Windows does not let this account read its log.");
            foreach (var x in r.Problems ?? []) Console.WriteLine($"  {x.Time.ToLocalTime():g}  {Troubles.Of(x.Kind)}{(x.Subject.Length > 0 ? $": {x.Subject}" : "")}. {(x.Kind == ProblemKind.BlueScreen && Troubles.Explain(x.Subject) is var (code, meaning) ? $"{code}. {meaning}" : x.Detail)}");
            if (r.Problems is { Count: 0 }) Console.WriteLine($"  No crash and no error in the last {EventLogs.Days} days.");
            foreach (var x in r.HeldUp ?? []) Console.WriteLine($"  Windows holds up {x.Name} since {x.Since.ToLocalTime():g}, because it crashed too often.");
            foreach (var x in r.SlowStarters ?? []) Console.WriteLine($"  {x.Time.ToLocalTime():g}  Slowed the start down: {x.Name}, {x.Late.TotalSeconds:0.0} s longer than usual.");
            foreach (var x in r.Files) Console.WriteLine($"  Crash file: {x.Path}, {x.Bytes / 1048576.0:N0} MB");
            return Ok;
        }));
        root.Add(Command("report", $"Write one text file about this PC for somebody who helps you. Sends nothing.", async (p, s) =>
        {
            var context = await DetectAsync(s);
            var audit = s.Engine.Audit(context);
            var (health, troubles, scan) = (HealthReader.ReadAsync(s, context, audit), Troubles.ReadAsync(), DetectorReader.ScanAsync(s, context, audit));
            var target = Target(p.GetValue(folder));
            Directory.CreateDirectory(target);
            var file = Path.Combine(target, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            await File.WriteAllTextAsync(file, Troubles.Write(context, s.RealPlanName, HealthChecks.Judge(await health), await troubles, await scan, audit, ProductInfo.Version));
            Console.WriteLine($"  {file}");
            return Ok;
        }, folder));
    }

    private static SnapshotStore StoreOf(RemedyOsSystem system) => new(SettingsStore.FolderFor(system.IsSandbox));
    private static string Target(DirectoryInfo? chosen) => chosen?.FullName ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ProductInfo.Name);
}
