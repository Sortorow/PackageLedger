using System.Text.RegularExpressions;

namespace PackageLedger.Core;

public sealed record WingetWarnings(UnmatchedPackages Unmatched, IReadOnlyList<string> ReferenceWarnings);

/// <summary>
/// winget export が表示する警告を解析する。
/// 文言は winget 1.30 のリソースに合わせており、表示言語は日本語と英語に対応する。
/// </summary>
public static partial class WingetWarningParser
{
    // どのソースとも照合できなかった（エクスポートされたJSONにも含まれない）
    private static readonly string[] UNMATCHED_PREFIXES = [
        "インストールされているパッケージはどのソースからも利用できません:",
        "Installed package is not available from any source:",
    ];

    // パッケージ自体は照合できており、JSONにも含まれる。二重に数えないよう参考情報として扱う
    private static readonly string[] REFERENCE_PREFIXES = [
        "インストールされているパッケージのバージョンは、どのソースからも使用できません:",
        "Installed version of package is not available from any source:",
        "エクスポートされたパッケージをインストールするには、使用許諾契約書が必要です:",
        "Exported package requires license agreement to install:",
    ];

    public static WingetWarnings parse(string standard_output, string standard_error)
    {
        var names = new List<string>();
        var raw_warnings = new List<string>();
        var reference_warnings = new List<string>();

        foreach (var line in splitLines(standard_output).Concat(splitLines(standard_error)))
        {
            // 名前自体に「:」を含むアプリがあるため、区切り文字ではなく文言の一致で切り分ける
            var prefix = Array.Find(UNMATCHED_PREFIXES, text => line.StartsWith(text, StringComparison.Ordinal));
            if (prefix is not null && line.Length > prefix.Length)
            {
                names.Add(line[prefix.Length..].Trim());
            }
            else if (Array.Exists(REFERENCE_PREFIXES, text => line.StartsWith(text, StringComparison.Ordinal)))
            {
                reference_warnings.Add(line);
            }
            else
            {
                raw_warnings.Add(line);
            }
        }
        names.Sort(StringComparer.Ordinal);
        return new WingetWarnings(new UnmatchedPackages(raw_warnings.Count == 0, names, raw_warnings),
                                  reference_warnings);
    }

    private static IEnumerable<string> splitLines(string text)
    {
        return ansiEscapeRegex()
            .Replace(text, "")
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !progressRegex().IsMatch(line));
    }

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]")]
    private static partial Regex ansiEscapeRegex();

    // 進行状況の回転記号や進捗バー（例: 「-」「██▒▒ 1.2 MB / 3.4 MB」）
    [GeneratedRegex(@"^[\s\-\\|/\u2580-\u259F]+([\d.]+\s*([KMG]?B|%)(\s*/\s*[\d.]+\s*[KMG]?B)?)?$")]
    private static partial Regex progressRegex();
}
