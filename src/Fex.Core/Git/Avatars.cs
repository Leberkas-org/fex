using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Fex.Core.Git;

/// <summary>Profile pictures of commit authors.</summary>
public interface IAvatars
{
    /// <summary>The encoded picture, or null if there is none or it cannot be loaded now.</summary>
    Task<byte[]?> Get(string email, CancellationToken cancellation);

    /// <summary>Stops all requests and forgets all pictures, also those on the disk.</summary>
    void Clear();
}

/// <summary>
/// Loads pictures from Gravatar. Only the hash of an address and the picture's size are sent, always to the same server.
/// Whoever calls this makes sure that the user has agreed.
/// </summary>
/// <param name="folder">For the pictures. Holds nothing else.</param>
/// <param name="send">Talks to the server.</param>
public sealed class Avatars(string folder, HttpMessageHandler send, TimeProvider time) : IAvatars
{
    public const int Size = 64;
    private const int MaxBytes = 256 * 1024;
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    private readonly HttpClient _client = new(send) { Timeout = TimeSpan.FromSeconds(10) };
    private readonly SemaphoreSlim _slots = new(4);
    private readonly ConcurrentDictionary<string, Task<byte[]?>> _loading = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failed = new();
    private CancellationTokenSource _clear = new();
    private long _pausedUntil;

    /// <summary>Follows no redirects, so that the address of a picture cannot lead anywhere else.</summary>
    public static HttpMessageHandler Web() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, Credentials = null };

    /// <summary>As Gravatar documents it.</summary>
    public static string Hash(string email) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));

    public async Task<byte[]?> Get(string email, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(email))
            return null;

        // The same author appears many times at once and is asked for only once. Those who no longer wait do not stop it.
        var hash = Hash(email);
        var clear = Volatile.Read(ref _clear).Token;
        var task = _loading.GetOrAdd(hash, h => Task.Run(() => Load(h, clear), CancellationToken.None));
        try
        {
            return await task.WaitAsync(cancellation);
        }
        finally
        {
            if (task.IsCompleted)
                _loading.TryRemove(new KeyValuePair<string, Task<byte[]?>>(hash, task));
        }
    }

    private async Task<byte[]?> Load(string hash, CancellationToken clear)
    {
        try
        {
            var file = new FileInfo(Path.Combine(folder, hash));
            if (file.Exists && time.GetUtcNow() - file.LastWriteTimeUtc < KeepFor)
                return file.Length == 0 ? null : await File.ReadAllBytesAsync(file.FullName, clear);
            if (IsWaiting(hash))
                return null;

            await _slots.WaitAsync(clear);
            try
            {
                return IsWaiting(hash) ? null : await Request(hash, clear);
            }
            finally
            {
                _slots.Release();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or HttpRequestException)
        {
            _failed[hash] = time.GetUtcNow() + RetryAfter;
            return null;
        }
    }

    private bool IsWaiting(string hash) =>
        time.GetUtcNow().UtcTicks < Interlocked.Read(ref _pausedUntil)
        || _failed.TryGetValue(hash, out var until) && time.GetUtcNow() < until;

    private async Task<byte[]?> Request(string hash, CancellationToken clear)
    {
        using var response = await _client.GetAsync(
            $"https://gravatar.com/avatar/{hash}?s={Size}&d=404&r=g", HttpCompletionOption.ResponseHeadersRead, clear);
        byte[]? picture = null;
        if (response.StatusCode == HttpStatusCode.OK)
        {
            picture = await Read(response, clear);
        }
        else if (response.StatusCode != HttpStatusCode.NotFound)
        {
            _failed[hash] = time.GetUtcNow() + RetryAfter;
            if (response.Headers.RetryAfter is { } wait)
            {
                var until = wait.Date ?? time.GetUtcNow() + (wait.Delta ?? RetryAfter);
                Interlocked.Exchange(ref _pausedUntil, until.UtcTicks);
            }

            return null;
        }

        // Turning pictures off deletes them, and none may appear after that.
        lock (_slots)
        {
            clear.ThrowIfCancellationRequested();
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, hash);
            File.WriteAllBytes(path, picture ?? []);
            File.SetLastWriteTimeUtc(path, time.GetUtcNow().UtcDateTime);
        }

        return picture;
    }

    /// <summary>Null if the answer is too large or not a picture.</summary>
    private static async Task<byte[]?> Read(HttpResponseMessage response, CancellationToken cancellation)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        var buffer = new byte[MaxBytes + 1];
        var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellation);
        return count <= MaxBytes && IsPicture(buffer.AsSpan(0, count)) ? buffer[..count] : null;
    }

    private static bool IsPicture(ReadOnlySpan<byte> data) =>
        data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47])
        || data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || data.StartsWith("GIF8"u8)
        || data.Length > 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8);

    public void Clear()
    {
        lock (_slots)
        {
            var before = Interlocked.Exchange(ref _clear, new CancellationTokenSource());
            before.Cancel();
            _loading.Clear();
            _failed.Clear();
            try
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Another window reads one at this moment. It is replaced after seven days at the latest.
            }
        }
    }
}
