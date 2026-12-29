using System.Security.Cryptography;

namespace RemedyOs.Management;

/// <param name="Hosts">Where the file may come from, also after the server passed the request on. "*.example.com" stands for everything below example.com.</param>
/// <param name="Hash">What the file has to be, as SHA-256 or SHA-1. Null only for files whose signature is checked afterwards.</param>
public sealed record DownloadSource(Uri Address, long Bytes, IReadOnlyList<string> Hosts, string? Hash = null)
{
    public bool Allows(Uri? address) => address is { Scheme: "https", IsDefaultPort: true } && Hosts.Any(h => h.StartsWith("*.", StringComparison.Ordinal)
        ? address.Host.EndsWith(h[1..], StringComparison.OrdinalIgnoreCase) : address.Host.Equals(h, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Loads one file from a known place. Until it is complete and checked it has another name, so nobody can take a part for the whole.</summary>
public static class Download
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    public static HttpClient NewClient(HttpMessageHandler? handler = null)
    {
        // The time limit is for silence and not for the whole file, see below
        var client = new HttpClient(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Core.ProductInfo.Name);   // the name of the program, and nothing about the user
        return client;
    }

    /// <summary>A short answer in text form. Null when there is nothing under this address.</summary>
    public static Task<string?> TextAsync(HttpClient client, Uri address, int maxBytes, string? accept = null, CancellationToken cancel = default) => ReadAsync(client, address, maxBytes, accept, c => c.ReadAsStringAsync(cancel), cancel);
    public static Task<byte[]?> BytesAsync(HttpClient client, Uri address, int maxBytes, CancellationToken cancel = default) => ReadAsync(client, address, maxBytes, null, c => c.ReadAsByteArrayAsync(cancel), cancel);

    private static async Task<T?> ReadAsync<T>(HttpClient client, Uri address, int maxBytes, string? accept, Func<HttpContent, Task<T>> read, CancellationToken cancel) where T : class
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (accept is not null) request.Headers.Accept.ParseAdd(accept);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(maxBytes, limit.Token);
        return await read(response.Content);
    }

    /// <summary>For makers that do not say exactly how large their file is. 0 when the server does not say it either.</summary>
    public static async Task<long> SizeAsync(HttpClient client, Uri address, CancellationToken cancel = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.SendAsync(new(HttpMethod.Head, address), HttpCompletionOption.ResponseHeadersRead, limit.Token);
        return response.EnsureSuccessStatusCode().Content.Headers.ContentLength ?? 0;
    }

    /// <param name="progress">From 0 to 1.</param>
    /// <returns>The SHA-256 of what the server sent. Whoever uses the file later compares with it, and so notices when it was exchanged on the disk.</returns>
    /// <exception cref="InvalidDataException">The file is not what was announced. Nothing is left of it.</exception>
    public static async Task<string> ToFileAsync(HttpClient client, DownloadSource source, string file, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        if (!source.Allows(source.Address)) throw new InvalidDataException($"{source.Address.Host} is not a known place for this file.");
        if (source.Bytes <= 0) throw new InvalidDataException("The size of the file is not known.");
        if (File.Exists(file) && source.Hash is not null && new FileInfo(file).Length == source.Bytes && await KnownAsync(file, source.Hash, cancel) is { } known) { progress?.Report(1); return known; }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(file))!).AvailableFreeSpace is var free && free < source.Bytes + (200L << 20)) throw new IOException($"There is not enough space: {source.Bytes >> 20} MB are needed, and {free >> 20} MB are free.");
        var part = file + ".part";
        try
        {
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            silence.CancelAfter(Patience);
            using var response = await client.GetAsync(source.Address, HttpCompletionOption.ResponseHeadersRead, silence.Token);
            response.EnsureSuccessStatusCode();
            if (!source.Allows(response.RequestMessage?.RequestUri)) throw new InvalidDataException($"The download was passed on to {response.RequestMessage?.RequestUri?.Host}, which is not a known place for this file.");
            if (response.Content.Headers.ContentLength is { } length && length != source.Bytes) throw new InvalidDataException("The file has another size than announced.");
            using var hash = source.Hash is null ? null : IncrementalHash.CreateHash(AlgorithmOf(source.Hash));
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var from = await response.Content.ReadAsStreamAsync(silence.Token))
            await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 18];
                long done = 0;
                for (int read; (read = await from.ReadAsync(buffer, silence.Token)) > 0;)
                {
                    silence.CancelAfter(Patience);
                    if ((done += read) > source.Bytes) throw new InvalidDataException("The file is larger than announced.");
                    hash?.AppendData(buffer, 0, read);
                    sha256.AppendData(buffer, 0, read);
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel);
                    progress?.Report((double)done / source.Bytes);
                }
                if (done != source.Bytes) throw new InvalidDataException("The download ended too early.");
            }
            if (hash is not null && !Convert.ToHexString(hash.GetHashAndReset()).Equals(source.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The file is not the one that was announced: its checksum is different. It was deleted.");
            File.Move(part, file, overwrite: true);
            return Convert.ToHexString(sha256.GetHashAndReset());
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new HttpRequestException("The server did not answer for a minute."); }
        finally { File.Delete(part); }
    }

    /// <summary>The SHA-256 of a file that is there already, or null when it is another one.</summary>
    private static async Task<string?> KnownAsync(string file, string hash, CancellationToken cancel)
    {
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);   // the same bytes both times
        if (!Convert.ToHexString(await CryptographicOperations.HashDataAsync(AlgorithmOf(hash), stream, cancel)).Equals(hash, StringComparison.OrdinalIgnoreCase)) return null;
        stream.Position = 0;
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancel));
    }

    private static HashAlgorithmName AlgorithmOf(string hash) => hash.Length switch { 64 => HashAlgorithmName.SHA256, 40 => HashAlgorithmName.SHA1, _ => throw new InvalidDataException("Not a known kind of checksum.") };
}
