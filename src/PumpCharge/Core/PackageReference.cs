namespace PumpCharge.Core;

public sealed record PackageReference(string Owner, string Name, string Version)
{
    private static readonly string[] ModManagers = ["ebkr-r2modman", "Kesomannen-GaleModManager"];

    public string FullName => $"{Owner}-{Name}";
    public bool IsHandledByApp =>
        Name.StartsWith("BepInExPack", StringComparison.OrdinalIgnoreCase)
        || ModManagers.Contains(FullName, StringComparer.OrdinalIgnoreCase);

    public static PackageReference? Parse(string text)
    {
        var parts = text.Split('-');
        return parts.Length < 3 ? null : new(string.Join('-', parts[..^2]), parts[^2], parts[^1]);
    }
}
