using System.Runtime.InteropServices;
using System.Text;

namespace LocalMacStudio.Infrastructure.Persistence;

/// <summary>
/// Safe, minimal P/Invoke wrapper over Windows' built-in winsqlite3.dll.
/// Supports parameterized UTF-8 SQL statements, transactions, and busy timeouts with zero external NuGet dependencies.
/// </summary>
internal static class WinSqlite3
{
    private const string DllName = "winsqlite3.dll";

    public const int SqliteOk = 0;
    public const int SqliteRow = 100;
    public const int SqliteDone = 101;
    public const int SqliteNull = 5;
    public const int OpenReadWriteCreate = 0x00000002 | 0x00000004;
    private static readonly IntPtr SqliteTransient = new(-1);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_open_v2")]
    private static extern int sqlite3_open_v2(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filename,
        out IntPtr ppDb,
        int flags,
        IntPtr zVfs);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_close_v2")]
    private static extern int sqlite3_close_v2(IntPtr db);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_busy_timeout")]
    private static extern int sqlite3_busy_timeout(IntPtr db, int ms);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_exec")]
    private static extern int sqlite3_exec(
        IntPtr db,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string sql,
        IntPtr callback,
        IntPtr arg,
        out IntPtr errmsg);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_free")]
    private static extern void sqlite3_free(IntPtr ptr);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_prepare_v2")]
    private static extern int sqlite3_prepare_v2(
        IntPtr db,
        byte[] zSql,
        int nByte,
        out IntPtr ppStmt,
        out IntPtr pzTail);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_step")]
    private static extern int sqlite3_step(IntPtr stmt);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_finalize")]
    private static extern int sqlite3_finalize(IntPtr stmt);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_bind_parameter_index")]
    private static extern int sqlite3_bind_parameter_index(
        IntPtr stmt,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string zName);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_bind_null")]
    private static extern int sqlite3_bind_null(IntPtr stmt, int index);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_bind_int64")]
    private static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_bind_text")]
    private static extern int sqlite3_bind_text(
        IntPtr stmt,
        int index,
        byte[] value,
        int nBytes,
        IntPtr destructor);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_column_type")]
    private static extern int sqlite3_column_type(IntPtr stmt, int iCol);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_column_int64")]
    private static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_column_text")]
    private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_column_bytes")]
    private static extern int sqlite3_column_bytes(IntPtr stmt, int iCol);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_last_insert_rowid")]
    private static extern long sqlite3_last_insert_rowid(IntPtr db);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_errmsg")]
    private static extern IntPtr sqlite3_errmsg(IntPtr db);

    public sealed class SqliteDbConnection : IDisposable
    {
        private IntPtr _db;

        public SqliteDbConnection(string databasePath)
        {
            int rc = sqlite3_open_v2(databasePath, out _db, OpenReadWriteCreate, IntPtr.Zero);
            if (rc != SqliteOk || _db == IntPtr.Zero)
            {
                string err = _db != IntPtr.Zero ? GetErrorMessage(_db) : $"SQLite open error code {rc}";
                if (_db != IntPtr.Zero)
                {
                    sqlite3_close_v2(_db);
                    _db = IntPtr.Zero;
                }
                throw new InvalidOperationException($"Failed to open SQLite database '{databasePath}': {err}");
            }

            sqlite3_busy_timeout(_db, 5000);
        }

        public void ExecuteBatch(string sql)
        {
            int rc = sqlite3_exec(_db, sql, IntPtr.Zero, IntPtr.Zero, out IntPtr errPtr);
            if (rc != SqliteOk)
            {
                string msg = errPtr != IntPtr.Zero ? Marshal.PtrToStringUTF8(errPtr) ?? "Unknown SQLite error" : GetErrorMessage(_db);
                if (errPtr != IntPtr.Zero)
                {
                    sqlite3_free(errPtr);
                }
                throw new InvalidOperationException($"SQLite batch error ({rc}): {msg}");
            }
        }

        public int ExecuteNonQuery(string sql, IReadOnlyDictionary<string, object?>? parameters = null)
        {
            using SqliteStatement stmt = Prepare(sql, parameters);
            int rc = stmt.Step();
            if (rc != SqliteDone && rc != SqliteRow)
            {
                throw new InvalidOperationException($"SQLite error ({rc}): {GetErrorMessage(_db)}");
            }
            return 1;
        }

