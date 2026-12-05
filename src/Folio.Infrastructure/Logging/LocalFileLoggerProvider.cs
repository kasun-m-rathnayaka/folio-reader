using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Logging;

/// <summary>
/// Writes Information and above to <c>logs\folio.jsonl</c> (rotated at 2 MB, three old files kept). Callers only queue
/// the record; a background task appends batches to the file, so logging never blocks the UI thread on disk I/O.
/// </summary>
public sealed class LocalFileLoggerProvider : ILoggerProvider
{
    private const long MaxBytes = 2_000_000;
    private readonly string _directory;
    private readonly Channel<string> _lines = Channel.CreateBounded<string>(new BoundedChannelOptions(10_000)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.DropOldest,
    });
    private readonly Task _writer;

    public LocalFileLoggerProvider(string directory)
    {
        _directory = directory;
        _writer = Task.Run(WriteLoopAsync);
    }

    public ILogger CreateLogger(string categoryName) => new LocalLogger(this, categoryName);

    /// <summary>Stops accepting records and waits (briefly) for the queued ones to reach the file.</summary>
    public void Dispose()
    {
        _lines.Writer.TryComplete();
        try { _writer.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
    }

    private void Enqueue(string category, LogLevel level, string message, Exception? exception)
    {
        var record = new
        {
            AtUtc = DateTimeOffset.UtcNow, Level = level.ToString(), Category = category, Message = message,
            ExceptionType = exception?.GetType().Name, ExceptionDetail = exception?.GetBaseException().Message,
        };
        _lines.Writer.TryWrite(JsonSerializer.Serialize(record));
    }

    private async Task WriteLoopAsync()
    {
        var batch = new List<string>();
        while (await _lines.Reader.WaitToReadAsync())
        {
            batch.Clear();
            while (batch.Count < 500 && _lines.Reader.TryRead(out var line)) batch.Add(line);
            try
            {
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, "folio.jsonl");
                Rotate(path);
                await File.AppendAllLinesAsync(path, batch);
            }
            catch (IOException) { /* Diagnostics must not crash the reader. */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Rotate(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length <= MaxBytes) return;
        for (var index = 2; index >= 1; index--)
        {
            var previous = path + "." + index;
            if (File.Exists(previous)) File.Move(previous, path + "." + (index + 1), true);
        }
        File.Move(path, path + ".1", true);
    }

    private sealed class LocalLogger(LocalFileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level >= LogLevel.Information;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (IsEnabled(level)) provider.Enqueue(category, level, formatter(state, exception), exception); }
    }
}
