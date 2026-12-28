using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using PackageLedger.Core;

namespace PackageLedger.App;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly SnapshotStore store;
    private readonly SnapshotRecorder recorder;
    private readonly CancellationTokenSource closing_source = new();
    private IReadOnlyList<SnapshotItem> snapshots = [];
    private SnapshotItem? first_snapshot;
    private SnapshotItem? second_snapshot;
    private string search_text = "";
    private string status_text = "";
    private string error_text = "";
    private string warning_text = "";
    private string unreadable_text = "";
    private string diff_title = "";
    private string inventory_title = "";
    private IReadOnlyList<DiffSection> diff_sections = [];
    private IReadOnlyList<InventoryRow> inventory_rows = [];
    private bool is_busy;

    public MainViewModel(SnapshotStore store, SnapshotRecorder recorder)
    {
        this.store = store;
        this.recorder = recorder;
        RecordCommand = new AsyncCommand(recordAsync, () => !IsBusy);
        CompareLatestCommand = new AsyncCommand(compareLatestAsync, () => !IsBusy && Snapshots.Count >= 2);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AsyncCommand RecordCommand { get; }

    public AsyncCommand CompareLatestCommand { get; }

    /// <summary>記録の一覧（新しい順）。</summary>
    public IReadOnlyList<SnapshotItem> Snapshots
    {
        get => snapshots;
    private
        set => setValue(ref snapshots, value);
    }

    public SnapshotItem? FirstSnapshot
    {
        get => first_snapshot;
        set {
            if (setValue(ref first_snapshot, value))
            {
                refreshView();
            }
        }
    }

    public SnapshotItem? SecondSnapshot
    {
        get => second_snapshot;
        set {
            if (setValue(ref second_snapshot, value))
            {
                refreshView();
            }
        }
    }

    public string SearchText
    {
        get => search_text;
        set {
            if (setValue(ref search_text, value))
            {
                refreshView();
            }
        }
    }

    public string StatusText
    {
        get => status_text;
    private
        set => setValue(ref status_text, value);
    }

    public string ErrorText
    {
        get => error_text;
    private
        set => setValue(ref error_text, value);
    }

    /// <summary>記録の一部を読み取れなかったことなど、結果を見るときに知っておくべき注意。</summary>
    public string WarningText
    {
        get => warning_text;
    private
        set => setValue(ref warning_text, value);
    }

    public string DiffTitle
    {
        get => diff_title;
    private
        set => setValue(ref diff_title, value);
    }

    public string InventoryTitle
    {
        get => inventory_title;
    private
        set => setValue(ref inventory_title, value);
    }

    public IReadOnlyList<DiffSection> DiffSections
    {
        get => diff_sections;
    private
        set => setValue(ref diff_sections, value);
    }

    public IReadOnlyList<InventoryRow> InventoryRows
    {
        get => inventory_rows;
    private
        set => setValue(ref inventory_rows, value);
    }

    public bool IsBusy
    {
        get => is_busy;
    private
        set {
            if (setValue(ref is_busy, value))
            {
                RecordCommand.notifyCanExecuteChanged();
                CompareLatestCommand.notifyCanExecuteChanged();
            }
        }
    }

    public Task initializeAsync()
    {
        return runBusyAsync("記録を読み込んでいます…", "記録を読み込めませんでした。",
                            async () =>
                            {
                                await reloadAsync();
                                return Snapshots.Count == 0 ? "まだ記録がありません。"
                                                            : $"{Snapshots.Count}件の記録を読み込みました。";
                            });
    }

    /// <summary>実行中の外部コマンドを止める。</summary>
    public void Dispose()
    {
        closing_source.Cancel();
        closing_source.Dispose();
    }

    private Task recordAsync()
    {
        return runBusyAsync("現在の状態を取得しています…（数十秒かかることがあります）", "記録できませんでした。",
                            async () =>
                            {
                                var file_path = await Task.Run(
                                    async () => store.save(await recorder.recordAsync(closing_source.Token)));
                                await reloadAsync();
                                return $"記録しました: {file_path}";
                            });
    }

    private Task compareLatestAsync()
    {
        selectLatest();
        return Task.CompletedTask;
    }

    private async Task runBusyAsync(string busy_text, string failure_text, Func<Task<string>> action)
    {
        IsBusy = true;
        ErrorText = "";
        StatusText = busy_text;
        try
        {
            StatusText = await action();
        }
        catch (OperationCanceledException)
        {
            // ウィンドウを閉じたときだけ発生する
            StatusText = "";
        }
        catch (Exception exception)
            when (exception is ToolException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            StatusText = "";
            ErrorText = $"{failure_text}\n{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task reloadAsync()
    {
        var history = await Task.Run(store.loadAll);
        Snapshots = [..history.Snapshots.Select(stored => new SnapshotItem(stored))];
        unreadable_text =
            history.Unreadable.Count == 0
                ? ""
                : $"読み込めない記録が{history.Unreadable.Count}件あります: " +
                      string.Join("、", history.Unreadable.Select(
                                            item => $"{Path.GetFileName(item.FilePath)}（{item.Reason}）"));
        selectLatest();
    }

    private void selectLatest()
    {
        first_snapshot = Snapshots.ElementAtOrDefault(1);
        second_snapshot = Snapshots.ElementAtOrDefault(0);
        notifyChanged(nameof(FirstSnapshot));
        notifyChanged(nameof(SecondSnapshot));
        refreshView();
    }

    private void refreshView()
    {
        // 選んだ順番に関係なく、常に「古い記録 → 新しい記録」の向きで表示する
        SnapshotItem[] selected = [..new[] { FirstSnapshot, SecondSnapshot }.OfType<SnapshotItem>().OrderBy(
            item => item.Snapshot.RecordedAt)];
        refreshDiff(selected);
        refreshInventory(selected.LastOrDefault());
        WarningText = string.Join(
            '\n',
            selected.Distinct().SelectMany(describeProblems).Prepend(unreadable_text).Where(text => text.Length > 0));
    }

    private void refreshDiff(SnapshotItem[] selected)
    {
        if (selected.Length < 2 || selected[0] == selected[1])
        {
            DiffSections = [];
            DiffTitle = Snapshots.Count switch {
                0 => "「今の状態を記録」を押すと、最初の記録を作成します。",
                1 => "差分を表示するには、もう1回記録してください。",
                _ => "異なる2つの記録を選んでください。",
            };
            return;
        }
        DiffTitle = $"{selected[0].DateText} → {selected[1].DateText} の変更";
        DiffSections = DisplayBuilder.buildSections(
            SnapshotComparer.compare(selected[0].Snapshot, selected[1].Snapshot), SearchText);
    }

    private void refreshInventory(SnapshotItem? item)
    {
        InventoryRows = item is null ? [] : DisplayBuilder.buildInventory(item.Snapshot, SearchText);
        InventoryTitle = item is null ? "表示する記録がありません。"
                                      : $"{item.DateText} の記録（選んだ2つのうち新しい方）: {InventoryRows.Count}件";
    }

    private static IEnumerable<string> describeProblems(SnapshotItem item)
    {
        if (!item.Snapshot.Unmatched.IsParsed)
        {
            yield return $"{item.DateText} の記録: wingetの警告{item.Snapshot.Unmatched.RawWarnings.Count}行を解析できず、" +
                "原文のまま保存しました。";
        }
        if (item.Snapshot.UnparsedVscodeLines.Count > 0)
        {
            yield return $"{item.DateText} の記録: VSCodeの出力{item.Snapshot.UnparsedVscodeLines.Count}行を解析できず、" +
                "原文のまま保存しました。";
        }
    }

    private bool setValue<T>(ref T field, T value, [CallerMemberName] string property_name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        notifyChanged(property_name);
        return true;
    }

    private void notifyChanged(string property_name)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property_name));
    }
}
