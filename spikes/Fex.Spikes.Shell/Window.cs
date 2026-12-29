using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Fex.Spikes.Shell;

internal sealed class SpikeApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new SpikeWindow();
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Manual checks: drag files in and out, right-click items and the background, copy, cut and paste.</summary>
internal sealed class SpikeWindow : Window
{
    private readonly ListBox _files = new() { ItemTemplate = new FuncDataTemplate<string>((f, _) => new TextBlock { Text = Path.GetFileName(f) }) };
    private readonly TextBlock _log = new() { Margin = new Thickness(8), Text = "Drag files in or out. Right-click a file or the empty area." };
    private Point? _pressed;

    public SpikeWindow()
    {
        for (var i = 1; i <= 3; i++) File.WriteAllText(Path.Combine(Program.Root, $"sample {i}.txt"), $"sample {i}");
        Title = "fex shell spike";
        Width = 500;
        Height = 400;

        var bar = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8) };
        bar.Children.Add(Button("Copy", () => { if (Selected is { } f) Transfer.SetClipboard(f, Transfer.Copy); }));
        bar.Children.Add(Button("Cut", () => { if (Selected is { } f) Transfer.SetClipboard(f, Transfer.Move); }));
        bar.Children.Add(Button("Paste", () =>
        {
            var data = Transfer.GetClipboard();
            Import(Transfer.Files(data), (Transfer.PreferredEffect(data) & Transfer.Move) != 0);
        }));
        bar.Children.Add(Button("Open folder in Explorer", () => System.Diagnostics.Process.Start("explorer.exe", $"\"{Program.Root}\"")?.Dispose()));
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_log, Dock.Bottom);
        Content = new DockPanel { Children = { bar, _log, _files } };

        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        DragDrop.AddDropHandler(this, (_, e) => Import(e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray() ?? [], false));

        _files.AddHandler(PointerPressedEvent, (_, e) => _pressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? e.GetPosition(this) : null, RoutingStrategies.Tunnel);
        _files.AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Refresh();
        timer.Start();
        Refresh();
    }

    private string? Selected => _files.SelectedItem as string;
    private nint Handle => TryGetPlatformHandle()?.Handle ?? 0;

    private Button Button(string text, Action action)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => Try(text, () => { action(); return "done"; });
        return button;
    }

    private void Try(string name, Func<string> action)
    {
        try { _log.Text = $"{name}: {action()}"; }
        catch (Exception e) { _log.Text = $"{name} failed: {e.Message}"; }
        Refresh();
    }

    private void Refresh()
    {
        var files = Directory.GetFileSystemEntries(Program.Root);
        if (_files.ItemsSource is string[] old && old.SequenceEqual(files)) return;
        _files.ItemsSource = files;
    }

    private void Import(string[] files, bool move) => Try(move ? "Move in" : "Copy in", () =>
    {
        var foreign = files.Where(f => Path.GetDirectoryName(f) != Program.Root).ToArray();
        if (foreign.Length == 0) return "nothing to import";
        Native.RunSta(() => FileOperations.Perform(0x40, o =>
        {
            foreach (var f in foreign)
                if (move) o.MoveItem(Native.Item(f), Native.Item(Program.Root), null, null);
                else o.CopyItem(Native.Item(f), Native.Item(Program.Root), null, null);
        }));
        return string.Join(", ", foreign.Select(Path.GetFileName));
    });

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } start || Selected is not { } file) return;
        var distance = e.GetPosition(this) - start;
        if (Math.Abs(distance.X) + Math.Abs(distance.Y) < 6) return;
        _pressed = null;
        e.Pointer.Capture(null);
        Try("Drag out", () =>
        {
            var data = Transfer.ShellDataObject(file);
            try { return $"0x{Native.DoDragDrop(data, DropSource.Mouse(), Transfer.Copy | Transfer.Move, out var effect):X}, effect {effect}"; }
            finally { Marshal.Release(data); }
        });
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pressed = null;
        if (e.InitialPressMouseButton != MouseButton.Right) return;
        var item = (e.Source as StyledElement)?.DataContext as string;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        Try("Menu", () => Menus.Show(item is null ? Menus.ForBackground(Program.Root, Handle) : Menus.ForItem(item), Handle, Program.Root, shift));
    }
}
