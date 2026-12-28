using System.Diagnostics;
using System.Text;

namespace PackageLedger.Core;

public sealed record ToolResult(int ExitCode, string StandardOutput, string StandardError);

/// <summary>外部コマンドを実行できなかった、または失敗した。Message は利用者にそのまま表示する。</summary>
public sealed class ToolException(string message, Exception? inner_exception = null) : Exception
(message, inner_exception);

public enum Tool
{
    Winget,
    Vscode,
}

public interface IToolRunner
{
    Task<ToolResult> runAsync(Tool tool, IReadOnlyList<string> arguments, TimeSpan timeout,
                              CancellationToken cancellation_token);
}

/// <summary>画面を出さずに外部コマンドを実行し、標準出力と標準エラーを捕捉する。</summary>
public sealed class ProcessToolRunner : IToolRunner
{
    public async Task<ToolResult> runAsync(Tool tool, IReadOnlyList<string> arguments, TimeSpan timeout,
                                           CancellationToken cancellation_token)
    {
        using var process = new Process { StartInfo = createStartInfo(tool, arguments) };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new ToolException($"{getDisplayName(tool)} を起動できません: {exception.Message}", exception);
        }

        // 入力待ちで止まらないよう、標準入力はすぐに閉じる
        process.StandardInput.Close();
        var output_task = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error_task = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeout_source = CancellationTokenSource.CreateLinkedTokenSource(cancellation_token);
        timeout_source.CancelAfter(timeout);
        // 登録したコールバックは Cancel() の中で実行されるため、アプリの終了時にも子プロセスが残らない
        using var registration = timeout_source.Token.Register(() => killProcess(process));
        try
        {
            await process.WaitForExitAsync(timeout_source.Token).ConfigureAwait(false);
            var output = await output_task.WaitAsync(timeout_source.Token).ConfigureAwait(false);
            var error = await error_task.WaitAsync(timeout_source.Token).ConfigureAwait(false);
            return new ToolResult(process.ExitCode, output, error);
        }
        catch (OperationCanceledException) when (!cancellation_token.IsCancellationRequested)
        {
            throw new ToolException($"{getDisplayName(tool)} が{timeout.TotalSeconds:0}秒以内に終了しませんでした。");
        }
    }

    private static ProcessStartInfo createStartInfo(Tool tool, IReadOnlyList<string> arguments)
    {
        var tool_path = findTool(tool);
        var start_info = new ProcessStartInfo {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Environment.SystemDirectory,
        };
        if (tool == Tool.Vscode)
        {
            // code はバッチファイルなので cmd 経由で実行する。引数はこのアプリの固定値だけを渡す
            start_info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            start_info.Arguments = $"/d /s /c \"\"{tool_path}\" {string.Join(' ', arguments)}\"";
        }
        else
        {
            start_info.FileName = tool_path;
            foreach (var argument in arguments)
            {
                start_info.ArgumentList.Add(argument);
            }
        }
        return start_info;
    }

    // カレントフォルダに置かれた同名のファイルを実行しないよう、PATHの絶対パスと既定の導入先だけを探す
    private static string findTool(Tool tool)
    {
        var file_name = tool == Tool.Winget ? "winget.exe" : "code.cmd";
        var local_app_data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var program_files = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] default_directories =
            tool == Tool.Winget ? [Path.Combine(local_app_data, "Microsoft", "WindowsApps")] : [
                Path.Combine(local_app_data, "Programs", "Microsoft VS Code", "bin"),
                Path.Combine(program_files, "Microsoft VS Code", "bin")
            ];

        return (Environment.GetEnvironmentVariable("PATH") ?? "")
                   .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Select(directory => directory.Trim('"'))
                   .Where(Path.IsPathFullyQualified)
                   .Concat(default_directories)
                   .Select(directory => Path.Combine(directory, file_name))
                   .FirstOrDefault(File.Exists) ??
               throw new ToolException(
                   $"{getDisplayName(tool)} が見つかりません。インストールとPATHの設定を確認してください。");
    }

    private static void killProcess(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception)
            when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException)
        {
            // すでに終了しているなら何もしなくてよい
        }
    }

    public static string getDisplayName(Tool tool)
    {
        return tool == Tool.Winget ? "winget" : "VSCode（code コマンド）";
    }
}
