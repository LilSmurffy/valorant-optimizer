using System.CommandLine;
using RemedyOs.Core;
using RemedyOs.Management;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.CLI;

/// <summary>Everything for the day something went wrong. Works in Safe Mode, where the window may not start.</summary>
public static partial class Program
{
    private static void AddRecovery(RootCommand root, Option<bool> yes, Option<DirectoryInfo?> folder)
    {
        root.Add(Command("check", "Check that every saved original can really go back. Changes nothing.", (p, s) => Task.FromResult(CheckBackups(p, s))));

        var startOver = new Option<bool>("--start-over") { Description = "If there is no earlier copy either, begin with an empty record. RemedyOS then no longer knows the originals it saved." };
        root.Add(Command("repair", "Make a damaged record of saved originals usable again. Changes no setting.", (p, s) => RepairAsync(p, s, p.GetValue(startOver), p.GetValue(yes)), startOver, yes));

        var recovery = new Option<FileInfo>("--file") { Description = "A RemedyOs-recovery-….json file, or a backup of Valorant Optimizer.", Required = true };
        root.Add(Command("import-recovery", "Take over saved originals from a recovery file. Never replaces an original, and changes no setting.", (p, s) => ImportRecoveryAsync(s, p.GetValue(recovery)!, p.GetValue(yes)), recovery, yes));

        root.Add(Command("export-plan", "Save the power plan in use as a file.", async (p, _) =>
        {
            var plans = new WindowsPowerPlans();
            var active = plans.GetActive();
            Console.WriteLine($"  {await PowerPlanFile.ExportAsync(p.GetValue(folder)?.FullName ?? DefaultFolder, new(active, plans.NameOf(active)), DateTimeOffset.Now)}");
            return Ok;
        }, folder));
        var plan = new Option<FileInfo>("--file") { Description = "A .pow file.", Required = true };
        root.Add(Command("import-plan", "Add a saved power plan to Windows, next to the others. Does not switch to it.", async (p, s) =>
        {
            var from = p.GetValue(plan)!.FullName;
            var bytes = ApprovedFile.Read(from, PowerPlanFile.MaxBytes);
            if (!Confirm($"Add the power plan from {from} to Windows?", p.GetValue(yes))) { Console.WriteLine("Nothing was changed."); return Ok; }
            return Report(p, [await Coordinator(s).ImportPlanAsync(from, bytes)]);
        }, plan, yes));
    }

