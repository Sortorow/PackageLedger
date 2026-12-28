using PackageLedger.Core;

namespace PackageLedger.SelfTest;

/// <summary>実際のコマンドの代わりにフィクスチャの内容を返す。</summary>
internal sealed class FakeToolRunner(string? export_json, ToolResult winget_result, ToolResult vscode_result)
    : IToolRunner
{
    public List<string> WingetArguments { get; } = [];

    public Task<ToolResult> runAsync(Tool tool, IReadOnlyList<string> arguments, TimeSpan timeout,
                                     CancellationToken cancellation_token)
    {
        if (tool == Tool.Vscode)
        {
            return Task.FromResult(vscode_result);
        }
        WingetArguments.AddRange(arguments);
        if (export_json is not null)
        {
            var output_index = WingetArguments.IndexOf("--output") + 1;
            File.WriteAllText(WingetArguments[output_index], export_json);
        }
        return Task.FromResult(winget_result);
    }
}
