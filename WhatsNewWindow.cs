// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using DIsland.Services;

namespace DIsland;

/// <summary>
/// What changed in each version, shown once after D-Island updates (automatically or by running a
/// newer installer) and from Settings. Add an entry here for every release.
/// </summary>
public static class WhatsNew
{
    public sealed record Item(string Glyph, string Color, string Title, string Text);

    /// <summary>One page of a release's changes; the window shows its title above the items.</summary>
    public sealed record Page(string Title, IReadOnlyList<Item> Items);

    public sealed record Release(Version Version, IReadOnlyList<Page> Pages)
    {
        public Release(Version version, IReadOnlyList<Item> items) : this(version, new[] { new Page("", items) }) { }
    }

    public static readonly IReadOnlyList<Release> Releases = new[]
    {
        new Release(new Version(1, 6, 1), new[]
        {
            new Item("\uE896", "#FF30D158", "Download button",
                "Forgot to add a download button for picture packs and cutouts."),
        }),
        new Release(new Version(1, 6, 0), new[]
        {
            new Page("Music showcase", new[]
            {
                new Item("\uE8D6", "#FFFF375F", "A montage for every song",
                    "Full-screen lyrics that move with the song, over pictures of what it sings about. Switch it on in Settings > Music & Activities."),
                new Item("\uE790", "#FFBF5AF2", "Seven styles",
                    "Cinematic, Hype, Clean, Dreamy, Theatre, Cosmos and Collage."),
                new Item("\uE945", "#FFFFD60A", "Words that act",
                    "Over 600 word effects, and long notes stretch as they're sung."),
                new Item("\uE8B9", "#FF30D158", "Picture packs",
                    "The music showcase can use extra packs of photos and cutouts, which are separate downloads."),
            }),
            new Page("Lyrics", new[]
            {
                new Item("\uE90B", "#FF0A84FF", "Lyrics in the island",
                    "Line by line, or word by word for many songs. Click a line to jump there."),
                new Item("\uE774", "#FF64D2FF", "More sources",
                    "LRCLIB by default. Spotify, Apple Music and YouTube Music are optional and unofficial."),
            }),
            new Page("Two models of our own", new[]
            {
                new Item("\uE916", "#FFFF9F0A", "Learn when words are sung",
                    "Listens to a song in the music showcase and times its words for the next play."),
                new Item("\uE8E9", "#FFBF5AF2", "Large words",
                    "Picks the words that should stand out. Right-click a lyric line to choose your own."),
                new Item("\uE72E", "#FF30D158", "Private and experimental",
                    "Both are off by default and run on your PC. They can get things wrong."),
            }),
            new Page("The island", new[]
            {
                new Item("\uE713", "#FF0A84FF", "PC Settings",
                    "Change many Windows settings from the island."),
                new Item("\uEA8F", "#FFFF9F0A", "Notifications only in the island",
                    "Turn off Windows' own pop-ups. In Settings > Pages."),
                new Item("\uE710", "#FF30D158", "Also new",
                    "VLC support, alert sounds, emojis in color and steadier glass."),
            }),
            new Page("One last thing", new[]
            {
                new Item("\uE946", "#FFFFD60A", "Not perfect",
                    "The music showcase and its models aren't perfect, and probably never will be."),
                new Item("\uE898", "#FF64D2FF", "Your own montages",
                    "The author is currently working on a way for you to upload your own, for yourself or for everyone."),
            }),
        }),
        new Release(new Version(1, 5, 0), new[]
        {
            new Item("\uE790", "#FF64D2FF", "New Liquid Glass",
                "The Refractive style bends what's behind the island like a real lens, with light that follows the pointer and a soft give when you press."),
            new Item("\uE8D2", "#FFBF5AF2", "Buttons and fonts",
                "Five button styles, including Liquid Glass, and any font you like, even from a file. In Settings > Appearance."),
            new Item("\uE765", "#FF0A84FF", "Copilot key",
                "Let it open your apps in the island, or one app you choose. In Settings > System."),
            new Item("\uE950", "#FF30D158", "Lighter",
                "Uses much less memory: usually under 85 MB."),
            new Item("\uE90F", "#FFFF9F0A", "More reliable",
                "Safer saving of settings and notes, and fixes for the calendar, alarms, shelf and motion artwork."),
        }),
        new Release(new Version(1, 4, 1), new[]
        {
            new Item("\uE8D6", "#FF64D2FF", "Smoother second activity",
                "When the island closes, the bubble now waits for it instead of flashing up large over the card."),
            new Item("\uEB51", "#FFFF375F", "Thank you",
                "To @HogdumerXD, @Abdul518-web and @V1i2c, whose GitHub reports led to the fixes and ideas in 1.3 and 1.4."),
        }),
        new Release(new Version(1, 4, 0), new[]
        {
            new Item("\uE740", "#FF0A84FF", "Two sizes",
                "Size the island you always see and the card that opens on hover separately, in Settings > Appearance. " +
                "Suggested by @V1i2c."),
        }),
        new Release(new Version(1, 3, 1), new[]
        {
            new Item("\uEA8F", "#FF30D158", "Notifications on Windows 10",
                "Setting up notifications now works on Windows 10. Run it again from Settings > Pages. " +
                "Reported by @HogdumerXD."),
            new Item("\uE9E9", "#FF0A84FF", "Controls page fits",
                "The page no longer cuts off its bottom row when the brightness slider appears."),
        }),
        new Release(new Version(1, 3, 0), new[]
        {
            new Item("", "#FF30D158", "A better music card",
                "Drag the bar to scrub (suggested by @Abdul518-web), set the volume on the card, and pick a " +
                "Line, Thick or Wave bar."),
            new Item("", "#FF0A84FF", "Controls page",
                "Volume, brightness, mic, Do Not Disturb, Snip, Lock, Wi-Fi and Bluetooth."),
            new Item("", "#FFFF9F0A", "Buttons on alerts",
                "Add a minute to a timer, snooze an alarm or reminder, or join a meeting."),
            new Item("", "#FFBF5AF2", "New Settings",
                "Pages by topic, search, one-click looks and a live preview of the island."),
            new Item("", "#FF64D2FF", "Glass that fits in",
                "Follows Windows' effects and High contrast, with new Tinted and Refractive looks."),
            new Item("", "#FFFFD60A", "Motion",
                "Fluid, Balanced or Battery saver, and a bubble that splits off like a drop."),
        }),
        new Release(new Version(1, 2, 1), new[]
        {
            new Item("", "#FF30D158", "Updates install by themselves",
                "A downloaded update now installs within seconds of the island being free, instead of " +
                "waiting up to 10 minutes. Settings > Updates shows what it's waiting for."),
        }),
        new Release(new Version(1, 2, 0), new[]
        {
            new Item("", "#FF30D158", "To-Do list",
                "A new page for quick tasks. Type, press Enter, tick them off. Saved on this PC."),
            new Item("", "#FFFFD60A", "Notes",
                "A scratch pad in the island that saves as you type. Press Esc to give the keyboard back."),
            new Item("", "#FF64D2FF", "Smoother animations",
                "Switching between Dynamic Island and notch now morphs, and hiding or showing the island " +
                "shrinks it into the top edge and back."),
            new Item("", "#FF5AC8FA", "Your town in Weather",
                "With \"My location\", the weather page now shows where you are instead of \"My location\"."),
            new Item("", "#FFFF9F0A", "Hide shortcut works everywhere",
                "If another app already uses the shortcut, D-Island still responds to it, and Settings tells you."),
            new Item("", "#FFBF5AF2", "What's new",
                "This window, after every update. Find it again in Settings > Updates."),
        }),
    };

