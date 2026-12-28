using System.CommandLine;
using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Optimization.Cleanup;
using RemedyOs.Recovery;

namespace RemedyOs.CLI;

public static partial class Program
{
    private static void AddCleanup(RootCommand root)
    {
        var preset = new Option<CleanupPreset>("--preset") { Description = "Essentials, Balanced, Gaming, Laptop, Privacy, Minimal or Custom, which starts empty.", DefaultValueFactory = _ => CleanupPreset.Essentials };
        var without = new Option<Capability[]>("--without") { Description = $"What you do without. Everything else is kept: {string.Join(", ", CleanupText.Capabilities)}.", AllowMultipleArgumentsPerToken = true };
        var include = new Option<string[]>("--include") { Description = "A rule to select as well, for example app.news. Repeat it, or separate ids with commas.", AllowMultipleArgumentsPerToken = true };
        var keep = new Option<string[]>("--keep") { Description = "A rule to leave alone.", AllowMultipleArgumentsPerToken = true };
        var file = new Option<FileInfo?>("--file") { Description = "Start from a preset that was exported. It never brings an approval with it." };
        var export = new Option<FileInfo?>("--export") { Description = "Write the list to a file to read: .html, .txt or .json." };
        var apply = new Option<bool>("--apply") { Description = "Make the changes, after you agreed. Without it, the list is only shown." };
        var approve = new Option<string?>("--approve") { Description = "Agree without a question, to exactly the list with this code. An earlier run shows the code. It no longer fits when anything on the PC or in the list is different." };
        var loss = new Option<bool>("--accept-data-loss") { Description = "Together with --approve, when the list uninstalls apps." };
        var all = new Option<bool>("--all") { Description = "Show the rules that do not apply here as well." };
        root.Add(Command("cleanup", "Look for apps, startup entries and settings that can go, and show the list. Changes nothing without --apply.", async (p, s) =>
        {
            var choices = p.GetValue(file) is { } from ? CleanupStore.Import(File.ReadAllBytes(from.FullName)).Choices : new CleanupChoices { Preset = p.GetValue(preset) };
            foreach (var capability in p.GetValue(without) ?? []) choices = choices.WithCapability(capability, keep: false);
            foreach (var (ids, choice) in new[] { (Split(p.GetValue(include)), Choice.Include), (Split(p.GetValue(keep)), Choice.Keep) })
                foreach (var id in ids) choices = choices.With(CleanupCatalog.Load().Find(id) is null ? throw new InvalidOperationException($"There is no rule {id}.") : id, choice);
            return await CleanupAsync(p, s, choices, p.GetValue(export), p.GetValue(apply), p.GetValue(approve), p.GetValue(loss), p.GetValue(all));
        }, preset, without, include, keep, file, export, apply, approve, loss, all));
    }

