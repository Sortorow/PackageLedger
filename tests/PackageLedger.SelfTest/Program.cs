using System.Text;
using PackageLedger.Core;
using PackageLedger.SelfTest;

Console.OutputEncoding = Encoding.UTF8;

(string Name, Action Run)[] tests = [
    ("winget: 追加・削除・バージョン変更を検出する", testWingetDiff),
    ("winget: 同じID・同じバージョンでソースだけ違えば削除＋追加になる", testSourceChange),
    ("winget: ソース名が取れなくても不明（null）として読み込む", testUnknownSource),
    ("winget: 壊れたJSONはエラーになる", testBrokenWingetJson),
    ("winget: 必須項目がないJSONはエラーになる", testIncompleteWingetJson),
    ("winget: 複数バージョンの並存を1項目として比較する", testSideBySideVersions),
    ("VSCode拡張: 追加・削除・バージョン変更を検出する", testVscodeDiff),
    ("VSCode拡張: 解析できない行を捨てずに残す", testUnparsedVscodeLine),
    ("照合できなかったもの: 追加・削除と件数の増減を検出する", testUnmatchedDiff),
    ("照合できなかったもの: 照合済みパッケージの警告を混ぜない", testReferenceWarnings),
    ("照合できなかったもの: 英語の警告を解析する", testEnglishWarnings),
    ("照合できなかったもの: 解析に失敗したら警告文をそのまま保存する", testWarningParseFailure),
    ("照合できなかったもの: 解析に失敗した記録とは比較しない", testIncomparableUnmatched),
    ("照合できなかったもの: 進行状況の表示を警告とみなさない", testProgressOutput),
    ("保存: 書き込んだ内容をそのまま読み戻せる", testRoundTrip),
    ("保存: 壊れた記録があっても残りを新しい順に読み込む", testBrokenSnapshotFile),
    ("保存: 未対応・不完全な記録はエラーになる", testInvalidSnapshots),
    ("保存: 既存の記録を上書きしない", testNoOverwrite),
    ("記録: 取得結果をまとめ、禁止したオプションを使わない", testRecord),
    ("記録: コマンドが失敗したらエラーになる", testRecordFailure),
    ("検索: 部分一致し、大文字・全角・かなの違いを無視する", testNameFilter),
];

var failure_count = 0;
foreach (var (name, run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"[成功] {name}");
    }
    catch (Exception exception)
    {
        failure_count++;
        Console.WriteLine($"[失敗] {name}\n{exception}");
    }
}
Console.WriteLine($"\n{tests.Length}件中 {tests.Length - failure_count}件成功、{failure_count}件失敗");
return failure_count == 0 ? 0 : 1;

static void testWingetDiff()
{
    var changes = SnapshotComparer.compare(createOldSnapshot(), createNewSnapshot()).Winget;
    Check.isTrue(changes.Contains(new PackageChange(ChangeKind.Added, "winget", "Contoso.Added", null, "0.9.0")),
                 "追加");
    Check.isTrue(changes.Contains(new PackageChange(ChangeKind.Removed, "winget", "Contoso.Removed", "3.1.4", null)),
                 "削除");
    Check.isTrue(
        changes.Contains(new PackageChange(ChangeKind.VersionChanged, "winget", "Contoso.Updated", "1.0.0", "1.1.0")),
        "バージョン変更");
    Check.isTrue(changes.All(change => change.Name != "Contoso.Same"), "変更のないものは出ない");
    Check.equal(5, changes.Count);
}

static void testSourceChange()
{
    var changes = SnapshotComparer.compare(createOldSnapshot(), createNewSnapshot())
                      .Winget.Where(change => change.Name == "Contoso.Moved");
    Check.sequence(
        [
            new PackageChange(ChangeKind.Added, "other-source", "Contoso.Moved", null, "5.0.0"),
            new PackageChange(ChangeKind.Removed, "winget", "Contoso.Moved", "5.0.0", null)
        ],
        changes);
}

