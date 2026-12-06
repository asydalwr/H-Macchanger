using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public static class HistoryExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string ExportToJson(IEnumerable<MacHistoryEntry> entries) =>
        JsonSerializer.Serialize(entries, JsonOptions);

    public static string ExportToCsv(IEnumerable<MacHistoryEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Id,TimestampUtc,AdapterName,AdapterGuid,AdapterDescription,OperationType,PreviousMac,RequestedMac,VerifiedMac,ExecutionMethod,ResultStatus,NetworkStateAfter,ErrorDetails");

        foreach (MacHistoryEntry e in entries)
        {
            sb.Append(e.Id.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(EscapeCsv(e.TimestampUtc.ToString("O", CultureInfo.InvariantCulture))).Append(',')
              .Append(EscapeCsv(e.AdapterName)).Append(',')
              .Append(EscapeCsv(e.AdapterGuid)).Append(',')
              .Append(EscapeCsv(e.AdapterDescription)).Append(',')
              .Append(EscapeCsv(e.OperationType.ToString())).Append(',')
              .Append(EscapeCsv(e.PreviousMac)).Append(',')
              .Append(EscapeCsv(e.RequestedMac)).Append(',')
              .Append(EscapeCsv(e.VerifiedMac)).Append(',')
              .Append(EscapeCsv(e.ExecutionMethod)).Append(',')
              .Append(EscapeCsv(e.ResultStatus.ToString())).Append(',')
              .Append(EscapeCsv(e.NetworkStateAfter)).Append(',')
              .Append(EscapeCsv(e.ErrorDetails))
              .AppendLine();
        }

        return sb.ToString();
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        string escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}
