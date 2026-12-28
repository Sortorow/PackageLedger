namespace PackageLedger.Core;

public enum ChangeKind
{
    Added,
    Removed,
    VersionChanged,
}

/// <summary>
/// 1件の変更。OldValue と NewValue はバージョンを表す。
/// 「照合できなかったもの」はバージョンを持たないため、同名が複数あるときだけ件数を入れる。
/// </summary>
public sealed record PackageChange(ChangeKind Kind, string? Source, string Name, string? OldValue, string? NewValue);

/// <summary>2つの記録の差分。Unmatched が null のときは、警告を解析できなかった記録を含むため比較できない。</summary>
public sealed record SnapshotDiff(IReadOnlyList<PackageChange> Winget, IReadOnlyList<PackageChange> Vscode,
                                  IReadOnlyList<PackageChange>? Unmatched);

public static class SnapshotComparer
{
    private const string NO_VERSION = "（バージョンなし）";

    public static SnapshotDiff compare(Snapshot older, Snapshot newer)
    {
        return new SnapshotDiff(
            compareVersions(
                older.WingetPackages.Select(package => new Entry(package.Source, package.Id, package.Version)),
                newer.WingetPackages.Select(package => new Entry(package.Source, package.Id, package.Version))),
            compareVersions(
                older.VscodeExtensions.Select(extension => new Entry(null, extension.Id, extension.Version)),
                newer.VscodeExtensions.Select(extension => new Entry(null, extension.Id, extension.Version))),
            older.Unmatched.IsParsed && newer.Unmatched.IsParsed
                ? compareNames(older.Unmatched.Names, newer.Unmatched.Names)
                : null);
    }

    private static List<PackageChange> compareVersions(IEnumerable<Entry> older, IEnumerable<Entry> newer)
    {
        var old_groups = groupByKey(older);
        var new_groups = groupByKey(newer);
        var changes = new List<PackageChange>();

        foreach (var (key, new_group) in new_groups)
        {
            if (!old_groups.TryGetValue(key, out var old_group))
            {
                changes.Add(
                    new PackageChange(ChangeKind.Added, new_group.Source, new_group.Name, null, new_group.Versions));
            }
            else if (old_group.Versions != new_group.Versions)
            {
                changes.Add(new PackageChange(ChangeKind.VersionChanged, new_group.Source, new_group.Name,
                                              old_group.Versions, new_group.Versions));
            }
        }
        foreach (var (key, old_group) in old_groups)
        {
            if (!new_groups.ContainsKey(key))
            {
                changes.Add(
                    new PackageChange(ChangeKind.Removed, old_group.Source, old_group.Name, old_group.Versions, null));
            }
        }
        return sort(changes);
    }

    private static List<PackageChange> compareNames(IReadOnlyList<string> older, IReadOnlyList<string> newer)
    {
        var old_counts = older.CountBy(name => name, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        var new_counts = newer.CountBy(name => name, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        var changes = new List<PackageChange>();

        foreach (var name in old_counts.Keys.Union(new_counts.Keys, StringComparer.Ordinal))
        {
            var old_count = old_counts.GetValueOrDefault(name);
            var new_count = new_counts.GetValueOrDefault(name);
            if (old_count == new_count)
            {
                continue;
            }
            // 1件だけの追加・削除では件数を出さない
            var needs_count = Math.Max(old_count, new_count) > 1;
            changes.Add(new PackageChange(new_count > old_count ? ChangeKind.Added : ChangeKind.Removed, null, name,
                                          needs_count ? $"{old_count}件" : null,
                                          needs_count ? $"{new_count}件" : null));
        }
        return sort(changes);
    }

    // 同じキーで複数のバージョンが並存する場合は、1項目にまとめて比較する
    private static Dictionary<(string?, string), PackageGroup> groupByKey(IEnumerable<Entry> entries)
    {
        return entries.GroupBy(entry => (entry.Source?.ToUpperInvariant(), entry.Name.ToUpperInvariant()))
            .ToDictionary(group => group.Key,
                          group => new PackageGroup(group.First().Source, group.First().Name,
                                                    string.Join(", ", group.Select(entry => entry.Version ?? NO_VERSION)
                                                                          .Order(StringComparer.Ordinal))));
    }

    private static List<PackageChange> sort(List<PackageChange> changes)
    {
        return [..changes.OrderBy(change => change.Kind)
                    .ThenBy(change => change.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(change => change.Source, StringComparer.OrdinalIgnoreCase)];
    }

    private sealed record Entry(string? Source, string Name, string? Version);

    private sealed record PackageGroup(string? Source, string Name, string Versions);
}
