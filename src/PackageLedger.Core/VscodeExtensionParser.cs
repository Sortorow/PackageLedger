using System.Text.RegularExpressions;

namespace PackageLedger.Core;

public sealed record VscodeExtensionList(IReadOnlyList<VscodeExtension> Extensions,
                                         IReadOnlyList<string> UnparsedLines);

/// <summary>code --list-extensions --show-versions の出力を解析する。</summary>
public static partial class VscodeExtensionParser
{
    public static VscodeExtensionList parse(string standard_output)
    {
        var extensions = new List<VscodeExtension>();
        var unparsed_lines = new List<string>();
        foreach (var line in standard_output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries |
                                                                     StringSplitOptions.TrimEntries))
        {
            var match = extensionRegex().Match(line);
            if (match.Success)
            {
                extensions.Add(new VscodeExtension(match.Groups["id"].Value, match.Groups["version"].Value));
            }
            else
            {
                unparsed_lines.Add(line);
            }
        }
        return new VscodeExtensionList(extensions, unparsed_lines);
    }

    [GeneratedRegex(@"^(?<id>[\w-]+\.[\w.-]+)@(?<version>\S+)$")]
    private static partial Regex extensionRegex();
}