static void testUnknownSource()
{
    var export = WingetExportParser.parse(readFixture("winget-unknown-source.json"));
    Check.sequence(
        [new WingetPackage(null, "Contoso.NoDetails", "1.0"), new WingetPackage(null, "Contoso.NoName", null)],
        export.Packages);
}

static void testBrokenWingetJson()
{
    Check.throws<InvalidDataException>(() => WingetExportParser.parse(readFixture("winget-broken.json")));
}

static void testIncompleteWingetJson()
{
    string[] documents = [
        "",
        "[]",
        "{}",
        "{\"Sources\":[{}]}",
        "{\"Sources\":[{\"Packages\":[{\"Version\":\"1\"}]}]}",
    ];
    foreach (var json in documents)
    {
        Check.throws<InvalidDataException>(() => WingetExportParser.parse(json));
    }
}

static void testSideBySideVersions()
{
    var older = createOldSnapshot()
        with { WingetPackages = [new("winget", "Contoso.Sdk", "2.0"), new("winget", "Contoso.Sdk", "1.0")] };
    var reordered = older with { WingetPackages = [..older.WingetPackages.Reverse()] };
    var newer =
        older with { WingetPackages = [new("winget", "Contoso.Sdk", "1.0"), new("winget", "Contoso.Sdk", "3.0")] };
    Check.equal(0, SnapshotComparer.compare(older, reordered).Winget.Count);
    Check.sequence([new PackageChange(ChangeKind.VersionChanged, "winget", "Contoso.Sdk", "1.0, 2.0", "1.0, 3.0")],
                   SnapshotComparer.compare(older, newer).Winget);
}

static void testVscodeDiff()
{
    Check.sequence(
        [
            new PackageChange(ChangeKind.Added, null, "contoso.added", null, "0.1.0"),
            new PackageChange(ChangeKind.Removed, null, "contoso.removed", "2.0.0", null),
            new PackageChange(ChangeKind.VersionChanged, null, "contoso.updated", "1.0.0", "1.2.0-beta.1")
        ],
        SnapshotComparer.compare(createOldSnapshot(), createNewSnapshot()).Vscode);
}

static void testUnparsedVscodeLine()
{
    var list = VscodeExtensionParser.parse("Some notice from VSCode\r\ncontoso.same@1.0.0\r\n");
    Check.sequence([new VscodeExtension("contoso.same", "1.0.0")], list.Extensions);
    Check.sequence(["Some notice from VSCode"], list.UnparsedLines);
}

static void testUnmatchedDiff()
{
    Check.sequence(
        [
            new PackageChange(ChangeKind.Added, null, "新しいアプリ", null, null),
            new PackageChange(ChangeKind.Removed, null, "Fabrikam Runtime", "2件", "1件"),
            new PackageChange(ChangeKind.Removed, null, "架空のアプリ", null, null)
        ],
        SnapshotComparer.compare(createOldSnapshot(), createNewSnapshot()).Unmatched!);
}

static void testReferenceWarnings()
{
    var warnings = WingetWarningParser.parse(readFixture("warnings-new-ja.txt"), "");
    Check.isTrue(warnings.Unmatched.IsParsed, "解析に成功");
    Check.sequence(["Fabrikam Runtime", "Fabrikam: The Game", "新しいアプリ"], warnings.Unmatched.Names);
    Check.equal(2, warnings.ReferenceWarnings.Count);
}

static void testEnglishWarnings()
{
    // 標準エラーに出力された場合も同じように扱う
    var warnings = WingetWarningParser.parse("", readFixture("warnings-en.txt"));
    Check.isTrue(warnings.Unmatched.IsParsed, "解析に成功");
    Check.sequence(["Fabrikam: The Game"], warnings.Unmatched.Names);
    Check.equal(2, warnings.ReferenceWarnings.Count);
}

