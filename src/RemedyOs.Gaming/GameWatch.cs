using System.Diagnostics;

namespace RemedyOs.Gaming;

public enum GamePhase { WaitingForGame, Playing, Ended }

/// <summary>Whether a game runs. Replaceable, so tests need no game.</summary>
public interface IGameWatch
{
    TimeSpan Interval { get; }
    /// <summary>How long to wait for the game to start.</summary>
    TimeSpan StartLimit { get; }
    bool IsRunning(string process);
}

/// <summary>Looks at the list of running programs every few seconds. Never opens the game's process, so anti-cheat has nothing to object to.</summary>
public sealed class GameWatch : IGameWatch
{
    public TimeSpan Interval => TimeSpan.FromSeconds(3);
    public TimeSpan StartLimit => TimeSpan.FromMinutes(10);
    public bool IsRunning(string process) => Find(process) is not null;

    /// <summary>The program that has a window, or else the newest one.</summary>
    public static int? Find(string process)
    {
        var found = Process.GetProcessesByName(process);
        try { return found.Length == 0 ? null : (found.FirstOrDefault(p => p.MainWindowHandle != 0) ?? found.MaxBy(p => p.Id)!).Id; }
        finally { foreach (var p in found) p.Dispose(); }
    }
}
