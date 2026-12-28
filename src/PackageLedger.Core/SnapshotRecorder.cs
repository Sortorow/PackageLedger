namespace PackageLedger.Core;

/// <summary>現在の状態を取得してスナップショットを作る。どれか1つでも取得に失敗したら例外にする。</summary>
public sealed class SnapshotRecorder(IToolRunner tool_runner)
{
    private const int ERROR_LINE_COUNT = 5;
    private static readonly TimeSpan WINGET_TIMEOUT = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan VSCODE_TIMEOUT = TimeSpan.FromMinutes(1);

    /// <exception cref="ToolException">コマンドを実行できない、または失敗した。</exception>
    /// <exception cref="InvalidDataException">コマンドの出力を解析できない。</exception>
    public async Task<Snapshot> recordAsync(CancellationToken cancellation_token)
    {
        var (export, warnings) = await exportWingetAsync(cancellation_token).ConfigureAwait(false);
        var extensions = await listExtensionsAsync(cancellation_token).ConfigureAwait(false);
        return new Snapshot(Snapshot.CURRENT_FORMAT_VERSION, DateTimeOffset.Now, export.WingetVersion, export.Packages,
                            extensions.Extensions, extensions.UnparsedLines, warnings.Unmatched,
                            warnings.ReferenceWarnings);
    }

    private async Task<(WingetExport, WingetWarnings)> exportWingetAsync(CancellationToken cancellation_token)
    {
        var temporary_directory = Directory.CreateTempSubdirectory("PackageLedger-");
        try
        {
            var export_path = Path.Combine(temporary_directory.FullName, "export.json");
            // 規約への同意を代行しないため --accept-source-agreements は付けない。
            // 警告を記録するため --nowarn も付けない。
            // 同意を求められたときに見えない画面で止まらないよう、対話だけを無効にする。
            var result =
                await runAsync(Tool.Winget,
                               ["export", "--output", export_path, "--include-versions", "--disable-interactivity"],
                               WINGET_TIMEOUT, cancellation_token)
                    .ConfigureAwait(false);
            if (!File.Exists(export_path))
            {
                throw new ToolException("winget がエクスポートファイルを出力しませんでした。" + describeOutput(result));
            }
            var json = await File.ReadAllTextAsync(export_path, cancellation_token).ConfigureAwait(false);
            return (WingetExportParser.parse(json),
                    WingetWarningParser.parse(result.StandardOutput, result.StandardError));
        }
        finally
        {
            deleteTemporaryDirectory(temporary_directory);
        }
    }

    private async Task<VscodeExtensionList> listExtensionsAsync(CancellationToken cancellation_token)
    {
        var result =
            await runAsync(Tool.Vscode, ["--list-extensions", "--show-versions"], VSCODE_TIMEOUT, cancellation_token)
                .ConfigureAwait(false);
        return VscodeExtensionParser.parse(result.StandardOutput);
    }

    private async Task<ToolResult> runAsync(Tool tool, IReadOnlyList<string> arguments, TimeSpan timeout,
                                            CancellationToken cancellation_token)
    {
        var result = await tool_runner.runAsync(tool, arguments, timeout, cancellation_token).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new ToolException($"{ProcessToolRunner.getDisplayName(tool)} が失敗しました" +
                                    $"（終了コード 0x{result.ExitCode:X8}）。" + describeOutput(result));
        }
        return result;
    }

    private static string describeOutput(ToolResult result)
    {
        var lines = (result.StandardError + "\n" + result.StandardOutput)
                        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "" : "\n" + string.Join('\n', lines.TakeLast(ERROR_LINE_COUNT));
    }

    private static void deleteTemporaryDirectory(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 一時ファイルを消せなくても記録は成立する
        }
    }
}
