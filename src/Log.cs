using System.IO;

namespace Gklets;

/// <summary>Diagnostic log, only written when started with --log FILE.</summary>
internal static class Log
{
    public static string? File;

    public static void Write(string line)
    {
        if (File == null) return;
        try { System.IO.File.AppendAllText(File, $"{DateTime.Now:HH:mm:ss.fff} {line}\r\n"); } catch (IOException) { }
    }
}