        public long InsertAndGetRowId(string sql, IReadOnlyDictionary<string, object?>? parameters = null)
        {
            using SqliteStatement stmt = Prepare(sql, parameters);
            int rc = stmt.Step();
            if (rc != SqliteDone && rc != SqliteRow)
            {
                throw new InvalidOperationException($"SQLite insert error ({rc}): {GetErrorMessage(_db)}");
            }
            return sqlite3_last_insert_rowid(_db);
        }

        public List<T> Query<T>(
            string sql,
            Func<SqliteRowReader, T> mapper,
            IReadOnlyDictionary<string, object?>? parameters = null)
        {
            using SqliteStatement stmt = Prepare(sql, parameters);
            var results = new List<T>();
            var reader = new SqliteRowReader(stmt);

            while (true)
            {
                int rc = stmt.Step();
                if (rc == SqliteRow)
                {
                    results.Add(mapper(reader));
                }
                else if (rc == SqliteDone)
                {
                    break;
                }
                else
                {
                    throw new InvalidOperationException($"SQLite query error ({rc}): {GetErrorMessage(_db)}");
                }
            }

            return results;
        }

        private SqliteStatement Prepare(string sql, IReadOnlyDictionary<string, object?>? parameters)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(sql);
            int rc = sqlite3_prepare_v2(_db, utf8, utf8.Length, out IntPtr stmtHandle, out _);
            if (rc != SqliteOk || stmtHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException($"SQLite prepare error ({rc}): {GetErrorMessage(_db)}");
            }

            var stmt = new SqliteStatement(stmtHandle);
            try
            {
                if (parameters is not null)
                {
                    foreach (KeyValuePair<string, object?> kvp in parameters)
                    {
                        int idx = sqlite3_bind_parameter_index(stmtHandle, kvp.Key);
                        if (idx <= 0)
                        {
                            continue;
                        }

                        int bindRc = kvp.Value switch
                        {
                            null => sqlite3_bind_null(stmtHandle, idx),
                            int i => sqlite3_bind_int64(stmtHandle, idx, i),
                            long l => sqlite3_bind_int64(stmtHandle, idx, l),
                            bool b => sqlite3_bind_int64(stmtHandle, idx, b ? 1L : 0L),
                            _ => BindUtf8Text(stmtHandle, idx, kvp.Value.ToString() ?? string.Empty)
                        };

                        if (bindRc != SqliteOk)
                        {
                            throw new InvalidOperationException($"SQLite bind error ({bindRc}) for '{kvp.Key}': {GetErrorMessage(_db)}");
                        }
                    }
                }
                return stmt;
            }
            catch
            {
                stmt.Dispose();
                throw;
            }
        }

        private static int BindUtf8Text(IntPtr stmt, int idx, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            return sqlite3_bind_text(stmt, idx, bytes, bytes.Length, SqliteTransient);
        }

        private static string GetErrorMessage(IntPtr db)
        {
            IntPtr ptr = sqlite3_errmsg(db);
            return ptr == IntPtr.Zero ? "Unknown error" : Marshal.PtrToStringUTF8(ptr) ?? "Unknown error";
        }

        public void Dispose()
        {
            if (_db != IntPtr.Zero)
            {
                sqlite3_close_v2(_db);
                _db = IntPtr.Zero;
            }
        }
    }

    public sealed class SqliteStatement : IDisposable
    {
        internal IntPtr Handle { get; private set; }

        internal SqliteStatement(IntPtr handle)
        {
            Handle = handle;
        }

        public int Step() => sqlite3_step(Handle);

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                sqlite3_finalize(Handle);
                Handle = IntPtr.Zero;
            }
        }
    }

    public readonly struct SqliteRowReader
    {
        private readonly SqliteStatement _stmt;

        internal SqliteRowReader(SqliteStatement stmt)
        {
            _stmt = stmt;
        }

        public bool IsNull(int col) => sqlite3_column_type(_stmt.Handle, col) == SqliteNull;

        public long GetInt64(int col) => sqlite3_column_int64(_stmt.Handle, col);

        public string GetString(int col)
        {
            if (IsNull(col))
            {
                return string.Empty;
            }

            IntPtr ptr = sqlite3_column_text(_stmt.Handle, col);
            int bytes = sqlite3_column_bytes(_stmt.Handle, col);
            if (ptr == IntPtr.Zero || bytes <= 0)
            {
                return string.Empty;
            }

            return Marshal.PtrToStringUTF8(ptr, bytes) ?? string.Empty;
        }

        public string? GetNullableString(int col) => IsNull(col) ? null : GetString(col);
    }
}
