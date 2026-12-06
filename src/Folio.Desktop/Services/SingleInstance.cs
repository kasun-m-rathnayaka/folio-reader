using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Folio.Desktop.Services;

/// <summary>
/// One Folio per library. A second launch (for example "Open with" on a PDF) hands its files to the running window and exits,
/// so two processes never share one SQLite database, job worker or WebView2 profile. Libraries in different data roots
/// (isolated test profiles) get different names and can run side by side.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(Mutex mutex, string pipeName) { _mutex = mutex; _pipeName = pipeName; }

    /// <summary>Names derived from the user and the library folder, so users on one PC and separate libraries never collide.</summary>
    public static string NameFor(string libraryRoot)
    {
        var key = Environment.UserName + "|" + Path.GetFullPath(libraryRoot).TrimEnd('\\', '/').ToLowerInvariant();
        return "Folio-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24];
    }

    /// <summary>Returns the owner when this is the first Folio for the library, otherwise null.</summary>
    public static SingleInstance? TryAcquire(string name)
    {
        var mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var created);
        if (created) return new SingleInstance(mutex, name);
        mutex.Dispose();
        return null;
    }

    /// <summary>The JSON message sent to the running instance: the PDFs (or folders) to add; empty means just show the window.</summary>
    public static string Encode(IEnumerable<string> paths) => JsonSerializer.Serialize(new Message("open", paths.ToArray()));

    public static IReadOnlyList<string> Decode(string json)
    {
        try
        {
            var message = JsonSerializer.Deserialize<Message>(json);
            return message is { Kind: "open", Paths: not null }
                ? message.Paths.Where(path => !string.IsNullOrWhiteSpace(path) && path.Length < 32_000).Take(1000).ToArray()
                : [];
        }
        catch (JsonException) { return []; }
    }

    /// <summary>Sends the files to the running instance. False when it did not answer in time.</summary>
    public static async Task<bool> SendAsync(string name, IEnumerable<string> paths, TimeSpan timeout)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync((int)timeout.TotalMilliseconds).ConfigureAwait(false);
            await using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            await writer.WriteLineAsync(Encode(paths)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Starts listening; <paramref name="onMessage"/> runs on a pool thread for every launch that hands files over.</summary>
    public void Listen(Action<IReadOnlyList<string>> onMessage) => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var line = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
                if (line is { Length: < 2_000_000 }) onMessage(Decode(line));
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { await Task.Delay(200).ConfigureAwait(false); }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
        _stop.Dispose();
    }

    private sealed record Message(string Kind, string[]? Paths);
}
