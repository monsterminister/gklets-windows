using System.Diagnostics;
using System.Text;

namespace Gklets;

/// <summary>Runs a PowerShell command in the background, without a console window and with a timeout.</summary>
internal static class CommandRunner
{
    public static async Task<string> RunAsync(string command, TimeSpan timeout)
    {
        var script = "$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" + command;
        var info = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-OutputFormat", "Text",
                     "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
            info.ArgumentList.Add(arg);

        Process? process = null;
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            process = Process.Start(info)!;
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(cancel.Token);
            var error = process.StandardError.ReadToEndAsync(cancel.Token);
            var text = (await output).TrimEnd();
            var errorText = (await error).TrimEnd();
            await process.WaitForExitAsync(cancel.Token);
            return text.Length > 0 ? text : errorText;
        }
        catch (OperationCanceledException)
        {
            try { process?.Kill(entireProcessTree: true); } catch { /* already gone */ }
            return $"(timeout after {timeout.TotalSeconds:0} s)";
        }
        catch (Exception e)
        {
            return e.Message;
        }
        finally
        {
            process?.Dispose();
        }
    }
}
