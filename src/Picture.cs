using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gklets;

/// <summary>A picture from a file or web address, ready to draw.</summary>
internal sealed record Picture(BitmapSource Image, string Hash)
{
    private const int MaxBytes = 50_000_000;
    private const int MaxPixels = 2560; // longer side; bigger pictures would only cost memory

    private static readonly HttpClient Web = new() { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxBytes };

    /// <summary>Throws if the picture cannot be loaded; Reason makes a readable message of that.</summary>
    public static async Task<Picture> LoadAsync(string source, TimeSpan timeout)
    {
        using var patience = new CancellationTokenSource(timeout);
        var load = Task.Run(async () =>
        {
            var bytes = source.Contains("://") ? await Download(source, patience.Token) : await Read(source, patience.Token);
            return new Picture(Decode(bytes), Convert.ToHexString(SHA256.HashData(bytes)));
        });
        return await load.WaitAsync(timeout); // a file on a dead network drive does not react to the token
    }

    public static string Reason(Exception e) => e switch
    {
        OperationCanceledException or TimeoutException => "The picture could not be loaded in time.",
        HttpRequestException { StatusCode: { } status } => $"The picture could not be loaded: the server answered {(int)status}.",
        NotSupportedException or FileFormatException => "This is not a picture Windows can read.",
        _ => $"The picture could not be loaded: {e.Message}",
    };

    private static async Task<byte[]> Download(string address, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.UserAgent.ParseAdd("Gklets");
        request.Headers.CacheControl = new() { NoCache = true }; // webcams, satellites: always a fresh one
        using var response = await Web.SendAsync(request, stop);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(stop);
    }

    private static async Task<byte[]> Read(string path, CancellationToken stop)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        if (path.StartsWith('~')) path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
        if (new FileInfo(path).Length > MaxBytes) throw new IOException("The file is too large.");
        return await File.ReadAllBytesAsync(path, stop);
    }

    private static BitmapSource Decode(byte[] bytes)
    {
        var info = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = new MemoryStream(bytes);
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (Math.Max(info.PixelWidth, info.PixelHeight) > MaxPixels)
        {
            if (info.PixelWidth >= info.PixelHeight) image.DecodePixelWidth = MaxPixels; else image.DecodePixelHeight = MaxPixels;
        }
        image.EndInit();

        // phones store photos lying on their side, with a note how to turn them
        var angle = Orientation(info) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        BitmapSource result = angle == 0 ? image : new TransformedBitmap(image, new RotateTransform(angle));
        result.Freeze(); // may now be used by other threads
        return result;
    }

    private static int Orientation(BitmapFrame frame)
    {
        try { return frame.Metadata is BitmapMetadata m && m.GetQuery("/app1/ifd/{ushort=274}") is ushort o ? o : 1; }
        catch (Exception e) when (e is NotSupportedException or ArgumentException or InvalidOperationException or IOException) { return 1; }
    }
}