    private static async Task<int> CleanupAsync(ParseResult parsed, RemedyOsSystem system, CleanupChoices choices, FileInfo? export, bool apply, string? approve, bool loss, bool all)
    {
        var asJson = parsed.GetValue(AsJson);
        var folder = SettingsStore.FolderFor(system.IsSandbox);
        var context = await DetectAsync(system);
        var journal = new CleanupJournal(folder);
        if (journal.FindUnfinished() is { } left)
        {
            // Looking at it is enough here. Whatever is still open is simply in the new list again
            Console.Error.WriteLine($"The last cleanup from {left.Started.ToLocalTime():g} was interrupted. What became of it:");
            foreach (var step in left.Reconcile(system, context)) Console.Error.WriteLine($"  {step.Step.Label}: {step.Text}");
            journal.Close();
        }
        var plan = CleanupPlanner.Plan(await CleanupScanner.ScanAsync(system, context, null, CancellationToken.None), choices);
        var code = plan.Fingerprint(BatchRunner.Account);
        if (export is not null) File.WriteAllText(export.FullName, export.Extension.ToUpperInvariant() switch { ".HTML" => PlanReport.ToHtml(plan), ".JSON" => PlanReport.ToJson(plan), ".TXT" => PlanReport.ToText(plan), _ => throw new InvalidOperationException("The name of the file must end with .html, .txt or .json.") });
        if (!asJson) PrintCleanup(plan, all);

        IReadOnlyList<StepResult>? results = null;
        if (apply && plan.Selected.Count > 0)
        {
            if (approve is not null)
            {
                if (!approve.Equals(code, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The list is not the one you agreed to. Look at it again, and use the new code.");
                if (plan.LosesData && !loss) throw new InvalidOperationException("The list uninstalls apps, and their data is lost. Add --accept-data-loss when that is fine.");
            }
            else if (Console.IsInputRedirected) throw new InvalidOperationException($"To agree without a question, add --approve {code}");
            else if (!Confirm($"\n{plan.Action}?", yes: false) || (plan.LosesData && !Confirm("The settings and data of these apps on this PC are lost. Continue?", yes: false))) { Console.WriteLine("Nothing was changed."); return Ok; }
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
            var names = BatchRunner.StepsOf(plan).ToDictionary(s => s.Id, s => s.Label);
            results = await Coordinator(system).RunBatchAsync(BatchRunner.StepsOf(plan), context, journal, m => { if (m.Result is { } r && !asJson) Console.WriteLine($"  {(r.Kind switch { OutcomeKind.Changed => "+", OutcomeKind.AlreadyFine => "=", OutcomeKind.Skipped => "-", _ => "!" })} {names[m.Id]}: {r.Detail}"); }, stop.Token);
        }
        if (asJson)
            PrintJson(new
            {
                Windows = plan.Inventory.Windows.Line, plan.Inventory.Windows.Standing, plan.Inventory.Windows.Problem, Unread = plan.Inventory.Unread.ToDictionary(u => u.Key.ToString(), u => u.Value), Code = code, plan.Action, plan.Summary, plan.LosesData,
                Lines = plan.Lines.Select(l => new { l.Id, l.Name, l.Rule.Kind, l.State, l.Eligibility, l.Why, l.Reason, l.Current, l.Proposed, l.Scope, l.HasReturned, Steps = l.Steps.Select(s => new { s.Target, s.Current, s.Proposed }) }),
                Results = results?.Select(r => new { Rule = r.Id.Split('|')[0], r.Id, r.Kind, r.Detail, r.Finishes }),
            });
        else if (plan.Selected.Count > 0 && !apply) Console.WriteLine($"\nNothing was changed. To do it: add --apply\nCode of this list: {code}");
        return results?.Any(r => r.Kind == OutcomeKind.Failed) == true ? Failed : Ok;
    }

    private static void PrintCleanup(CleanupPlan plan, bool all)
    {
        Console.WriteLine($"  {plan.Inventory.Windows.Line}");
        if (plan.Inventory.Windows.Problem is { } problem) Console.WriteLine($"  {problem}");
        foreach (var (area, why) in plan.Inventory.Unread) Console.WriteLine($"  Not read: {CleanupText.NameOf(area)}. {why}");
        foreach (var state in new[] { LineState.Selected, LineState.Suggested, LineState.NeedsReview, LineState.Keep, LineState.AlreadySet, LineState.Unavailable })
        {
            // What a preset does not mention, and what is not here, only makes the list long
            var lines = plan.Lines.Where(l => l.State == state && (all || l.IsConflict || state is LineState.Selected or LineState.Suggested or LineState.Keep || (state == LineState.NeedsReview && CleanupPlan.IsPartOf(l.Rule, plan.Choices.Preset) && l.Eligibility == Eligibility.Ready))).ToList();
            if (lines.Count == 0) continue;
            Console.WriteLine($"\n{NameOf(state)}");
            foreach (var l in lines) Console.WriteLine($"  {l.Id,-34} {l.Name}{(l.Proposed.Length > 0 ? $": {l.Current} → {l.Proposed}" : "")}\n{"",-36} {l.Why}{(l.HasReturned ? " It came back since RemedyOS removed it." : "")}");
        }
        Console.WriteLine($"\n{(plan.Selected.Count == 0 ? "No changes selected" : string.Join(" · ", plan.Summary))}.");
    }

    private static string NameOf(LineState state) => state switch { LineState.AlreadySet => "Already set", LineState.NeedsReview => "Needs review", _ => state.ToString() };
}
