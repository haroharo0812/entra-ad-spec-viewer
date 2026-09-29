using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpecViewer.Core.Learn;

/// <summary>取得結果を JSON で保存する。保存先は %LOCALAPPDATA%\SpecViewer\snapshots\&lt;データセット&gt;\。</summary>
public sealed class SnapshotStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>1 出典あたり保持する履歴の件数。</summary>
    public const int HistoryLimit = 5;

    public SnapshotStore(string datasetKey, string? rootFolder = null)
    {
        DatasetKey = Sanitize(datasetKey);
        Root = rootFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpecViewer", "snapshots");
        Folder = Path.Combine(Root, DatasetKey);
    }

    public string DatasetKey { get; }
    public string Root { get; }
    public string Folder { get; }

    public static string Sanitize(string name)
    {
        var s = Regex.Replace(name ?? string.Empty, @"[^\w\-.]+", "_").Trim('_');
        return s.Length == 0 ? "default" : s;
    }

    /// <summary>
    /// 保存先のキー。画面と CLI で同じ規則を使わないとスナップショットが分かれてしまうため、ここに集約する。
    /// </summary>
    public static string KeyFor(string folderName, int setIndex) => Sanitize($"{folderName}_{setIndex + 1}");

    public string PathFor(string sourceId) => Path.Combine(Folder, Sanitize(sourceId) + ".json");

    public SnapshotFile Load(string sourceId)
    {
        var path = PathFor(sourceId);
        if (!File.Exists(path)) return new SnapshotFile { SourceId = sourceId };
        try
        {
            var file = JsonSerializer.Deserialize<SnapshotFile>(File.ReadAllText(path), Json);
            return file ?? new SnapshotFile { SourceId = sourceId };
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new SnapshotFile { SourceId = sourceId };
        }
    }

    /// <summary>新しい取得結果を先頭に積む。本文が前回と同じなら履歴は増やさず日時だけ更新する。</summary>
    public SnapshotFile Save(SourceSnapshot snapshot)
    {
        var file = Load(snapshot.SourceId);
        var latest = file.Latest;

        if (latest is not null && latest.ContentHash == snapshot.ContentHash && snapshot.ContentHash.Length > 0)
        {
            latest.FetchedAt = snapshot.FetchedAt;
            latest.HttpStatus = snapshot.HttpStatus;
            latest.Error = snapshot.Error;
            latest.MsDate = snapshot.MsDate;
            latest.UpdatedAt = snapshot.UpdatedAt;
            latest.Title = snapshot.Title;
        }
        else
        {
            file.History.Insert(0, snapshot);
            while (file.History.Count > HistoryLimit) file.History.RemoveAt(file.History.Count - 1);
        }

        file.SourceId = snapshot.SourceId;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(PathFor(snapshot.SourceId), JsonSerializer.Serialize(file, Json));
        return file;
    }

    public IEnumerable<string> StoredSourceIds()
    {
        if (!Directory.Exists(Folder)) yield break;
        foreach (var path in Directory.GetFiles(Folder, "*.json"))
        {
            yield return Path.GetFileNameWithoutExtension(path);
        }
    }

    public DateTime? LastFetchedAt()
    {
        DateTime? last = null;
        foreach (var id in StoredSourceIds())
        {
            var f = Load(id);
            if (f.Latest is null) continue;
            if (last is null || f.Latest.FetchedAt > last) last = f.Latest.FetchedAt;
        }
        return last;
    }

    public void Clear()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
    }
}
