using Microsoft.Data.Sqlite;

namespace MediaDock.Core;

public sealed class HistoryStore
{
    readonly string _cs;
    readonly object _gate = new();

    public HistoryStore(string dbPath)
    {
        _cs = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        Exec(@"CREATE TABLE IF NOT EXISTS Downloads(
            Id INTEGER PRIMARY KEY AUTOINCREMENT, Url TEXT NOT NULL, Platform INTEGER NOT NULL, MediaId TEXT, Title TEXT,
            Quality TEXT, FilePath TEXT, FileSize INTEGER, ThumbPath TEXT, Status INTEGER NOT NULL, Error TEXT,
            ErrorKind INTEGER NOT NULL DEFAULT 0, CreatedUtc TEXT NOT NULL, CompletedUtc TEXT);
          CREATE INDEX IF NOT EXISTS IX_Media ON Downloads(Platform, MediaId);
          PRAGMA journal_mode=WAL;");
    }

    /// <summary>Anything left mid-flight by a crash/forced close becomes Interrupted (resumable via Retry).</summary>
    public int MarkInterrupted() => Exec($"UPDATE Downloads SET Status={(int)DownloadStatus.Interrupted}, Error='Interrupted - press Retry to resume.' WHERE Status IN ({(int)DownloadStatus.Queued},{(int)DownloadStatus.Downloading},{(int)DownloadStatus.Verifying})");

    public void Save(DownloadRecord r)
    {
        lock (_gate)
        {
            using var c = Open(); using var cmd = c.CreateCommand();
            cmd.CommandText = r.Id == 0
                ? @"INSERT INTO Downloads(Url,Platform,MediaId,Title,Quality,FilePath,FileSize,ThumbPath,Status,Error,ErrorKind,CreatedUtc,CompletedUtc)
                    VALUES($u,$p,$m,$t,$q,$f,$s,$th,$st,$e,$ek,$c,$d); SELECT last_insert_rowid();"
                : @"UPDATE Downloads SET Url=$u,Platform=$p,MediaId=$m,Title=$t,Quality=$q,FilePath=$f,FileSize=$s,ThumbPath=$th,Status=$st,Error=$e,ErrorKind=$ek,CreatedUtc=$c,CompletedUtc=$d WHERE Id=$id; SELECT $id;";
            cmd.Parameters.AddWithValue("$id", r.Id);
            cmd.Parameters.AddWithValue("$u", r.Url); cmd.Parameters.AddWithValue("$p", (int)r.Platform);
            cmd.Parameters.AddWithValue("$m", (object?)r.MediaId ?? DBNull.Value); cmd.Parameters.AddWithValue("$t", r.Title);
            cmd.Parameters.AddWithValue("$q", r.Quality); cmd.Parameters.AddWithValue("$f", (object?)r.FilePath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$s", (object?)r.FileSize ?? DBNull.Value); cmd.Parameters.AddWithValue("$th", (object?)r.ThumbPath ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$st", (int)r.Status); cmd.Parameters.AddWithValue("$e", (object?)r.Error ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$ek", (int)r.ErrorKind);
            cmd.Parameters.AddWithValue("$c", r.CreatedUtc.ToString("o")); cmd.Parameters.AddWithValue("$d", (object?)r.CompletedUtc?.ToString("o") ?? DBNull.Value);
            r.Id = Convert.ToInt64(cmd.ExecuteScalar());
        }
    }

    public List<DownloadRecord> All(int limit = 1000) => Query($"SELECT * FROM Downloads ORDER BY Id DESC LIMIT {limit}");

    public DownloadRecord? FindCompleted(Platform p, string mediaId, string quality) =>
        Query($"SELECT * FROM Downloads WHERE Platform={(int)p} AND MediaId=$m AND Quality=$q AND Status={(int)DownloadStatus.Completed} ORDER BY Id DESC",
              ("$m", mediaId), ("$q", quality))
        .FirstOrDefault(r => r.FilePath != null && File.Exists(r.FilePath));

    public void Delete(long id) => Exec($"DELETE FROM Downloads WHERE Id={id}");

    List<DownloadRecord> Query(string sql, params (string, object)[] ps)
    {
        lock (_gate)
        {
            using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql;
            foreach (var (k, v) in ps) cmd.Parameters.AddWithValue(k, v);
            using var rd = cmd.ExecuteReader(); var list = new List<DownloadRecord>();
            while (rd.Read())
                list.Add(new DownloadRecord
                {
                    Id = rd.GetInt64(0), Url = rd.GetString(1), Platform = (Platform)rd.GetInt32(2), MediaId = rd.IsDBNull(3) ? null : rd.GetString(3),
                    Title = rd.IsDBNull(4) ? "" : rd.GetString(4), Quality = rd.IsDBNull(5) ? "" : rd.GetString(5), FilePath = rd.IsDBNull(6) ? null : rd.GetString(6),
                    FileSize = rd.IsDBNull(7) ? null : rd.GetInt64(7), ThumbPath = rd.IsDBNull(8) ? null : rd.GetString(8), Status = (DownloadStatus)rd.GetInt32(9),
                    Error = rd.IsDBNull(10) ? null : rd.GetString(10), ErrorKind = (ErrorKind)rd.GetInt32(11),
                    CreatedUtc = DateTime.Parse(rd.GetString(12), null, System.Globalization.DateTimeStyles.RoundtripKind),
                    CompletedUtc = rd.IsDBNull(13) ? null : DateTime.Parse(rd.GetString(13), null, System.Globalization.DateTimeStyles.RoundtripKind),
                });
            return list;
        }
    }

    int Exec(string sql) { lock (_gate) { using var c = Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql; return cmd.ExecuteNonQuery(); } }
    SqliteConnection Open() { var c = new SqliteConnection(_cs); c.Open(); return c; }
}
