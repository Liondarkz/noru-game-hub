using Microsoft.Data.Sqlite;

namespace Noru.Database.Backup;

/// <summary>Consistent copy of a live SQLite database using the online backup API.</summary>
public static class SqliteSnapshot
{
    public static string Create(string databasePath, string backupsDirectory, string reason, DateTimeOffset now)
    {
        Directory.CreateDirectory(backupsDirectory);
        var safeReason = string.Concat(reason.Where(char.IsLetterOrDigit));
        var target = Path.Combine(backupsDirectory, $"noru-{now:yyyyMMdd-HHmmss}-{safeReason}.db");
        var suffix = 1;
        while (File.Exists(target))
        {
            target = Path.Combine(backupsDirectory, $"noru-{now:yyyyMMdd-HHmmss}-{safeReason}-{suffix++}.db");
        }

        // The backup API fails at once with SQLITE_BUSY/LOCKED when another handle (e.g. an antivirus scan of a file
        // just written) holds the file for a moment; retry briefly instead of failing the whole upgrade.
        const int attempts = 6;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Copy(databasePath, target);
                break;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 && attempt < attempts)
            {
                SqliteConnection.ClearAllPools();
                try { File.Delete(target); } catch (IOException) { }
                Thread.Sleep(150 * attempt);
            }
        }

        return target;
    }

    private static void Copy(string databasePath, string target)
    {
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString());
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }
}
