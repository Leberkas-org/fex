using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Fex.App.Appearance;
using Fex.Core.Git;
using Fex.Core.Settings;

namespace Fex.App.Git;

/// <summary>
/// Pictures of commit authors, or their initials. Asks for pictures only while the user's setting allows it.
/// </summary>
public sealed class Portraits : IDisposable
{
    /// <summary>White text is readable on all of them.</summary>
    private static readonly IBrush[] Colors =
    [
        .. new uint[] { 0xFF7A4FB5, 0xFFA8480F, 0xFF20694A, 0xFF2F5FA8, 0xFFA5376B, 0xFF6B5B12, 0xFF1F6F78, 0xFF8C3B3B, 0xFF4F5B66, 0xFF4B4FA8 }
            .Select(c => new ImmutableSolidColorBrush(Color.FromUInt32(c))),
    ];

    private readonly Lazy<IAvatars> _avatars;
    private readonly SettingsStore _settings;
    private readonly Action<Action> _post;

    /// <summary>By address. Null while it loads or if there is none.</summary>
    private readonly Dictionary<string, Bitmap?> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _end = new();
    private bool _isOn;

    /// <param name="open">Called when pictures are first needed, or have to be deleted.</param>
    public Portraits(Func<IAvatars> open, SettingsStore settings, Action<Action> post)
    {
        _avatars = new Lazy<IAvatars>(open);
        _settings = settings;
        _post = post;
        _isOn = settings.Current.ProfilePictures == true;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>A picture has loaded, or all of them are gone.</summary>
    public event Action? Changed;

    /// <summary>Draws a round picture with a border.</summary>
    public void Draw(DrawingContext context, string name, string email, Point center, double radius, IBrush border)
    {
        var area = new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        var palette = Palette.Current;
        if (PictureOf(email) is { } picture)
        {
            using (context.PushGeometryClip(new EllipseGeometry(area)))
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(picture, area);
        }
        else
        {
            var text = new FormattedText(
                Initials(name), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, weight: FontWeight.SemiBold), radius * 0.85,
                palette.IsContrast ? palette.Text : Brushes.White);
            context.DrawEllipse(palette.IsContrast ? palette.Content : ColorOf(name, email), null, center, radius, radius);
            context.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
        }

        context.DrawEllipse(null, new Pen(border, 2), center, radius, radius);
    }

    private Bitmap? PictureOf(string email)
    {
        if (!_isOn || string.IsNullOrWhiteSpace(email))
            return null;
        if (!_pictures.TryGetValue(email, out var picture))
        {
            _pictures[email] = null;
            _ = Load(email);
        }

        return picture;
    }

    private async Task Load(string email)
    {
        var picture = await Task.Run(async () =>
        {
            try
            {
                return await _avatars.Value.Get(email, _end.Token) is { } data
                    ? Bitmap.DecodeToWidth(new MemoryStream(data), Avatars.Size)
                    : null;
            }
            catch (Exception)
            {
                // Damaged pictures fail in many ways. Initials do as well.
                return null;
            }
        });
        if (picture is null)
            return;
        _post(() =>
        {
            if (!_isOn)
                return;
            _pictures[email] = picture;
            Changed?.Invoke();
        });
    }

    private void OnSettingsChanged()
    {
        var isOn = _settings.Current.ProfilePictures == true;
        if (isOn == _isOn)
            return;
        _isOn = isOn;
        _pictures.Clear();
        if (!isOn)
        {
            var avatars = _avatars.Value;
            Task.Run(avatars.Clear);
        }

        Changed?.Invoke();
    }

    /// <summary>The first letters of the first and the last word.</summary>
    internal static string Initials(string name)
    {
        var words = name.Split([' ', '.', '_', '-', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => StringInfo.GetNextTextElement(w)).Where(w => char.IsLetterOrDigit(w, 0)).ToList();
        return words switch
        {
            [] => "?",
            [var only] => only.ToUpperInvariant(),
            _ => (words[0] + words[^1]).ToUpperInvariant(),
        };
    }

    /// <summary>The same for an author everywhere, so it depends on nothing but the author.</summary>
    internal static IBrush ColorOf(string name, string email)
    {
        var key = string.IsNullOrWhiteSpace(email) ? name : email;
        var hash = key.Trim().ToLowerInvariant().Aggregate(2166136261, (h, c) => (h ^ c) * 16777619);
        return Colors[(hash ^ hash >> 16) % (uint)Colors.Length];
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _end.Cancel();
    }
}
