using System.Globalization;
using System.IO;
using PackageLedger.Core;

namespace PackageLedger.App;

/// <summary>記録の選択欄に表示する1件。</summary>
public sealed record SnapshotItem(StoredSnapshot Stored)
{
    public Snapshot Snapshot => Stored.Snapshot;

    public string DateText =>
        Snapshot.RecordedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);

    public string Label =>
        $"{DateText}（winget {Snapshot.WingetPackages.Count}件、" + $"VSCode拡張 {Snapshot.VscodeExtensions.Count}件）";

    // 選択欄の読み上げと文字入力による選択に使われる
    public override string ToString()
    {
        return Label;
    }
}

/// <summary>差分の1行。</summary>
public sealed record ChangeRow(string Name, string Source, string Detail);

/// <summary>「追加」「削除」「バージョン変更」のいずれか1区分。</summary>
public sealed record ChangeGroup(ChangeKind Kind, string Title, IReadOnlyList<ChangeRow> Rows);

/// <summary>「winget」「VSCode拡張」「照合できなかったもの」のいずれか1つ分の差分。</summary>
public sealed record DiffSection(string Title, string Note, IReadOnlyList<ChangeGroup> Groups);

/// <summary>記録の中身の1行。</summary>
public sealed record InventoryRow(string Category, string Name, string Source, string Version);

/// <summary>記録と差分を画面表示用の形に変換する。</summary>
public static class DisplayBuilder
{
    private const string WINGET_TITLE = "wingetパッケージ";
    private const string VSCODE_TITLE = "VSCode拡張";
    private const string UNMATCHED_TITLE = "照合できなかったもの";
    private const string UNKNOWN_SOURCE = "（ソース不明）";

    private static readonly(ChangeKind Kind, string Title)[] VERSIONED_KINDS = [
        (ChangeKind.Added, "追加"),
        (ChangeKind.Removed, "削除"),
        (ChangeKind.VersionChanged, "バージョン変更"),
    ];

    public static IReadOnlyList<DiffSection> buildSections(SnapshotDiff diff, string search_text)
    {
        return [
            new DiffSection(
                WINGET_TITLE, "",
                buildGroups(diff.Winget, VERSIONED_KINDS, search_text, change => change.Source ?? UNKNOWN_SOURCE)),
            new DiffSection(VSCODE_TITLE, "",
                            buildGroups(diff.Vscode, VERSIONED_KINDS, search_text,
                                        _ => "")),
            diff.Unmatched is null
                ? new DiffSection(UNMATCHED_TITLE,
                                  "比較できません。wingetの警告を解析できなかった記録が含まれています。" +
                                      "警告の原文は記録のJSONファイルに保存されています。",
                                  [])
                : new DiffSection(UNMATCHED_TITLE, "",
                                  buildGroups(diff.Unmatched, VERSIONED_KINDS[..2], search_text,
                                              _ => "")),
        ];
    }

    public static IReadOnlyList<InventoryRow> buildInventory(Snapshot snapshot, string search_text)
    {
        var rows =
            snapshot.WingetPackages
                .Select(package => new InventoryRow(WINGET_TITLE, package.Id, package.Source ?? UNKNOWN_SOURCE,
                                                    package.Version ?? ""))
                .Concat(snapshot.VscodeExtensions.Select(
                    extension => new InventoryRow(VSCODE_TITLE, extension.Id, "", extension.Version)))
                .Concat(snapshot.Unmatched.Names.Select(name => new InventoryRow(UNMATCHED_TITLE, name, "", "")));
        return [..rows.Where(row => NameFilter.matches(row.Name, search_text))];
    }

    private static IReadOnlyList<ChangeGroup> buildGroups(IReadOnlyList<PackageChange> changes,
                                                          IEnumerable<(ChangeKind Kind, string Title)> kinds,
                                                          string search_text, Func<PackageChange, string> get_source)
    {
        var groups = new List<ChangeGroup>();
        foreach (var (kind, title) in kinds)
        {
            var all_changes = changes.Where(change => change.Kind == kind).ToList();
            var rows = all_changes.Where(change => NameFilter.matches(change.Name, search_text))
                           .Select(change => new ChangeRow(change.Name, get_source(change), describeValues(change)))
                           .ToList();
            // 検索で絞り込んだことに気づけるよう、全体の件数も示す
            var count_text =
                rows.Count == all_changes.Count ? $"{rows.Count}件" : $"{all_changes.Count}件中 {rows.Count}件";
            groups.Add(new ChangeGroup(kind, $"{title}　{count_text}", rows));
        }
        return groups;
    }

    private static string describeValues(PackageChange change)
    {
        return change is { OldValue : not null, NewValue : not null } ? $"{change.OldValue} → {change.NewValue}"
                                                                      : change.NewValue ?? change.OldValue ?? "";
    }
}
