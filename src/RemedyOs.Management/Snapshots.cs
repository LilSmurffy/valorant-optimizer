using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Recovery;

namespace RemedyOs.Management;

/// <summary>How services, tasks, startup apps, features, DNS, the page file and the registry values of the tweaks were at one moment, saved as a file the user keeps.</summary>
public sealed record Snapshot(int Schema, string Version, DateTimeOffset Taken, IReadOnlyList<ItemChange> Items)
{
    public const int CurrentSchema = 1;
    private const long MaxBytes = 16 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static Snapshot Take(ManagementSystem system)
    {
        var items = new List<ItemChange>();
        // Whole lists at the same time, because asking Windows for hundreds of things one by one takes minutes
        var (services, tasks, features) = (Task.Run(ServiceHandler.List), Task.Run(Tasks), Task.Run(FeatureHandler.List));
        items.AddRange(services.GetAwaiter().GetResult().Where(s => s.Protected is null).Select(s => new ItemChange(ItemKind.Service, s.Name, s.StartType, s.DisplayName)));
        items.AddRange(tasks.GetAwaiter().GetResult().Where(t => t.Protected is null).Select(t => new ItemChange(ItemKind.Task, t.Path, t.IsEnabled ? Switch.On : Switch.Off, t.Name)));
        items.AddRange(system.Startup.List().Select(s => new ItemChange(ItemKind.Startup, s.Target, s.IsEnabled ? Switch.On : Switch.Off, s.Name)));
        items.AddRange(features.GetAwaiter().GetResult().Where(f => f.Protected is null).Select(f => new ItemChange(ItemKind.Feature, f.Name, f.IsEnabled ? Switch.On : Switch.Off, f.Title)));
        foreach (var adapter in NetworkTools.Adapters())
            foreach (var v6 in new[] { false, true }) items.Add(new(ItemKind.Dns, DnsHandler.Target(adapter.Id, v6), null, $"DNS of {adapter.Name}, IPv{(v6 ? 6 : 4)}"));
        items.Add(new(ItemKind.PageFile, PageFileHandler.Target, null, "Page file"));
        items.AddRange(system.Watched.Select(w => new ItemChange(ItemKind.RegistryValue, RegFile.Target(w.Address), null, w.Label)));
        return new(CurrentSchema, ProductInfo.Version, DateTimeOffset.Now,
            [.. items.Select(i => i with { Value = i.Value is null ? system.Items.Read(i.Id) : system.Items.Current(i.Kind, i.Target, i.Value) }).Where(i => i.Value is not null || i.Kind == ItemKind.RegistryValue)]);   // a registry value that does not exist is a state too
    }

    /// <summary>A snapshot without tasks is better than none, on a PC whose Task Scheduler is switched off.</summary>
    private static IReadOnlyList<TaskEntry> Tasks() { try { return TaskHandler.List(); } catch (SwitchedOffException) { return []; } }

    public string Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"RemedyOs-snapshot-{Taken:yyyyMMdd-HHmmss}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(this, Json));
        return file;
    }

    public static Snapshot Load(string file)
    {
        if (new FileInfo(file).Length > MaxBytes) throw new InvalidDataException("This file is too large to be a snapshot.");
        try
        {
            return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file), Json) is { Schema: CurrentSchema, Items: not null } snapshot && !snapshot.Items.Contains(null!) ? snapshot : throw new InvalidDataException("This is not a RemedyOS snapshot.");
        }
        catch (JsonException) { throw new InvalidDataException("This is not a RemedyOS snapshot."); }
    }

    /// <summary>What has to change to get back to the snapshot. Things that no longer exist, or that are protected, are left out and counted.</summary>
    public (IReadOnlyList<(ItemChange Change, string? Now)> Changes, int Missing) Compare(ManagementSystem system)
    {
        var list = new List<(ItemChange, string?)>();
        var missing = 0;
        var today = Take(system).Items.ToDictionary(i => i.Id, i => i.Value);
        foreach (var item in Items.DistinctBy(i => i.Id))
        {
            // A snapshot is a file anyone could have edited, so it may only touch what a snapshot of today would have, and nothing else in the registry
            if (!today.TryGetValue(item.Id, out var now)) missing++;   // gone, or protected
            else if (now != item.Value) { if (system.Items.Refuse(item) is null) list.Add((item, now)); else missing++; }
        }
        return (list, missing);
    }
}
