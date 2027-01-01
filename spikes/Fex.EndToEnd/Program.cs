using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using Fex.Core.Files;
using Fex.Windows.Files;
using Fex.EndToEnd;

// Operates the published app as a user would and checks what Windows and other programs see of it.
// Runs only on the invisible desktop: python scripts/run-hidden.py 60 <this program> <fex.exe> <empty work folder> <check>
// The check "clipboard" also needs --own-clipboard. Avalonia cannot open windows there, so it uses the clipboard code directly.
if (Win.DesktopName() != "fex-hidden")
{
    Console.WriteLine("Start this with scripts/run-hidden.py.");
    return 2;
}

var checks = new Checks(args[0], Path.GetFullPath(args[1]), "end-to-end-" + args[2]);

// The app must not be left running if a check hangs.
using var limit = new Timer(_ =>
{
    Console.WriteLine("FAILED takes too long");
    checks.Stop();
    Environment.Exit(1);
}, null, TimeSpan.FromSeconds(60), Timeout.InfiniteTimeSpan);
try
{
    switch (args[2])
    {
        case "window": checks.Window(); break;
        case "clipboard": checks.Clipboard(); break;
        case "dialogs": checks.Dialogs(); break;
        case "closing": checks.Closing(); break;
        case "menu": checks.Menu(); break;
        case "menu-speed": checks.MenuSpeed(); break;
        case "create": checks.Create(); break;
        case "session": checks.Session(); break;
        case "session-speed": checks.SessionSpeed(); break;
        case "running": checks.Running(); break;
        case "network": checks.Network(); break;
        case "speed": checks.Speed(args[3]); break;
        case "preview-speed": checks.PreviewSpeed(); break;
        case "preview-keys": checks.PreviewKeys(); break;
        case "old-settings": checks.OldSettings(); break;
        case "git": checks.Repository(); break;
        case "status-bar": checks.StatusBar(); break;
        case "git-speed": checks.RepositorySpeed(args[3]); break;
        case "jump-list": checks.JumpList(); break;
        case "claude": checks.Claude(); break;
        case "solution": checks.Solution(); break;
        case "solution-speed": checks.SolutionSpeed(args[3]); break;
        default: throw new ArgumentException(args[2]);
    }
}
catch (Exception e)
{
    checks.That("runs to the end: " + e, false);
}
finally
{
    checks.Stop();
}

return checks.Failed ? 1 : 0;

internal sealed class Checks(string exe, string root, string profile)
{
    private const int Enter = 0x0D, Escape = 0x1B, Down = 0x28, PageDown = 0x22, End = 0x23, Home = 0x24, Up = 0x26, Delete = 0x2E, F10 = 0x79;
    private Process? _app;

    public bool Failed { get; private set; }

    public void That(string what, bool passed)
    {
        Failed |= !passed;
        Console.WriteLine($"{(passed ? "ok    " : "FAILED")} {what}");
    }

