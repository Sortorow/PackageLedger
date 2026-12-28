using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PackageLedger.Core;

public sealed record StoredSnapshot(string FilePath, Snapshot Snapshot);

public sealed record UnreadableSnapshot(string FilePath, string Reason);

public sealed record SnapshotHistory(IReadOnlyList<StoredSnapshot> Snapshots,
                                     IReadOnlyList<UnreadableSnapshot> Unreadable);

/// <summary>スナップショットのJSONファイルを読み書きする。</summary>
public sealed class SnapshotStore(string directory_path)
{
    private static readonly JsonSerializerOptions JSON_OPTIONS = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // 日本語のアプリ名を読める形で保存する。HTMLには埋め込まないため緩いエスケープで問題ない
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>既定の保存先（%LOCALAPPDATA%\PackageLedger\snapshots）。</summary>
    public static string getDefaultDirectory()
    {
        var local_app_data = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(local_app_data))
        {
            local_app_data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
        return Path.Combine(local_app_data, "PackageLedger", "snapshots");
    }

    /// <summary>日時付きのファイル名で保存し、そのパスを返す。既存の記録は上書きしない。</summary>
    public string save(Snapshot snapshot)
    {
        Directory.CreateDirectory(directory_path);
        var file_name = snapshot.RecordedAt.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json";
        var file_path = Path.Combine(directory_path, file_name);
        var temporary_path = file_path + ".tmp";
        try
        {
            // 書き込みの途中で終了しても壊れた記録が残らないよう、書き終えてから正式な名前にする
            File.WriteAllText(temporary_path, serialize(snapshot));
            File.Move(temporary_path, file_path, overwrite: false);
        }
        finally
        {
            File.Delete(temporary_path);
        }
        return file_path;
    }

    /// <summary>すべての記録を新しい順に読み込む。読めないファイルがあっても残りは読み込む。</summary>
    public SnapshotHistory loadAll()
    {
        var snapshots = new List<StoredSnapshot>();
        var unreadable = new List<UnreadableSnapshot>();
        if (Directory.Exists(directory_path))
        {
            foreach (var file_path in Directory.EnumerateFiles(directory_path, "*.json"))
            {
                try
                {
                    snapshots.Add(new StoredSnapshot(file_path, deserialize(File.ReadAllText(file_path))));
                }
                catch (Exception exception)
                    when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    unreadable.Add(new UnreadableSnapshot(file_path, exception.Message));
                }
            }
        }
        return new SnapshotHistory([..snapshots.OrderByDescending(stored => stored.Snapshot.RecordedAt)], unreadable);
    }

    public static string serialize(Snapshot snapshot)
    {
        return JsonSerializer.Serialize(snapshot, JSON_OPTIONS);
    }

    /// <exception cref="InvalidDataException">JSONが壊れている、または対応していない形式。</exception>
    public static Snapshot deserialize(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("formatVersion", out var version_element) ||
                version_element.ValueKind != JsonValueKind.Number ||
                !version_element.TryGetInt32(out var format_version))
            {
                throw new InvalidDataException("formatVersion がありません。");
            }
            if (format_version != Snapshot.CURRENT_FORMAT_VERSION)
            {
                throw new InvalidDataException($"formatVersion {format_version} には対応していません。");
            }

            var snapshot = document.Deserialize<Snapshot>(JSON_OPTIONS)!;
            // 配列の要素の null はシリアライザーでは検出されない
            if (snapshot.WingetPackages.Contains(null!) || snapshot.VscodeExtensions.Contains(null!) ||
                snapshot.Unmatched.Names.Contains(null!))
            {
                throw new InvalidDataException("記録に空の項目が含まれています。");
            }
            return snapshot;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("JSONを解析できません。", exception);
        }
    }
}