static void testWarningParseFailure()
{
    var unmatched = WingetWarningParser.parse(readFixture("warnings-unknown.txt"), "").Unmatched;
    Check.equal(false, unmatched.IsParsed);
    Check.sequence(["架空のアプリ"], unmatched.Names);
    Check.sequence(["Das installierte Paket ist in keiner Quelle vorhanden: Fabrikam"], unmatched.RawWarnings);

    // 保存して読み戻しても原文が残る
    var restored =
        SnapshotStore.deserialize(SnapshotStore.serialize(createOldSnapshot() with { Unmatched = unmatched }));
    Check.sequence(unmatched.RawWarnings, restored.Unmatched.RawWarnings);

    // 名前が空の警告も解析失敗として扱う
    Check.equal(
        false,
        WingetWarningParser.parse("Installed package is not available from any source: ", "").Unmatched.IsParsed);
}

static void testIncomparableUnmatched()
{
    var failed = createNewSnapshot()
        with { Unmatched = WingetWarningParser.parse(readFixture("warnings-unknown.txt"), "").Unmatched };
    Check.isTrue(SnapshotComparer.compare(createOldSnapshot(), failed).Unmatched is null, "新しい側が解析失敗");
    Check.isTrue(SnapshotComparer.compare(failed, createNewSnapshot()).Unmatched is null, "古い側が解析失敗");
    Check.equal(5, SnapshotComparer.compare(createOldSnapshot(), failed).Winget.Count);
}

static void testProgressOutput()
{
    var output = "\r   - \r   \\ \r\u001b[2K██████▒▒▒▒  1.20 MB / 3.40 MB\r██████████  100%\r\n" +
                 readFixture("warnings-en.txt");
    var unmatched = WingetWarningParser.parse(output, "").Unmatched;
    Check.sequence([], unmatched.RawWarnings);
    Check.sequence(["Fabrikam: The Game"], unmatched.Names);
}

static void testRoundTrip()
{
    var snapshot = createNewSnapshot()
        with { WingetPackages = WingetExportParser.parse(readFixture("winget-unknown-source.json")).Packages };
    var json = SnapshotStore.serialize(snapshot);
    Check.isTrue(json.Contains("\"formatVersion\": 1"), "formatVersion: 1 を含む");
    Check.isTrue(json.Contains("\"source\": null"), "不明なソースを明示する");
    Check.isTrue(json.Contains("新しいアプリ"), "日本語を読める形で保存する");
    Check.equal(json, SnapshotStore.serialize(SnapshotStore.deserialize(json)));
}

static void testBrokenSnapshotFile()
{
    useTemporaryDirectory(
        directory_path =>
        {
            var store = new SnapshotStore(directory_path);
            Check.equal(0, store.loadAll().Snapshots.Count);
            store.save(createOldSnapshot());
            store.save(createNewSnapshot());
            File.WriteAllText(Path.Combine(directory_path, "broken.json"), "{ \"formatVersion\": 1, ");

            var history = store.loadAll();
            Check.sequence([createNewSnapshot().RecordedAt, createOldSnapshot().RecordedAt],
                           history.Snapshots.Select(stored => stored.Snapshot.RecordedAt));
            Check.sequence(["broken.json"], history.Unreadable.Select(item => Path.GetFileName(item.FilePath)));
        });
}

static void testInvalidSnapshots()
{
    var valid_json = SnapshotStore.serialize(createOldSnapshot());
    string[] documents = [
        "null",
        "{}",
        "{\"formatVersion\":1}",
        valid_json.Replace("\"formatVersion\": 1", "\"formatVersion\": 2"),
        valid_json.Replace("\"names\": [", "\"names\": [null,"),
        valid_json.Replace("\"id\": \"Contoso.Same\"", "\"id\": null"),
    ];
    foreach (var json in documents)
    {
        Check.throws<InvalidDataException>(() => SnapshotStore.deserialize(json));
    }
}

