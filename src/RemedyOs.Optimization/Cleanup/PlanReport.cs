using System.Net;
using System.Text;
using System.Text.Json;

namespace RemedyOs.Optimization.Cleanup;

/// <summary>
/// The list as a file for people. It holds names of rules and apps, states and reasons, and no account, path, serial number or other fact about the person.
/// Everything is escaped, because names of apps come from other people.
/// </summary>
public static class PlanReport
{
    private sealed record Row(string Action, string Item, string Current, string Proposed, string Scope, string Stops, string DataLoss, string Recovery);

    private static Row RowOf(PlanLine l) => new(
        l.Rule.Kind switch { CleanupKind.App => "Uninstall", CleanupKind.Startup => "Turn off at sign-in", CleanupKind.Task => "Turn off task", CleanupKind.Feature => "Turn off feature", CleanupKind.Service => "Change service", _ => "Change setting" },
        l.Name, l.Current, l.Proposed, l.IsMachineWide ? "Everybody on this PC" : "Only you", l.Rule.Stops, l.Rule.Loses ?? (l.Rule.IsRemoval ? "Its settings and data on this PC." : "Nothing."), $"{PlanLine.NameOf(l.Recovery)}. {l.RecoveryText}");

    public static string ToText(CleanupPlan plan)
    {
        var text = new StringBuilder().AppendLine("RemedyOS cleanup plan").AppendLine(plan.Inventory.Windows.Line).AppendLine($"Preset: {CleanupText.NameOf(plan.Choices.Preset)}").AppendLine("This is a list to read. Nothing was changed by making it.").AppendLine();
        text.AppendLine(plan.Selected.Count == 0 ? "No changes selected." : string.Join(" · ", plan.Summary) + ".");
        foreach (var row in plan.Selected.Select(RowOf))
            text.AppendLine().AppendLine($"{row.Action}: {row.Item}").AppendLine($"  Now:        {row.Current}").AppendLine($"  Then:       {row.Proposed}").AppendLine($"  For:        {row.Scope}").AppendLine($"  What stops: {row.Stops}").AppendLine($"  Data lost:  {row.DataLoss}").AppendLine($"  Way back:   {row.Recovery}");
        var kept = plan.Lines.Where(l => l.State == LineState.Keep).ToList();
        if (kept.Count > 0) { text.AppendLine().AppendLine("Kept"); foreach (var l in kept) text.AppendLine($"  {l.Name}: {l.Why}"); }
        return text.ToString();
    }

    public static string ToHtml(CleanupPlan plan)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>RemedyOS cleanup plan</title>\n<style>body{font:15px/1.5 'Segoe UI',sans-serif;max-width:1100px;margin:32px auto;padding:0 16px}table{border-collapse:collapse;width:100%}th,td{text-align:left;vertical-align:top;padding:8px;border-bottom:1px solid #ccc}</style></head><body>\n");
        html.Append($"<h1>RemedyOS cleanup plan</h1>\n<p>{E(plan.Inventory.Windows.Line)}<br>Preset: {E(CleanupText.NameOf(plan.Choices.Preset))}</p>\n<p>This is a list to read. Nothing was changed by making it.</p>\n<h2>{E(plan.Selected.Count == 0 ? "No changes selected" : string.Join(" · ", plan.Summary))}</h2>\n");
        if (plan.Selected.Count > 0)
        {
            html.Append("<table><tr><th>Action</th><th>Item</th><th>Now</th><th>Then</th><th>For</th><th>What stops working</th><th>Data lost</th><th>Way back</th></tr>\n");
            foreach (var r in plan.Selected.Select(RowOf)) html.Append($"<tr>{string.Concat(new[] { r.Action, r.Item, r.Current, r.Proposed, r.Scope, r.Stops, r.DataLoss, r.Recovery }.Select(c => $"<td>{E(c)}</td>"))}</tr>\n");
            html.Append("</table>\n");
        }
        var kept = plan.Lines.Where(l => l.State == LineState.Keep).ToList();
        if (kept.Count > 0) html.Append("<h2>Kept</h2>\n<ul>").Append(string.Concat(kept.Select(l => $"<li>{E(l.Name)}: {E(l.Why)}</li>"))).Append("</ul>\n");
        return html.Append("</body></html>\n").ToString();
    }

    public static string ToJson(CleanupPlan plan) => JsonSerializer.Serialize(new
    {
        Format = "RemedyOS cleanup plan", Schema = 1, Windows = plan.Inventory.Windows.Line, Rules = CleanupCatalog.Load().Version, Preset = CleanupText.NameOf(plan.Choices.Preset),
        Changes = plan.Selected.Select(l => new { Rule = l.Id, l.Rule.Kind, Item = l.Name, l.Current, l.Proposed, l.Scope, l.Rule.Stops, DataLoss = l.Rule.Loses, Recovery = PlanLine.NameOf(l.Recovery) }),
        Kept = plan.Lines.Where(l => l.State == LineState.Keep).Select(l => new { Rule = l.Id, Item = l.Name, l.Why }),
    }, CleanupStore.Json);
}
