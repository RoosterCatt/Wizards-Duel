using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>[2026-12-22] One line on top of whatever page of a run with others is shown: the host does not answer ("Not sent yet", and the page takes no clicks), or what was lost with the line.</summary>
internal sealed partial class MainWindow
{
    private string? _notice;                // said until then
    private DateTime _noticeUntil;
    private UIElement? _locked;             // the page that takes no clicks now
    private IInputElement? _hadKeys;
    private OnTop? _onTop;

    /// <summary>What it says; null = nothing.</summary>
    internal string? Banner { get; private set; }

    private void SyncBanner()
    {
        var page = Content as UIElement;
        string? waits = page is DuelScreen ? null : _lobby?.NotSentYet;         // a fight has its own words for a slow line
        if (_locked is { } was && (waits is null || !ReferenceEquals(was, page)))
        {
            was.IsEnabled = true;
            _locked = null;
            if (ReferenceEquals(was, page)) _hadKeys?.Focus();
        }
        if (waits is not null && _locked is null && page is not null)
        {
            _hadKeys = Keyboard.FocusedElement;
            _locked = page;
            page.IsEnabled = false;
        }
        Banner = waits ?? (_lobby is not null && _notice is not null && DateTime.UtcNow < _noticeUntil ? _notice : null);
        if (_onTop is { } old && (old.Words != Banner || !ReferenceEquals(old.AdornedElement, page)))
        {
            old.Layer.Remove(old);
            _onTop = null;
        }
        if (_onTop is null && Banner is { } words && page is not null && AdornerLayer.GetAdornerLayer(page) is { } layer) layer.Add(_onTop = new OnTop(page, layer, words));
    }

    private sealed class OnTop : Adorner
    {
        private readonly FrameworkElement _look;
        public AdornerLayer Layer { get; }
        public string Words { get; }

        public OnTop(UIElement page, AdornerLayer layer, string words) : base(page)
        {
            (Layer, Words, IsHitTestVisible) = (layer, words, false);
            _look = Sketch.TipLook(words);
            _look.HorizontalAlignment = HorizontalAlignment.Center;
            _look.VerticalAlignment = VerticalAlignment.Top;
            _look.Margin = new Thickness(0, 10, 0, 0);
            AddVisualChild(_look);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _look;

        protected override Size MeasureOverride(Size constraint)
        {
            _look.Measure(AdornedElement.RenderSize);
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _look.Arrange(new Rect(finalSize));
            return finalSize;
        }
    }
}
