using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using RemedyOs.Core;
using RemedyOs.Security;

namespace RemedyOs.Management;

/// <summary>What the window writes down before it closes for an update, so that the next start can say how it went and offer the way back.</summary>
/// <param name="IsTold">The user has seen the result.</param>
public sealed record UpdateNote(string From, string To, DateTimeOffset Started, bool IsTold = false);

/// <summary>Both sides of an update write to the folder with the preferences. The installed version leaves its result in the registry, where only administrators can write.</summary>
public sealed class UpdateNotes(string folder)
{
    private string File(string name) => Path.Combine(folder, name);
    private static T? Read<T>(string? text) where T : class { try { return text is null ? null : JsonSerializer.Deserialize<T>(text); } catch (JsonException) { return null; } }

    /// <summary>Where the downloads and the copy of the helper lie until the update is done.</summary>
    public string Downloads => File("Update");
    public string Folder => folder;

    public UpdateNote? Load() => Read<UpdateNote>(WholeFile.Read(File("update.json")));
    public void Save(UpdateNote note) => WholeFile.Write(File("update.json"), JsonSerializer.Serialize(note));
    public void Save(UpdateResult result) => WholeFile.Write(File("update-result.json"), JsonSerializer.Serialize(result));

    /// <summary>Null when the runner did not get to the end.</summary>
    public UpdateResult? Result(UpdateNote note, bool isInstalled) =>
        Read<UpdateResult>(isInstalled ? Registry.GetValue($@"HKEY_LOCAL_MACHINE\SOFTWARE\{ProductInfo.Name}", UpdateInstall.ResultValue, null) as string : WholeFile.Read(File("update-result.json"))) is { } result && result.Time >= note.Started ? result : null;
}

public enum UpdateOutcome
{
    Done,
    /// <summary>Done, and some files are only exchanged when Windows starts again.</summary>
    NeedsRestart,
    /// <summary>It did not work, and the version from before is there and works.</summary>
    KeptOld,
    /// <summary>It did not work, and the version from before could not be put back either.</summary>
    Broken,
}

/// <summary>What became of an update. Written by the runner, because the window is closed meanwhile.</summary>
public sealed record UpdateResult(UpdateOutcome Outcome, string Text, DateTimeOffset Time);

/// <summary>Windows Installer, as far as an update needs it.</summary>
public interface ISetup
{
    /// <summary>The installed RemedyOS: its product code, and the installer that Windows keeps of it.</summary>
    (string Code, string? Package)? Find();
    /// <summary>Runs msiexec without a window and returns its code.</summary>
    int Run(params string[] arguments);
    /// <summary>Whether the program in Program Files starts.</summary>
    bool Works();
}

/// <summary>
/// Replaces RemedyOS by another version of itself. A program cannot exchange its own files while it runs, so a copy of the helper does it from a folder of its own,
/// after the window was closed. If the new version cannot be installed or does not start, the old one comes back.
/// </summary>
public static class UpdateInstall
{
    public const string FolderPrefix = "RemedyOs-update-", PackageName = "update.msi", ResultValue = "Update";
    private const string Helper = "remedyos-cli";
    private const int NeedsRestart = 3010, IsBusy = 1618, IsUnknown = 1605;

