using System.Text.Json;
using System.Text.Json.Serialization;
using RemedyOs.Core;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Management;

/// <summary>Everything outside the tweak catalog. In the sandbox every write stays in memory.</summary>
public sealed class ManagementSystem
{
    public ItemEngine Items { get; }
    public AppManager Apps { get; }
    public StartupHandler Startup { get; }
    public RegistryBrowser Registry { get; }
    public IPowerPlans Power { get; }
    /// <summary>The registry values that belong in a snapshot: those the tweaks can change.</summary>
    public IReadOnlyList<(RegistryAddress Address, string Label)> Watched { get; init; } = [];

    /// <summary>For tests, with parts that are made up.</summary>
    internal ManagementSystem(ItemEngine items, AppManager apps, IRegistry registry, IPowerPlans power) =>
        (Items, Apps, Startup, Power, Registry) = (items, apps, new StartupHandler(registry), power, new RegistryBrowser(null, null));

    /// <param name="overlay">The registry in memory, in the sandbox only.</param>
    /// <param name="power">Already in memory in the sandbox, like the registry.</param>
    public ManagementSystem(IRegistry registry, OverlayRegistry? overlay, IPowerPlans power, StateStore machine, StateStore user, IChangeLock changeLock, TimeProvider clock)
    {
        IItemHandler Safe(IItemHandler handler) => overlay is null ? handler : new OverlayHandler(handler);
        // These three write through the registry given, which is already in memory in the sandbox
        Startup = new StartupHandler(registry);
        Power = power;
        var keys = Safe(new RegistryKeyHandler());
        Items = new ItemEngine(new Dictionary<ItemKind, IItemHandler>
        {
            [ItemKind.Startup] = Startup, [ItemKind.RegistryValue] = new RegistryValueHandler(registry), [ItemKind.PageFile] = new PageFileHandler(registry),
            [ItemKind.RegistryKey] = keys, [ItemKind.Service] = Safe(new ServiceHandler()), [ItemKind.Task] = Safe(new TaskHandler()),
            [ItemKind.Feature] = Safe(new FeatureHandler()), [ItemKind.Provisioned] = Safe(new ProvisionedHandler()), [ItemKind.Dns] = Safe(new DnsHandler()),
            [ItemKind.PowerSetting] = new PowerSettingHandler(power), [ItemKind.PowerPlan] = new PowerPlanHandler(power), [ItemKind.ActivePlan] = new ActivePlanHandler(power),
            [ItemKind.BootOption] = Safe(new BootOptionHandler(new WindowsBootOptions())),
        }, machine, user, changeLock, clock);
        Apps = new AppManager(overlay is null ? new WindowsAppPackages() : new SandboxAppPackages(new WindowsAppPackages()), user, changeLock, clock);
        Registry = new RegistryBrowser(overlay, keys as OverlayHandler);
    }
}

/// <summary>
/// What the elevated helper is asked to do with items. Written to a file whose SHA-256 is part of the command line that
/// the user approves, so nothing can swap the file in between. The helper checks every item again by its own rules.
/// </summary>
public sealed record ItemRequest(IReadOnlyList<ItemChange>? Apply, IReadOnlyList<ItemId>? Restore, bool RestoreAll = false)
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public (string File, string Sha256) Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        var file = Path.Combine(folder, $"request-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(file, bytes);
        return (file, ApprovedFile.Hash(bytes));
    }

    public static ItemRequest Load(string file, string sha256) =>
        JsonSerializer.Deserialize<ItemRequest>(ApprovedFile.Read(file, MaxBytes, sha256), Json) ?? throw new InvalidDataException("The request is empty.");

    public IReadOnlyList<TweakOutcome> Run(ItemEngine engine) =>
        [.. Apply is { Count: > 0 } ? engine.Apply(Apply, SettingScope.Machine) : [], .. RestoreAll || Restore is { Count: > 0 } ? engine.Restore(RestoreAll ? null : Restore, SettingScope.Machine) : []];
}
