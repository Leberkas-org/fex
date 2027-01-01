using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Fex.Core.StatusBar;
using Fex.Previews;

namespace Fex.App.Appearance;

/// <summary>
/// The colors of Explorer for the light, dark and contrast themes. Publishes them as resources named "Fex..." and
/// replaces them all when Windows changes its theme or accent color.
/// </summary>
public sealed partial class Palette
{
    private readonly Application _app;

    private Palette(Application app) => _app = app;

    public static Palette Current { get; private set; } = null!;

    /// <summary>Raised after all brushes have been replaced.</summary>
    public event Action? Changed;

    /// <summary>Title bar with the tabs.</summary>
    public IBrush Window { get; private set; } = Brushes.White;

    /// <summary>Active tab, address row and command bar.</summary>
    public IBrush Bar { get; private set; } = Brushes.White;

    public IBrush Content { get; private set; } = Brushes.White;
    public IBrush Input { get; private set; } = Brushes.White;
    public IBrush Text { get; private set; } = Brushes.Black;
    public IBrush SecondaryText { get; private set; } = Brushes.Gray;
    public IBrush DisabledText { get; private set; } = Brushes.Gray;
    public IBrush Line { get; private set; } = Brushes.LightGray;
    public IBrush Hover { get; private set; } = Brushes.LightGray;
    public IBrush Pressed { get; private set; } = Brushes.LightGray;
    public IBrush Selected { get; private set; } = Brushes.LightBlue;
    public IBrush SelectedText { get; private set; } = Brushes.Black;
    public IBrush Accent { get; private set; } = Brushes.Blue;
    public IBrush Error { get; private set; } = Brushes.Red;

    /// <summary>Links in documents. The accent color could be too close to the background.</summary>
    public IBrush Link { get; private set; } = Brushes.Blue;

    /// <summary>Text on <see cref="Accent"/>.</summary>
    public IBrush AccentText { get; private set; } = Brushes.White;

    /// <summary>Lines of a commit graph. They repeat if there are more lanes.</summary>
    public IReadOnlyList<IBrush> Lanes { get; private set; } = [Brushes.Blue];

    /// <param name="Text">On <paramref name="Background"/>.</param>
    /// <param name="Subtle">Text on <see cref="Bar"/>.</param>
    public sealed record SegmentBrushes(IBrush Background, IBrush Text, IBrush Subtle);

    private SegmentBrushes _calm = null!, _selection = null!, _branch = null!, _sync = null!, _running = null!, _changes = null!, _operation = null!, _conflicts = null!, _sessions = null!, _urgentSessions = null!;

    /// <summary>The part of a progress that is done. The text on it is that of the segment.</summary>
    public IBrush SegmentProgress { get; private set; } = Brushes.Teal;

    /// <summary>Marks of sessions that are at work or need the user. The accent color, changed as far as needed to be seen.</summary>
    public IBrush Claude { get; private set; } = Brushes.Purple;

    /// <summary>Mark of a session that has finished.</summary>
    public IBrush Finished { get; private set; } = Brushes.Green;

    /// <summary>In the status bar, teal is git, cream are changes, orange is unfinished, red needs the user and violet is Claude.</summary>
    /// <param name="isUrgent">A session needs the user.</param>
    public SegmentBrushes Segment(SegmentKind kind, bool isUrgent = false) => kind switch
    {
        SegmentKind.Sessions => isUrgent ? _urgentSessions : _sessions,
        SegmentKind.Selection => _selection,
        SegmentKind.Conflicts => _conflicts,
        SegmentKind.Operation => _operation,
        SegmentKind.Changes => _changes,
        SegmentKind.Progress => _running,
        SegmentKind.Sync => _sync,
        SegmentKind.Branch => _branch,
        _ => _calm,
    };

    private void SetSegments(uint calm, uint selection, uint selectionText, uint changes, uint changesText, uint git, uint orange)
    {
        var (teal, warm) = (Brush(git), Brush(orange));
        _calm = new(Brush(calm), Text, Text);
        _selection = new(Brush(selection), Brush(selectionText), Text);
        _branch = new(Brush(0xFF0D5C52), Brushes.White, teal);
        _sync = new(Brush(0xFF137A6B), Brushes.White, teal);
        _running = new(Brush(0xFF0A4A42), Brushes.White, teal);
        SegmentProgress = Brush(0xFF137A6B);
        _changes = new(Brush(changes), Brush(changesText), warm);
        _operation = new(Brush(0xFFFF6B3B), Brush(0xFF2B0D00), warm);
        _conflicts = new(Brush(0xFFC42B1C), Brushes.White, Error);
    }