    /// <summary>Releases newer than <paramref name="since"/> up to this version, newest first.</summary>
    public static IReadOnlyList<Release> Since(Version? since) =>
        Releases.Where(r => (since is null || r.Version > since) && r.Version <= UpdateService.CurrentVersion)
            .OrderByDescending(r => r.Version)
            .ToList();
}

/// <summary>A small dark card in the island's style; built in code like Settings.</summary>
public sealed class WhatsNewWindow : Window
{
    private static readonly Brush Secondary = Frozen(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));

    public WhatsNewWindow(IReadOnlyList<WhatsNew.Release> releases, Version? updatedFrom)
    {
        Title = "What's new in D-Island";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        Icon = null;

        var content = new StackPanel { Margin = new Thickness(26, 24, 26, 22) };

        // Header: the island itself, then the title.
        var pill = new Grid { Width = 92, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
        pill.Children.Add(new Border { CornerRadius = new CornerRadius(15), Background = Brushes.Black, BorderBrush = Frozen(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) });
        pill.Children.Add(new Ellipse
        {
            Width = 9, Height = 9, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0),
            Fill = Frozen(Color.FromRgb(0x30, 0xD1, 0x58)),
        });
        content.Children.Add(pill);

        var current = UpdateService.CurrentVersion;
        content.Children.Add(new TextBlock
        {
            Text = updatedFrom is null ? "What's new in D-Island" : "D-Island is up to date",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 16, 0, 0),
        });
        content.Children.Add(new TextBlock
        {
            Text = updatedFrom is null ? $"Version {current}" : $"Updated from {updatedFrom} to {current}. Here's what's new:",
            Foreground = Secondary,
            Margin = new Thickness(0, 4, 0, 8),
        });

        // The newest version, and others that came with several pages, page by page; the rest share a last page that scrolls. All pages are
        // laid out at once, so the window keeps its size when they change.
        var pages = new List<ScrollViewer>();
        var stack = new Grid();
        void AddPage(StackPanel list)
        {
            var scroller = new ScrollViewer
            {
                Content = list,
                MaxHeight = 420,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Focusable = false,
                Visibility = pages.Count == 0 ? Visibility.Visible : Visibility.Hidden,
            };
            // Keep the text clear of the scroll bar when it shows.
            scroller.ScrollChanged += (_, _) =>
                list.Margin = new Thickness(0, list.Margin.Top, scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 12 : 0, list.Margin.Bottom);
            pages.Add(scroller);
            stack.Children.Add(scroller);
        }
        static TextBlock Heading(string text) => new()
        {
            Text = text.ToUpperInvariant(),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Secondary,
            Margin = new Thickness(0, 12, 0, 0),
        };
        var paged = releases.Where((r, i) => i == 0 || r.Pages.Count > 1).ToList();
        foreach (var (release, page) in paged.SelectMany(r => r.Pages.Select(p => (r, p))))
        {
            var list = new StackPanel();
            var version = releases.Count > 1 ? $"Version {release.Version}" : "";
            if (page.Title.Length + version.Length > 0) list.Children.Add(Heading(string.Join("  ·  ", new[] { version, page.Title }.Where(t => t.Length > 0))));
            foreach (var item in page.Items) list.Children.Add(ItemRow(item));
            AddPage(list);
        }
        if (releases.Count > paged.Count)
        {
            var earlier = new StackPanel();
            foreach (var release in releases.Except(paged))
            {
                earlier.Children.Add(Heading($"Version {release.Version}"));
                foreach (var item in release.Pages.SelectMany(p => p.Items)) earlier.Children.Add(ItemRow(item));
            }
            AddPage(earlier);
        }
        content.Children.Add(stack);

        var notes = new Button { Style = (Style)Application.Current.FindResource("ChipButton"), Content = "Release notes", Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left };
        notes.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    $"https://github.com/{UpdateService.Repository}/releases/tag/v{current}") { UseShellExecute = true });
            }
            catch (Exception) { /* no browser */ }
        };
        var ok = new Button
        {
            Style = (Style)Application.Current.FindResource("ChipButton"),
            Content = "Got it",
            Padding = new Thickness(22, 7, 22, 7),
            Background = Frozen(Color.FromRgb(0x0A, 0x84, 0xFF)),
            Margin = new Thickness(8, 0, 0, 0),
            IsDefault = true,
        };
        var back = new Button { Style = (Style)Application.Current.FindResource("ChipButton"), Content = "Back", Margin = new Thickness(0) };
        var place = new TextBlock { Foreground = Secondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var at = 0;
        void Show(int page)
        {
            at = Math.Clamp(page, 0, pages.Count - 1);
            for (var i = 0; i < pages.Count; i++) pages[i].Visibility = i == at ? Visibility.Visible : Visibility.Hidden;
            place.Text = $"{at + 1} of {pages.Count}";
            place.Visibility = pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            back.Visibility = at > 0 ? Visibility.Visible : Visibility.Collapsed;
            ok.Content = at < pages.Count - 1 ? "Next" : "Got it";
        }
        back.Click += (_, _) => Show(at - 1);
        ok.Click += (_, _) =>
        {
            if (at < pages.Count - 1) Show(at + 1);
            else Close();
        };
        Show(0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(place);
        right.Children.Add(back);
        right.Children.Add(ok);
        var buttons = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(notes);
        buttons.Children.Add(right);
        content.Children.Add(buttons);

        var card = new Border
        {
            CornerRadius = new CornerRadius(22),
            Background = Frozen(Color.FromRgb(0x1C, 0x1C, 0x1E)),
            BorderBrush = Frozen(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(16), // room for the shadow
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.5 },
            Child = content,
        };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        Content = card;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Left) Show(at - 1);
            else if (e.Key == Key.Right) Show(at + 1);
        };

        // Arrive like the island: a quick scale and fade.
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.94, 0.94);
        card.RenderTransform = scale;
        card.Opacity = 0;
        Loaded += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(260);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
        };
    }

    private static UIElement ItemRow(WhatsNew.Item item)
    {
        var color = (Color)ColorConverter.ConvertFromString(item.Color);
        var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());

        var badge = new Grid { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Top };
        badge.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Frozen(Color.FromArgb(0x2E, color.R, color.G, color.B)) });
        badge.Children.Add(new TextBlock
        {
            Style = (Style)Application.Current.FindResource("Glyph"),
            Text = item.Glyph,
            FontSize = 16,
            Foreground = Frozen(color),
        });
        row.Children.Add(badge);

        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        text.Children.Add(new TextBlock { Text = item.Text, Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