    public static string InstalledFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ProductInfo.Name);

    // ---------- The runner ----------

    /// <summary>Copies the helper and what it needs into another folder, and returns the program there.</summary>
    public static string CopyRunner(string program, string to)
    {
        Directory.CreateDirectory(to);
        using var parts = JsonDocument.Parse(File.ReadAllText(Path.Combine(program, $"{Helper}.deps.json")));
        var names = parts.RootElement.GetProperty("targets").EnumerateObject().SelectMany(t => t.Value.EnumerateObject())
            .SelectMany(l => new[] { "runtime", "native" }.Where(k => l.Value.TryGetProperty(k, out _)).SelectMany(k => l.Value.GetProperty(k).EnumerateObject().Select(f => Path.GetFileName(f.Name))))
            .Concat([$"{Helper}.exe", $"{Helper}.dll", $"{Helper}.deps.json", $"{Helper}.runtimeconfig.json"]).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names) if (File.Exists(Path.Combine(program, name))) File.Copy(Path.Combine(program, name), Path.Combine(to, name));
        return Path.Combine(to, $"{Helper}.exe");
    }

    public static void Start(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program)! };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not start the program that installs the update.");
    }

    /// <summary>Waits until no RemedyOS runs from this folder any more.</summary>
    public static async Task WaitForEndAsync(string folder, TimeSpan patience)
    {
        var clock = Stopwatch.StartNew();
        while (IsRunning() && clock.Elapsed < patience) await Task.Delay(250);
        bool IsRunning() => new[] { ProductInfo.Name, Helper }.SelectMany(Process.GetProcessesByName).Any(p =>
        {
            using (p) try { return p.Id != Environment.ProcessId && Path.GetDirectoryName(p.MainModule?.FileName) is { } place && place.Equals(Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        });
    }

    /// <summary>Whether the version in this folder starts. It only says its number and changes nothing.</summary>
    public static bool Works(string folder)
    {
        if (!File.Exists(Path.Combine(folder, $"{ProductInfo.Name}.exe"))) return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(folder, $"{Helper}.exe"), "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            if (process.WaitForExit(60_000)) return process.ExitCode == 0;
            process.Kill();
            return false;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    // ---------- The installed version ----------

    /// <summary>With administrator rights: takes the approved installer and a copy of the helper into a folder that only administrators can open, and starts the copy.</summary>
    public static async Task PrepareAsync(string installer, string sha256, bool isBack)
    {
        TidyUp();
        var folder = ApprovedFile.CreateProtectedFolder(Path.Combine(ProgramFiles, $"{FolderPrefix}{Guid.NewGuid():N}"));
        try
        {
            await ApprovedFile.CopyAsync(installer, sha256, Path.Combine(folder.FullName, PackageName));
            Start(CopyRunner(AppContext.BaseDirectory, Path.Combine(folder.FullName, "runner")), ["worker", "update-run", .. isBack ? ["--back"] : Array.Empty<string>()]);
        }
        catch { folder.Delete(recursive: true); throw; }
    }

    /// <summary>The copy's work. It takes no path from anybody: the installer lies next to it.</summary>
    public static async Task RunAsync(bool isBack)
    {
        var folder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
        if (!Path.GetFileName(folder).StartsWith(FolderPrefix, StringComparison.Ordinal) || !Elevation.IsAdministrator) throw new InvalidOperationException("This only runs as a part of an update.");
        await WaitForEndAsync(InstalledFolder, TimeSpan.FromSeconds(60));
        var result = Exchange(new WindowsSetup(), folder, isBack);
        using (var key = Registry.LocalMachine.CreateSubKey($@"SOFTWARE\{ProductInfo.Name}")) key.SetValue(ResultValue, JsonSerializer.Serialize(result));
        // Explorer passes this on to the desktop of the user, so the window does not get the rights of this helper
        var next = result.Outcome == UpdateOutcome.Broken ? $"{ProductInfo.RepositoryUrl}/releases" : Path.Combine(InstalledFolder, $"{ProductInfo.Name}.exe");
        Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), next);
        // This program cannot delete the folder it runs from. The new version does it
        if (File.Exists(Path.Combine(InstalledFolder, $"{Helper}.exe"))) Start(Path.Combine(InstalledFolder, $"{Helper}.exe"), "worker", "update-tidy");
    }

    // Not Windows\Temp: every program may create folders there, and one with a link in it could lead a deletion with administrator rights somewhere else
    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    /// <summary>Deletes what earlier updates left, as far as nothing runs from there.</summary>
    public static void TidyUp()
    {
        foreach (var folder in Directory.EnumerateDirectories(ProgramFiles, FolderPrefix + "*"))
        {
            if (!Guid.TryParseExact(Path.GetFileName(folder)[FolderPrefix.Length..], "N", out _)) continue;
            try { Directory.Delete(folder, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* still in use: next time */ }
        }
    }

    public static UpdateResult Exchange(ISetup setup, string folder, bool isBack)
    {
        UpdateResult Say(UpdateOutcome outcome, string text) => new(outcome, text, DateTimeOffset.UtcNow);
        var old = setup.Find();
        string? saved = null;
        if (old?.Package is { } package && File.Exists(package)) File.Copy(package, saved = Path.Combine(folder, "before.msi"));
        // Windows Installer never puts an older version over a newer one, so the newer one goes first. Only when there is a way back
        if (isBack && old is { } newer)
        {
            if (saved is null) return Say(UpdateOutcome.KeptOld, "Windows has no copy of the current installer, so there would be no way back if the older version failed. Nothing was changed.");
            if (setup.Run("/x", newer.Code) is var gone && !IsFine(gone)) return Say(UpdateOutcome.KeptOld, Explain(gone));
        }
        var code = setup.Run("/i", Path.Combine(folder, PackageName));
        if (IsFine(code) && setup.Works()) return Say(code == NeedsRestart ? UpdateOutcome.NeedsRestart : UpdateOutcome.Done, "");
        // Refused before anything was done
        if (code == IsUnknown && !(isBack && old is not null)) return Say(UpdateOutcome.KeptOld, Explain(code));
        var why = IsFine(code) ? "The new version was installed but did not start." : Explain(code);
        var now = setup.Find();
        if (now is { } same && same.Code == old?.Code && setup.Works()) return Say(UpdateOutcome.KeptOld, why);
        if (saved is null) return Say(UpdateOutcome.Broken, why);
        if (now is { } half) setup.Run("/x", half.Code);
        return IsFine(setup.Run("/i", saved)) && setup.Works() ? Say(UpdateOutcome.KeptOld, $"{why} The version from before was put back.") : Say(UpdateOutcome.Broken, why);
    }

    private static bool IsFine(int code) => code is 0 or NeedsRestart or 1641;

    private static string Explain(int code) => code switch
    {
        1602 => "The installation was cancelled.",
        1603 => "Windows Installer could not finish and put everything back.",
        IsBusy => "Another program is being installed. Try again when it is done.",
        IsUnknown => "Windows does not clearly say that RemedyOS is registered for the whole PC and not for your account alone.",
        1625 or 1643 or 1644 => "A policy on this PC does not allow it.",
        1633 or 1654 => "This version is not made for this Windows.",
        _ => "Windows Installer could not install it.",
    } + $" (Windows Installer {code})";

    private sealed class WindowsSetup : ISetup
    {
        private const string UpgradeCode = "{BB31A28E-55F4-47FB-AAEC-6D313C3A4BC1}";   // the same as in Package.wxs
        private const string IsInstalled = "5";   // INSTALLSTATE_DEFAULT
        private const int NoMore = 259;   // ERROR_NO_MORE_ITEMS
        private const int OneAccount = 2, WholePc = 4;   // MSIINSTALLCONTEXT_USERUNMANAGED and _MACHINE
        private const int IgnoreThisPc = 1;   // MSIOPENPACKAGEFLAGS_IGNOREMACHINESTATE

        // Every program can register something for this account alone, also under this code. What Windows keeps of it would then run with administrator rights
        public (string Code, string? Package)? Find() => Versions()?.Where(v => Read(v, "State") == IsInstalled).Select(v => ((string, string?)?)(v, Read(v, "LocalPackage"))).FirstOrDefault();

        /// <summary>The codes of all versions that Windows knows, for the whole PC or for this account alone. Null when it cannot read them all: a damaged entry of this account must not hide the others.</summary>
        private static List<string>? Versions()
        {
            var (all, code, answer) = (new List<string>(), new StringBuilder(39), 0);
            while ((answer = MsiEnumRelatedProductsW(UpgradeCode, 0, all.Count, code)) == 0) all.Add(code.ToString());
            return answer == NoMore ? all : null;
        }

        /// <summary>About a program that is installed for the whole PC. Null for all others.</summary>
        private static string? Read(string product, string what)
        {
            var text = new StringBuilder(1024);
            var length = text.Capacity;
            return MsiGetProductInfoExW(product, null, WholePc, what, text, ref length) == 0 && length > 0 ? text.ToString() : null;
        }

        /// <summary>Every answer but a clear "unknown" counts as yes.</summary>
        private static bool IsForOneAccount(string product)
        {
            var length = 0;
            return MsiGetProductInfoExW(product, null, OneAccount, "State", null, ref length) != IsUnknown;
        }

        public int Run(params string[] arguments)
        {
            var product = arguments is ["/x", var code] ? code : CodeOf(arguments[1]);
            for (var left = 24; ; left--)
            {
                // Windows would prefer what is registered for this account alone, so this is asked before each try. For the other versions too, because an installer removes them
                if (product is null || Versions() is not { } versions || versions.Append(product).Any(IsForOneAccount)) return IsUnknown;
                var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var argument in arguments.Concat(["/qn", "/norestart"])) start.ArgumentList.Add(argument);
                using var process = Process.Start(start)!;
                process.WaitForExit();
                // Windows installs one thing at a time. Two minutes are enough for most of them
                if (process.ExitCode != IsBusy || left == 0) return process.ExitCode;
                Thread.Sleep(5000);
            }
        }

        /// <summary>The code of the version in an installer. Only reads the file.</summary>
        private static string? CodeOf(string package)
        {
            if (MsiOpenPackageExW(package, IgnoreThisPc, out var open) != 0) return null;
            var code = new StringBuilder(39);
            var length = code.Capacity;
            try { return MsiGetProductPropertyW(open, "ProductCode", code, ref length) == 0 && length > 0 ? code.ToString() : null; }
            finally { _ = MsiCloseHandle(open); }
        }

        public bool Works() => UpdateInstall.Works(InstalledFolder);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiEnumRelatedProductsW(string upgradeCode, int reserved, int index, StringBuilder product);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiGetProductInfoExW(string product, string? user, int context, string property, StringBuilder? value, ref int length);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiOpenPackageExW(string package, int options, out uint product);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)] private static extern int MsiGetProductPropertyW(uint product, string property, StringBuilder value, ref int length);
        [DllImport("msi.dll")] private static extern int MsiCloseHandle(uint handle);
    }

    // ---------- The portable version ----------

    /// <summary>The copy's work for a version that runs from a folder of the user. It has no administrator rights and needs none.</summary>
    public static async Task RunPortableAsync(string zip, string sha256, string folder, string notes, bool start)
    {
        await WaitForEndAsync(folder, TimeSpan.FromSeconds(60));
        UpdateResult result;
        // Held open from the check to the end, so that it stays the file that was checked
        try
        {
            using var held = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
            result = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(held)).Equals(sha256, StringComparison.OrdinalIgnoreCase)
                ? ExchangeFolder(zip, folder, Works) : new(UpdateOutcome.KeptOld, "The file was changed after you approved it. Nothing was done.", DateTimeOffset.UtcNow);
        }
        catch (IOException e) { result = new(UpdateOutcome.KeptOld, e.Message, DateTimeOffset.UtcNow); }
        new UpdateNotes(notes).Save(result);
        if (start) Start(Path.Combine(folder, $"{ProductInfo.Name}.exe"));
    }

    /// <summary>
    /// Exchanges the files of a portable version for those in the ZIP file. Only files that are in the ZIP file are touched, so whatever else lies in the folder stays.
    /// The new files are unpacked first, and then only renamed. If something fails, all renames are taken back.
    /// </summary>
    /// <param name="works">Whether the version in the folder starts.</param>
    public static UpdateResult ExchangeFolder(string zip, string folder, Func<string, bool> works)
    {
        var place = Path.Combine(folder, ".update");
        var (fresh, before) = (Path.Combine(place, "new"), Path.Combine(place, "before"));
        var done = new Stack<(string From, string To)>();
        try
        {
            if (Directory.Exists(place)) Directory.Delete(place, recursive: true);
            ZipFile.ExtractToDirectory(zip, fresh);
            if (!File.Exists(Path.Combine(fresh, $"{ProductInfo.Name}.exe"))) throw new InvalidDataException("The ZIP file does not contain RemedyOS.");
            foreach (var file in Directory.EnumerateFiles(fresh, "*", SearchOption.AllDirectories).ToList())
            {
                var name = Path.GetRelativePath(fresh, file);
                if (File.Exists(Path.Combine(folder, name))) Move(Path.Combine(folder, name), Path.Combine(before, name));
                Move(file, Path.Combine(folder, name));
            }
            if (!works(folder)) throw new InvalidOperationException("The new version does not start.");
            Forget();
            return new(UpdateOutcome.Done, "", DateTimeOffset.UtcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            try { while (done.TryPop(out var step)) File.Move(step.To, step.From); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return new(UpdateOutcome.Broken, $"{e.Message} The files from before are in {before}.", DateTimeOffset.UtcNow); }
            Forget();
            return new(UpdateOutcome.KeptOld, $"{e.Message} The version from before was put back.", DateTimeOffset.UtcNow);
        }

        void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Move(from, to);
            done.Push((from, to));
        }
        void Forget() { try { if (Directory.Exists(place)) Directory.Delete(place, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the next update does it */ } }
    }
}
