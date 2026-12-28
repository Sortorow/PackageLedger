using System.Globalization;

namespace PackageLedger.Core;

/// <summary>パッケージ名の部分一致検索。大文字・小文字、全角・半角、ひらがな・カタカナを区別しない。</summary>
public static class NameFilter
{
    private const CompareOptions OPTIONS =
        CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;

    public static bool matches(string name, string search_text)
    {
        var trimmed_text = search_text.Trim();
        return trimmed_text.Length == 0 ||
               CultureInfo.InvariantCulture.CompareInfo.IndexOf(name, trimmed_text, OPTIONS) >= 0;
    }
}
