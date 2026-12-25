using WinPulse.Core;
using WinPulse.Gaming;
using WinPulse.Hardware;
using WinPulse.Recovery;
using WinPulse.Security;

namespace WinPulse.Optimization;

/// <summary>Connects the engine to Windows, or to an in-memory copy of it in sandbox mode.</summary>
public sealed class WinPulseSystem
{
    public bool IsSandbox { get; }
    public IRegistry Registry { get; }
    public IPowerPlans Power { get; }
    public OptimizationEngine Engine { get; }

    /// <summary>The plan Windows is really using. In the sandbox that is not the plan the sandbox pretends to use.</summary>
    public string RealPlanName { get { var real = new WindowsPowerPlans(); return real.NameOf(real.GetActive()); } }

    public WinPulseSystem(bool sandbox)
    {
        IsSandbox = sandbox;
        Registry = new GuardedRegistry(sandbox ? new OverlayRegistry(new WindowsRegistry()) : new WindowsRegistry());
        Power = sandbox ? new OverlayPowerPlans(new WindowsPowerPlans()) : new WindowsPowerPlans();
        Engine = new OptimizationEngine(Catalog.LoadBuiltIn(), Registry, Power,
            new StateStore(Registry, SettingScope.Machine), new StateStore(Registry, SettingScope.User),
            sandbox ? new NoChangeLock() : new SystemChangeLock(), TimeProvider.System);
    }

    public async Task<SystemContext> DetectAsync()
    {
        var hardware = Task.Run(HardwareDetector.Detect);
        var games = Task.Run(() => GameDetector.Detect(LauncherFolders.Real()));
        var signedIn = Task.Run(Elevation.IsSignedInUser);
        var antivirus = Task.Run(AntivirusStatus.IsOn);
        return new SystemContext(await hardware, await games)
        {
            IsSignedInUser = await signedIn, AntivirusOn = await antivirus, UserAccountControlOn = Elevation.IsPromptOn, OnBattery = SystemMonitor.ReadBattery() is { PluggedIn: false },
        };
    }
}

/// <summary>
/// Makes changes with as few rights as possible: per-user settings in this process, machine-wide ones in an
/// elevated winpulse-cli.exe that only accepts tweak ids from its own built-in catalog.
/// </summary>
public sealed class ChangeCoordinator(WinPulseSystem system, string helperPath)
{
    public const string Declined = "Administrator rights were declined. Nothing machine-wide was changed.";

    private bool CanChangeMachine => system.IsSandbox || Elevation.IsAdministrator;

    public async Task<IReadOnlyList<TweakOutcome>> ApplyAsync(IReadOnlyCollection<string> ids, SystemContext context)
    {
        var plan = system.Engine.Plan(ids, context);
        if (plan.Problems.Count > 0) return [.. plan.Problems.Select(p => new TweakOutcome(p.Id, OutcomeKind.Failed, p.Message))];
        var outcomes = new List<TweakOutcome>(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.User)));
        var machine = plan.Changes.Where(c => c.Tweak.Definition.RequiresAdministrator).Select(c => c.Id).ToList();
        if (machine.Count == 0 || CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.Apply(ids, context, SettingScope.Machine)));
        else outcomes.AddRange(await RunHelperAsync("apply", "Apply", machine));
        return outcomes;
    }

    /// <param name="ids">Null restores everything.</param>
    public async Task<IReadOnlyList<TweakOutcome>> RestoreAsync(IReadOnlyCollection<string>? ids)
    {
        var outcomes = new List<TweakOutcome>(await Task.Run(() => system.Engine.Restore(ids, SettingScope.User)));
        var state = system.Engine.LoadState(SettingScope.Machine);
        var machine = state.Applied.Select(a => a.Id).Concat(state.Baseline.Select(b => b.TweakId ?? b.Address.ToString()))
            .Concat(state.Power is null ? [] : state.Power.Claims.Select(c => c.TweakId).Append("power-plan"))
            .Distinct().Where(id => ids is null || ids.Contains(id)).ToList();
        if (machine.Count == 0) return outcomes;
        if (CanChangeMachine) outcomes.AddRange(await Task.Run(() => system.Engine.Restore(ids, SettingScope.Machine)));
        else outcomes.AddRange(await RunHelperAsync("restore", "Restore", ids is null ? [] : machine));
        return outcomes;
    }

    /// <summary>Returns a message for the user.</summary>
    public async Task<string> ImportLegacyAsync(SystemContext context)
    {
        if (LegacyReader.ReadInstalled(system.Registry) is not { } legacy) return "This PC has no Valorant Optimizer backup.";
        var user = system.Engine.ImportLegacy(legacy, context, SettingScope.User);
        var machine = CanChangeMachine ? system.Engine.ImportLegacy(legacy, context, SettingScope.Machine) : null;
        if (!CanChangeMachine)
        {
            var code = await Elevation.RunElevatedAsync(helperPath, ["worker", "import"]);
            if (code is null) return Declined;
            if (code == 0) machine = system.Engine.LoadState(SettingScope.Machine).LegacyImport;
        }
        var values = (user?.Values ?? 0) + (machine?.Values ?? 0);
        return values == 0 && machine is not { PowerPlan: true }
            ? "Nothing new to import: WinPulse already has these originals."
            : $"Imported {values} original value(s){(machine is { PowerPlan: true } ? " and your original power plan" : "")}. No Windows setting was changed.";
    }

    private async Task<IReadOnlyList<TweakOutcome>> RunHelperAsync(string command, string action, IReadOnlyCollection<string> ids)
    {
        var started = DateTimeOffset.UtcNow;
        var code = await Elevation.RunElevatedAsync(helperPath, ["worker", command, .. ids.SelectMany(id => new[] { "--id", id })]);
        if (code is null) return [.. ids.DefaultIfEmpty("machine-wide settings").Select(id => new TweakOutcome(id, OutcomeKind.Skipped, Declined))];
        // The helper has no window. What it did is in the machine-wide history, which only it could have written.
        var done = system.Engine.LoadState(SettingScope.Machine).History.Where(h => h.Time >= started && h.Action == action)
            .Select(h => new TweakOutcome(h.Target, h.Success ? OutcomeKind.Changed : OutcomeKind.Failed, h.Detail)).ToList();
        return done.Count > 0 ? done : [new("machine-wide settings", OutcomeKind.Failed, $"The administrator helper stopped with code {code}.")];
    }
}