    private void SetClaude(Color accent, uint violet, uint pale, uint paleText, uint finished)
    {
        (Claude, Finished) = (Visible(accent), Brush(finished));
        _sessions = new(Brush(pale), Brush(paleText), Brush(violet));
        _urgentSessions = new(Brush(0xFF5B3CC4), Brushes.White, Brush(violet));
    }

    /// <summary>For source code, in the order of <see cref="CodeStyle"/>.</summary>
    private IReadOnlyList<IBrush> _code = [];

    /// <summary>In contrast themes, states are shown with borders because colors are not enough.</summary>
    public bool IsContrast { get; private set; }

    public IBrush CodeBrush(CodeStyle style) => (int)style >= 0 && (int)style < _code.Count ? _code[(int)style] : Text;

    public static void Start(Application app)
    {
        Current = new Palette(app);
        if (app.PlatformSettings is { } platform)
        {
            Current.Apply(platform.GetColorValues());
            platform.ColorValuesChanged += (_, values) => Current.Apply(values);
        }
        else
        {
            Current.Apply(new PlatformColorValues());
        }
    }

    public void Apply(PlatformColorValues values)
    {
        IsContrast = values.ContrastPreference == ColorContrastPreference.High;
        var dark = values.ThemeVariant == PlatformThemeVariant.Dark;
        if (IsContrast)
            ApplyContrast();
        else if (dark)
            ApplyDark(values.AccentColor1);
        else
            ApplyLight(values.AccentColor1);

        // Stock controls such as menus and scroll bars follow the same choice.
        _app.RequestedThemeVariant = (IsContrast ? IsDark(Content) : dark) ? ThemeVariant.Dark : ThemeVariant.Light;
        Publish();
        Changed?.Invoke();
    }

    private void ApplyLight(Color accent)
    {
        Window = Brush(0xFFE8EBF0);
        Bar = Brush(0xFFF7F9FC);
        Content = Brush(0xFFFFFFFF);
        Input = Brush(0xFFFFFFFF);
        Text = Brush(0xFF1B1B1B);
        SecondaryText = Brush(0xFF5F5F5F);
        DisabledText = Brush(0xFFA0A0A0);
        Line = Brush(0xFFE3E5E8);
        Hover = Brush(0x0F000000);
        Pressed = Brush(0x18000000);
        Selected = Tint(accent, 0x38);
        SelectedText = Text;
        Accent = new ImmutableSolidColorBrush(accent);
        Error = Brush(0xFFC42B1C);
        Link = Brush(0xFF005A9E);
        Lanes = [Brush(0xFF0067C0), Brush(0xFFB14A00), Brush(0xFF287A3C), Brush(0xFF8A3FB0)];
        _code =
        [
            Brush(0xFF0000E0), Brush(0xFFA31515), Brush(0xFF9A4800), Brush(0xFF287A28),
            Brush(0xFF1B6B85), Brush(0xFF74531F), Brush(0xFF800000), Brush(0xFF0451A5),
        ];
        SetSegments(0xFFDDE1E7, 0xFFC6DCF0, 0xFF10304D, 0xFFFFDFBD, 0xFF4A2300, git: 0xFF0D6B5E, orange: 0xFFA83C10);
        SetClaude(accent, 0xFF5B3CC4, pale: 0xFFDCD3F5, paleText: 0xFF2E1C66, finished: 0xFF1F6B32);
        AccentText = TextOn(accent);
    }

