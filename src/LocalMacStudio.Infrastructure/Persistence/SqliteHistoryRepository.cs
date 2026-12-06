using System.Globalization;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Infrastructure.Persistence;

public sealed class SqliteHistoryRepository : IHistoryRepository
{
    private readonly SqliteDatabaseInitializer _db;

    public SqliteHistoryRepository(SqliteDatabaseInitializer db)
    {
        _db = db;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _db.InitializeAsync(cancellationToken);

    public async Task<long> AddAsync(MacHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            const string sql = """
                INSERT INTO MacHistory (
                    TimestampUtc, AdapterName, AdapterGuid, AdapterDescription,
                    PreviousMac, RequestedMac, VerifiedMac, OperationType,
                    ExecutionMethod, ResultStatus, ErrorDetails, NetworkStateAfter
                ) VALUES (
                    @TimestampUtc, @AdapterName, @AdapterGuid, @AdapterDescription,
                    @PreviousMac, @RequestedMac, @VerifiedMac, @OperationType,
                    @ExecutionMethod, @ResultStatus, @ErrorDetails, @NetworkStateAfter
                );
                """;

            var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["@TimestampUtc"] = entry.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
                ["@AdapterName"] = entry.AdapterName,
                ["@AdapterGuid"] = entry.AdapterGuid.ToUpperInvariant(),
                ["@AdapterDescription"] = entry.AdapterDescription,
                ["@PreviousMac"] = entry.PreviousMac,
                ["@RequestedMac"] = entry.RequestedMac,
                ["@VerifiedMac"] = entry.VerifiedMac,
                ["@OperationType"] = entry.OperationType.ToString(),
                ["@ExecutionMethod"] = entry.ExecutionMethod,
                ["@ResultStatus"] = entry.ResultStatus.ToString(),
                ["@ErrorDetails"] = entry.ErrorDetails,
                ["@NetworkStateAfter"] = entry.NetworkStateAfter
            };

            return conn.InsertAndGetRowId(sql, parameters);
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task<IReadOnlyList<MacHistoryEntry>> QueryAsync(
        string? searchText = null,
        string? adapterGuid = null,
        CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            var conditions = new List<string>();
            var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);

            if (!string.IsNullOrWhiteSpace(adapterGuid))
            {
                conditions.Add("AdapterGuid = @AdapterGuid");
                parameters["@AdapterGuid"] = adapterGuid.Trim().ToUpperInvariant();
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                conditions.Add("""
                    (AdapterName LIKE @Search
                     OR AdapterDescription LIKE @Search
                     OR IFNULL(PreviousMac, '') LIKE @Search
                     OR IFNULL(RequestedMac, '') LIKE @Search
                     OR IFNULL(VerifiedMac, '') LIKE @Search
                     OR OperationType LIKE @Search
                     OR ResultStatus LIKE @Search
                     OR IFNULL(ErrorDetails, '') LIKE @Search)
                    """);
                parameters["@Search"] = $"%{searchText.Trim()}%";
            }

            string where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : string.Empty;
            string sql = $"""
                SELECT Id, TimestampUtc, AdapterName, AdapterGuid, AdapterDescription,
                       PreviousMac, RequestedMac, VerifiedMac, OperationType,
                       ExecutionMethod, ResultStatus, ErrorDetails, NetworkStateAfter
                FROM MacHistory
                {where}
                ORDER BY Id DESC;
                """;

            return conn.Query(sql, MapRow, parameters);
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task<MacHistoryEntry?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            const string sql = """
                SELECT Id, TimestampUtc, AdapterName, AdapterGuid, AdapterDescription,
                       PreviousMac, RequestedMac, VerifiedMac, OperationType,
                       ExecutionMethod, ResultStatus, ErrorDetails, NetworkStateAfter
                FROM MacHistory
                ORDER BY Id DESC
                LIMIT 1;
                """;

            return conn.Query(sql, MapRow).FirstOrDefault();
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task DeleteByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            conn.ExecuteNonQuery("DELETE FROM MacHistory WHERE Id = @Id;", new Dictionary<string, object?> { ["@Id"] = id });
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            conn.ExecuteNonQuery("DELETE FROM MacHistory;");
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    private static MacHistoryEntry MapRow(WinSqlite3.SqliteRowReader r) => new()
    {
        Id = r.GetInt64(0),
        TimestampUtc = DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        AdapterName = r.GetString(2),
        AdapterGuid = r.GetString(3),
        AdapterDescription = r.GetString(4),
        PreviousMac = r.GetNullableString(5),
        RequestedMac = r.GetNullableString(6),
        VerifiedMac = r.GetNullableString(7),
        OperationType = Enum.Parse<MacChangeMode>(r.GetString(8)),
        ExecutionMethod = r.GetString(9),
        ResultStatus = Enum.Parse<MacOperationResultStatus>(r.GetString(10)),
        ErrorDetails = r.GetNullableString(11),
        NetworkStateAfter = r.GetString(12)
    };
}
