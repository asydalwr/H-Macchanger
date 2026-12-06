namespace LocalMacStudio.Infrastructure.Persistence;

public sealed class SqliteDatabaseInitializer
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SqliteDatabaseInitializer(string? databasePath = null)
    {
        DatabasePath = string.IsNullOrWhiteSpace(databasePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "H-Macchanger",
                "hmacchanger.db")
            : databasePath;
    }

    public string DatabasePath { get; }

    internal SemaphoreSlim Gate => _gate;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string? dir = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using var conn = new WinSqlite3.SqliteDbConnection(DatabasePath);
            conn.ExecuteBatch("""
                PRAGMA journal_mode=WAL;

                CREATE TABLE IF NOT EXISTS MacHistory (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    TimestampUtc TEXT NOT NULL,
                    AdapterName TEXT NOT NULL,
                    AdapterGuid TEXT NOT NULL,
                    AdapterDescription TEXT NOT NULL,
                    PreviousMac TEXT NULL,
                    RequestedMac TEXT NULL,
                    VerifiedMac TEXT NULL,
                    OperationType TEXT NOT NULL,
                    ExecutionMethod TEXT NOT NULL,
                    ResultStatus TEXT NOT NULL,
                    ErrorDetails TEXT NULL,
                    NetworkStateAfter TEXT NOT NULL
                );

                CREATE INDEX IF NOT EXISTS IX_MacHistory_AdapterGuid_Timestamp
                    ON MacHistory (AdapterGuid, TimestampUtc DESC);

                CREATE TABLE IF NOT EXISTS AdapterSnapshots (
                    AdapterGuid TEXT PRIMARY KEY,
                    CapturedAtUtc TEXT NOT NULL,
                    AdapterName TEXT NOT NULL,
                    AdapterDescription TEXT NOT NULL,
                    PreviousMac TEXT NOT NULL,
                    PermanentMac TEXT NULL,
                    AdvancedPropertyKeyword TEXT NULL,
                    AdvancedPropertyDisplayName TEXT NULL,
                    AdvancedPropertyValue TEXT NULL,
                    AdvancedPropertyDisplayValue TEXT NULL,
                    HadCustomMacBeforeTool INTEGER NOT NULL
                );
                """);
        }
        finally
        {
            _gate.Release();
        }
    }
}
