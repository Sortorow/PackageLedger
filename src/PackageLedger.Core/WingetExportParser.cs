using System.Text.Json;

namespace PackageLedger.Core;

public sealed record WingetExport(string? WingetVersion, IReadOnlyList<WingetPackage> Packages);

/// <summary>winget export が出力するJSONを解析する。</summary>
public static class WingetExportParser
{
    /// <exception cref="InvalidDataException">JSONが壊れている、または必須の項目がない。</exception>
    public static WingetExport parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var packages = new List<WingetPackage>();
            foreach (var source in getRequired(root, "Sources", JsonValueKind.Array).EnumerateArray())
            {
                var source_name = getSourceName(source);
                foreach (var package in getRequired(source, "Packages", JsonValueKind.Array).EnumerateArray())
                {
                    var id = getOptionalString(package, "PackageIdentifier") ??
                             throw new InvalidDataException("PackageIdentifier のないパッケージがあります。");
                    packages.Add(new WingetPackage(source_name, id, getOptionalString(package, "Version")));
                }
            }
            return new WingetExport(getOptionalString(root, "WinGetVersion"), packages);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("winget export のJSONを解析できません。", exception);
        }
    }

    // ソース名は取れなくても記録を失敗させない
    private static string? getSourceName(JsonElement source)
    {
        return source.TryGetProperty("SourceDetails", out var details) ? getOptionalString(details, "Name") : null;
    }

    private static JsonElement getRequired(JsonElement parent, string name, JsonValueKind kind)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) &&
            value.ValueKind == kind)
        {
            return value;
        }
        throw new InvalidDataException($"winget export のJSONに {name} がないか、形式が違います。");
    }

    private static string? getOptionalString(JsonElement parent, string name)
    {
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
