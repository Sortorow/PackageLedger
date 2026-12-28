namespace PackageLedger.Core;

/// <summary>wingetのソースと照合できたパッケージ。Source が null のときはソース名が不明。</summary>
public sealed record WingetPackage(string? Source, string Id, string? Version);

/// <summary>VSCode拡張。</summary>
public sealed record VscodeExtension(string Id, string Version);

/// <summary>
/// wingetのどのソースとも照合できなかったもの。
/// 解析できない警告が1行でもあれば IsParsed は false になり、その行を RawWarnings に原文のまま残す。
/// </summary>
public sealed record UnmatchedPackages(bool IsParsed, IReadOnlyList<string> Names, IReadOnlyList<string> RawWarnings);

/// <summary>ある時点の記録。JSONファイルの構造と1対1で対応する。</summary>
public sealed record Snapshot(int FormatVersion, DateTimeOffset RecordedAt, string? WingetVersion,
                              IReadOnlyList<WingetPackage> WingetPackages,
                              IReadOnlyList<VscodeExtension> VscodeExtensions,
                              IReadOnlyList<string> UnparsedVscodeLines, UnmatchedPackages Unmatched,
                              IReadOnlyList<string> ReferenceWarnings)
{
    public const int CURRENT_FORMAT_VERSION = 1;
}
