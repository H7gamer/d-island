// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.WIC;

namespace DIsland;

/// <summary>
/// Emojis in colour. WPF can't draw colour fonts and shows their outlines, so Direct2D draws each emoji to a
/// small picture. In a TextBlock the picture replaces the emoji; in a TextBox, which holds only text, it's
/// drawn over it (<see cref="EmojiOverlay"/>).
/// </summary>
internal static class EmojiText
{
    /// <summary>The picture's height above and below the baseline, in font sizes.</summary>
    internal const double Ascent = 1.05, Descent = 0.3;

    /// <summary>Emojis in every text box of the app.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(TextBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            var box = (TextBox)s;
            EmojiOverlay.Attach(box);
            box.IsVisibleChanged -= OnBoxVisible; // Loaded can come more than once
            box.IsVisibleChanged += OnBoxVisible;
        }));

    /// <summary>A box on a hidden page has no layout to draw by; it does after its first one.</summary>
    private static void OnBoxVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            ((TextBox)sender).Dispatcher.InvokeAsync(() => EmojiOverlay.Attach((TextBox)sender), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Shows <paramref name="text"/>. Its <see cref="TextBlock.Text"/> then lacks the emojis: don't read it back.</summary>
    public static void SetText(this TextBlock block, string? text)
    {
        block.Inlines.Clear(); // Text alone can look unchanged after a text with emojis
        if (!HasEmoji(text)) block.Text = text ?? "";
        else Fill(block.Inlines, text!, block);
    }

    /// <summary>The same for part of a TextBlock.</summary>
    public static void SetText(this Span span, string? text) => Fill(span.Inlines, text ?? "", span);

    /// <summary>For a new TextBlock: its text, with the emojis in colour.</summary>
    public static TextBlock WithEmoji(this TextBlock block)
    {
        block.SetText(block.Text);
        return block;
    }

    private static void Fill(InlineCollection inlines, string text, DependencyObject owner)
    {
        inlines.Clear();
        // A text cut short still draws the pictures of its hidden lines, over whatever is below it.
        DependencyObject? whole = owner;
        while (whole is not null and not TextBlock) whole = LogicalTreeHelper.GetParent(whole);
        if (whole is TextBlock block)
        {
            block.ClipToBounds = true;
            block.SizeChanged -= OnSizeChanged;
            block.SizeChanged += OnSizeChanged;
            block.Dispatcher.InvokeAsync(() => HidePastCut(block), System.Windows.Threading.DispatcherPriority.Loaded); // once it's laid out
        }

        var plain = 0;
        foreach (var (start, length) in Find(text))
        {
            var size = TextElement.GetFontSize(owner);
            if (Draw(text.Substring(start, length), size) is not { } picture) continue; // stays an outline
            if (start > plain) inlines.Add(new Run(text[plain..start]));
            plain = start + length;
            inlines.Add(new InlineUIContainer(new Image
            {
                Source = picture,
                Width = picture.Width,
                Height = picture.Height,
                Margin = new Thickness(0, 0, 0, -Descent * size), // onto the baseline, without a taller line
            }) { BaselineAlignment = BaselineAlignment.Baseline });
        }
        if (plain < text.Length) inlines.Add(new Run(text[plain..]));
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => HidePastCut((TextBlock)sender);

    /// <summary>WPF piles the pictures from the part of a line that "…" stands for on top of the "…": hides them.</summary>
    private static void HidePastCut(TextBlock block)
    {
        if (block.TextTrimming == TextTrimming.None || block.ActualWidth <= 0) return;
        var pictures = Pictures(block.Inlines).ToList();
        if (pictures.Count == 0) return;

        // The same text without a limit says whether this one is cut.
        var full = Like(block);
        full.TextWrapping = block.TextWrapping;
        Copy(block.Inlines, full.Inlines);
        var wraps = block.TextWrapping != TextWrapping.NoWrap;
        full.Measure(new Size(wraps ? block.ActualWidth : double.PositiveInfinity, double.PositiveInfinity));
        var cut = wraps ? full.DesiredSize.Height > block.ActualHeight + 1 : full.DesiredSize.Width > block.ActualWidth + 0.5;

        var dots = Like(block);
        dots.Text = "…";
        dots.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        foreach (var picture in pictures)
        {
            var place = picture.IsDescendantOf(block)
                ? picture.TransformToAncestor(block).TransformBounds(new Rect(picture.RenderSize)) : Rect.Empty;
            // Only the last line has the dots, and what's shown on it ends before them.
            var lastLine = place.Bottom > block.ActualHeight - dots.DesiredSize.Height / 2;
            picture.Opacity = cut && lastLine && place.Right > block.ActualWidth - dots.DesiredSize.Width + 0.5 ? 0 : 1;
        }
    }

    private static IEnumerable<Image> Pictures(InlineCollection inlines) => inlines.SelectMany(i => i switch
    {
        InlineUIContainer { Child: Image picture } => new[] { picture },
        Span span => Pictures(span.Inlines),
        _ => Enumerable.Empty<Image>(),
    });

    private static TextBlock Like(TextBlock block) => new()
    {
        FontFamily = block.FontFamily, FontSize = block.FontSize, FontWeight = block.FontWeight, FontStyle = block.FontStyle, FontStretch = block.FontStretch,
    };

    private static void Copy(InlineCollection from, InlineCollection to)
    {
        foreach (var inline in from)
            if (inline is Span span) Copy(span.Inlines, to);
            else if (inline is InlineUIContainer { Child: Image picture })
                to.Add(new InlineUIContainer(new Border { Width = picture.Width, Height = picture.Height, Margin = picture.Margin }) { BaselineAlignment = BaselineAlignment.Baseline });
            else if (inline is Run run)
                to.Add(new Run(run.Text) { FontFamily = run.FontFamily, FontSize = run.FontSize, FontWeight = run.FontWeight, FontStyle = run.FontStyle });
            else if (inline is LineBreak) to.Add(new LineBreak());
    }

    // ---- finding them

    public static bool HasEmoji(string? text) => text is not null && Find(text).Any();

    /// <summary>Whole emojis: a family or a skin tone is several characters that belong together.</summary>
    public static IEnumerable<(int Start, int Length)> Find(string text)
    {
        if (text.All(c => c < 0x2000)) yield break; // nearly every text (keycaps have a U+20E3)
        for (var i = 0; i < text.Length;)
        {
            var length = StringInfo.GetNextTextElementLength(text, i);
            if (IsEmoji(text.AsSpan(i, length))) yield return (i, length);
            i += length;
        }
    }

    private static bool IsEmoji(ReadOnlySpan<char> cluster)
    {
        if (cluster.Contains('\uFE0E')) return false; // asks for the plain form
        if (cluster.Contains('\uFE0F') || cluster.Contains('\u20E3')) return true;
        foreach (var rune in cluster.EnumerateRunes())
            // Flags (1F1E6-1F1FF) stay text: Windows' font has only their letters.
            return rune.Value is (>= 0x1F000 and < 0x1F100) or 0x1F18E or (>= 0x1F191 and <= 0x1F19A) or (>= 0x1F200 and <= 0x1FAFF)
                || Shown.Contains((char)Math.Min(rune.Value, 0xFFFF));
        return false;
    }

    /// <summary>The older symbols that are emojis on their own, plus the heart, which often comes without its marker.</summary>
    private const string Shown = "\u231A\u231B\u23E9\u23EA\u23EB\u23EC\u23F0\u23F3\u25FD\u25FE\u2614\u2615\u2648\u2649\u264A\u264B\u264C\u264D\u264E\u264F" +
        "\u2650\u2651\u2652\u2653\u267F\u2693\u26A1\u26AA\u26AB\u26BD\u26BE\u26C4\u26C5\u26CE\u26D4\u26EA\u26F2\u26F3\u26F5\u26FA\u26FD\u2705\u270A\u270B" +
        "\u2728\u274C\u274E\u2753\u2754\u2755\u2757\u2764\u2795\u2796\u2797\u27B0\u27BF\u2B1B\u2B1C\u2B50\u2B55";

    // ---- drawing them

    private const double Sharpness = 3; // pixels per unit: enough for 200% scaling at 150% size

    private static readonly Dictionary<(string, double), BitmapSource?> Cache = new();
    private static ID2D1Factory? _direct2D;
    private static IDWriteFactory? _directWrite;
    private static IWICImagingFactory? _imaging;

    /// <summary>One emoji at a font size, or null if it can't be drawn (UI thread).</summary>
    internal static BitmapSource? Draw(string emoji, double fontSize)
    {
        if (Cache.TryGetValue((emoji, fontSize), out var known)) return known;
        if (Cache.Count >= 150) Cache.Clear();
        BitmapSource? picture = null;
        try
        {
            _direct2D ??= D2D1.D2D1CreateFactory<ID2D1Factory>();
            _directWrite ??= DWrite.DWriteCreateFactory<IDWriteFactory>();
            _imaging ??= new IWICImagingFactory();
            using var format = _directWrite.CreateTextFormat("Segoe UI Emoji", Vortice.DirectWrite.FontWeight.Normal,
                Vortice.DirectWrite.FontStyle.Normal, (float)fontSize);
            using var layout = _directWrite.CreateTextLayout(emoji, format, 1000, 1000);
            var width = layout.Metrics.WidthIncludingTrailingWhitespace;
            var baseline = layout.LineMetrics[0].Baseline;
            var (w, h) = ((int)Math.Ceiling(width * Sharpness), (int)Math.Ceiling((Ascent + Descent) * fontSize * Sharpness));
            using var bitmap = _imaging.CreateBitmap((uint)w, (uint)h, Vortice.WIC.PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
            // Software: the graphics driver would cost ~100 MB (MemorySaver).
            using var target = _direct2D.CreateWicBitmapRenderTarget(bitmap, new RenderTargetProperties
            {
                Type = RenderTargetType.Software,
                DpiX = (float)(96 * Sharpness),
                DpiY = (float)(96 * Sharpness),
            });
            using var white = target.CreateSolidColorBrush(new Vortice.Mathematics.Color4(1, 1, 1, 1)); // the few that aren't coloured
            target.BeginDraw();
            target.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
            target.DrawTextLayout(new System.Numerics.Vector2(0, (float)(Ascent * fontSize) - baseline), layout, white, DrawTextOptions.EnableColorFont);
            target.EndDraw().CheckError();
            var pixels = new byte[w * h * 4];
            bitmap.CopyPixels((uint)(w * 4), pixels);
            picture = BitmapSource.Create(w, h, 96 * Sharpness, 96 * Sharpness, PixelFormats.Pbgra32, null, pixels, w * 4);
            picture.Freeze();
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
        return Cache[(emoji, fontSize)] = picture;
    }
}

/// <summary>Colour emojis over a text box's own: cuts the outlines out of its text and draws the pictures there.</summary>
internal sealed class EmojiOverlay : Adorner
{
    private readonly TextBox _box;
    private readonly FrameworkElement _text;

    public static void Attach(TextBox box)
    {
        // The text itself is inside the box's scroller, whose own layer clips the pictures as they scroll.
        if (Find<ScrollContentPresenter>(box) is not { Content: FrameworkElement text } scroller) return;
        if (AdornerLayer.GetAdornerLayer(text) is not { } layer) return;
        if (layer.GetAdorners(text)?.OfType<EmojiOverlay>().FirstOrDefault() is { } attached) attached.Update(); // shown again
        else layer.Add(new EmojiOverlay(box, text));
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }

    private EmojiOverlay(TextBox box, FrameworkElement text) : base(text)
    {
        _box = box;
        _text = text;
        IsHitTestVisible = false;
        box.TextChanged += (_, _) => Update();
        box.SizeChanged += (_, _) => Update();
        box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Update()));
        Update();
    }

    /// <summary>After the layout that the change causes: the characters' places come from it.</summary>
    private void Update()
    {
        if (!EmojiText.HasEmoji(_box.Text))
        {
            if (_text.Clip is null) return;
            _text.Clip = null;
            InvalidateVisual();
            return;
        }
        Dispatcher.InvokeAsync(InvalidateVisual, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var text = _box.Text;
        if (!EmojiText.HasEmoji(text) || !_box.IsVisible) return;
        var toText = _box.TransformToDescendant(_text);
        var size = _box.FontSize;
        var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var (start, length) in EmojiText.Find(text))
        {
            var from = _box.GetRectFromCharacterIndex(start);
            var to = _box.GetRectFromCharacterIndex(start + length - 1, trailingEdge: true);
            if (from.IsEmpty || to.IsEmpty || to.X <= from.X || Math.Abs(to.Y - from.Y) > 1) continue; // out of sight
            if (EmojiText.Draw(text.Substring(start, length), size) is not { } picture) continue;
            var place = toText.TransformBounds(new Rect(from.TopLeft, to.BottomRight));
            holes.Children.Add(new RectangleGeometry(place));
            var top = place.Top + (place.Height - picture.Height) / 2;
            drawing.DrawImage(picture, new Rect(place.Left + (place.Width - picture.Width) / 2, top, picture.Width, picture.Height));
        }
        var all = new RectangleGeometry(new Rect(-10, -10, _text.ActualWidth + 20, Math.Max(_text.ActualHeight, _box.ActualHeight) + 20));
        _text.Clip = holes.Children.Count == 0 ? null : new CombinedGeometry(GeometryCombineMode.Exclude, all, holes);
    }
}
