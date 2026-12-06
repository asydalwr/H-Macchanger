using System.Globalization;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Infrastructure.Persistence;

public sealed class SqliteSnapshotRepository : ISnapshotRepository
{
    private readonly SqliteDatabaseInitializer _db;

    public SqliteSnapshotRepository(SqliteDatabaseInitializer db)
    {
        _db = db;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        _db.InitializeAsync(cancellationToken);

    public async Task SaveSnapshotAsync(AdapterSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            const string sql = """
                INSERT INTO AdapterSnapshots (
                    AdapterGuid, CapturedAtUtc, AdapterName, AdapterDescription,
                    PreviousMac, PermanentMac, AdvancedPropertyKeyword, AdvancedPropertyDisplayName,
                    AdvancedPropertyValue, AdvancedPropertyDisplayValue, HadCustomMacBeforeTool
                ) VALUES (
                    @AdapterGuid, @CapturedAtUtc, @AdapterName, @AdapterDescription,
                    @PreviousMac, @PermanentMac, @AdvancedPropertyKeyword, @AdvancedPropertyDisplayName,
                    @AdvancedPropertyValue, @AdvancedPropertyDisplayValue, @HadCustomMacBeforeTool
                )
                ON CONFLICT(AdapterGuid) DO UPDATE SET
                    CapturedAtUtc = excluded.CapturedAtUtc,
                    AdapterName = excluded.AdapterName,
                    AdapterDescription = excluded.AdapterDescription,
                    PreviousMac = excluded.PreviousMac,
                    PermanentMac = excluded.PermanentMac,
                    AdvancedPropertyKeyword = excluded.AdvancedPropertyKeyword,
                    AdvancedPropertyDisplayName = excluded.AdvancedPropertyDisplayName,
                    AdvancedPropertyValue = excluded.AdvancedPropertyValue,
                    AdvancedPropertyDisplayValue = excluded.AdvancedPropertyDisplayValue,
                    HadCustomMacBeforeTool = excluded.HadCustomMacBeforeTool;
                """;

            var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["@AdapterGuid"] = snapshot.AdapterGuid.ToUpperInvariant(),
                ["@CapturedAtUtc"] = snapshot.CapturedAtUtc.ToString("O", CultureInfo.InvariantCulture),
                ["@AdapterName"] = snapshot.AdapterName,
                ["@AdapterDescription"] = snapshot.AdapterDescription,
                ["@PreviousMac"] = snapshot.PreviousMac,
                ["@PermanentMac"] = snapshot.PermanentMac,
                ["@AdvancedPropertyKeyword"] = snapshot.AdvancedPropertyKeyword,
                ["@AdvancedPropertyDisplayName"] = snapshot.AdvancedPropertyDisplayName,
                ["@AdvancedPropertyValue"] = snapshot.AdvancedPropertyValue,
                ["@AdvancedPropertyDisplayValue"] = snapshot.AdvancedPropertyDisplayValue,
                ["@HadCustomMacBeforeTool"] = snapshot.HadCustomMacBeforeTool ? 1L : 0L
            };

            conn.ExecuteNonQuery(sql, parameters);
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task<AdapterSnapshot?> GetLatestSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            const string sql = """
                SELECT AdapterGuid, CapturedAtUtc, AdapterName, AdapterDescription,
                       PreviousMac, PermanentMac, AdvancedPropertyKeyword, AdvancedPropertyDisplayName,
                       AdvancedPropertyValue, AdvancedPropertyDisplayValue, HadCustomMacBeforeTool
                FROM AdapterSnapshots
                WHERE AdapterGuid = @AdapterGuid
                LIMIT 1;
                """;

            var parameters = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["@AdapterGuid"] = adapterGuid.Trim().ToUpperInvariant()
            };

            return conn.Query(sql, r => new AdapterSnapshot
            {
                AdapterGuid = r.GetString(0),
                CapturedAtUtc = DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                AdapterName = r.GetString(2),
                AdapterDescription = r.GetString(3),
                PreviousMac = r.GetString(4),
                PermanentMac = r.GetNullableString(5),
                AdvancedPropertyKeyword = r.GetNullableString(6),
                AdvancedPropertyDisplayName = r.GetNullableString(7),
                AdvancedPropertyValue = r.GetNullableString(8),
                AdvancedPropertyDisplayValue = r.GetNullableString(9),
                HadCustomMacBeforeTool = r.GetInt64(10) != 0
            }, parameters).FirstOrDefault();
        }
        finally
        {
            _db.Gate.Release();
        }
    }

    public async Task DeleteSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default)
    {
        await _db.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var conn = new WinSqlite3.SqliteDbConnection(_db.DatabasePath);
            conn.ExecuteNonQuery(
                "DELETE FROM AdapterSnapshots WHERE AdapterGuid = @AdapterGuid;",
                new Dictionary<string, object?> { ["@AdapterGuid"] = adapterGuid.Trim().ToUpperInvariant() });
        }
        finally
        {
            _db.Gate.Release();
        }
    }
}
