using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace PumpCharge.Core;

public sealed record ModMetadata(string Name, string Version, string Description)
{
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    public static ModMetadata? FromManifest(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string Get(string key) =>
                root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            if (Get("name") is not { Length: > 0 } name) return null;

            var dependencies = root.TryGetProperty("dependencies", out var d) && d.ValueKind == JsonValueKind.Array
                ? d.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!)
                    .ToList()
                : [];
            return new(name, Get("version_number"), Get("description")) { Dependencies = dependencies };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed record AssemblyInfo(bool IsManaged, bool IsPatcher, ModMetadata? Plugin)
{
    public IReadOnlyList<string> PluginGuids { get; init; } = [];

    public IReadOnlyList<string> RequiredGuids { get; init; } = [];

    public IReadOnlyList<string> TypeNames { get; init; } = [];

    public static AssemblyInfo Read(string path)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(path));
            if (!pe.HasMetadata) return new(false, false, null);
            var md = pe.GetMetadataReader();

            var isPatcher = md.PropertyDefinitions
                .Any(h => md.StringComparer.Equals(md.GetPropertyDefinition(h).Name, "TargetDLLs"));

            ModMetadata? plugin = null;
            var guids = new List<string>();
            var required = new List<string>();
            foreach (var attribute in md.CustomAttributes.Select(md.GetCustomAttribute))
            {
                switch (AttributeName(md, attribute))
                {
                    case "BepInPlugin":
                        var blob = Arguments(md, attribute);
                        var guid = blob.ReadSerializedString() ?? "";
                        var name = blob.ReadSerializedString();
                        guids.Add(guid);
                        var version = blob.ReadSerializedString() ?? "";
                        plugin ??= new(string.IsNullOrWhiteSpace(name) ? guid : name, version, "");
                        break;
                    case "BepInDependency" when ReadRequired(md, attribute) is { } dependency:
                        required.Add(dependency);
                        break;
                }
            }

            var types = md.TypeDefinitions.Select(md.GetTypeDefinition)
                .Where(t => !t.IsNested && !t.Namespace.IsNil)
                .Select(t => $"{md.GetString(t.Namespace)}.{md.GetString(t.Name)}");
            return new(true, isPatcher, plugin)
            {
                PluginGuids = guids,
                RequiredGuids = required,
                TypeNames = types.ToList(),
            };
        }
        catch (BadImageFormatException)
        {
            return new(false, false, null);
        }
    }

    private static string? AttributeName(MetadataReader md, CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != HandleKind.MemberReference) return null;
        var parent = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
        return parent.Kind == HandleKind.TypeReference
            ? md.GetString(md.GetTypeReference((TypeReferenceHandle)parent).Name)
            : null;
    }

    private static BlobReader Arguments(MetadataReader md, CustomAttribute attribute)
    {
        var blob = md.GetBlobReader(attribute.Value);
        blob.ReadUInt16();
        return blob;
    }

    private static string? ReadRequired(MetadataReader md, CustomAttribute attribute)
    {
        const int hardDependency = 1;
        var signature = md.GetBlobReader(
            md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Signature);
        signature.ReadSignatureHeader();
        signature.ReadCompressedInteger();
        signature.ReadSignatureTypeCode();
        signature.ReadSignatureTypeCode();
        var hasVersion = signature.ReadSignatureTypeCode() == SignatureTypeCode.String;

        var arguments = Arguments(md, attribute);
        var guid = arguments.ReadSerializedString();
        return hasVersion || (arguments.ReadInt32() & hardDependency) != 0 ? guid : null;
    }
}
