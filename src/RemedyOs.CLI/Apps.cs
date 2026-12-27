using System.CommandLine;
using RemedyOs.Packages;

namespace RemedyOs.CLI;

/// <summary>
/// The App Center on the command line. It runs as the user who typed it. The hidden "worker" that has administrator rights knows none of this,
/// so nobody can use RemedyOS to install something with rights the user did not give.
/// </summary>
public static partial class Program
{
    private static readonly Option<bool> StoreTerms = new("--accept-store-terms") { Description = "Also use the Microsoft Store. Its terms are at https://aka.ms/microsoft-store-terms-of-transaction, and it learns the region of this PC.", Recursive = true };

    private static void AddApps(RootCommand root, Option<bool> yes)
    {
        var apps = new Command("apps", "Find, install, update and remove apps with Windows Package Manager.") { StoreTerms };
        var ids = new Argument<string[]>("id") { Description = "Exact ids such as Mozilla.Firefox. Ids of the Microsoft Store start with msstore:.", Arity = ArgumentArity.ZeroOrMore };
        var words = new Argument<string>("words") { Description = "What to look for." };
        var filter = new Argument<string?>("words") { Description = "Show only what fits.", Arity = ArgumentArity.ZeroOrOne };
        var online = new Option<bool>("--online") { Description = "Also ask the source for package ids and newer versions." };
        var all = new Option<bool>("--all") { Description = "Every app that has a newer version." };
        var file = new Option<FileInfo?>("--file") { Description = "A list of apps that RemedyOS wrote." };
        var collection = new Option<string?>("--collection") { Description = "A collection: essentials, gaming, creator, developer or privacy." };
        var output = new Option<FileInfo>("--file") { Description = "Where to write the list.", Required = true };
        var name = new Option<string>("--name") { Description = "A title for the list.", DefaultValueFactory = _ => "My apps" };

        Command Sub(string title, string description, Func<ParseResult, IPackageProvider, CancellationToken, Task<int>> run, params Symbol[] parts)
        {
            var command = new Command(title, description);
            foreach (var part in parts) if (part is Option option) command.Add(option); else command.Add((Argument)part);
            command.SetAction((p, stop) => run(p, p.GetValue(Sandbox) ? FakeProvider.ForSandbox(AppCatalog.Default) : new WinGetProvider { IsStoreAllowed = p.GetValue(StoreTerms) }, stop));
            apps.Add(command);
            return command;
        }

        Sub("status", "Is Windows Package Manager there? Changes nothing.", async (p, provider, stop) =>
        {
            var state = await provider.CheckAsync(stop);
            if (p.GetValue(AsJson)) PrintJson(state);
            else Console.WriteLine(state.IsReady ? $"  Windows Package Manager {state.Version} is ready." : $"  {state.Message}");
            return state.IsReady ? Ok : Failed;
        });
        Sub("list", "Show the apps that RemedyOS picked. Works without the internet.", (p, _, _) =>
        {
            var found = AppCatalog.Default.Search(p.GetValue(filter));
            if (p.GetValue(AsJson)) return Task.FromResult(PrintJson(found.Select(a => new { a.Name, a.Publisher, a.Category, a.Purpose, Id = a.Winget, Source = "winget", a.Note })));
            foreach (var app in found) Console.WriteLine($"  {app.Name,-34} {app.Winget,-46} {app.Purpose}");
            Console.WriteLine($"  {found.Count} of {AppCatalog.Default.Apps.Count} apps, last compared with the source on {AppCatalog.Default.Checked:d}.");
            return Task.FromResult(Ok);
        }, filter);
        Sub("search", "Search the whole catalogue of Windows Package Manager. This goes online.", async (p, provider, stop) =>
        {
            var found = await provider.SearchAsync(p.GetValue(words)!, 50, stop);
            if (p.GetValue(AsJson)) return PrintJson(found.Select(f => new { f.Name, f.Publisher, f.Version, f.Key.Id, Source = f.Key.SourceName, Picked = AppCatalog.Default.Find(f.Key) is not null }));
            foreach (var app in found) Console.WriteLine($"  {(AppCatalog.Default.Find(app.Key) is null ? ' ' : '*')} {app.Name,-34} {app.Key.Id,-46} {app.Version,-18} {app.Publisher}");
            Console.WriteLine(found.Count == 0 ? "  Nothing was found." : "  * is in the list of RemedyOS. Everything else was not looked at by RemedyOS.");
            return Ok;
        }, words);
        Sub("installed", "Show the installed programs. Changes nothing.", async (p, provider, stop) => PrintInstalled(p, await provider.InstalledAsync(p.GetValue(online), stop), p.GetValue(online)), online);
        Sub("updates", "Show programs that have a newer version. This goes online.", async (p, provider, stop) => PrintInstalled(p, [.. (await provider.InstalledAsync(true, stop)).Where(a => a.Available is not null)], true));

        Sub("install", "Install apps, after showing what they are.", async (p, provider, stop) => await ChangeAsync(p, provider, PackageAction.Install, await WantedAsync(p.GetValue(ids), p.GetValue(file), p.GetValue(collection), stop), p.GetValue(yes), stop), ids, file, collection, yes);
        Sub("update", "Update installed apps, after showing what they are.", async (p, provider, stop) =>
        {
            var wanted = p.GetValue(all) ? [.. (await provider.InstalledAsync(true, stop)).Where(a => a is { Key: not null, Available: not null }).Select(a => a.Key!)] : await WantedAsync(p.GetValue(ids), null, null, stop);
            if (wanted.Count == 0) { if (p.GetValue(AsJson)) return PrintJson(Array.Empty<object>()); Console.WriteLine("  Everything that Windows Package Manager knows is up to date."); return Ok; }
            return await ChangeAsync(p, provider, PackageAction.Update, wanted, p.GetValue(yes), stop);
        }, ids, all, yes);
        Sub("remove", "Remove installed apps, after showing what they are. Their data can be lost.", async (p, provider, stop) => await ChangeAsync(p, provider, PackageAction.Remove, await WantedAsync(p.GetValue(ids), null, null, stop), p.GetValue(yes), stop), ids, yes);
        Sub("export", "Write a list of apps for another PC. Without ids or a collection, it holds the installed apps that Windows Package Manager knows.", async (p, provider, stop) =>
        {
            var keys = p.GetValue(ids) is { Length: > 0 } || p.GetValue(collection) is not null ? await WantedAsync(p.GetValue(ids), null, p.GetValue(collection), stop) : [.. (await provider.InstalledAsync(true, stop)).Where(a => a.Key is not null).Select(a => a.Key!).Distinct()];
            var target = p.GetValue(output)!;
            await File.WriteAllTextAsync(target.FullName, AppListFile.Write(p.GetValue(name)!, keys), stop);
            Console.WriteLine($"  Wrote {keys.Count} apps to {target.FullName}.");
            return Ok;
        }, ids, collection, output, name);
        Sub("preview", "Show what a list of apps holds. Installs nothing.", async (p, provider, stop) =>
        {
            var list = await AppListFile.OpenAsync(p.GetValue(output)!.FullName, stop);
            if (p.GetValue(AsJson)) return PrintJson(new { list.Name, Apps = list.Apps.Select(k => new { k.Id, Source = k.SourceName, AppCatalog.Default.Find(k)?.Name }) });
            Console.WriteLine($"  {list.Name}: {list.Apps.Count} apps");
            foreach (var key in list.Apps) Console.WriteLine($"  {key,-52} {AppCatalog.Default.Find(key)?.Name ?? "not in the list of RemedyOS"}");
            return Ok;
        }, output);
        var report = new Option<FileInfo?>("--report") { Description = "Also write every live entry into this file." };
        Sub("validate", "Compare every app that RemedyOS picked with the source. Changes nothing.", async (p, provider, stop) =>
        {
            // One look first: without a connection, every entry would seem to be wrong
            if (await provider.CheckAsync(stop) is { IsReady: false } state) throw new InvalidOperationException(state.Message);
            await provider.DetailsAsync(AppCatalog.Default.Apps[0].Key, stop);
            var found = await CatalogCheck.RunAsync(provider, AppCatalog.Default.Apps, null, stop);
            var wrong = found.Where(f => f.Problem is not null).ToList();
            if (p.GetValue(report) is { } target) await File.WriteAllTextAsync(target.FullName, System.Text.Json.JsonSerializer.Serialize(found.Select(f => new { f.App.Winget, f.App.Name, f.App.Category, Publisher = f.Live?.Publisher, f.Live?.Version, f.Live?.InstallerType, f.Live?.Architecture, f.Problem }), Json), stop);
            if (p.GetValue(AsJson)) PrintJson(wrong.Select(f => new { f.App.Winget, f.Problem }));
            else foreach (var f in wrong) Console.WriteLine($"  {f.App.Winget}: {f.Problem}");
            if (!p.GetValue(AsJson)) Console.WriteLine($"  {found.Count - wrong.Count} of {found.Count} apps in {found.Select(f => f.App.Category).Distinct().Count()} categories are as they should be.");
            return wrong.Count == 0 ? Ok : Failed;
        }, report);
        root.Add(apps);
    }

