using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Benchmark;
using RemedyOs.Core;
using RemedyOs.Diagnostics;
using RemedyOs.Gaming;
using RemedyOs.Hardware;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.CLI;

public static partial class Program
{
    private const int Ok = 0, Failed = 1;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private static readonly Option<bool> Sandbox = new("--sandbox") { Description = "Try everything on an in-memory copy. Nothing is written to Windows.", Recursive = true };
    private static readonly Option<bool> AsJson = new("--json") { Description = "Machine-readable output.", Recursive = true };
    private static readonly Option<string?> Group = new("--group") { Description = "Marks what belongs together in the history.", Recursive = true };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try { return await Build().Parse(args).InvokeAsync(new InvocationConfiguration { EnableDefaultExceptionHandler = false }); }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.Error.WriteLine($"Problem: {e.Message}"); return Failed; }
    }

    public static RootCommand Build()
    {
        var ids = new Option<string[]>("--id") { Description = "A tweak id. Repeat it, or separate ids with commas.", AllowMultipleArgumentsPerToken = true };
        var profile = new Option<string?>("--profile") { Description = "Everything a profile selects on this PC: one of RemedyOS, or one of your own." };
        var yes = new Option<bool>("--yes", "-y") { Description = "Do not ask for confirmation." };
        var all = new Option<bool>("--all") { Description = "Restore everything." };
        var folder = new Option<DirectoryInfo?>("--folder") { Description = "Where to write the files. Default: Documents\\RemedyOs." };
        var file = new Option<FileInfo?>("--file") { Description = "A version 1 backup file (backups\\state.json)." };
        var itemKind = new Option<ItemKind?>("--kind") { Description = "Together with --target: one service, task, startup app and so on, as 'list Changed' shows it." };
        var itemTarget = new Option<string?>("--target") { Description = "Which one." };
        var removedApp = new Option<string?>("--app") { Description = "Install one app again that RemedyOS removed, by its name or package family. Works as long as its files are on this PC. Its old data does not come back." };
        var pointFirst = new Option<bool>("--restore-point") { Description = "Make sure Windows has a recent restore point first. Without one, nothing is changed." };
        var since = new Option<DateTime?>("--since") { Description = "Only rounds from this date on." };
        var seconds = new Option<int>("--seconds") { Description = "Length of each run.", DefaultValueFactory = _ => 7 };
        seconds.Validators.Add(r => { if (r.GetValueOrDefault<int>() is < 3 or > 60) r.AddError("--seconds must be from 3 to 60."); });
        var compare = new Option<bool>("--compare") { Description = "Compare your original power plan with the RemedyOS one. Switches plans during the test, then switches back." };

        var test = new Option<SyntheticTest?>("--test") { Description = "Run another test instead of the frame-pacing one." };

        var root = new RootCommand($"{ProductInfo.DisplayName} {ProductInfo.Version} by {ProductInfo.Developer}. {ProductInfo.Tagline}") { Sandbox, AsJson };
        root.Add(Command("info", "Show this PC.", InfoAsync));
        root.Add(Command("status", "Show what Windows is really set to, and advice. Changes nothing.", StatusAsync));
        root.Add(Command("plan", "Dry run: show what would change.", (p, s) => PlanAsync(p, s, p.GetValue(ids), p.GetValue(profile)), ids, profile));
        root.Add(Command("apply", "Apply tweaks, then read them back.", (p, s) => ApplyAsync(p, s, p.GetValue(ids), p.GetValue(profile), p.GetValue(yes), p.GetValue(pointFirst)), ids, profile, yes, pointFirst));
        root.Add(Command("restore", "Put original settings back.", (p, s) => p.GetValue(removedApp) is { } app ? ReinstallAppAsync(p, s, app, p.GetValue(yes)) : p.GetValue(itemTarget) is { } one ? RestoreItemAsync(p, s, p.GetValue(itemKind), one, p.GetValue(yes)) : RestoreAsync(p, s, p.GetValue(ids), p.GetValue(all), p.GetValue(yes)), ids, all, itemKind, itemTarget, removedApp, yes));
        var pair = new Option<string[]>("--compare") { Description = "Two names, to see what one selects and the other does not.", AllowMultipleArgumentsPerToken = true };
        var powerPlan = new Option<string?>("--plan") { Description = "The plan to show, by name or id. Default: the one in use." };
        var otherPlan = new Option<string?>("--compare") { Description = "Show only what is different from this plan." };
        var everything = new Option<bool>("--all") { Description = "Also the settings that Windows hides and RemedyOS has no explanation for." };
        root.Add(Command("power", "Show the power plans and what they say. Changes nothing.", (p, s) => PowerAsync(p, s, p.GetValue(powerPlan), p.GetValue(otherPlan), p.GetValue(everything)), powerPlan, otherPlan, everything));
        root.Add(Command("health", "Look at protection, updates, drives and crashes. Changes nothing.", HealthAsync));
        root.Add(Command("scan", "Look for settings that do harm or nothing, such as leftovers of tweaking tools. Changes nothing.", ScanAsync));
        root.Add(Command("advice", "Show what suits this PC, and why. Changes nothing.", AdviceAsync));
        root.Add(Command("profiles", "Show the profiles and what they select on this PC.", (p, s) => ProfilesAsync(p, s, p.GetValue(pair)), pair));
        root.Add(Command("drift", "Show what something else changed after RemedyOS did. Changes nothing.", DriftAsync));
        root.Add(Command("history", "Show what RemedyOS did on this PC.", HistoryAsync));
        root.Add(Command("export", "Write recovery files that work without RemedyOS.", (p, s) => ExportAsync(p, s, p.GetValue(folder)), folder));
        root.Add(Command("import-legacy", "Take over the originals saved by Valorant Optimizer.", (p, s) => ImportAsync(s, p.GetValue(file), p.GetValue(yes)), file, yes));
        root.Add(Command("games", "Show the games that were found.", GamesAsync));
        root.Add(Command("fps", "Show real Valorant FPS from the game's own logs.", (p, _) => FpsAsync(p, p.GetValue(since)), since));
        root.Add(Command("bench", "Synthetic tests of this PC. Not game FPS.", (p, s) => p.GetValue(test) is { } t ? SyntheticAsync(p, s, t) : BenchAsync(p, s, p.GetValue(seconds), p.GetValue(compare)), seconds, compare, test));
        root.Add(Command("monitor", "Show one live reading.", MonitorAsync));

        AddManagement(root, yes, pointFirst);
        AddRecovery(root, yes, folder);
        AddLab(root, folder);
        AddApps(root, yes);
        AddCleanup(root);
        AddDrivers(root);

        // Started through the Windows administrator prompt. Everything it is given is checked again by its own rules.
        var worker = new Command("worker", "Machine-wide part of a change.") { Hidden = true };
        worker.Add(Group);
        worker.Add(Command("apply", "", async (p, s) => Report(p, s.Engine.Apply(Split(p.GetValue(ids)), await s.DetectAsync(), SettingScope.Machine)), ids));
        worker.Add(Command("restore", "", (p, s) => Task.FromResult(Report(p, Split(p.GetValue(ids)) is { Length: > 0 } some
            ? s.Engine.Restore(some, SettingScope.Machine)
            : [.. s.Engine.Restore(null, SettingScope.Machine), .. s.Manage.Items.Restore(null, SettingScope.Machine)])), ids));
        AddWorker(worker, ids);
        root.Add(worker);
        return root;
    }

    private static Command Command(string name, string description, Func<ParseResult, RemedyOsSystem, Task<int>> run, params Option[] options)
    {
        var command = new Command(name, description);
        foreach (var option in options) command.Add(option);
        command.SetAction((parsed, _) =>
        {
            var system = new RemedyOsSystem(parsed.GetValue(Sandbox));
            if (parsed.GetResult(Group) is not null && parsed.GetValue(Group) is { } mark) system.BeginGroup(mark);
            return run(parsed, system);
        });
        return command;
    }

    private static string[] Split(string[]? ids) => [.. (ids ?? []).SelectMany(i => i.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
    /// <summary>The games the user pointed to on the Games page.</summary>
    private static AppSettings SettingsOf(RemedyOsSystem system) => new SettingsStore(SettingsStore.FolderFor(system.IsSandbox)).Load();
    private static Task<SystemContext> DetectAsync(RemedyOsSystem system) { var settings = SettingsOf(system); return system.DetectAsync(settings.Games, settings.GamePrograms); }
    private static ChangeCoordinator Coordinator(RemedyOsSystem system) => new(system, Environment.ProcessPath!);
    private static int PrintJson(object value) { Console.WriteLine(JsonSerializer.Serialize(value, Json)); return Ok; }
    private static string N(double? value, string unit = "", string format = "0") => value is { } v ? v.ToString(format, CultureInfo.CurrentCulture) + unit : "not available";
    private static string Gb(long? bytes) => N(bytes / (double)(1L << 30), " GB", "0.0");   // counted like Windows does

    private static bool Confirm(string question, bool yes)
    {
        if (yes) return true;
        if (Console.IsInputRedirected) throw new InvalidOperationException("Add --yes to run this without a question.");
        Console.Write($"{question} (y/n) ");
        return Console.ReadLine()?.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase) == true;
    }

    // ---------- Commands ----------

    private static async Task<int> InfoAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var context = await DetectAsync(system);
        if (parsed.GetValue(AsJson)) return PrintJson(context);
        Console.WriteLine($"  {context.Hardware.Model}");
        foreach (var (label, text) in SpecSheet.Of(context, system.Power.NameOf(system.Power.GetActive()))) Console.WriteLine($"  {label,-19} {text}");
        return Ok;
    }

    private static async Task<int> StatusAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var context = await DetectAsync(system);
        var audit = system.Engine.Audit(context);
        var advice = Advice.For(context);
        if (parsed.GetValue(AsJson))
            return PrintJson(new { Tweaks = audit.Select(s => new { s.Id, s.Tweak.Name, s.Condition, s.Tweak.Fit.Fit, s.Reason, s.Tweak.Definition.Risk, s.Tweak.Definition.Evidence, s.Settings }), Advice = advice });
        WarnAboutRecords(system);
        foreach (var status in audit) PrintStatus(status);
        if (advice.Count > 0) Console.WriteLine("\nDo these yourself");
        foreach (var item in advice) Console.WriteLine($"  {(item.Level == AdviceLevel.Important ? "!" : "-")} {item.Title}. {item.Detail}");
        return Ok;
    }

    private static void PrintStatus(TweakStatus status)
    {
        var label = status.Condition switch
        {
            TweakCondition.NotApplicable => "SKIP", TweakCondition.AlreadySet => "OK", TweakCondition.Applied => "APPLIED", TweakCondition.ChangedSince => "CHANGED",
            TweakCondition.Interrupted => "STOPPED", _ => status.Tweak.Fit.Fit == Fit.Optional ? "OPTIONAL" : "TO DO",
        };
        Console.WriteLine($"  {label,-9} {status.Id,-26} {status.Tweak.Name}");
        if (status.Condition == TweakCondition.NotApplicable) Console.WriteLine($"  {"",-36} {status.Reason}");
        foreach (var s in status.Settings.Where(s => !s.Ok)) Console.WriteLine($"  {"",-36} {s.Label}: now {s.Current}, tweak sets {s.Wanted}");
        if (status.NeedsWork && status.Tweak.Definition.Irreversible is { } lost) Console.WriteLine($"  {"",-36} Cannot be undone: {lost}");
    }

    private static string[] Select(RemedyOsSystem system, SystemContext context, string[]? ids, string? profile)
    {
        string[] chosen = [.. Split(ids), .. profile is null ? [] : ProfileIds(system, context, profile)];
        return chosen.Length > 0 ? chosen : throw new InvalidOperationException("Choose tweaks with --profile or --id. 'remedyos-cli status' lists the ids.");
    }

    private static async Task<int> HealthAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var context = await DetectAsync(system);
        var checks = HealthChecks.Judge(await HealthReader.ReadAsync(system, context, system.Engine.Audit(context)));
        if (parsed.GetValue(AsJson)) { PrintJson(checks); return Ok; }
        foreach (var c in checks.OrderBy(c => c.State)) Console.WriteLine($"  {c.State.ToString().ToUpperInvariant(),-10} {c.Title}: {string.Join("\n" + new string(' ', 13), [.. c.Detail.Split('\n'), .. c.Raw])}");
        return Ok;
    }

    private static async Task<int> PowerAsync(ParseResult parsed, RemedyOsSystem system, string? name, string? compare, bool all)
    {
        var plans = system.Power;
        PowerPlan Find(string text) => plans.List().FirstOrDefault(p => p.Id.ToString().Equals(text, StringComparison.OrdinalIgnoreCase) || p.Name.Equals(text, StringComparison.CurrentCultureIgnoreCase)) ?? throw new InvalidOperationException($"There is no power plan \"{text}\".");
        var active = plans.GetActive();
        var plan = name is null ? new(active, plans.NameOf(active)) : Find(name);
        var other = compare is null ? null : Find(compare);
        var rows = PowerWorkspace.Read(plans, plan.Id, other?.Id, (await system.DetectAsync()).Hardware).Where(r => (all || r.Note is not null) && (other is null || r.IsDifferent)).ToList();
        if (parsed.GetValue(AsJson))
            return PrintJson(new { Plans = plans.List(), Active = active, Plan = plan, Settings = rows.Select(r => new { r.Name, r.Area, WindowsName = r.Info.Name, r.Ac, r.Dc, r.OtherAc, r.OtherDc, r.NoEffect, r.Protected, r.Note?.Text, r.Note?.Cost, Target = PowerSettingHandler.Target(plan.Id, r.Info.Id, false) }) });
        foreach (var p in plans.List()) Console.WriteLine($"  {(p.Id == active ? "in use" : ""),-7} {p.Name}  {p.Id}");
        Console.WriteLine($"\n  {plan.Name}{(other is null ? "" : $", and where {other.Name} is different")}: plugged in | on battery");
        foreach (var area in rows.GroupBy(r => r.Area))
        {
            Console.WriteLine($"  {area.Key}");
            foreach (var r in area) Console.WriteLine($"    {r.Name,-46} {r.Show(r.Ac)} | {r.Show(r.Dc)}{(other is null ? "" : $"   ({r.Show(r.OtherAc)} | {r.Show(r.OtherDc)})")}{(r.NoEffect is null ? "" : $"  {r.NoEffect}")}");
        }
        return Ok;
    }

    private static async Task<int> ScanAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var context = await DetectAsync(system);
        var result = await DetectorReader.ScanAsync(system, context, system.Engine.Audit(context));
        if (parsed.GetValue(AsJson)) { PrintJson(result); return Ok; }
        foreach (var f in result.Findings)
        {
            Console.WriteLine($"  {FindingText.Of(f.Confidence).ToUpperInvariant()}: {f.Title}");
            foreach (var (label, text) in FindingText.Lines(f)) Console.WriteLine($"      {label + ":",-14} {text}");
            Console.WriteLine();
        }
        Console.WriteLine(FindingText.Summary(result));
        if (result.Unread.Count > 0) Console.WriteLine($"Could not be read: {string.Join(", ", result.Unread)}.");
        return Ok;
    }

    private static async Task<int> AdviceAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var context = await DetectAsync(system);
        var advice = Advice.All(context, system.Engine.Audit(context));
        if (parsed.GetValue(AsJson)) { PrintJson(advice); return Ok; }
        foreach (var a in advice)
        {
            Console.WriteLine($"  {a.Level switch { AdviceLevel.Important => "IMPORTANT", AdviceLevel.Suggestion => "SUGGESTION", _ => "LEAVE IT" },-11} {a.Title}");
            Console.WriteLine($"  {"",-11} {a.Detail} Because: {a.Because}.");
            if (a.Tweaks.Length > 0) Console.WriteLine($"  {"",-11} remedyos-cli plan --id {string.Join(",", a.Tweaks)}");
        }
        return Ok;
    }

    private static ProfileStore OwnProfiles(RemedyOsSystem system) => new(SettingsStore.FolderFor(system.IsSandbox), system.Engine.Catalog, TimeProvider.System);

    private static IReadOnlyList<string> ProfileIds(RemedyOsSystem system, SystemContext context, string name) =>
        Profiles.TryParse(name, out var builtIn) && builtIn != Profile.Custom ? system.Engine.SelectProfile(builtIn, context)
        : OwnProfiles(system).Find(name)?.Tweaks ?? throw new InvalidOperationException($"There is no profile '{name}'. 'remedyos-cli profiles' lists them.");

    private static async Task<int> ProfilesAsync(ParseResult parsed, RemedyOsSystem system, string[]? compare)
    {
        var context = await DetectAsync(system);
        if (compare is { Length: > 0 })
        {
            if (compare.Length != 2) throw new InvalidOperationException("Name two profiles, for example: profiles --compare Balanced Gaming");
            var result = ProfileStore.Compare([.. ProfileIds(system, context, compare[0])], [.. ProfileIds(system, context, compare[1])]);
            if (parsed.GetValue(AsJson)) { PrintJson(result); return Ok; }
            void Print(string title, IReadOnlyList<string> ids) { Console.WriteLine($"\n{title}"); foreach (var id in ids.DefaultIfEmpty("nothing")) Console.WriteLine($"  {id}"); }
            Print($"Only in {compare[0]}", result.OnlyLeft);
            Print($"Only in {compare[1]}", result.OnlyRight);
            Print("In both", result.Both);
            return Ok;
        }
        var all = Profiles.BuiltIn.Select(p => (Name: Profiles.NameOf(p), Text: Profiles.Describe(p), Ids: system.Engine.SelectProfile(p, context)))
            .Concat(OwnProfiles(system).Load().Select(p => (p.Name, Text: "Your own.", Ids: (IReadOnlyList<string>)p.Tweaks))).ToList();
        if (parsed.GetValue(AsJson)) { PrintJson(all.Select(p => new { p.Name, Tweaks = p.Ids })); return Ok; }
        foreach (var (name, text, ids) in all) Console.WriteLine($"  {name,-16} {ids.Count,3} tweaks  {text}");
        return Ok;
    }

    private static async Task<int> DriftAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var found = system.FindDrift(system.Engine.Audit(await DetectAsync(system)));
        if (parsed.GetValue(AsJson)) { PrintJson(found); return Ok; }
        if (found.Count == 0) Console.WriteLine("  Everything is still as RemedyOS left it.");
        foreach (var d in found) Console.WriteLine($"  {d.Name}{(d.Setting.Length > 0 ? $", {d.Setting}" : "")}: RemedyOS set {d.Wrote}, now {d.Now}");
        return Ok;
    }

    private static async Task<int> PlanAsync(ParseResult parsed, RemedyOsSystem system, string[]? ids, string? profile)
    {
        var context = await DetectAsync(system);
        var plan = system.Engine.Plan(Select(system, context, ids, profile), context);
        if (parsed.GetValue(AsJson)) { PrintJson(new { Changes = plan.Changes.Select(c => new { c.Id, c.Settings }), plan.Problems, plan.NeedsAdministrator, plan.Restart, plan.HighestRisk }); return plan.Problems.Count == 0 ? Ok : Failed; }
        return PrintPlan(plan) ? Ok : Failed;
    }

    private static bool PrintPlan(ChangePlan plan)
    {
        foreach (var problem in plan.Problems) Console.Error.WriteLine($"  Problem: {problem.Id}: {problem.Message}");
        if (plan.Problems.Count > 0) return false;
        if (plan.Changes.Count == 0) Console.WriteLine("  Nothing to change: Windows already has every chosen setting that fits this PC.");
        else
        {
            Console.WriteLine("\nThis will change:");
            foreach (var change in plan.Changes) PrintStatus(change);
            Console.WriteLine($"\n  Highest risk: {plan.HighestRisk}. Administrator prompt: {(plan.NeedsAdministrator ? "yes" : "no")}. Restart: {plan.Restart switch { RestartNeed.Restart => "yes, for full effect", RestartNeed.SignOut => "sign out and in again for full effect", _ => "no" }}.");
        }
        return true;
    }

    private static async Task<int> ApplyAsync(ParseResult parsed, RemedyOsSystem system, string[]? ids, string? profile, bool yes, bool pointFirst)
    {
        var context = await DetectAsync(system);
        var chosen = Select(system, context, ids, profile);
        var plan = system.Engine.Plan(chosen, context);
        if (!parsed.GetValue(AsJson) && !PrintPlan(plan)) return Failed;
        if (plan.Problems.Count > 0) return Failed;
        if (plan.Changes.Count == 0) return parsed.GetValue(AsJson) ? Report(parsed, []) : Ok;
        if (!Confirm("\nApply?", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        if (pointFirst) await RequireRestorePointAsync(system);
        return Report(parsed, await Coordinator(system).ApplyAsync(chosen, context));
    }

    private static async Task<int> RestoreAsync(ParseResult parsed, RemedyOsSystem system, string[]? ids, bool all, bool yes)
    {
        var chosen = Split(ids);
        if (all == chosen.Length > 0) throw new InvalidOperationException("Use either --all, or --id, or --kind with --target, or --app.");
        if (!Confirm(all ? "Put all original settings back?" : $"Put back {string.Join(", ", chosen)}?", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        var outcomes = await Coordinator(system).RestoreAsync(all ? null : chosen);
        if (outcomes.Count == 0 && !parsed.GetValue(AsJson)) { Console.WriteLine("There is nothing to restore."); return Ok; }
        return Report(parsed, outcomes);
    }

    private static int Report(ParseResult parsed, IReadOnlyList<TweakOutcome> outcomes)
    {
        if (parsed.GetValue(AsJson)) PrintJson(outcomes);
        else foreach (var o in outcomes) Console.WriteLine($"  {o.Kind,-12} {o.Id,-26} {o.Detail}");
        if (parsed.GetValue(Sandbox) && !parsed.GetValue(AsJson)) Console.WriteLine("  Sandbox: nothing was written to Windows.");
        return outcomes.Any(o => o.Kind == OutcomeKind.Failed) ? Failed : Ok;
    }

    private static Task<int> HistoryAsync(ParseResult parsed, RemedyOsSystem system)
    {
        WarnAboutRecords(system);
        var history = new[] { SettingScope.Machine, SettingScope.User }.SelectMany(s => system.Engine.LoadState(s).History).OrderBy(h => h.Time).ToList();
        if (parsed.GetValue(AsJson)) return Task.FromResult(PrintJson(history));
        if (history.Count == 0 && system.Engine.CheckRecords().All(r => r.Condition == RecordCondition.Fine)) Console.WriteLine("RemedyOS has not changed anything on this PC.");
        foreach (var h in history) Console.WriteLine($"  {h.Time.ToLocalTime():yyyy-MM-dd HH:mm}  {(h.Success ? "ok" : "FAILED"),-7} {h.Action,-8} {h.Target,-26} {h.Detail}");
        return Task.FromResult(Ok);
    }

    private static Task<int> ExportAsync(ParseResult parsed, RemedyOsSystem system, DirectoryInfo? folder)
    {
        var target = folder?.FullName ?? DefaultFolder;
        var files = system.ExportRecovery(target);
        if (parsed.GetValue(AsJson)) return Task.FromResult(PrintJson(files));
        foreach (var f in files) Console.WriteLine($"  {f}");
        return Task.FromResult(Ok);
    }

    private static async Task<int> ImportAsync(RemedyOsSystem system, FileInfo? file, bool yes)
    {
        if (file is not null) return await ImportRecoveryAsync(system, file, yes);
        Console.WriteLine(await Coordinator(system).ImportLegacyAsync(await DetectAsync(system)));
        return Ok;
    }

    private static Task<int> GamesAsync(ParseResult parsed, RemedyOsSystem system)
    {
        var games = GameDetector.Detect(LauncherFolders.Real(), SettingsOf(system).Games, SettingsOf(system).GamePrograms);
        if (parsed.GetValue(AsJson)) return Task.FromResult(PrintJson(games));
        if (games.Count == 0) Console.WriteLine("No games were found.");
        foreach (var g in games) Console.WriteLine($"  {g.Name,-32} {g.Source,-12} {g.Note ?? "per-game settings available"}");
        return Task.FromResult(Ok);
    }

    private static Task<int> FpsAsync(ParseResult parsed, DateTime? since)
    {
        var sessions = ValorantLogReader.Read(ValorantLogReader.DefaultFolder, since ?? default);
        if (parsed.GetValue(AsJson)) return Task.FromResult(PrintJson(sessions));
        if (sessions.Count == 0) { Console.WriteLine("No finished Valorant rounds were found. Play a match first."); return Task.FromResult(Ok); }
        Console.WriteLine($"  {"Started",-17} {"Rounds",6} {"Avg FPS",8} {"Slowest",8} {"Fastest",8} {"240+ %",7} {"<144 %",7}");
        foreach (var s in sessions) Console.WriteLine($"  {s.Started:yyyy-MM-dd HH:mm}  {s.Rounds.Count,6} {s.AverageFps,8:0} {s.SlowestRoundFps,8:0} {s.FastestRoundFps,8:0} {s.PercentOver240,7:0.0} {s.PercentUnder144,7:0.00}");
        Console.WriteLine("  Compare the same game mode only: deathmatch always runs faster than a normal match.");
        return Task.FromResult(Ok);
    }

    private static async Task<int> BenchAsync(ParseResult parsed, RemedyOsSystem system, int seconds, bool compare)
    {
        var json = parsed.GetValue(AsJson);
        if (!compare)
        {
            var run = await FramePacing.RunAsync(TimeSpan.FromSeconds(seconds));
            if (json) return PrintJson(run);
            Console.WriteLine($"  {system.RealPlanName}: average {run.AverageFps:0}, 1% low {run.OnePercentLow:0}, 0.1% low {run.PointOnePercentLow:0} ({run.Frames} frames)");
        }
        else
        {
            if (system.IsSandbox) throw new InvalidOperationException("The sandbox does not really switch power plans, so there is nothing to compare.");
            if (system.Engine.LoadState(SettingScope.Machine).Power is not { } power || !system.Power.Exists(power.ManagedPlan) || !system.Power.Exists(power.SourcePlan))
                throw new InvalidOperationException("Apply a power tweak first. This test compares your own plan with the RemedyOS one.");
            var results = await new PowerPlanComparison(system.Power).RunAsync(power.SourcePlan, power.ManagedPlan, TimeSpan.FromSeconds(seconds), json ? null : new Progress<string>(Console.WriteLine));
            if (json) return PrintJson(results);
            foreach (var r in results) Console.WriteLine($"  {r.Plan.Name,-24} average {r.AverageFps:0} ({string.Join(" / ", r.Runs.Select(x => $"{x.AverageFps:0}"))}), 1% low {r.OnePercentLow:0}");
        }
        Console.WriteLine($"  Synthetic CPU test, not game FPS. Differences under about {PowerPlanComparison.NoisePercent}% are noise.");
        return Ok;
    }

    private static async Task<int> MonitorAsync(ParseResult parsed, RemedyOsSystem system)
    {
        using var monitor = new SystemMonitor();
        monitor.Read();
        await Task.Delay(1000);
        var s = monitor.Read();
        if (parsed.GetValue(AsJson)) return PrintJson(s);
        Console.WriteLine($"  CPU       {N(s.CpuPercent, " %")}, {N(s.CpuMhz, " MHz")}");
        Console.WriteLine($"  Memory    {Gb(s.RamUsedBytes)} of {Gb(s.RamTotalBytes)}");
        foreach (var g in s.Gpus) Console.WriteLine($"  Graphics  {g.Name}: {N(g.UsagePercent, " %")}, memory {Gb(g.VramUsedBytes)} of {Gb(g.VramTotalBytes)}, temperature {N(g.TemperatureC, " °C")}, clock {N(g.ClockMhz, " MHz")}");
        Console.WriteLine($"  Disk      active {N(s.DiskActivePercent, " %")}, read {N(s.DiskReadBytesPerSecond / 1e6, " MB/s", "0.0")}, write {N(s.DiskWriteBytesPerSecond / 1e6, " MB/s", "0.0")}");
        Console.WriteLine($"  Network   down {N(s.NetworkReceiveBytesPerSecond * 8 / 1e6, " Mbit/s", "0.0")}, up {N(s.NetworkSendBytesPerSecond * 8 / 1e6, " Mbit/s", "0.0")}");
        Console.WriteLine($"  Battery   {(s.Battery is { } b ? $"{N(b.Percent, " %")}, {(b.PluggedIn ? "plugged in" : "on battery")}" : "none")}");
        return Ok;
    }
}