static void testNoOverwrite()
{
    useTemporaryDirectory(
        directory_path =>
        {
            var store = new SnapshotStore(directory_path);
            var file_path = store.save(createOldSnapshot());
            Check.equal("20260101-090000-000.json", Path.GetFileName(file_path));
            var original_text = File.ReadAllText(file_path);
            Check.throws<IOException>(
                () => store.save(createNewSnapshot() with { RecordedAt = createOldSnapshot().RecordedAt }));
            Check.equal(original_text, File.ReadAllText(file_path));
            Check.equal(1, Directory.GetFiles(directory_path).Length);
        });
}

static void testRecord()
{
    var runner =
        new FakeToolRunner(readFixture("winget-new.json"), new ToolResult(0, readFixture("warnings-new-ja.txt"), ""),
                           new ToolResult(0, readFixture("vscode-new.txt"), ""));
    var snapshot = new SnapshotRecorder(runner).recordAsync(CancellationToken.None).GetAwaiter().GetResult();
    var expected = createNewSnapshot() with { RecordedAt = snapshot.RecordedAt };
    Check.equal(SnapshotStore.serialize(expected), SnapshotStore.serialize(snapshot));
    Check.isTrue(runner.WingetArguments.Contains("--include-versions"), "--include-versions を付ける");
    Check.isTrue(!runner.WingetArguments.Contains("--nowarn"), "--nowarn を付けない");
    Check.isTrue(!runner.WingetArguments.Contains("--accept-source-agreements"),
                 "--accept-source-agreements を付けない");
}

static void testRecordFailure()
{
    var success = new ToolResult(0, "", "");
    var failure = new ToolResult(1, "", "架空のエラー");
    var export_json = readFixture("winget-new.json");
    (string? Json, ToolResult Winget, ToolResult Vscode)[] cases =
    [
        (export_json, failure, success),
        (export_json, success, failure),
        (null, success, success),
    ];
    foreach (var (json, winget, vscode) in cases)
    {
        var recorder = new SnapshotRecorder(new FakeToolRunner(json, winget, vscode));
        Check.throws<ToolException>(() => recorder.recordAsync(CancellationToken.None).GetAwaiter().GetResult());
    }
}

static void testNameFilter()
{
    Check.isTrue(NameFilter.matches("Microsoft.VisualStudioCode", "studio"), "部分一致");
    Check.isTrue(NameFilter.matches("Microsoft.Edge", " ＥＤＧＥ "), "全角と前後の空白");
    Check.isTrue(NameFilter.matches("ペイント", "ぺいんと"), "ひらがなとカタカナ");
    Check.isTrue(NameFilter.matches("Contoso.App", ""), "空の検索語はすべてに一致");
    Check.isTrue(!NameFilter.matches("Contoso.App", "fabrikam"), "不一致");
}

static Snapshot createOldSnapshot()
{
    return createSnapshot("old", new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.FromHours(9)));
}

static Snapshot createNewSnapshot()
{
    return createSnapshot("new", new DateTimeOffset(2026, 1, 2, 9, 0, 0, TimeSpan.FromHours(9)));
}

static Snapshot createSnapshot(string label, DateTimeOffset recorded_at)
{
    var export = WingetExportParser.parse(readFixture($"winget-{label}.json"));
    var warnings = WingetWarningParser.parse(readFixture($"warnings-{label}-ja.txt"), "");
    var extensions = VscodeExtensionParser.parse(readFixture($"vscode-{label}.txt"));
    return new Snapshot(Snapshot.CURRENT_FORMAT_VERSION, recorded_at, export.WingetVersion, export.Packages,
                        extensions.Extensions, extensions.UnparsedLines, warnings.Unmatched,
                        warnings.ReferenceWarnings);
}

static string readFixture(string file_name)
{
    return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", file_name));
}

static void useTemporaryDirectory(Action<string> action)
{
    var directory = Directory.CreateTempSubdirectory("PackageLedger-SelfTest-");
    try
    {
        action(directory.FullName);
    }
    finally
    {
        directory.Delete(recursive: true);
    }
}
