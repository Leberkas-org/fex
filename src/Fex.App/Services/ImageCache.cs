using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Fex.Core.Folders;
using Fex.Core.Locations;
using Fex.Core.Shell;

namespace Fex.App.Services;

/// <summary>
/// Icons and thumbnails. Everything is loaded in the background and announced to those who asked. Belongs to the UI
/// thread.
/// </summary>
/// <param name="clock">Milliseconds that have passed. For tests.</param>
public sealed class ImageCache(IShellImages images, Action<Action> post, Func<long>? clock = null)
{
    /// <summary>How long to wait before an icon is tried again with the same item, in milliseconds.</summary>
    internal const long RetryDelay = 5000;

    private const int MaxIcons = 2000, MaxThumbnails = 600;

    // These carry their own icon; all other files share the one of their type.
    private static readonly HashSet<string> OwnIcon = [".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".scr", ".appref-ms", ".library-ms"];

    private static readonly HashSet<string> Pictures =
        [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff", ".heic", ".avif", ".mp4", ".mkv", ".mov", ".avi", ".wmv", ".webm", ".pdf"];

    private sealed class Pending
    {
        public readonly CancellationTokenSource Cancellation = new();
        public readonly HashSet<IImageConsumer> Waiting = [];
    }

    private readonly record struct Key(string Id, int Size, bool IsThumbnail);

    private readonly DeviceThreads _threads = new(threadsPerDevice: 3);
    private readonly Dictionary<Key, Bitmap?> _loaded = [];
    private readonly Queue<Key> _icons = new();
    private readonly Queue<Key> _thumbnails = new();
    private readonly Dictionary<Key, Pending> _pending = [];
    private readonly Dictionary<(Key Key, string Path), long> _failedIcons = [];
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);

    /// <summary>The best image available now. If a better one is on its way, the consumer is told when it arrives.</summary>
    /// <param name="size">In physical pixels.</param>
    public Bitmap? Get(FolderItem item, int size, bool thumbnail, IImageConsumer consumer)
    {
        if (thumbnail && HasThumbnail(item))
        {
            var picture = Get(new Key(item.Path + "|" + item.Modified.Ticks, size, true), item, consumer);
            if (picture is not null)
                return picture;
        }

        return Get(new Key(IconId(item), size, false), item, consumer);
    }

    /// <summary>Forgets requests of a consumer for images it no longer shows.</summary>
    public void Release(IImageConsumer consumer, IReadOnlySet<string> shownPaths)
    {
        foreach (var (key, pending) in _pending.ToList())
        {
            if (!key.IsThumbnail || shownPaths.Contains(key.Id[..key.Id.LastIndexOf('|')]))
                continue;
            pending.Waiting.Remove(consumer);
            if (pending.Waiting.Count > 0)
                continue;
            pending.Cancellation.Cancel();
            _pending.Remove(key);
        }
    }

    public static bool HasThumbnail(FolderItem item) => !item.IsFolder && Pictures.Contains(item.Extension);

    /// <summary>Items with the same identifier look the same.</summary>
    public static string IconId(FolderItem item)
    {
        if (item is DriveItem)
            return item.Path;
        if (item.IsFolder)
        {
            // Windows marks folders that have an icon of their own with one of these attributes.
            const FileAttributes customized = FileAttributes.ReadOnly | FileAttributes.System;
            return (item.Attributes & customized) != 0 || item.Modified == default ? item.Path : "\\";
        }

        return OwnIcon.Contains(item.Extension) ? item.Path : "*" + item.Extension;
    }

    private Bitmap? Get(Key key, FolderItem item, IImageConsumer consumer)
    {
        if (_loaded.TryGetValue(key, out var bitmap))
            return bitmap;

        if (!_pending.TryGetValue(key, out var pending))
        {
            if (_failedIcons.TryGetValue((key, item.Path), out var time) && _clock() - time < RetryDelay)
                return null;
            _pending[key] = pending = new Pending();
            Load(key, item.Path, pending);
        }

        pending.Waiting.Add(consumer);
        return null;
    }

    private void Load(Key key, string path, Pending pending)
    {
        // This PC and Quick access have shell identifiers instead of paths.
        if (!LocationParser.TryParse(path, out var location, out _))
            location = Location.ThisPc;
        _threads.Run(location, () =>
        {
            var image = key.IsThumbnail ? images.LoadThumbnail(path, key.Size) : images.LoadIcon(path, key.Size);
            return image is null ? null : ToBitmap(image);
        }, pending.Cancellation.Token).ContinueWith(task => post(() =>
        {
            if (task.IsCanceled || !_pending.Remove(key))
                return;
            var bitmap = task.IsCompletedSuccessfully ? task.Result : null;
            if (bitmap is null && !key.IsThumbnail)
                RememberFailure(key, path);
            else
                Store(key, bitmap);
            foreach (var consumer in pending.Waiting)
                consumer.OnImageLoaded();
        }), TaskScheduler.Default);
    }

    /// <summary>
    /// Many items share an icon, but only one of them was asked for it, and it may just have been deleted. So the next item is
    /// asked at once, and the same one later, but not with every frame.
    /// </summary>
    private void RememberFailure(Key key, string path)
    {
        if (_failedIcons.Count >= MaxIcons)
            _failedIcons.Clear();
        _failedIcons[(key, path)] = _clock();
    }

    private void Store(Key key, Bitmap? bitmap)
    {
        // Also remembers files without a thumbnail.
        _loaded[key] = bitmap;
        var (order, limit) = key.IsThumbnail ? (_thumbnails, MaxThumbnails) : (_icons, MaxIcons);
        order.Enqueue(key);

        // The bitmap may still be on its way to the screen, so freeing it is left to the garbage collector.
        if (order.Count > limit)
            _loaded.Remove(order.Dequeue());
    }

    public static Bitmap ToBitmap(PixelImage image)
    {
        var pixels = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(
                PixelFormat.Bgra8888, AlphaFormat.Premul, pixels.AddrOfPinnedObject(),
                new PixelSize(image.Width, image.Height), new Vector(96, 96), image.Width * 4);
        }
        finally
        {
            pixels.Free();
        }
    }
}

public interface IImageConsumer
{
    void OnImageLoaded();
}
