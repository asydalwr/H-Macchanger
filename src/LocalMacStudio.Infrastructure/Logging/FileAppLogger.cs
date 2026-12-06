using System.Globalization;
using System.Text;
using LocalMacStudio.Core.Interfaces;

namespace LocalMacStudio.Infrastructure.Logging;

public sealed class FileAppLogger : IAppLogger
{
    private readonly object _sync = new();

    public FileAppLogger(string? logDirectory = null)
    {
        LogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "H-Macchanger",
                "logs")
            : logDirectory;

        Directory.CreateDirectory(LogDirectory);
    }

    public string LogDirectory { get; }

    public void Info(string message) => WriteEntry("INFO", message, null);

    public void Warn(string message) => WriteEntry("WARN", message, null);

    public void Error(string message, Exception? exception = null) => WriteEntry("ERROR", message, exception);

    private void WriteEntry(string level, string message, Exception? exception)
    {
        string timestamp = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        string fileName = $"localmac-{DateTime.UtcNow:yyyyMMdd}.log";
        string path = Path.Combine(LogDirectory, fileName);

        var sb = new StringBuilder();
        sb.Append('[').Append(timestamp).Append("] [").Append(level).Append("] ").AppendLine(message);
        if (exception is not null)
        {
            sb.AppendLine(exception.ToString());
        }

        lock (_sync)
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
        }
    }
}
