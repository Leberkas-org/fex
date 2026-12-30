using Fex.App.Services;
using Fex.Core.Folders;
using Fex.Core.Shell;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

namespace Fex.App.Tests;

public sealed class ImageCacheTests
{
    private static FolderItem Item(string name, FileAttributes attributes = FileAttributes.Normal) =>
        new(name, @"C:\x\" + name, attributes, 1, new DateTime(2026, 1, 1));

    [Fact]
    public void Files_of_a_type_share_an_icon_unless_they_carry_their_own()
    {
        Assert.Equal(ImageCache.IconId(Item("a.txt")), ImageCache.IconId(Item("b.TXT")));
        Assert.NotEqual(ImageCache.IconId(Item("a.txt")), ImageCache.IconId(Item("a.md")));
        foreach (var extension in new[] { ".exe", ".lnk", ".ico" })
            Assert.NotEqual(ImageCache.IconId(Item("a" + extension)), ImageCache.IconId(Item("b" + extension)));
    }

    [Fact]
    public void Folders_share_an_icon_unless_they_are_customized()
    {
        const FileAttributes folder = FileAttributes.Directory;

        Assert.Equal(ImageCache.IconId(Item("a", folder)), ImageCache.IconId(Item("b", folder)));
        Assert.NotEqual(ImageCache.IconId(Item("a", folder)), ImageCache.IconId(Item("b", folder | FileAttributes.ReadOnly)));
        Assert.NotEqual(ImageCache.IconId(Item("a", folder)), ImageCache.IconId(Item("a")));
    }

    private sealed class Images : IShellImages
    {
        public int Icons, Thumbnails;
        public bool Fail;

        /// <summary>For this item only.</summary>
        public string? Gone;

        public PixelImage? LoadIcon(string path, int size)
        {
            Interlocked.Increment(ref Icons);
            return Fail || path == Gone ? null : new PixelImage(size, size, new byte[size * size * 4]);
        }

        public PixelImage? LoadThumbnail(string path, int size)
        {
            Interlocked.Increment(ref Thumbnails);
            return Fail ? null : new PixelImage(size * 2, size, new byte[size * size * 8]);
        }
    }

    private sealed class Consumer : IImageConsumer
    {
        public int Told;

        public void OnImageLoaded() => Told++;
    }

    [AvaloniaFact]
    public async Task Images_arrive_later_and_are_loaded_once()
    {
        var images = new Images();
        var cache = new ImageCache(images, a => Dispatcher.UIThread.Post(a));
        var (first, second) = (new Consumer(), new Consumer());

        // Nothing yet: the list draws a placeholder and is told when to draw again.
        Assert.Null(cache.Get(Item("a.txt"), 16, false, first));
        Assert.Null(cache.Get(Item("b.txt"), 16, false, second));
        await TestShell.WaitFor(() => first.Told == 1 && second.Told == 1);

        Assert.NotNull(cache.Get(Item("c.txt"), 16, false, first));
        Assert.Equal(1, images.Icons);
        Assert.Null(cache.Get(Item("a.txt"), 32, false, first));
        await TestShell.WaitFor(() => first.Told == 2);
        Assert.Equal(2, images.Icons);
    }

    [AvaloniaFact]
    public async Task Thumbnails_replace_icons_and_are_renewed_with_the_file()
    {
        var images = new Images();
        var cache = new ImageCache(images, a => Dispatcher.UIThread.Post(a));
        var consumer = new Consumer();
        var item = Item("a.jpg");

        cache.Get(item, 48, true, consumer);
        await TestShell.WaitFor(() => consumer.Told == 2);
        Assert.Equal(96, cache.Get(item, 48, true, consumer)!.PixelSize.Width);

        // The icon stays until the thumbnail of the changed file has arrived.
        var changed = item with { Modified = item.Modified.AddSeconds(1) };
        Assert.Equal(48, cache.Get(changed, 48, true, consumer)!.PixelSize.Width);
        await TestShell.WaitFor(() => consumer.Told == 3);
        Assert.Equal((1, 2), (images.Icons, images.Thumbnails));
    }

    [AvaloniaFact]
    public async Task Missing_images_are_not_tried_again_at_once()
    {
        var images = new Images { Fail = true };
        var cache = new ImageCache(images, a => Dispatcher.UIThread.Post(a));
        var consumer = new Consumer();

        cache.Get(Item("a.exe"), 16, false, consumer);
        await TestShell.WaitFor(() => consumer.Told == 1);

        Assert.Null(cache.Get(Item("a.exe"), 16, false, consumer));
        Assert.Equal(1, images.Icons);
    }

    [AvaloniaFact]
    public async Task One_folder_without_an_icon_does_not_take_it_from_all_others()
    {
        const FileAttributes folder = FileAttributes.Directory;
        var images = new Images { Gone = Item("deleted").Path };
        var cache = new ImageCache(images, a => Dispatcher.UIThread.Post(a));
        var consumer = new Consumer();
        cache.Get(Item("deleted", folder), 16, false, consumer);
        await TestShell.WaitFor(() => consumer.Told == 1);

        // The list draws again.
        Assert.Null(cache.Get(Item("deleted", folder), 16, false, consumer));
        Assert.Null(cache.Get(Item("b", folder), 16, false, consumer));
        await TestShell.WaitFor(() => consumer.Told == 2);

        Assert.NotNull(cache.Get(Item("deleted", folder), 16, false, consumer));
        Assert.NotNull(cache.Get(Item("b", folder), 16, false, consumer));
        Assert.Equal(2, images.Icons);
    }

    [AvaloniaFact]
    public async Task Missing_icon_is_tried_again_later()
    {
        long now = 0;
        var images = new Images { Fail = true };
        var cache = new ImageCache(images, a => Dispatcher.UIThread.Post(a), () => now);
        var consumer = new Consumer();
        cache.Get(Item("a.exe"), 16, false, consumer);
        await TestShell.WaitFor(() => consumer.Told == 1);

        images.Fail = false;
        now = ImageCache.RetryDelay - 1;
        cache.Get(Item("a.exe"), 16, false, consumer);
        Assert.Equal(1, images.Icons);
        now++;
        cache.Get(Item("a.exe"), 16, false, consumer);
        await TestShell.WaitFor(() => consumer.Told == 2);
        Assert.NotNull(cache.Get(Item("a.exe"), 16, false, consumer));
    }

    [Fact]
    public void Only_pictures_have_thumbnails()
    {
        Assert.True(ImageCache.HasThumbnail(Item("a.JPG")));
        Assert.False(ImageCache.HasThumbnail(Item("a.txt")));
        Assert.False(ImageCache.HasThumbnail(Item("a.jpg", FileAttributes.Directory)));
    }
}
