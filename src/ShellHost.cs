using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace Gklets;

/// <summary>
/// Runs commands in one long-lived, invisible PowerShell process (see ShellHost.ps1). Starting
/// PowerShell takes about a second, so doing that for every refresh would be slow and wasteful.
/// </summary>
internal sealed class ShellHost(string shell) : IDisposable
{
    private sealed class Connection(Process process, NamedPipeServerStream pipe, StreamWriter writer)
    {
        public readonly Process Process = process;
        public readonly NamedPipeServerStream Pipe = pipe;
        public readonly StreamWriter Writer = writer;
        public readonly ConcurrentDictionary<int, TaskCompletionSource<string?>> Pending = new();
        public volatile bool Closed;
    }

    private sealed class ConnectionLostException() : Exception("PowerShell stopped unexpectedly.");

    private readonly SemaphoreSlim _gate = new(1, 1); // guards starting and writing
    private Connection? _connection;
    private int _lastId;
    private volatile bool _disposed;

    public string Shell => shell;

    /// <summary>The output of a command, or a short message if it fails. Does not throw.</summary>
    public async Task<string> RunAsync(string command, TimeSpan timeout)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await RunOnceAsync(command, timeout); }
            catch (ConnectionLostException) when (attempt == 0 && !_disposed) { } // once more with a new process
            catch (Exception e) { return $"⚠ {e.Message}"; }
        }
    }

    private async Task<string> RunOnceAsync(string command, TimeSpan timeout)
    {
        var id = Interlocked.Increment(ref _lastId);
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Connection connection;

        await _gate.WaitAsync();
        try
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ShellHost));
            if (_connection is not { Closed: false }) _connection = await StartAsync();
            connection = _connection;
            connection.Pending[id] = answer;
            var text = Convert.ToBase64String(Encoding.UTF8.GetBytes(command));
            await connection.Writer.WriteLineAsync($"{id}\t{(int)timeout.TotalMilliseconds}\t{text}");
        }
        catch (IOException) { if (_connection != null) Close(_connection); throw new ConnectionLostException(); }
        finally { _gate.Release(); }
        if (connection.Closed) answer.TrySetException(new ConnectionLostException()); // closed while we were sending

        // PowerShell watches the timeout itself; this only catches a completely stuck process.
        string? output;
        try { output = await answer.Task.WaitAsync(timeout + TimeSpan.FromSeconds(60)); }
        catch (TimeoutException) { Close(connection); output = null; }
        finally { connection.Pending.TryRemove(id, out _); }
        return output ?? $"⏱ timeout after {timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";
    }

    private async Task<Connection> StartAsync()
    {
        var name = $"Gklets-{Guid.NewGuid():N}";
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Process? process = null;
        try
        {
            using var source = new StreamReader(typeof(ShellHost).Assembly.GetManifestResourceStream("ShellHost.ps1")!);
            var script = $"$PipeName = '{name}'\n" + await source.ReadToEndAsync();
            var info = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(shell))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true, // closed below, so that no command can wait for input
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                         "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
                info.ArgumentList.Add(argument);
            process = Process.Start(info)!;
            process.StandardInput.Close();

            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { await pipe.WaitForConnectionAsync(patience.Token); }
            catch (OperationCanceledException) { throw new InvalidOperationException($"{shell} does not respond."); }

            var utf8 = new UTF8Encoding(false);
            var connection = new Connection(process, pipe, new StreamWriter(pipe, utf8) { AutoFlush = true });
            _ = Task.Run(() => ReadAsync(connection, new StreamReader(pipe, utf8)));
            Log.Write($"shell: started {shell}, process {process.Id}");
            return connection;
        }
        catch
        {
            Kill(process);
            await pipe.DisposeAsync();
            throw;
        }
    }

    private void OnAnswer(Connection connection, string[] part)
    {
        if (part[1] == "recycle") { Log.Write("shell: a command cannot be stopped, restarting"); Close(connection); return; }
        if (!connection.Pending.TryRemove(int.Parse(part[0]), out var answer)) return;
        answer.TrySetResult(part[1] == "timeout" ? null : Encoding.UTF8.GetString(Convert.FromBase64String(part[2])));
    }

    private async Task ReadAsync(Connection connection, StreamReader reader)
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
                if (line.Split('\t') is { Length: 3 } part) OnAnswer(connection, part);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        Close(connection);
    }

    private static void Close(Connection connection)
    {
        lock (connection)
        {
            if (connection.Closed) return;
            connection.Closed = true;
        }
        Kill(connection.Process);
        try { connection.Pipe.Dispose(); } catch (IOException) { }
        foreach (var id in connection.Pending.Keys)
            if (connection.Pending.TryRemove(id, out var answer)) answer.TrySetException(new ConnectionLostException());
        Log.Write("shell: closed");
    }

    private static void Kill(Process? process)
    {
        try { process?.Kill(entireProcessTree: true); } catch { /* already gone */ }
        process?.Dispose();
    }

    public void Dispose()
    {
        _disposed = true;
        if (_connection != null) Close(_connection);
    }
}
