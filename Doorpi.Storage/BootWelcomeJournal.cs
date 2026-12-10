using Microsoft.Data.Sqlite;

namespace Doorpi.Storage;

// The elevated helper owns this machine-wide journal. The UI opens it read-only.
public sealed class BootWelcomeJournal(string path)
{
    public static string MachinePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.CommonProgramFiles), "Doorpi", "boot-welcome.db");

    public string? Read()
    {
        if (!File.Exists(path)) return null;
        using var db = Open(SqliteOpenMode.ReadOnly);
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT snapshot FROM welcome WHERE id=1";
        return (string?)cmd.ExecuteScalar();
    }

    public void Save(string? snapshot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var db = Open(SqliteOpenMode.ReadWriteCreate);
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS welcome(id INTEGER PRIMARY KEY CHECK(id=1),snapshot TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
        cmd.CommandText = snapshot == null ? "DELETE FROM welcome WHERE id=1" :
            "INSERT OR REPLACE INTO welcome VALUES(1,$data)";
        if (snapshot != null) cmd.Parameters.AddWithValue("$data", snapshot);
        cmd.ExecuteNonQuery();
        tx.Commit();
    }

    private SqliteConnection Open(SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = path, Mode = mode, Pooling = false
        }.ToString());
        db.Open();
        return db;
    }
}