    private static int PrintInstalled(ParseResult parsed, IReadOnlyList<InstalledApp> apps, bool asked)
    {
        if (parsed.GetValue(AsJson)) return PrintJson(apps.Select(a => new { a.Name, a.Publisher, a.Version, a.Available, a.Key?.Id, Source = a.Key?.SourceName, a.LocalId }));
        foreach (var app in apps) Console.WriteLine($"  {app.Name,-44} {app.Version,-22} {(app.Available is null ? "" : "→ " + app.Available),-22} {app.Key?.Id ?? (asked ? "unknown to Windows Package Manager" : "")}");
        Console.WriteLine($"  {apps.Count} programs{(asked ? "" : ". With --online, you also see their package ids and newer versions")}");
        return Ok;
    }

    private static async Task<IReadOnlyList<PackageKey>> WantedAsync(string[]? ids, FileInfo? file, string? collection, CancellationToken stop)
    {
        var keys = (ids ?? []).Select(id => (id.Contains(':') ? PackageKey.Parse(id) : PackageKey.From(id, "winget")) ?? throw new InvalidOperationException($"'{id}' is not a package id.")).ToList();
        if (file is not null) keys.AddRange((await AppListFile.OpenAsync(file.FullName, stop)).Apps);
        if (collection is not null) keys.AddRange((AppCatalog.Default.Collections.FirstOrDefault(c => c.Id.Equals(collection, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException($"There is no collection '{collection}'.")).Apps.Select(a => new PackageKey(a, PackageSource.WinGet)));
        return [.. keys.Distinct()];
    }

    private static async Task<int> ChangeAsync(ParseResult parsed, IPackageProvider provider, PackageAction action, IReadOnlyList<PackageKey> keys, bool yes, CancellationToken stop)
    {
        if (keys.Count == 0) throw new InvalidOperationException("Name at least one app.");
        var state = await provider.CheckAsync(stop);
        if (!state.IsReady) throw new InvalidOperationException(state.Message);
        var json = parsed.GetValue(AsJson);
        var review = await PackageReview.PrepareAsync(provider, AppCatalog.Default, keys.Select(k => (k, AppCatalog.Default.Find(k)?.Name ?? k.Id, "")), action, null, stop);
        if (!json)
            foreach (var item in review)
            {
                Console.WriteLine($"  {(item.CanRun ? '+' : '-')} {item.Name} by {item.Publisher} ({item.Key})");
                if (item.Problem is not null) { Console.WriteLine($"      Left out: {item.Problem}"); continue; }
                var details = item.Details!;
                Console.WriteLine($"      {(action == PackageAction.Remove ? details.InstalledVersion : details.InstalledVersion is null ? details.Version : $"{details.InstalledVersion} → {details.AvailableUpdate}")}{(details.Elevation is Elevation.Needed or Elevation.AsksItself ? ", asks for administrator rights" : "")}");
                foreach (var agreement in action == PackageAction.Remove ? [] : details.Agreements) Console.WriteLine($"      {agreement.Label}: {(agreement.Text.Length > 200 ? agreement.Text[..200] + "…" : agreement.Text)} {agreement.Link}");
                if (item.Warning is not null) Console.WriteLine($"      Note: {item.Warning}");
            }
        var ready = review.Where(r => r.CanRun).ToList();
        if (ready.Count == 0) { if (json) PrintJson(review.Select(r => new { r.Key.Id, End = "Skipped", Message = r.Problem })); else Console.WriteLine("  There is nothing to do."); return review.All(r => r.Details?.InstalledVersion is not null == (action != PackageAction.Remove)) ? Ok : Failed; }
        var question = action switch
        {
            PackageAction.Install => $"Install these {ready.Count} apps and accept the terms of their makers?",
            PackageAction.Update => $"Update these {ready.Count} apps? Going back to the old version is usually not possible.",
            _ => $"Remove these {ready.Count} apps? Their settings and data can be lost, and RemedyOS cannot bring them back.",
        };
        if (!Confirm(question, yes)) { Console.WriteLine("Nothing was changed."); return Ok; }
        var queue = new PackageQueue(provider);
        queue.Changed += job => { if (!json && job is { State: JobState.Finished, Result: { } r }) Console.WriteLine($"  {(r.IsFine ? "Done" : "Not done")}: {job.Name}. {r.Message}{(r.Code is null ? "" : $" ({r.Code})")}"); };
        using var interrupted = stop.Register(queue.Stop);
        queue.Add(ready.Select(r => (r.Key, r.Name)), action);
        await queue.RunAsync();
        if (json) PrintJson(queue.Jobs.Select(j => new { j.Key.Id, j.Action, j.Result!.End, j.Result.Message, j.Result.Code, j.Result.Version }));
        return queue.Jobs.All(j => j.Result!.IsFine) ? Ok : Failed;
    }
}
