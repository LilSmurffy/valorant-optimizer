using RemedyOs.Core;
using RemedyOs.Optimization;
using RemedyOs.Recovery;
using RemedyOs.Security;

namespace RemedyOs.Tests;

/// <summary>Can be told to fail, or to pretend a write worked, like a policy or a driver would.</summary>
internal sealed class FaultyRegistry(IRegistry inner) : IRegistry
{
    public Func<RegistryAddress, bool> Throws { get; set; } = _ => false;
    public Func<RegistryAddress, bool> Ignores { get; set; } = _ => false;

    /// <summary>What happened, in order.</summary>
    public List<string> Log { get; } = [];

    public RegistryData? Read(RegistryAddress address) => inner.Read(address);
    public void Flush(RegistryAddress address) => Log.Add($"flush {address.Key}");
    public void Write(RegistryAddress address, RegistryData data)
    {
        if (Throws(address)) throw new UnauthorizedAccessException("Access is denied.");
        Log.Add($"write {address.ValueName}");
        if (!Ignores(address)) inner.Write(address, data);
    }
    public void Delete(RegistryAddress address) { if (Throws(address)) throw new UnauthorizedAccessException("Access is denied."); inner.Delete(address); }
}

internal sealed class World
{
    public static readonly Guid UserPlan = new("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OtherPlan = new("22222222-2222-2222-2222-222222222222");
    public static readonly Guid LegacyPlan = new("33333333-3333-3333-3333-333333333333");
    public static readonly PowerSettingId Pcie = Setting("pcie-full-speed", 0), Idle = Setting("cpu-idle", 0), IdleP = Setting("cpu-idle", 1), Parking = Setting("p-cores-awake", 0);
    public static readonly RegistryAddress Scheduling = new(SettingScope.Machine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation");
    public static readonly RegistryAddress GameMode = new(SettingScope.User, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
    public static readonly RegistryAddress Gpu = new(SettingScope.User, @"Software\Microsoft\DirectX\UserGpuPreferences", ValorantExe);
    public const string ValorantExe = @"D:\Games [EU]\VALORANT-Win64-Shipping.exe";

    public FaultyRegistry Registry { get; } = new(new OverlayRegistry());
    public OverlayPowerPlans Power { get; }
    public OptimizationEngine Engine { get; }

    public World()
    {
        Dictionary<PowerSettingId, uint> values = new() { [Pcie] = 2, [Idle] = 100, [IdleP] = 100, [Parking] = 50 };
        foreach (var change in Catalog.LoadBuiltIn().Tweaks.SelectMany(t => t.Power)) values.TryAdd(change.Id, change.Fine == PowerFine.Higher ? change.Value - 5 : change.Value + 5);
        Power = new(UserPlan, [(new(UserPlan, "Mine"), new(values)), (new(OtherPlan, "Other"), new(values)), (new(PowerPlanExtensions.Balanced, "Balanced"), new(values))]);
        Engine = Create();
    }

    /// <summary>A second engine on the same PC, like starting the program again.</summary>
    public OptimizationEngine Create(Catalog? catalog = null)
    {
        var guarded = new GuardedRegistry(Registry);
        return new(catalog ?? Catalog.LoadBuiltIn(), guarded, Power, new StateStore(guarded, SettingScope.Machine), new StateStore(guarded, SettingScope.User), new NoChangeLock(), TimeProvider.System);
    }

    private static PowerSettingId Setting(string id, int index) => Catalog.LoadBuiltIn().Tweaks.Single(t => t.Id == id).Power[index].Id;

    public static SystemContext Pc(bool laptop = false, bool hybrid = false, bool twoGpus = false, bool valorant = true, bool signedIn = true, Vendor cpu = Vendor.Intel, int build = 26100)
    {
        var gpu = new GpuInfo("Test GPU", Vendor.Nvidia, "1.0", null);
        return new(new HardwareProfile("Test PC", laptop, new CpuInfo("Test CPU", cpu, 8, 16, hybrid ? 4 : 8, hybrid ? 4 : 0, 3000),
                twoGpus ? [gpu, gpu with { Vendor = Vendor.Intel }] : [gpu], new MemoryInfo(16L << 30, []), [], new OsInfo("Windows 11", build, 1, "x64")),
            valorant ? [new DetectedGame("valorant", "VALORANT", "Riot Games", null, ValorantExe)] : []) { IsSignedInUser = signedIn };
    }

    public static readonly SystemContext Laptop = Pc(laptop: true, hybrid: true, twoGpus: true);

    public TweakCondition Condition(string id) => Engine.Audit(Laptop).Single(s => s.Id == id).Condition;
    public TweakOutcome Apply(string id, SettingScope scope) => Assert.Single(Engine.Apply([id], Laptop, scope));
    public StateDocument Machine => Engine.LoadState(SettingScope.Machine);
    public StateDocument User => Engine.LoadState(SettingScope.User);
}