    private static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ProductInfo.Name);

    /// <summary>An unreadable record looks empty, so whoever shows what is in it has to say this first.</summary>
    private static void WarnAboutRecords(RemedyOsSystem system)
    {
        foreach (var bad in system.Engine.CheckRecords().Where(r => r.Condition != RecordCondition.Fine))
            Console.Error.WriteLine($"Problem: the record in {StateStore.Place(bad.Scope)} cannot be read, so this list is not complete. 'remedyos-cli check' says more.");
    }

    private static async Task RequireRestorePointAsync(RemedyOsSystem system)
    {
        if (await Coordinator(system).EnsureRestorePointAsync() is { } why) throw new InvalidOperationException($"There is no restore point, so nothing was changed. {why}");
    }

    private static int CheckBackups(ParseResult parsed, RemedyOsSystem system)
    {
        var report = system.CheckBackups();
        if (parsed.GetValue(AsJson)) { PrintJson(report); return report.Problems.Count == 0 ? Ok : Failed; }
        foreach (var problem in report.Problems) Console.WriteLine($"  ! {problem.Title}\n    {problem.Detail}");
        var readable = report.Records.All(r => r.Condition == RecordCondition.Fine) ? "" : " that can be read";
        Console.WriteLine($"  {report.Originals} saved original{(report.Originals == 1 ? "" : "s")}{readable}, {report.Problems.Count} problem{(report.Problems.Count == 1 ? "" : "s")}.");
        return report.Problems.Count == 0 ? Ok : Failed;
    }

    private static async Task<int> RepairAsync(ParseResult parsed, RemedyOsSystem system, bool startOver, bool yes)
    {
        var damaged = system.Engine.CheckRecords().Where(r => r.Condition == RecordCondition.Damaged).ToList();
        if (damaged.Count == 0) { Console.WriteLine("  There is nothing to repair."); return Ok; }
        foreach (var r in damaged) Console.WriteLine($"  {StateStore.Place(r.Scope)}: {r.Problem} {(r.HasEarlierCopy ? "The copy from before the last change will be used." : startOver ? "There is no earlier copy, so a new record begins." : "There is no earlier copy. Import a recovery file, or use --start-over.")}");
        if (!startOver && damaged.Exists(r => !r.HasEarlierCopy)) return Failed;
        if (!Confirm("The damaged record is kept under another name. Continue?", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        return Report(parsed, await Coordinator(system).RepairAsync(startOver));
    }

    private static async Task<int> ImportRecoveryAsync(RemedyOsSystem system, FileInfo file, bool yes)
    {
        var bytes = ApprovedFile.Read(file.FullName, RecoveryFile.MaxBytes);
        var context = await DetectAsync(system);
        var preview = system.Preview(RecoveryFile.Parse(bytes), context);
        foreach (var line in preview.Lines) Console.WriteLine($"  {line.Name}\n    now {line.Now}, original {line.Original}");
        if (preview.Left > 0) Console.WriteLine($"  {preview.Left} left out: they are protected, unknown, or for something that is not on this PC.");
        if (preview.Lines.Count == 0) { Console.WriteLine("  There is nothing new in this file."); return Ok; }
        if (!Confirm($"Take over {preview.Lines.Count} original(s)? No setting of Windows changes.", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        if (await Coordinator(system).ImportAsync(file.FullName, bytes, context) is not { } count) { Console.WriteLine($"  {ChangeCoordinator.Declined}"); return Failed; }
        Console.WriteLine($"  {count} original(s) taken over. No setting of Windows was changed. 'remedyos-cli restore --all' puts them back.");
        return Ok;
    }

    private static async Task<int> RestoreItemAsync(ParseResult parsed, RemedyOsSystem system, ItemKind? kind, string target, bool yes)
    {
        var item = system.Manage.Items.Changed().FirstOrDefault(c => c.Id.Kind == kind && string.Equals(c.Id.Target, target, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("RemedyOS has no original for this. 'remedyos-cli list Changed' shows what it has.");
        if (!Confirm($"{item.Label}: {ItemEngine.Show(item.Current)} → {ItemEngine.Show(item.Original)}. Continue?", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        return Report(parsed, await Coordinator(system).RestoreItemsAsync([item.Id]));
    }

    private static async Task<int> ReinstallAppAsync(ParseResult parsed, RemedyOsSystem system, string name, bool yes)
    {
        var removed = system.Manage.Apps.Removed();
        var app = removed.FirstOrDefault(r => string.Equals(r.FamilyName, name, StringComparison.OrdinalIgnoreCase) || string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"RemedyOS did not remove an app with this name. {(removed.Count == 0 ? "It removed none." : $"It removed: {string.Join(", ", removed.Select(r => r.Name))}.")}");
        if (!Confirm($"Install {app.Name} again? Its old data does not come back.", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        var back = await system.Manage.Apps.ReinstallAsync(app.FamilyName);
        return Report(parsed, [new(app.Name, back ? OutcomeKind.Changed : OutcomeKind.Failed, back ? "It is back. Its old data is not." : $"Its files are no longer on this PC. Install it from the Microsoft Store: {AppManager.StorePage(app.FamilyName)}")]);
    }

    private static async Task<int> GoBackAsync(ParseResult parsed, RemedyOsSystem system, FileInfo file, bool yes, bool pointFirst)
    {
        var (differences, missing) = Snapshot.Load(file.FullName).Compare(system.Manage);
        foreach (var (change, now) in differences) Console.WriteLine($"  {change.Kind,-13} {change.Label}: {ItemEngine.Show(now)} → {ItemEngine.Show(change.Value)}");
        if (missing > 0) Console.WriteLine($"  {missing} left out, because they no longer exist or RemedyOS may not change them.");
        if (differences.Count == 0) { Console.WriteLine("  Nothing changed since this snapshot."); return Ok; }
        if (!Confirm("Go back to the snapshot? This also takes back what Windows or other programs changed since then.", yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        if (pointFirst) await RequireRestorePointAsync(system);
        return Report(parsed, await Coordinator(system).ApplyItemsAsync([.. differences.Select(d => d.Change)]));
    }
}
