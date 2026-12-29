using Avalonia;
using Fex.App.Windows;

namespace Fex.App.Tabs;

/// <summary>
/// Drags one tab as Chrome does: within its strip it changes places, outside it becomes a window that follows the
/// pointer, and over the strip of another window a marker shows where it would be inserted. All positions are
/// physical screen pixels, so displays with different scaling need no special treatment.
/// </summary>
public sealed class TabDrag
{
    private const int StartDistance = 6, LeaveDistance = 24;

    private readonly WindowManager _windows;
    private readonly ExplorerWindow _origin;
    private readonly TabViewModel _tab;
    private readonly PixelPoint _start;
    private readonly PixelPoint _startWindow;
    private readonly int _startIndex;
    private readonly Point _grip;
    private readonly bool _wasOnlyTab;
    private bool _started;
    private ExplorerWindow? _floating;
    private ExplorerWindow? _target;

    /// <param name="grip">Where on the tab it is held.</param>
    public TabDrag(WindowManager windows, ExplorerWindow origin, TabViewModel tab, PixelPoint pointer, Point grip)
    {
        _windows = windows;
        _origin = origin;
        _tab = tab;
        _start = pointer;
        _startWindow = origin.Position;
        _startIndex = origin.Tabs.IndexOf(tab);
        _grip = grip;
        _wasOnlyTab = origin.Tabs.All.Count == 1;
    }

    public void Move(PixelPoint pointer)
    {
        var delta = pointer - _start;
        if (!_started)
        {
            if (Math.Abs(delta.X) < StartDistance && Math.Abs(delta.Y) < StartDistance)
                return;
            _started = true;
            if (_wasOnlyTab)
                _floating = _origin;
        }

        if (_floating is null)
        {
            var strip = _origin.StripArea;
            var near = new PixelRect(
                strip.X - LeaveDistance, strip.Y - LeaveDistance, strip.Width + 2 * LeaveDistance, strip.Height + 2 * LeaveDistance);
            if (near.Contains(pointer))
            {
                _origin.Tabs.Move(_tab, _origin.Strip.IndexAt(_origin.Strip.PointToClient(pointer).X));
                return;
            }

            PullOut();
        }

        _floating!.Position = _wasOnlyTab ? _startWindow + delta : PositionUnder(pointer);
        ShowTarget(pointer);
    }

    public void Drop()
    {
        if (!_started)
            return;
        var index = _target?.Strip.MarkerIndex;
        ClearTarget(out var target);
        if (target is not null && index is not null)
        {
            _floating!.Tabs.Remove(_tab);
            target.Tabs.Add(_tab, index);
            _floating.CloseEmpty();
            target.Activate();
        }
        else
        {
            _floating?.Activate();
        }
    }

    public void Cancel()
    {
        if (!_started)
            return;
        ClearTarget(out _);
        if (_floating is null)
        {
            _origin.Tabs.Move(_tab, _startIndex);
        }
        else if (_wasOnlyTab)
        {
            _origin.Position = _startWindow;
        }
        else
        {
            _floating.Tabs.Remove(_tab);
            _origin.Tabs.Add(_tab, _startIndex);
            _floating.CloseEmpty();
            _origin.Activate();
        }
    }

    private void PullOut()
    {
        _origin.Tabs.Remove(_tab);
        _floating = _windows.OpenFloating(_tab, _origin);
    }

    /// <summary>Keeps the pointer on the tab where it was grabbed. A pulled out tab is the first one in its window.</summary>
    private PixelPoint PositionUnder(PixelPoint pointer)
    {
        var scale = _floating!.RenderScaling;
        return pointer - new PixelPoint((int)((_grip.X + 8) * scale), (int)((_grip.Y + 6) * scale));
    }

    private void ShowTarget(PixelPoint pointer)
    {
        var target = _windows.StripAt(pointer, except: _floating!);
        if (target != _target)
        {
            ClearTarget(out _);
            _target = target;
        }

        if (target is not null)
            target.Strip.MarkerIndex = target.Strip.InsertionIndex(target.Strip.PointToClient(pointer).X);
    }

    private void ClearTarget(out ExplorerWindow? target)
    {
        target = _target;
        if (_target is not null)
            _target.Strip.MarkerIndex = null;
        _target = null;
    }
}
