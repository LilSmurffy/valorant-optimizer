using System.Reflection;

namespace WinPulse.Core;

public static class ProductInfo
{
    public const string Name = "WinPulse";
    public const string Developer = "LilSmurffy";
    public const string Tagline = "Performance. Precision. Control.";
    public const string RepositoryUrl = "https://github.com/LilSmurffy/valorant-optimizer";

    public static string Version { get; } =
        typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    public static string UserDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
}
