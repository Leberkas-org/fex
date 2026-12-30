using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Tabs;
using Fex.Core.Files;

namespace Fex.App.Files;

/// <summary>Column headers of the details view: click to sort, drag to reorder, drag or double-click an edge to resize.</summary>
public sealed class DetailsHeader : Canvas
{
    public const double HeaderHeight = 28;
    private const double EdgeWidth = 8, DragDistance = 6;

    private readonly Func<SortColumn, double> _fit;
    private TabViewModel? _tab;
    private double _sideOffset;

    /// <param name="fit">Width at which a column shows all items completely.</param>
    public DetailsHeader(Func<SortColumn, double> fit)
    {
        _fit = fit;
        Height = HeaderHeight;
        ClipToBounds = true;
        this[!BackgroundProperty] = this.GetResourceObservable("FexContent").ToBinding();
    }

    public TabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (_tab is not null)
                _tab.ViewChanged -= Rebuild;
            _tab = value;
            if (_tab is not null)
                _tab.ViewChanged += Rebuild;
            Rebuild();
        }
    }

    public double SideOffset
    {
        set
        {
            if (_sideOffset == value)
                return;
            _sideOffset = value;
            Place();
        }
    }

    private void Rebuild()
    {
        if (_tab is null)
        {
            Children.Clear();
            return;
        }

        // While an edge is dragged, its control must stay in place, or the drag would end.
        var columns = DetailsColumns.Of(_tab.View);
        if (Children.OfType<HeaderCell>().Select(c => c.Column).SequenceEqual(columns.Select(c => c.Column)))
        {
            foreach (var cell in Children.OfType<HeaderCell>())
                cell.ShowSort(_tab.View);
        }
        else
        {
            Children.Clear();
            foreach (var column in columns)
            {
                var cell = new HeaderCell(this, column.Column);
                cell.ShowSort(_tab.View);
                Children.Add(cell);
            }

            foreach (var column in columns)
                Children.Add(new Edge(this, column.Column));
        }

        Place();
    }

    private void Place()
    {
        if (_tab is null)
            return;
        var x = -_sideOffset;
        foreach (var column in DetailsColumns.Of(_tab.View))
        {
            var cell = Children.OfType<HeaderCell>().Single(c => c.Column == column.Column);
            SetLeft(cell, x);
            cell.Width = column.Width;
            x += column.Width;
            SetLeft(Children.OfType<Edge>().Single(c => c.Column == column.Column), x - EdgeWidth / 2);
        }
    }

    private double WidthOf(SortColumn column) => DetailsColumns.Of(_tab!.View).Single(c => c.Column == column).Width;

    /// <summary>Position among the columns for a dragged column.</summary>
    private int IndexAt(double x)
    {
        var right = -_sideOffset;
        var columns = DetailsColumns.Of(_tab!.View);
        for (var i = 0; i < columns.Count; i++)
        {
            right += columns[i].Width;
            if (x < right)
                return i;
        }

        return columns.Count - 1;
    }

    internal sealed class HeaderCell : Border
    {
        private readonly DetailsHeader _header;
        private readonly TextBlock _arrow;
        private Point? _pressed;
        private bool _dragging;

        public HeaderCell(DetailsHeader header, SortColumn column)
        {
            _header = header;
            Column = column;
            Height = HeaderHeight;
            Padding = new Thickness(column == SortColumn.Name ? 10 : 6, 0, 6, 0);
            BorderThickness = new Thickness(0, 0, 1, 1);
            this[!BorderBrushProperty] = this.GetResourceObservable("FexLine").ToBinding();
            Background = Brushes.Transparent;

            var title = new TextBlock
            {
                Text = DetailsColumns.Title(column),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _arrow = new TextBlock
            {
                FontFamily = Ui.IconFont,
                FontSize = 8,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 0, 0),
                IsHitTestVisible = false,
            };
            Child = new Panel { Children = { title, _arrow } };
            AutomationProperties.SetName(this, DetailsColumns.Title(column));
            AutomationProperties.SetControlTypeOverride(this, Avalonia.Automation.Peers.AutomationControlType.HeaderItem);
        }

        public SortColumn Column { get; }

        public void ShowSort(Core.Settings.FolderView view)
        {
            _arrow.Text = view.SortColumn != Column ? "" : view.Descending ? "\uE70D" : "\uE70E";
            AutomationProperties.SetItemStatus(
                this, view.SortColumn != Column ? "" : view.Descending ? "Sorted descending" : "Sorted ascending");
        }

        protected override void OnPointerEntered(PointerEventArgs e)
        {
            base.OnPointerEntered(e);
            this[!BackgroundProperty] = this.GetResourceObservable("FexHover").ToBinding();
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            Background = Brushes.Transparent;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                _pressed = e.GetPosition(_header);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_pressed is not { } pressed)
                return;
            var delta = e.GetPosition(_header).X - pressed.X;
            _dragging |= Math.Abs(delta) >= DragDistance;
            if (!_dragging)
                return;
            RenderTransform = new TranslateTransform(delta, 0);
            ZIndex = 1;
            Opacity = 0.7;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_pressed is null)
                return;
            var dragged = _dragging;
            End();
            if (_header._tab is not { } tab)
                return;
            if (dragged)
                tab.SetView(DetailsColumns.Move(tab.View, Column, _header.IndexAt(e.GetPosition(_header).X)));
            else
                tab.SortBy(Column);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            End();
        }

        private void End()
        {
            _pressed = null;
            _dragging = false;
            RenderTransform = null;
            ZIndex = 0;
            Opacity = 1;
        }
    }

    internal sealed class Edge : Border
    {
        private readonly DetailsHeader _header;
        private (double X, double Width)? _start;

        public Edge(DetailsHeader header, SortColumn column)
        {
            _header = header;
            Column = column;
            Width = EdgeWidth;
            Height = HeaderHeight;
            Background = Brushes.Transparent;
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
        }

        public SortColumn Column { get; }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            e.Handled = true;
            if (_header._tab is not { } tab || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2)
                tab.SetView(DetailsColumns.Resize(tab.View, Column, _header._fit(Column)));
            else
                _start = (e.GetPosition(_header).X, _header.WidthOf(Column));
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_start is { } start && _header._tab is { } tab)
                tab.SetView(DetailsColumns.Resize(tab.View, Column, start.Width + e.GetPosition(_header).X - start.X));
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _start = null;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _start = null;
        }
    }
}