    private static T? Wait<T>(Func<T?> get, double seconds = 10)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var value = get();
            if (value is not null and not false || watch.Elapsed.TotalSeconds > seconds)
                return value;
            Thread.Sleep(5);
        }
    }

    private Process Launch(string? folder = null)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        start.Environment["FEX_PROFILE"] = profile;
        start.Environment["GIT_CONFIG_GLOBAL"] = GitSettings;
        if (folder is not null)
            start.ArgumentList.Add(folder);
        return Process.Start(start)!;
    }

    private List<Win.Window> OwnWindows() => [.. Win.Windows().Where(w => w.Process == _app!.Id)];

    private nint Start(string folder)
    {
        _app = Launch(folder);
        var title = Path.GetFileName(folder) + " - fex";
        var window = Wait(() => OwnWindows().FirstOrDefault(w => w.Title == title))
            ?? throw new InvalidOperationException(
                $"The window did not appear. Exited: {_app.HasExited}. There are: {string.Join("; ", Win.Windows())}");
        Wait(() => ListOf(window.Handle) is not null);
        return window.Handle;
    }

    public void Stop()
    {
        if (_app is { HasExited: false })
        {
            _app.Kill();
            _app.WaitForExit();
        }

        // The app goes on after unexpected errors, so a check might not notice them.
        var errors = Path.Combine(SettingsFolder, "errors.log");
        if (System.IO.File.Exists(errors))
            That("no unexpected errors: " + System.IO.File.ReadAllText(errors), false);
        if (Directory.Exists(SettingsFolder))
            Directory.Delete(SettingsFolder, recursive: true);
    }

    private string SettingsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fex-" + profile);

    private string SessionFile => Path.Combine(SettingsFolder, "session.json");

    private static AutomationElement? Find(nint window, ControlType type, Func<string, bool> name) =>
        AutomationElement.FromHandle(window)
            .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type))
            .Cast<AutomationElement>().FirstOrDefault(e => name(e.Current.Name));

    private static AutomationElement? ListOf(nint window) =>
        Find(window, ControlType.List, n => n.StartsWith("Items in ", StringComparison.Ordinal));

    private static List<AutomationElement> Items(nint window) =>
        ListOf(window) is { } list ? [.. list.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>()] : [];

    private static string Names(nint window) => string.Join(' ', Items(window).Select(i => i.Current.Name));

    private static void Select(nint window, string name)
    {
        var item = Wait(() => Items(window).FirstOrDefault(i => i.Current.Name == name))
            ?? throw new InvalidOperationException($"{name} is not listed. There is: {Names(window)}");

        // Each takes 2 seconds here, because Windows tries in vain to bring the invisible window to the front.
        ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        item.SetFocus();
    }

    private static void Click(nint window, string button)
    {
        var found = Wait(() => Find(window, ControlType.Button, n => n.StartsWith(button, StringComparison.Ordinal)))
            ?? throw new InvalidOperationException($"There is no button {button}.");
        Wait(() => found.Current.IsEnabled);
        ((InvokePattern)found.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    private static void GoTo(nint window, string address)
    {
        Win.Press(window, 'L', Win.Control);
        Win.Type(window, address);
        Win.Press(window, Enter);
    }

    private static bool Shows(nint window, string folder) =>
        Wait(() => ListOf(window)?.Current.Name == "Items in " + folder);

    private Win.Window? Dialog(nint window, double seconds = 10) => Wait(() =>
        OwnWindows().FirstOrDefault(w => w.Handle != window && w.Class is "#32770" or "OperationStatusWindow"), seconds);

    private static string TextOf(Win.Window dialog) => string.Join(" | ", AutomationElement.FromHandle(dialog.Handle)
        .FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>()
        .Select(e => e.Current.Name).Where(n => n.Length > 0).Distinct());

    private static void Dismiss(Win.Window dialog)
    {
        // Windows ignores this while the dialog is still being built.
        Thread.Sleep(500);
        Win.PostMessageW(dialog.Handle, Win.Close, 0, 0);
    }

    private string File(string name, string content = "content")
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public void Window()
    {
        File("a.txt");
        File("b.txt");
        var window = Start(root);

        var second = Launch(root);
        That("a second start ends at once", second.WaitForExit(5000));
        That("and opens a window in the running instance",
            Wait(() => OwnWindows().Count(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal)) == 2));

        var maximize = Find(window, ControlType.Button, n => n == "Maximize")!.Current.BoundingRectangle;
        var (x, y) = ((int)(maximize.X + maximize.Width / 2), (int)(maximize.Y + maximize.Height / 2));
        That("Windows recognizes the maximize button, which snap layouts need",
            Win.SendMessageW(window, Win.NcHitTest, 0, (nint)(y << 16 | x & 0xFFFF)) == 9);

        // Only looks: pressing it would open VS Code on the user's screen.
        var installed = System.IO.File.Exists(@"C:\Program Files\Microsoft VS Code\Code.exe");
        That($"VS Code is {(installed ? "" : "not ")}offered", !installed || HasButton(window, "Open in VS Code"));

        var controls = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List))).Cast<AutomationElement>().ToList();
        var unnamed = controls.Where(c => c.Current.Name.Length == 0).ToList();
        That($"all {controls.Count} controls have a name for screen readers ({unnamed.Count} without: " +
            string.Join(", ", unnamed.Select(u => u.Current.ControlType.ProgrammaticName + " " + u.Current.ClassName)) + ")", unnamed.Count == 0);

        var announced = new List<string>();
        AutomationFocusChangedEventHandler listen = (sender, _) =>
        {
            lock (announced)
                announced.Add(((AutomationElement)sender).Current.Name);
        };
        Automation.AddAutomationFocusChangedEventHandler(listen);
        ListOf(window)!.SetFocus();
        Win.Press(window, Home);
        Win.Press(window, Down);
        Wait(() => { lock (announced) return announced.Contains("b.txt"); }, 3);
        Automation.RemoveAutomationFocusChangedEventHandler(listen);
        That($"moving to an item is announced ({string.Join(", ", announced)})", announced.Contains("b.txt"));
        var item = Items(window).Single(i => i.Current.Name == "b.txt");
        That("its selection state is exposed",
            ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected && item.Current.HasKeyboardFocus);
    }

    [System.Runtime.InteropServices.DllImport("ole32")] private static extern int OleInitialize(nint reserved);

    public void Clipboard()
    {
        var file = File(@"source\a.txt");
        var target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        var thread = new Thread(() =>
        {
            _ = OleInitialize(0);

            // The shell reads and writes the clipboard here exactly as Explorer does.
            var transfer = new FileTransfer();
            transfer.Set([file], cut: false);
            That("a copied file is recognized as the app's own", transfer.IsOwn);
            Shell(target, "Paste");
            That("Windows pastes a file copied in the app", System.IO.File.Exists(file) && System.IO.File.Exists(Path.Combine(target, "a.txt")));

            var other = File(@"other\cut.txt");

            // PowerShell cannot cut from outside of a folder window, so the clipboard is filled as Windows does it.
            var data = new System.Windows.DataObject();
            data.SetFileDropList([other]);
            data.SetData("Preferred DropEffect", new MemoryStream([2, 0, 0, 0]));
            System.Windows.Clipboard.SetDataObject(data, copy: true);
            var read = transfer.Get();
            That($"the app reads a file cut in Windows ({read?.IsCut} {string.Join(", ", read?.Paths ?? [])})", !transfer.IsOwn && read is { IsCut: true, Paths: [var path] } && path == other);

            var moved = File(@"source\moved.txt");
            transfer.Set([moved], cut: true);
            Shell(target, "Paste");
            That("Windows moves a file cut in the app", !System.IO.File.Exists(moved) && System.IO.File.Exists(Path.Combine(target, "moved.txt")));
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        while (!thread.Join(10))
        {
        }
    }

    /// <summary>Runs a menu command of Windows itself on a file or folder.</summary>
    private static void Shell(string path, string verb)
    {
        var script = $"$s = New-Object -ComObject Shell.Application; $s.Namespace('{Path.GetDirectoryName(path)}')" +
            $".ParseName('{Path.GetFileName(path)}').InvokeVerb('{verb.ToLowerInvariant()}'); Start-Sleep 2";
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-STA", "-Command", script]) { UseShellExecute = false })!;
        process.WaitForExit(20_000);
    }

    public void Dialogs()
    {
        var file = File(@"source\a.txt", "new");
        var existing = File(@"source\b.txt", "existing");
        var target = File(@"target\a.txt", "existing");

        // The app would copy through the clipboard, which belongs to the user. This is the same code without it.
        var copy = new FileOperationRunner().Run(new FileOperationRequest(
            [new FileStep(FileStepKind.Copy, file, Path.GetDirectoryName(target))]));
        var conflict = Wait(() => Win.Windows().FirstOrDefault(w => w.Process == Environment.ProcessId && w.Class is "#32770" or "OperationStatusWindow"));
        That("copying onto a file shows the Windows dialog: " + (conflict is null ? "" : TextOf(conflict)), conflict is not null);
        That("nothing is overwritten while it is open", System.IO.File.ReadAllText(target) == "existing");
        if (conflict is not null)
            Dismiss(conflict);
        That("closing it aborts and keeps the file", copy.Wait(10_000) && copy.Result.Aborted && System.IO.File.ReadAllText(target) == "existing");

        var window = Start(Path.Combine(root, "source"));
        Select(window, "a.txt");
        Win.Press(window, 0x71);
        Win.Press(window, 'A', Win.Control);
        Win.Type(window, "b.txt");
        Win.Press(window, Enter);
        var taken = Wait(() => OwnWindows().FirstOrDefault(w => w.Title == "Rename"));
        That("renaming to a taken name asks: " + (taken is null ? "" : TextOf(taken)), taken is not null);
        if (taken is not null)
            Dismiss(taken);
        Wait(() => OwnWindows().All(w => w.Title != "Rename"));
        That("closing the question keeps both files", System.IO.File.ReadAllText(file) == "new" && System.IO.File.ReadAllText(existing) == "existing");

        // The computer's own administrative share has no Recycle Bin, like any network share.
        GoTo(window, $@"\\localhost\{root[0]}${root[2..]}\source");
        That("a network share opens", Wait(() => Names(window) == "a.txt b.txt"));
        Select(window, "a.txt");
        Click(window, "Delete");
        var warning = Dialog(window);
        That("deleting without a Recycle Bin asks first: " + (warning is null ? "" : TextOf(warning)), warning is not null && System.IO.File.Exists(file));
        GoTo(window, Path.Combine(root, "source"));
        That("the app can be used while the question is open", Shows(window, "source") && Dialog(window, 0) is not null);
        if (warning is not null)
            Dismiss(warning);
        Wait(() => Dialog(window, 0) is null);
        That("closing the question keeps the file", System.IO.File.Exists(file));

        Select(window, "a.txt");
        Click(window, "Delete");
        That("with a Recycle Bin there is no question", Wait(() => !System.IO.File.Exists(file)) && Dialog(window, 0) is null);
        Wait(() => Names(window) == "b.txt");
        ListOf(window)!.SetFocus();
        Win.Press(window, 'Z', Win.Control);
        That("and undo brings the file back", Wait(() => System.IO.File.Exists(file)) && System.IO.File.ReadAllText(file) == "new");
    }

    public void Closing()
    {
        var file = File("a.txt");
        var window = Start(root);
        Select(window, "a.txt");
        Win.Press(window, Delete, Win.Shift);
        var question = Dialog(window);
        That("Shift+Delete asks first: " + (question is null ? "" : TextOf(question)), question is not null && System.IO.File.Exists(file));
        if (question is null)
            return;

        Win.PostMessageW(window, Win.Close, 0, 0);
        That("the last window closes at once", Wait(() => OwnWindows().All(w => w.Handle != window), 3));
        Thread.Sleep(2000);
        That("the unfinished operation keeps its dialog and the app running", !_app!.HasExited && OwnWindows().Any(w => w.Handle == question.Handle));
        Dismiss(question);
        That("the app ends with the operation", _app.WaitForExit(10_000));
        That("closing the question keeps the file", System.IO.File.Exists(file));
    }

    public void Menu()
    {
        File("a.txt");
        var window = Start(root);
        Select(window, "a.txt");
        ListOf(window)!.SetFocus();

        var item = Items(window).Single(i => i.Current.Name == "a.txt").Current.BoundingRectangle;

        // The menu keeps its thread busy until it is closed, so the key must not wait for an answer.
        var press = Task.Run(() => Win.Press(window, F10, Win.Shift));
        var menu = Wait(() => OwnWindows().FirstOrDefault(w => w.Class == "#32768"));
        That("Shift+F10 opens the Windows menu", menu is not null);
        if (menu is null)
            return;
        Console.WriteLine("       with: " + TextOfMenu(menu.Handle));
        var place = AutomationElement.FromHandle(menu.Handle).Current.BoundingRectangle;
        That($"next to the item ({place} and {item})", place.Left >= item.Left - 1 && place.Left <= item.Right);

        // The last entry is Properties.
        Thread.Sleep(300);
        Win.PostMessageW(window, 0x100, Up, 1);
        Win.PostMessageW(window, 0x100, Enter, 1);
        var properties = Dialog(window);
        That("an entry chosen with the keyboard runs: " + properties?.Title, properties?.Title.Contains("a.txt", StringComparison.Ordinal) == true);
        press.Wait(3000);
        if (properties is not null)
            Dismiss(properties);
    }

    /// <summary>Time from the menu key until the menu is visible, for new starts of the app.</summary>
    public void MenuSpeed()
    {
        const int menuKey = 0x5D;
        System.IO.Directory.CreateDirectory(Path.Combine(root, "a folder"));
        foreach (var name in new[] { "b.txt", "c.txt", "d.txt" })
            File(name);

        foreach (var pause in new[] { 3.0, 3.0, 3.0, 0, 0 })
        {
            var window = Start(root);
            Wait(() => Items(window).Any(i => i.Current.Name == "d.txt"));
            Thread.Sleep(TimeSpan.FromSeconds(pause));

            // Files first, from the last one up to the folder.
            Win.PostMessageW(window, 0x100, End, 1);
            var times = new List<string>();
            var stall = 0.0;
            foreach (var kind in new[] { "file", "file", "file", "folder" })
            {
                var watch = Stopwatch.StartNew();
                Win.PostMessageW(window, 0x100, menuKey, 1);
                Win.PostMessageW(window, 0x101, menuKey, 1);
                var menu = Wait(() =>
                {
                    stall = Math.Max(stall, Win.Delay(window));
                    return OwnWindows().FirstOrDefault(w => w.Class == "#32768");
                });
                times.Add($"{kind} {watch.ElapsedMilliseconds}{(menu is not null && TextOfMenu(menu.Handle).Contains("not responding", StringComparison.Ordinal) ? " (own menu)" : "")}");
                That("the menu opens", menu is not null);
                Thread.Sleep(200);
                Win.PostMessageW(window, 0x100, Escape, 1);
                Wait(() => OwnWindows().All(w => w.Class != "#32768"));
                Win.PostMessageW(window, 0x100, Up, 1);
                Thread.Sleep(100);
            }

            Console.WriteLine($"       {pause} s after the start, in ms: {string.Join(", ", times)}; longest stall {stall:F0}");
            Stop();
        }
    }

    /// <summary>Creates a file with the New submenu of the folder's own menu.</summary>
    public void Create()
    {
        Directory.CreateDirectory(Path.Combine(root, "folder"));
        var window = Start(Path.Combine(root, "folder"));
        ListOf(window)!.SetFocus();
        var press = Task.Run(() => Win.Press(window, F10, Win.Shift));
        var menu = Wait(() => OwnWindows().FirstOrDefault(w => w.Class == "#32768"));
        That("Shift+F10 opens the menu of the folder", menu is not null);
        if (menu is null)
            return;
        Thread.Sleep(300);
        That("with: " + TextOfMenu(menu.Handle), Choose(window, menu.Handle, "New"));
        var created = Wait(() => OwnWindows().FirstOrDefault(w => w.Class == "#32768" && w.Handle != menu.Handle && Win.Entries(w.Handle).Count > 0), 5);
        That("New opens: " + (created is null ? "" : TextOfMenu(created.Handle)), created is not null);
        if (created is null)
            return;
        Thread.Sleep(300);
        That("a text document can be chosen", Choose(window, created.Handle, "Text Document"));
        press.Wait(5000);
        var file = Path.Combine(root, "folder", "New Text Document.txt");
        That("the file is created", Wait(() => System.IO.File.Exists(file)));
        That("and its name is being edited", Wait(() => Find(window, ControlType.Edit, n => n == "Name")) is not null);
        Win.Type(window, "mine");
        Win.Press(window, Enter);
        That("the typed name is used", Wait(() => Directory.GetFiles(Path.Combine(root, "folder")).Any(f => Path.GetFileName(f) == "mine.txt")));
    }

    private static string TextOfMenu(nint menu) => string.Join(" | ", Win.Entries(menu).Select(e => e.Text));

    /// <summary>Moves down to an entry and presses Enter.</summary>
    private static bool Choose(nint window, nint menu, string entry)
    {
        var steps = Win.Entries(menu).Count + 1;
        while (steps-- > 0 && !Win.Entries(menu).Any(e => e.IsHighlighted && e.Text.StartsWith(entry, StringComparison.Ordinal)))
        {
            Win.PostMessageW(window, 0x100, Down, 1);
            Thread.Sleep(30);
        }

        Win.PostMessageW(window, 0x100, Enter, 1);
        return steps >= 0;
    }

    /// <summary>Closes the last window while an operation is busy, not just waiting for an answer.</summary>
    public void Running()
    {
        var many = Directory.CreateDirectory(Path.Combine(root, "many")).FullName;
        Parallel.For(0, 20_000, i => System.IO.File.WriteAllText(Path.Combine(many, i + ".txt"), ""));
        var window = Start(root);
        Select(window, "many");
        Win.Press(window, Delete, Win.Shift);
        var question = Dialog(window)!;
        Thread.Sleep(500);
        Win.PressFocused(question.Handle, Enter);
        That("Yes starts deleting", Wait(() => Directory.GetFiles(many).Length < 20_000, 5));
        Win.PostMessageW(window, Win.Close, 0, 0);
        That("the last window closes", Wait(() => OwnWindows().All(w => w.Handle != window), 3));
        var left = Directory.Exists(many) ? Directory.GetFiles(many).Length : 0;
        That($"while there are still {left} files to delete and the app keeps running", left > 0 && !_app!.HasExited);
        That("the app ends", _app!.WaitForExit(40_000));
        That("after finishing the operation", !Directory.Exists(many));
    }

    public void Network()
    {
        File("a.txt");
        var window = Start(root);

        // An address reserved for documentation, where nothing answers.
        GoTo(window, @"\\192.0.2.1\share");
        var stop = Wait(() => Find(window, ControlType.Button, n => n == "Stop loading (Esc)"), 3);
        That("a share that does not answer can be cancelled", stop is not null);
        var delays = new List<double>();
        for (var i = 0; i < 100; i++, Thread.Sleep(5))
            delays.Add(Win.Delay(window));
        That($"the app stays responsive meanwhile ({delays.Max():0} ms at most)", delays.Max() < 100);
        Win.Press(window, 'N', Win.Control);
        That("another window opens meanwhile", Wait(() => OwnWindows().Count(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal)) == 2, 3));
        if (stop is not null)
            ((InvokePattern)stop.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        That("after cancelling the tab is where it was", Wait(() => Find(window, ControlType.Button, n => n == "Refresh (F5)") is not null, 3)
            && Names(window) == "a.txt");
    }

    /// <summary>Titles of the app's windows from front to back, without " - fex".</summary>
    private string Titles() => string.Join(", ", OwnWindows()
        .Where(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal)).Select(w => w.Title[..^6]));

    private nint WindowOf(string folder) =>
        Wait(() => OwnWindows().FirstOrDefault(w => w.Title == folder + " - fex"))?.Handle
        ?? throw new InvalidOperationException($"There is no window for {folder}, only: {Titles()}");

    private void Reopens(string after, string expected)
    {
        if (!_app!.WaitForExit(5000))
            throw new InvalidOperationException($"The app does not end: {after}");
        _app = Launch();
        Wait(() => Titles().Split(", ").Length == expected.Split(", ").Length && Titles().Length == expected.Length, 3);

        // Anything that should not come back would have had the time to.
        Thread.Sleep(300);
        That($"{after}: {Titles()}", Titles() == expected);
    }

    public void Session()
    {
        foreach (var name in new[] { "one", "two", "three" })
            File(name + @"\inside of " + name);
        string FolderOf(string name) => Path.Combine(root, name);

        _app = Launch();
        That("the first start shows This PC", Wait(() => Titles() == "This PC"));
        GoTo(WindowOf("This PC"), FolderOf("one"));
        WindowOf("one");
        Launch(FolderOf("two")).WaitForExit();
        WindowOf("two");
        Launch(FolderOf("three")).WaitForExit();
        WindowOf("three");
        Win.SetWindowPos(WindowOf("one"), 0, 150, 120, 900, 600, 0x14);
        var placement = Win.PlacementOf(WindowOf("one"));

        // The spec allows to lose the last two seconds.
        Thread.Sleep(2000);
        _app.Kill();
        Reopens("after a crash", "three, two, one");
        That("at the same place: " + Win.PlacementOf(WindowOf("one")), Win.PlacementOf(WindowOf("one")) == placement);
        That("with its files", Wait(() => Names(WindowOf("one")) == "inside of one"));

        Win.EndSession((uint)_app.Id);
        Reopens("after signing out", "three, two, one");

        Win.ShowWindow(WindowOf("one"), 3);
        Thread.Sleep(300);
        Win.PostMessageW(WindowOf("three"), Win.Close, 0, 0);
        Win.PostMessageW(WindowOf("two"), Win.Close, 0, 0);
        Wait(() => Titles() == "one");
        Win.PostMessageW(WindowOf("one"), Win.Close, 0, 0);
        Reopens("after closing one window after the other", "one");
        var maximized = placement.Replace("state 1", "state 3", StringComparison.Ordinal);
        That("maximized: " + Win.PlacementOf(WindowOf("one")), Win.PlacementOf(WindowOf("one")) == maximized);
        Win.ShowWindow(WindowOf("one"), 9);
        That("and back to its size: " + Win.PlacementOf(WindowOf("one")), Win.PlacementOf(WindowOf("one")) == placement);

        Win.Press(WindowOf("one"), 'T', Win.Control);
        GoTo(WindowOf("one"), FolderOf("two"));
        Win.Press(WindowOf("two"), 'W', Win.Control);
        Win.Press(WindowOf("one"), 'W', Win.Control);
        Reopens("after closing the last tab", "This PC");
    }

    public void SessionSpeed()
    {
        var folders = Enumerable.Range(0, 60).Select(i => $"folder {i:00}").ToList();
        foreach (var folder in folders)
            File(folder + @"\a.txt");

        foreach (var (windows, tabs) in new[] { (1, 1), (3, 20) })
        {
            var (first, all) = (new List<double>(), new List<double>());
            for (var run = 0; run < 12; run++)
            {
                Directory.CreateDirectory(SettingsFolder);
                System.IO.File.WriteAllText(SessionFile, System.Text.Json.JsonSerializer.Serialize(new
                {
                    Windows = Enumerable.Range(0, windows).Select(w => new
                    {
                        Tabs = folders.Skip(w * tabs).Take(tabs).Select(f => Path.Combine(root, f)),
                        X = 50 + 40 * w, Y = 50 + 40 * w, Width = 1000, Height = 650,
                    }),
                }));
                var watch = Stopwatch.StartNew();
                _app = Launch();
                List<Win.Window> open;
                while ((open = [.. OwnWindows().Where(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal))]).Count == 0 && watch.Elapsed.TotalSeconds < 5)
                    Thread.Sleep(1);
                Win.Delay(open[0].Handle);
                first.Add(watch.Elapsed.TotalMilliseconds);
                Wait(() => (open = [.. OwnWindows().Where(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal))]).Count == windows);
                foreach (var window in open)
                    Win.Delay(window.Handle);
                all.Add(watch.Elapsed.TotalMilliseconds);
                That($"{windows} windows", open.Count == windows);
                _app.Kill();
                _app.WaitForExit();
            }

            Report($"{windows} windows with {tabs} tabs: start until the first window answers", first);
            Report($"{windows} windows with {tabs} tabs: start until all windows answer", all);
        }
    }

    public void Speed(string bigFolder)
    {
        File("a.txt");
        var (windows, starts) = (new List<double>(), new List<double>());
        for (var i = 0; i < 15; i++)
        {
            // Otherwise the window of the last run would come back as well.
            if (System.IO.File.Exists(SessionFile))
                System.IO.File.Delete(SessionFile);
            var watch = Stopwatch.StartNew();
            _app = Launch(root);
            Win.Window? window;
            while ((window = OwnWindows().FirstOrDefault(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal))) is null && watch.Elapsed.TotalSeconds < 5)
                Thread.Sleep(1);
            Win.Delay(window!.Handle);
            windows.Add(watch.Elapsed.TotalMilliseconds);
            Wait(() => Names(window.Handle) == "a.txt");
            starts.Add(watch.Elapsed.TotalMilliseconds);
            Win.PostMessageW(window.Handle, Win.Close, 0, 0);
            if (!_app.WaitForExit(5000))
                throw new InvalidOperationException("The app did not end after closing its window.");
        }

        Report("start until the window shows the folder and answers", windows);
        Report("start until another program has read the items", starts);

        // With an empty name cache the first navigation is slower, so it is done once before measuring.
        var parent = Path.GetDirectoryName(bigFolder)!;
        var app = Start(parent);
        Select(app, Path.GetFileName(bigFolder));
        Load(app, bigFolder, observe: false);
        Win.Press(app, 0x25, Win.Alt);
        var (title, first, all, stalls) = (new List<double>(), new List<double>(), new List<double>(), new List<double>());
        for (var i = 0; i < 7; i++)
        {
            var times = Load(app, bigFolder, observe: false);
            title.Add(times.Title);
            first.Add(times.First);
            all.Add(times.All);
            Win.Press(app, 0x25, Win.Alt);
        }

        // Observed in runs of their own, because asking the UI thread all the time slows down the loading.
        for (var i = 0; i < 7; i++)
        {
            stalls.Add(Load(app, bigFolder, observe: true).Stall);
            if (i < 6)
                Win.Press(app, 0x25, Win.Alt);
        }

        Report("the big folder is accepted, the title changes", title);
        Report("another program can read the first item", first);
        Report("the status bar shows all items", all);
        Report("longest stall while loading", stalls);

        ListOf(app)!.SetFocus();
        var scroll = new List<double>();
        for (var i = 0; i < 300; i++)
        {
            Win.PostMessageW(app, 0x100, i == 150 ? End : i == 200 ? Home : PageDown, 1);
            scroll.Add(Win.Delay(app));
            Thread.Sleep(10);
        }

        Report("stall per page while scrolling", scroll);
        _app!.Refresh();
        Console.WriteLine($"private memory with that folder open: {_app.PrivateMemorySize64 >> 20} MB");
    }

    private (double Title, double First, double All, double Stall) Load(nint app, string bigFolder, bool observe)
    {
        var name = Path.GetFileName(bigFolder);
        Shows(app, Path.GetFileName(Path.GetDirectoryName(bigFolder)!));
        Wait(() => Names(app) == name);
        var list = ListOf(app)!;
        using var stop = new CancellationTokenSource();
        var longest = 0.0;
        var watcher = observe
            ? Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    longest = Math.Max(longest, Win.Delay(app));
                    Thread.Sleep(1);
                }
            })
            : Task.CompletedTask;

        var watch = Stopwatch.StartNew();
        Win.PostMessageW(app, 0x100, Enter, 1);
        while (Win.TitleOf(app) != name + " - fex" && watch.Elapsed.TotalSeconds < 2)
            Thread.SpinWait(200);
        var title = watch.Elapsed.TotalMilliseconds;
        while (watch.Elapsed.TotalSeconds < 2
            && !(TreeWalker.RawViewWalker.GetFirstChild(list) is { } child && System.IO.File.Exists(Path.Combine(bigFolder, child.Current.Name))))
        {
        }

        var first = watch.Elapsed.TotalMilliseconds;
        Wait(() => Find(app, ControlType.Text, n => n.StartsWith("100", StringComparison.Ordinal) && n.EndsWith("000 items", StringComparison.Ordinal)) is not null);
        var all = watch.Elapsed.TotalMilliseconds;
        stop.Cancel();
        watcher.Wait();
        return (title, first, all, longest);
    }

    /// <summary>The checks do not depend on the settings of whoever runs them.</summary>
    private string GitSettings => Path.Combine(root, "gitconfig");

    private string Git(string repo, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", arguments) { WorkingDirectory = repo, CreateNoWindow = true, RedirectStandardOutput = true };
        start.Environment["GIT_CONFIG_GLOBAL"] = GitSettings;
        using var git = Process.Start(start)!;
        var output = git.StandardOutput.ReadToEnd().Trim();
        git.WaitForExit();
        return git.ExitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed");
    }

    private static List<string> Commits(nint window) => Find(window, ControlType.List, n => n == "Commits") is { } list
        ? [.. list.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>().Select(c => c.Current.Name)]
        : [];

    private static bool HasButton(nint window, string name) => Wait(() => Find(window, ControlType.Button, n => n == name) is not null);

    public void Repository()
    {
        // The address is the example of Gravatar's documentation and has a picture.
        System.IO.File.WriteAllText(GitSettings, "[user]\nname = Sam Example\nemail = beau@dentedreality.com.au\n[init]\ndefaultBranch = main\n");
        var repo = Path.Combine(root, "repository");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "-q");
        File(@"repository\a.txt");
        Git(repo, "add", "-A");
        Git(repo, "commit", "-q", "-m", "first");

        var app = Start(repo);
        That("the branch is shown", HasButton(app, "Branch main"));
        Win.Press(app, 'P', Win.Alt);
        That("the history lists the commit", Wait(() => Commits(app) is [var name] && name.StartsWith("first, Sam Example", StringComparison.Ordinal)));
        Git(repo, "commit", "-q", "--allow-empty", "-m", "second");
        That("a commit from a terminal appears", Wait(() => Commits(app).Count == 2));
        Git(repo, "switch", "-q", "-c", "feature/x");
        That("a branch from a terminal appears", HasButton(app, "Branch feature/x"));

        var pictures = Path.Combine(SettingsFolder, "avatars");
        Thread.Sleep(500);
        That("no picture was requested yet", !Directory.Exists(pictures));
        Click(app, "Show pictures");
        That("a real picture was loaded after consent",
            Wait(() => Directory.Exists(pictures) && Directory.GetFiles(pictures) is [var picture] && new FileInfo(picture).Length > 100, 20));

        File(@"repository\b.txt");
        That("nothing in the way: " + Git(repo, "status", "--porcelain"), Git(repo, "status", "--porcelain") == "?? b.txt");

        // Fetching goes through the published app with a server that is a folder.
        var server = Path.Combine(root, "server");
        Git(root, "clone", "-q", "--bare", "repository", "server");
        Git(repo, "remote", "add", "origin", server);
        Wait(() => false, 1);
        Click(app, "Fetch");
        That("fetching works", Wait(() => Git(repo, "branch", "-r").Contains("origin/main", StringComparison.Ordinal)));
        That("no console window appeared", !Win.Windows().Any(w => w.Class.Contains("Console", StringComparison.OrdinalIgnoreCase)));

        // Git holds the folder for a moment whenever the app reads the state.
        That("the folder can be renamed while it is open", Wait(() =>
        {
            try
            {
                Directory.Move(repo, repo + "2");
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }, 3));
    }

    /// <summary>The segments follow a real repository through a conflict, a clone and the switch for Powerline.</summary>
    public void StatusBar()
    {
        System.IO.File.WriteAllText(GitSettings, "[user]\nname = Sam Example\nemail = sam@example.com\n[init]\ndefaultBranch = main\n[pull]\nrebase = false\n");
        var server = Path.Combine(root, "server");
        Directory.CreateDirectory(server);
        Git(server, "init", "-q");
        CommitFile(server, "a.txt", "one");
        Git(root, "clone", "-q", "server", "repository");
        var repo = Path.Combine(root, "repository");

        var app = Start(repo);
        That("up to date", HasButton(app, "Branch main") && HasButton(app, "Up to date with the upstream"));
        That("the free space is shown", Wait(() => Find(app, ControlType.Button, n => n.Contains(" free on ", StringComparison.Ordinal)) is not null));

        File(@"repository\b.txt");
        File(@"repository\c.txt");
        That("changes are counted with a closed pane", HasButton(app, "2 changes"));
        System.IO.File.Delete(Path.Combine(repo, "b.txt"));
        System.IO.File.Delete(Path.Combine(repo, "c.txt"));
        That("and disappear", Wait(() => Find(app, ControlType.Button, n => n == "2 changes") is null) && HasButton(app, "1 item"));

        Git(repo, "switch", "-q", "-c", "feature/x");
        That("another branch without an upstream", HasButton(app, "Branch feature/x") && HasButton(app, "The branch has no upstream"));
        Git(repo, "switch", "-q", "main");
        That("back again", HasButton(app, "Branch main") && HasButton(app, "Up to date with the upstream"));

        CommitFile(server, "a.txt", "theirs");
        CommitFile(repo, "a.txt", "ours");
        That("one commit ahead", HasButton(app, "1 commit ahead"));
        Wait(() => false, 1);
        Click(app, "Pull");
        That("the conflict", HasButton(app, "1 conflict") && HasButton(app, "Unfinished merge") && HasButton(app, "1 commit ahead, 1 commit behind"));
        Click(app, "1 conflict");
        That("a click shows the changes", Wait(() => Find(app, ControlType.Button, n => n.StartsWith("Abort", StringComparison.Ordinal)) is not null));
        Click(app, "Abort");
        var question = Wait(() => OwnWindows().FirstOrDefault(w => w.Handle != app && w.Title.Length > 0 && !w.Title.EndsWith(" - fex", StringComparison.Ordinal)))
            ?? throw new InvalidOperationException("No question before aborting. There are: " + string.Join("; ", OwnWindows()));
        Click(question.Handle, "Abort");
        That("nothing of it is left after aborting", Wait(() => Find(app, ControlType.Button, n => n is "1 conflict" or "Unfinished merge") is null));

        // A server that never answers, so that the clone runs until it is canceled.
        using var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        var projects = Directory.CreateDirectory(Path.Combine(root, "projects")).FullName;
        GoTo(app, projects);
        Shows(app, "projects");
        That("no git outside of a repository", Wait(() => Find(app, ControlType.Button, n => n.StartsWith("Branch ", StringComparison.Ordinal)) is null));
        GoTo(app, $"http://localhost:{((System.Net.IPEndPoint)silent.LocalEndpoint).Port}/big.git");
        That("the clone is shown", HasButton(app, "Cloning big..."));
        Click(app, "Cloning big");
        AutomationElement? cancel = null;
        That("a click lists it", Wait(() => (cancel = OwnWindows().Select(w => Find(w.Handle, ControlType.Button, n => n.StartsWith("Cancel Cloning big", StringComparison.Ordinal)))
            .FirstOrDefault(b => b is not null)) is not null));
        ((InvokePattern)cancel!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();

        // The list is a window of its own. Windows reports an error if it goes away during a search.
        Wait(() => OwnWindows().Count == 1);
        Thread.Sleep(200);
        That("and it can be canceled", Wait(() => Find(app, ControlType.Button, n => n == "Cloning big...") is null)
            && Directory.GetFileSystemEntries(projects).Length == 0);

        GoTo(app, repo);
        Shows(app, "repository");
        HasButton(app, "1 commit ahead, 1 commit behind");
        Powerline();
        That("without Powerline, the branch is in the command bar", HasButton(app, "Branch main, 1 ahead, 1 behind"));
        That("and there are no segments", Find(app, ControlType.Button, n => n.Contains(" free on ", StringComparison.Ordinal) || n == "1 item") is null
            && Wait(() => Find(app, ControlType.Text, n => n == "1 item") is not null));
        Powerline();
        That("and back", HasButton(app, "Branch main") && HasButton(app, "1 commit ahead, 1 commit behind") && HasButton(app, "1 item"));
        That("no console window appeared", !Win.Windows().Any(w => w.Class.Contains("Console", StringComparison.OrdinalIgnoreCase)));

        void CommitFile(string folder, string name, string text)
        {
            System.IO.File.WriteAllText(Path.Combine(folder, name), text);
            Git(folder, "add", "-A");
            Git(folder, "commit", "-q", "-m", text);
        }

        void Powerline()
        {
            Win.Press(app, 0x7B);
            var option = Wait(() => Find(app, ControlType.Button, n => n == "Powerline")) ?? throw new InvalidOperationException("No option for Powerline.");
            ((TogglePattern)option.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            Win.Press(app, 0x7B);
        }
    }

    /// <summary>A settings file of an earlier version, without the entries that came later.</summary>
    /// <summary>What an entry of the Jump List does. The real list is not touched, because this is a copy for testing.</summary>
    public void JumpList()
    {
        var folder = Path.Combine(root, "Ärger & Söhne (50 %)");
        Directory.CreateDirectory(folder);
        var before = JumpListsWith(root);
        Process Choose(string argument)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, Arguments = argument };
            start.Environment["FEX_PROFILE"] = profile;
            return Process.Start(start)!;
        }

        bool Appears(string title) => Wait(() => OwnWindows().Any(w => w.Title.StartsWith(title, StringComparison.Ordinal)));

        _app = Choose($"\"{folder}\"");
        That("a folder opens while the app is closed", Appears("Ärger & Söhne (50 %) - fex"));
        Choose("\"C:\\\\\"").WaitForExit(5000);
        That("the root of a drive opens in a new window", Wait(() => OwnWindows().Count(w => w.Title.EndsWith(" - fex", StringComparison.Ordinal)) == 2)
            && OwnWindows().Any(w => w.Title.Contains("C:", StringComparison.Ordinal)));
        Choose($"\"{Path.Combine(root, "gone")}\"").WaitForExit(5000);
        That("a missing folder opens a window that names it", Wait(() => OwnWindows().Any(w => w.Title.Length > 0
            && Find(w.Handle, ControlType.Text, n => n.Contains("gone' could not be found", StringComparison.Ordinal)) is not null)));

        // The list would have been written one second after the start.
        Thread.Sleep(2000);
        That("a copy for testing writes no list", JumpListsWith(root) == before);
    }

    /// <summary>The files of all Jump Lists that mention a path.</summary>
    private static int JumpListsWith(string path)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent\CustomDestinations");
        var text = System.Text.Encoding.Unicode.GetBytes(path);
        return new DirectoryInfo(folder).GetFiles().Where(f => f.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-5))
            .Count(f => System.IO.File.ReadAllBytes(f.FullName).AsSpan().IndexOf(text) >= 0);
    }

    /// <summary>
    /// Once the file "ready" is there, someone has to start a background session in the folder "work" with the hooks of this profile.
    /// The button and "Open" are not pressed, because the user's default terminal could appear on the user's screen.
    /// </summary>
    public void Claude()
    {
        var work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
        var watch = Stopwatch.StartNew();
        var app = Start(work);
        That("the arrow appears", HasButton(app, "Claude sessions"));
        Console.WriteLine($"       {watch.ElapsedMilliseconds} ms after the start");
        bool IsMarked() => Find(app, ControlType.TabItem, n => n.StartsWith("work, Claude: ", StringComparison.Ordinal)) is not null;
        That("no mark without a session", !IsMarked());
        File("ready");

        var signal = Path.Combine(SettingsFolder, "claude-signal");
        That("a session is reported", Wait(() => System.IO.File.Exists(signal), 35));
        That("the tab gets a mark", Wait(IsMarked));
        Console.WriteLine($"       {(DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(signal)).TotalMilliseconds:0} ms after the last report");
        Console.WriteLine("       " + Find(app, ControlType.TabItem, n => n.StartsWith("work, ", StringComparison.Ordinal))!.Current.Name);
        That("the status bar has a segment", Wait(() => Find(app, ControlType.Button, n => n.StartsWith("1 Claude session ", StringComparison.Ordinal)) is not null));

        Click(app, "Claude sessions");
        AutomationElement? InList(string name) => OwnWindows().Select(w => Find(w.Handle, ControlType.Button, n => n == name)).FirstOrDefault(e => e is not null);
        That("the list can open and stop it", Wait(() => InList("Open work") is not null && InList("Stop work") is not null));
        ((InvokePattern)InList("Stop work")!.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        That("the mark disappears after stopping", Wait(() => !IsMarked(), 15));
        That("no console window appeared", Win.Windows().All(w => w.Class is not ("ConsoleWindowClass" or "PseudoConsoleWindow")));
    }

    public void OldSettings()
    {
        System.IO.File.WriteAllText(GitSettings, "[user]\nname = Sam Example\nemail = sam@example.com\n[init]\ndefaultBranch = main\n");
        var repo = Path.Combine(root, "repository");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "-q");
        Git(repo, "commit", "-q", "--allow-empty", "-m", "first");
        Directory.CreateDirectory(SettingsFolder);
        System.IO.File.WriteAllText(Path.Combine(SettingsFolder, "settings.json"), "{\"HookRepositories\":null,\"ShowExtensions\":true}");

        var app = Start(repo);
        That("the branch is shown", HasButton(app, "Branch main"));

        // Not through its automation, because that would catch errors as well.
        Find(app, ControlType.Button, n => n == "Branch main")!.SetFocus();
        Win.Press(app, 0x20);
        Thread.Sleep(1000);
        That("the app is still running", !_app!.HasExited);
        var log = Path.Combine(SettingsFolder, "errors.log");
        That("there was no error", !System.IO.File.Exists(log));
        if (System.IO.File.Exists(log))
            Console.WriteLine(System.IO.File.ReadAllText(log)[..400]);
        That("the window answers", Win.Delay(app) < 1000 && Shows(app, "repository"));
    }

    public void RepositorySpeed(string repo)
    {
        System.IO.File.WriteAllText(GitSettings, "");
        var parent = Path.GetDirectoryName(repo)!;
        var app = Start(repo);
        Win.Press(app, 'P', Win.Alt);
        That("the history appears", Wait(() => Commits(app).Count > 5, 20));

        double Enter(bool observe)
        {
            GoTo(app, parent);
            Shows(app, Path.GetFileName(parent));
            Thread.Sleep(300);
            Win.Press(app, 'L', Win.Control);
            Win.Type(app, repo);
            var watch = Stopwatch.StartNew();
            Win.PostMessageW(app, 0x100, 0x0D, 1);
            if (observe)
            {
                var longest = 0.0;
                while (watch.Elapsed.TotalSeconds < 2)
                {
                    longest = Math.Max(longest, Win.Delay(app));
                    Thread.Sleep(1);
                }

                return longest;
            }

            Shows(app, Path.GetFileName(repo));
            Wait(() => Commits(app).Count > 5);
            return watch.Elapsed.TotalMilliseconds;
        }

        Report("from the address to the first commits", [.. Enumerable.Range(0, 7).Select(_ => Enter(observe: false))]);
        Report("longest stall while loading", [.. Enumerable.Range(0, 7).Select(_ => Enter(observe: true))]);

        Wait(() => Commits(app).Count > 5);
        Find(app, ControlType.List, n => n == "Commits")!.SetFocus();
        var (scroll, more) = (new List<double>(), new List<double>());
        for (var i = 0; i < 100; i++)
        {
            Win.PostMessageW(app, 0x100, PageDown, 1);
            scroll.Add(Win.Delay(app));
            Thread.Sleep(10);
        }

        for (var i = 0; i < 40; i++)
        {
            Win.PostMessageW(app, 0x100, End, 1);
            var longest = 0.0;
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 400)
            {
                longest = Math.Max(longest, Win.Delay(app));
                Thread.Sleep(1);
            }

            more.Add(longest);
        }

        Report("stall per page while scrolling", scroll);
        Report("longest stall while older commits are added", more);
        var last = Find(app, ControlType.List, n => n == "Commits")!.FindAll(TreeScope.Children, Condition.TrueCondition)
            .Cast<AutomationElement>().Max(e => (int)e.GetCurrentPropertyValue(AutomationElement.PositionInSetProperty));
        Console.WriteLine($"commits loaded in the end: {last}");
        _app!.Refresh();
        Console.WriteLine($"private memory: {_app.PrivateMemorySize64 >> 20} MB");
    }

    private static void Report(string what, List<double> times)
    {
        times.Sort();
        Console.WriteLine($"{what}: median {times[times.Count / 2]:0.0} ms, range {times[0]:0.0} to {times[^1]:0.0}");
    }

    // Solutions

    private static List<string> Projects(nint window) => Find(window, ControlType.List, n => n == "Projects") is { } list
        ? [.. list.FindAll(TreeScope.Children, Condition.TrueCondition).Cast<AutomationElement>().Select(e => e.Current.Name)]
        : [];

    private static AutomationElement ProjectRow(nint window, string beginning) => Wait(() => Find(window, ControlType.ListItem, n => n.StartsWith(beginning, StringComparison.Ordinal)))
        ?? throw new InvalidOperationException($"There is no {beginning}. There are: {string.Join("; ", Projects(window))}");

    /// <summary>A solution with traps, which another program changes and whose folder is renamed.</summary>
    public void Solution()
    {
        void Write(string name, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, name))!);
            System.IO.File.WriteAllText(Path.Combine(root, name), text);
        }

        var marker = Path.Combine(root, "marker.txt");
        const string net10 = "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";
        Write("work/App/App.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk" InitialTargets="Run">
              {net10}
              <PropertyGroup><X>$([System.IO.File]::WriteAllText('{marker}', 'x'))</X></PropertyGroup>
              <ItemGroup><ProjectReference Include="..\Core\Core.csproj" /><ProjectReference Include="\\fex-test.invalid\share\Far.csproj" /></ItemGroup>
              <Target Name="Run"><Exec Command="cmd /c echo x &gt; {marker}" /></Target>
            </Project>
            """);
        Write("work/Core/Core.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">{net10}</Project>");
        Write("work/All.slnx", "<Solution><Folder Name=\"/src/\"><Project Path=\"App/App.csproj\" /><Project Path=\"Core/Core.csproj\" /></Folder></Solution>");
        var work = Path.Combine(root, "work");
        var app = Start(work);
        Win.Press(app, 'P', Win.Alt);
        That("the projects appear without git", Wait(() => Projects(app).SequenceEqual(["src, solution folder, 2 projects", "App, library, net10.0", "Core, library, net10.0"])));
        That("the only view is the solution", HasButton(app, "Solution") && Find(app, ControlType.Button, n => n == "History") is null);

        ((ExpandCollapsePattern)ProjectRow(app, "App,").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        That("a project unfolds", Wait(() => Projects(app).Contains("Far, not read") && Projects(app).Contains("Projects, 2")));
        That("a screen reader hears that", ((ExpandCollapsePattern)ProjectRow(app, "App,").GetCurrentPattern(ExpandCollapsePattern.Pattern)).Current.ExpandCollapseState == ExpandCollapseState.Expanded);

        Write("work/Core/Core.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">{net10}<ItemGroup><PackageReference Include=\"New.One\" Version=\"1.2.3\" /></ItemGroup></Project>");
        Find(app, ControlType.Edit, n => n == "Find a project or package")!.SetFocus();
        ((ValuePattern)Find(app, ControlType.Edit, n => n == "Find a project or package")!.GetCurrentPattern(ValuePattern.Pattern)).SetValue("new.one");
        That("an added package is found", Wait(() => Projects(app).Contains("New.One, 1.2.3")));
        ((ValuePattern)Find(app, ControlType.Edit, n => n == "Find a project or package")!.GetCurrentPattern(ValuePattern.Pattern)).SetValue("");

        That("the tree is back", Wait(() => Projects(app).Contains("App, library, net10.0")));
        ProjectRow(app, "Core,").SetFocus();
        Win.Press(app, Enter);
        That("Enter opens a project", Shows(app, "Core"));
        That("which is marked", Wait(() => Projects(app).Any(p => p.StartsWith("Core,", StringComparison.Ordinal) && p.EndsWith("contains the open folder", StringComparison.Ordinal))));
        That("with its users", HasButton(app, "Used by App"));
        Click(app, "Back");
        That("and Back returns", Shows(app, "work"));
        That("nothing of the project ran", !System.IO.File.Exists(marker));
        That("the folder can be renamed", Wait(() =>
        {
            try
            {
                Directory.Move(work, work + "2");
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }, 3));
    }

    public void SolutionSpeed(string folder)
    {
        System.IO.File.WriteAllText(GitSettings, "");
        Directory.CreateDirectory(SettingsFolder);
        System.IO.File.WriteAllText(Path.Combine(SettingsFolder, "settings.json"), "{\"ShowPreviewPane\":true,\"PreviewPaneWidth\":450,\"PrefersSolution\":true}");
        var parent = Path.GetDirectoryName(folder)!;
        var app = Start(folder);
        bool IsShown() => Projects(app).Any(p => p.StartsWith("Area", StringComparison.Ordinal));
        That("the projects appear", Wait(() => IsShown(), 20));

        double Open(bool observe)
        {
            GoTo(app, parent);
            Shows(app, Path.GetFileName(parent));
            Thread.Sleep(300);
            Win.Press(app, 'L', Win.Control);
            Win.Type(app, folder);
            var watch = Stopwatch.StartNew();
            Win.PostMessageW(app, 0x100, 0x0D, 1);
            var longest = 0.0;
            while (observe && watch.Elapsed.TotalSeconds < 2)
            {
                longest = Math.Max(longest, Win.Delay(app));
                Thread.Sleep(1);
            }

            if (observe)
                return longest;
            Wait(() => IsShown());
            return watch.Elapsed.TotalMilliseconds;
        }

        double Watch(Action act, int milliseconds)
        {
            act();
            var (longest, watch) = (0.0, Stopwatch.StartNew());
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                longest = Math.Max(longest, Win.Delay(app));
                Thread.Sleep(1);
            }

            return longest;
        }

        Report("from the address to the projects", [.. Enumerable.Range(0, 7).Select(_ => Open(observe: false))]);
        Report("longest stall while loading", [.. Enumerable.Range(0, 7).Select(_ => Open(observe: true))]);
        Wait(() => IsShown());
        Find(app, ControlType.ListItem, n => n.StartsWith("Area", StringComparison.Ordinal))!.SetFocus();
        Report("stall per page while scrolling", [.. Enumerable.Range(0, 60).Select(i => Watch(() => Win.PostMessageW(app, 0x100, i / 20 % 2 == 0 ? PageDown : 0x21, 1), 30))]);
        var search = (ValuePattern)Find(app, ControlType.Edit, n => n == "Find a project or package")!.GetCurrentPattern(ValuePattern.Pattern);

        // Many projects match the last one, so that all of them are unfolded.
        Report("longest stall while searching", [.. new[] { "part1", "", "package07", "", "e", "", "package", "" }.Select(t => Watch(() => search.SetValue(t), 400))]);
        var project = Path.Combine(folder, "src", "P001", "P001.csproj");
        var text = System.IO.File.ReadAllText(project);
        Report("longest stall after a change on the disk", [.. Enumerable.Range(0, 6).Select(i => Watch(() => System.IO.File.WriteAllText(project, i == 5 ? text : text + $"<!-- {i} -->"), 700))]);
    }

    // Previews

    private static readonly string SourceFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private const string Drawing = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 90 60'><rect width='90' height='60' fill='teal'/><circle cx='45' cy='30' r='20' fill='gold'/></svg>";

    /// <summary>Real source code and real pages, longer than what a preview shows.</summary>
    private static (string Code, string Page) LongTexts()
    {
        string All(string folder, string pattern) => string.Join("\n\n", Directory.EnumerateFiles(Path.Combine(SourceFolder, folder), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains("\\obj\\") && !f.Contains("\\bin\\")).Order(StringComparer.Ordinal).Select(System.IO.File.ReadAllText));
        return (All("src", "*.cs"), All("docs", "*.md"));
    }

    private void ShowPreviews()
    {
        Directory.CreateDirectory(SettingsFolder);
        System.IO.File.WriteAllText(Path.Combine(SettingsFolder, "settings.json"), "{\"ShowPreviewPane\":true,\"PreviewPaneWidth\":450}");
    }

    private static bool ShowsCode(nint window, string beginning) => Find(window, ControlType.Document, _ => true) is { } code
        && code.TryGetCurrentPattern(ValuePattern.Pattern, out var value) && ((ValuePattern)value).Current.Value.StartsWith(beginning, StringComparison.Ordinal);

    private static bool ShowsText(nint window, string heading) => AutomationElement.FromHandle(window)
        .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, heading)) is not null;

    public void PreviewSpeed()
    {
        var (code, page) = LongTexts();
        File("work/1.txt", "one");
        File("work/2.cs", "// marker\n" + code);
        File("work/3.txt", "three");
        File("work/4.md", "# Marker\n\n" + page);
        File("work/5.txt", "five");
        File("work/6.svg", Drawing);
        Console.WriteLine($"code {code.Length >> 10} KB, page {page.Length >> 10} KB");
        var (first, later, stalls) = (new Dictionary<string, List<double>>(), new Dictionary<string, List<double>>(), new Dictionary<string, List<double>>());

        // Always from the plain text before it.
        double Next(nint window, Func<bool>? shown)
        {
            var watch = Stopwatch.StartNew();
            Win.PostMessageW(window, 0x100, Down, 1);
            if (shown is not null)
            {
                if (!Wait(shown))
                    throw new InvalidOperationException("The preview does not appear.");
                return watch.Elapsed.TotalMilliseconds;
            }

            var longest = 0.0;
            while (watch.Elapsed.TotalSeconds < 1)
            {
                longest = Math.Max(longest, Win.Delay(window));
                Thread.Sleep(1);
            }

            return longest;
        }

        for (var start = 0; start < 3; start++)
        {
            if (Directory.Exists(SettingsFolder))
                Directory.Delete(SettingsFolder, recursive: true);
            ShowPreviews();
            var app = Start(Path.Combine(root, "work"));
            Select(app, "1.txt");
            Wait(() => ShowsText(app, "one"));

            // The first start only measures stalls, because looking for the preview needs the UI thread as well. The last one
            // measures them again after a program has read the pages, as a screen reader does.
            for (var round = 0; round < start switch { 0 => 4, 1 => 1, _ => 6 }; round++)
            {
                var observe = start == 0 || round > 2;
                foreach (var (name, shown) in new (string, Func<bool>)[]
                {
                    ("code", () => ShowsCode(app, "// marker")), ("page", () => ShowsText(app, "Marker")),
                    ("drawing", () => Find(app, ControlType.Image, _ => true) is not null),
                })
                {
                    var time = Next(app, observe ? null : shown);
                    var list = observe ? stalls : round == 0 ? first : later;
                    var key = observe ? name + (start > 0 ? ", with a reader" : round == 0 ? ", first" : ", later") : name;
                    if (!list.TryGetValue(key, out var times))
                        list[key] = times = [];
                    times.Add(time);
                    if (observe && start > 0 && !Wait(shown))
                        throw new InvalidOperationException($"No preview of the {name}.");
                    if (name != "drawing")
                    {
                        Win.PostMessageW(app, 0x100, Down, 1);
                        if (start > 0)
                            Wait(() => ShowsText(app, name == "code" ? "three" : "five"));
                        Thread.Sleep(300);
                    }
                }

                Win.PostMessageW(app, 0x100, Home, 1);
                if (start > 0)
                    Wait(() => ShowsText(app, "one"));
                Thread.Sleep(300);
            }

            _app!.Refresh();
            Console.WriteLine($"private memory: {_app.PrivateMemorySize64 >> 20} MB");
            Win.PostMessageW(app, Win.Close, 0, 0);
            _app.WaitForExit(5000);
        }

        foreach (var (name, times) in first)
            Report($"first preview, {name}", times);
        foreach (var (name, times) in later)
            Report($"later preview, {name}", times);
        foreach (var (name, times) in stalls)
        {
            Report($"longest stall, {name}", times);
            That($"no stall of 50 ms, {name}", times.Max() < 50);
        }
    }

    public void PreviewKeys()
    {
        var (code, page) = LongTexts();
        const int count = 300;
        for (var i = 1; i <= count; i++)
        {
            // Different texts, so that nothing can be reused.
            var name = $"work/{i:000}";
            if (i % 3 == 0)
                File(name + ".md", $"# Page {i}\n\n" + page[(i * 100)..]);
            else if (i % 3 == 1)
                File(name + ".svg", Drawing);
            else
                File(name + ".cs", $"// code {i}\n" + code[(i * 100)..]);
        }

        ShowPreviews();
        var app = Start(Path.Combine(root, "work"));
        Select(app, "001.svg");
        That("the drawing is shown at first", Wait(() => Find(app, ControlType.Image, _ => true) is not null));

        // As fast as Windows repeats a key, and then with breaks that let every preview start.
        var fast = new List<double>();
        for (var i = 1; i < 200; i++)
        {
            Win.PostMessageW(app, 0x100, Down, 1);
            fast.Add(Win.Delay(app));
            Thread.Sleep(30);
        }

        var slow = new List<double>();
        for (var i = 200; i < count; i++)
        {
            Win.PostMessageW(app, 0x100, Down, 1);
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 160)
            {
                slow.Add(Win.Delay(app));
                Thread.Sleep(2);
            }
        }

        Report("stall per key, held", fast);
        Report("stall with a break after each key", slow);
        That("the list always answers within 50 ms", fast.Concat(slow).Max() < 50);
        That("the last file is shown", Wait(() => ShowsText(app, "Page 300")));
        That("the last file is selected", Items(app).Any(i => i.Current.Name == "300.md"
            && ((SelectionItemPattern)i.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected));

        // A plugin that did not end its work in time would be missing now.
        Win.PostMessageW(app, 0x100, Up, 1);
        That("source code is still shown", Wait(() => ShowsCode(app, "// code 299")));
        Win.PostMessageW(app, 0x100, Up, 1);
        That("drawings are still shown", Wait(() => Find(app, ControlType.Image, _ => true) is not null));
    }
}
