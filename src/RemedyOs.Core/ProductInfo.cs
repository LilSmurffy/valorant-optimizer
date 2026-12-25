using System.Reflection;

namespace RemedyOs.Core;

public static class ProductInfo
{
    public const string Name = "RemedyOs";
    public const string Developer = "LilSmurffy";
    public const string Tagline = "Performance. Precision. Control.";
    public const string RepositoryUrl = "https://github.com/LilSmurffy/valorant-optimizer";

    public static string Version { get; } =
        typeof(ProductInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Below the developer's name, so that it is never shared with something else that is called RemedyOs.</summary>
    public static string UserDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Developer, Name);
}
