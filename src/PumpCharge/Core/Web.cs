using System.IO;
using System.Net;
using System.Net.Http;

namespace PumpCharge.Core;

public static class Web
{
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    public static HttpClient Client { get; } =
        new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });

    public static async Task DownloadAsync(
        string url, string target, IProgress<int>? percent = null, CancellationToken cancel = default)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stall.CancelAfter(StallLimit);
        try
        {
            using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(stall.Token);
            await using var file = File.Create(target);
            await CopyAsync(source, file, response.Content.Headers.ContentLength, percent, stall);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new TimeoutException("The download stopped responding. Try again.");
        }
    }

    private static async Task CopyAsync(
        Stream source, Stream target, long? length, IProgress<int>? percent, CancellationTokenSource stall)
    {
        var buffer = new byte[1 << 17];
        var copied = 0L;
        var reported = -1;
        int read;
        while ((read = await source.ReadAsync(buffer, stall.Token)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), stall.Token);
            stall.CancelAfter(StallLimit);
            copied += read;
            if (length is not > 0) continue;
            var current = (int)(copied * 100 / length.Value);
            if (current == reported) continue;
            reported = current;
            percent?.Report(current);
        }
    }
}