    private void ApplyDark(Color accent)
    {
        Window = Brush(0xFF1C1F24);
        Bar = Brush(0xFF2A2D31);
        Content = Brush(0xFF191919);
        Input = Brush(0xFF1F2124);
        Text = Brush(0xFFFFFFFF);
        SecondaryText = Brush(0xFFC0C0C0);
        DisabledText = Brush(0xFF707070);
        Line = Brush(0xFF3A3D41);
        Hover = Brush(0x14FFFFFF);
        Pressed = Brush(0x24FFFFFF);
        Selected = Tint(accent, 0x70);
        SelectedText = Text;
        Accent = new ImmutableSolidColorBrush(accent);
        Error = Brush(0xFFFF99A4);
        Link = Brush(0xFF6CB0EA);
        Lanes = [Brush(0xFF4CC2FF), Brush(0xFFFFB067), Brush(0xFF7FD694), Brush(0xFFD9A2F5)];
        _code =
        [
            Brush(0xFF6CB0EA), Brush(0xFFDE9F85), Brush(0xFFC3DAB6), Brush(0xFF80B56C),
            Brush(0xFF4EC9B0), Brush(0xFFDCDCAA), Brush(0xFF6CB0EA), Brush(0xFF9CDCFE),
        ];
        SetSegments(0xFF454A51, 0xFF24567F, 0xFFFFFFFF, 0xFFFFF1E0, 0xFF3D1D00, git: 0xFF5FD0BA, orange: 0xFFFF9A73);
        SetClaude(accent, 0xFFB9A4FF, pale: 0xFF3D3066, paleText: 0xFFFFFFFF, finished: 0xFF7FD494);
        AccentText = TextOn(accent);
    }

    private void ApplyContrast()
    {
        const int window = 5, windowText = 8, highlight = 13, highlightText = 14, grayText = 17, hotlight = 26;
        Window = Bar = Content = Input = System(window);
        Text = SecondaryText = Line = System(windowText);
        DisabledText = System(grayText);
        Hover = Pressed = Brushes.Transparent;
        Selected = Accent = System(highlight);
        SelectedText = AccentText = System(highlightText);
        Lanes = [Text];
        _code = [];
        Error = Text;
        Link = System(hotlight);
        _calm = _selection = _branch = _sync = _running = _changes = _operation = _conflicts = _sessions = _urgentSessions = new(Bar, Text, Text);
        Claude = Finished = Text;
        SegmentProgress = Text;
    }

    private void Publish()
    {
        void Set(string name, IBrush brush) => _app.Resources["Fex" + name] = brush;
        Set(nameof(Window), Window);
        Set(nameof(Bar), Bar);
        Set(nameof(Content), Content);
        Set(nameof(Input), Input);
        Set(nameof(Text), Text);
        Set(nameof(SecondaryText), SecondaryText);
        Set(nameof(DisabledText), DisabledText);
        Set(nameof(Line), Line);
        Set(nameof(Hover), Hover);
        Set(nameof(Pressed), Pressed);
        Set(nameof(Selected), Selected);
        Set(nameof(SelectedText), SelectedText);
        Set(nameof(Accent), Accent);
        Set(nameof(AccentText), AccentText);
        Set(nameof(Error), Error);
    }

    /// <summary>The user can choose any accent color, so the better one of black and white is used.</summary>
    private static IImmutableSolidColorBrush TextOn(Color color)
        => Luminance(color) > 0.179 ? Brushes.Black : Brushes.White;

    private static double Luminance(Color color)
    {
        static double Linear(byte c) => c <= 10 ? c / 3294.6 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    /// <summary>Mixes the color with that of the text until it has enough contrast on every background.</summary>
    private ImmutableSolidColorBrush Visible(Color color)
    {
        var text = ((ISolidColorBrush)Text).Color;
        var backgrounds = new[] { Window, Bar, Content }.Select(b => Luminance(((ISolidColorBrush)b).Color)).ToList();
        for (var part = 0.0; ; part += 0.05)
        {
            byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * Math.Min(part, 1));
            var mixed = Color.FromRgb(Mix(color.R, text.R), Mix(color.G, text.G), Mix(color.B, text.B));
            var own = Luminance(mixed);
            if (part >= 1 || backgrounds.All(b => (Math.Max(own, b) + 0.05) / (Math.Min(own, b) + 0.05) >= 4.5))
                return new(mixed);
        }
    }

    private static bool IsDark(IBrush brush) =>
        brush is ISolidColorBrush { Color: var c } && c.R * 0.3 + c.G * 0.6 + c.B * 0.1 < 128;

    private static ImmutableSolidColorBrush Brush(uint color) => new(Color.FromUInt32(color));

    private static ImmutableSolidColorBrush Tint(Color color, byte alpha) => new(Color.FromArgb(alpha, color.R, color.G, color.B));

    private static ImmutableSolidColorBrush System(int index)
    {
        var color = GetSysColor(index);
        return new(Color.FromRgb((byte)color, (byte)(color >> 8), (byte)(color >> 16)));
    }

    [LibraryImport("user32")]
    private static partial uint GetSysColor(int index);
}
