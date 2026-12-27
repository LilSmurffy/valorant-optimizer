using RemedyOs.Core;

namespace RemedyOs.Hardware;

/// <param name="Url">Always the maker's own site. RemedyOs opens it in the browser, and never downloads a driver or firmware itself.</param>
public sealed record OfficialPage(string Name, string Url);

/// <summary>Where the makers themselves offer drivers and firmware.</summary>
public static class OfficialPages
{
    private static readonly (string Word, OfficialPage Page)[] Makers =
    [
        ("GIGABYTE", new("GIGABYTE", "https://www.gigabyte.com/Support")), ("AORUS", new("GIGABYTE", "https://www.gigabyte.com/Support")), ("ASUS", new("ASUS", "https://www.asus.com/support/")), ("Micro-Star", new("MSI", "https://www.msi.com/support")),
        ("MSI", new("MSI", "https://www.msi.com/support")), ("Dell", new("Dell", "https://www.dell.com/support/home")), ("Alienware", new("Dell", "https://www.dell.com/support/home")), ("Hewlett", new("HP", "https://support.hp.com/")), ("HP", new("HP", "https://support.hp.com/")),
        ("Lenovo", new("Lenovo", "https://support.lenovo.com/")), ("Acer", new("Acer", "https://www.acer.com/us-en/support")), ("ASRock", new("ASRock", "https://www.asrock.com/support/index.asp")), ("Microsoft", new("Microsoft Surface", "https://support.microsoft.com/surface")),
        ("Razer", new("Razer", "https://support.razer.com/")), ("Framework", new("Framework", "https://frame.work/support")), ("Samsung", new("Samsung", "https://www.samsung.com/us/support/")), ("LG", new("LG", "https://www.lg.com/us/support")),
    ];

    /// <summary>Null for makers that are not in the list. A made up address would be worse than none.</summary>
    public static OfficialPage? ForMaker(string maker) => Makers.FirstOrDefault(m => maker.Split(' ', ',', '.').Any(w => w.Equals(m.Word, StringComparison.OrdinalIgnoreCase)) || (m.Word.Length >= 4 && maker.Split(" ").Any(w => w.StartsWith(m.Word, StringComparison.OrdinalIgnoreCase)))).Page;

    public static OfficialPage? ForGraphics(Vendor vendor) => vendor switch
    {
        Vendor.Nvidia => new("NVIDIA", "https://www.nvidia.com/en-us/drivers/"), Vendor.Amd => new("AMD", "https://www.amd.com/en/support/download/drivers.html"),
        Vendor.Intel => new("Intel", "https://www.intel.com/content/www/us/en/download-center/home.html"), Vendor.Qualcomm => new("Qualcomm", "https://softwarecenter.qualcomm.com/"), _ => null,
    };
}
