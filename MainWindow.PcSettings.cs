// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DIsland.Services;

namespace DIsland;

/// <summary>The PC Settings page: Windows' settings, changed from the island (<see cref="PcSettings"/>).</summary>
public partial class MainWindow
{
    private readonly Dictionary<PcSetting, object?> _pcValues = new(); // as last read; null: this PC doesn't have it
    private PcSetting? _pcOpen;      // the choice whose options are showing
    private bool _pcAllPages;        // the full list of Windows' pages is showing
    private bool _pcReading;
    private bool _pcSliding;

    /// <summary>Reads every setting on a worker, then shows them. Called when the page opens and after a change.</summary>
    private async void RefreshPcSettings()
    {
        if (_pcReading) return;
        _pcReading = true;
        try
        {
            var values = await Task.Run(() => PcSettings.Direct.Select(s => (s, Value: ReadPcSetting(s))).ToList());
            foreach (var (setting, value) in values) _pcValues[setting] = value;
        }
        finally { _pcReading = false; }
        if (!_pcSliding) BuildPcSettings();
    }

    private static object? ReadPcSetting(PcSetting setting)
    {
        try
        {
            return setting switch
            {
                PcToggle t => t.Get(),
                PcChoice c => c.Get(),
                PcSlider s => s.Get(),
                PcList l => l.Get() is { Count: > 0 } items ? items : null,
                PcPicture => true,
                _ => null,
            };
        }
        catch (Exception) { return null; } // not on this PC, or not on this version of Windows
    }

    private async void ChangePcSetting(PcSetting setting, Action change)
    {
        try
        {
            if (setting.Group == "Connections") await PcSettings.AskForRadiosAsync();
            await Task.Run(change);
        }
        catch (Exception ex) when ((ex is AggregateException { InnerException: { } inner } ? inner : ex) is PcSettingException explained)
        {
            _pcMessage = explained.Message;
            RefreshPcSettings();
            return;
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            LeaveFor(setting.Uri); // Windows refused: its own page is where it can still be changed
            return;
        }
        if (setting is PcChoice { Keep: not null } trial) AskToKeep(trial);
        if (_page == ExpandedPage.PcSettings) RefreshPcSettings();
        else if (_page == ExpandedPage.Controls) UpdateControlsPage();
    }

    // ---- the Controls page's tiles for the same settings

    private string? _wifiName;

    /// <summary>Shows what's known at once, then asks Windows (the radios answer on a worker).</summary>
    private void UpdateRadioTiles()
    {
        Show();
        _ = Task.Run(() => new[] { "Wi-Fi", "Bluetooth" }.Select(PcToggleNamed).Select(s => (s, ReadPcSetting(s))).ToList())
            .ContinueWith(t =>
            {
                foreach (var (setting, value) in t.Result) _pcValues[setting] = value;
                Show();
            }, TaskScheduler.FromCurrentSynchronizationContext());

        void Show()
        {
            var blue = ((SolidColorBrush)FindResource("Blue")).Color;
            var wifi = _pcValues.GetValueOrDefault(PcToggleNamed("Wi-Fi")) as bool?;
            var bluetooth = _pcValues.GetValueOrDefault(PcToggleNamed("Bluetooth")) as bool?;
            WifiTileText.Text = _wifiName ?? (wifi == false ? "Off" : "Not connected");
            BluetoothTileText.Text = bluetooth switch { true => "On", false => "Off", null => "Not available" };
            SetTileActive(WifiTile, wifi == true, blue);
            SetTileActive(BluetoothTile, bluetooth == true, blue);
            foreach (var (tile, text) in new[] { (WifiTile, WifiTileText), (BluetoothTile, BluetoothTileText) })
                text.Foreground = _activeTiles.ContainsKey(tile) ? tile.Foreground : (Brush)FindResource("Secondary");
        }
    }

    private static PcToggle PcToggleNamed(string name) => (PcToggle)PcSettings.Direct.First(s => s.Name == name);

    /// <summary>A tile click: the opposite of what Windows says now, not of what the tile shows.</summary>
    private void TogglePcSetting(string name)
    {
        var setting = PcToggleNamed(name);
        ChangePcSetting(setting, () => setting.Set(!(setting.Get() ?? throw new InvalidOperationException($"{name} isn't available"))));
    }

    private void OnTileRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        LeaveFor((string)((Button)sender).Tag);
    }

    private void BuildPcSettings()
    {
        var words = PcSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Found(PcSetting s) => words.All(w => $"{s.Name} {s.Group} {s.Words}".Contains(w, StringComparison.CurrentCultureIgnoreCase));

        var offset = PcScroller.VerticalOffset;
        PcRows.Children.Clear();
        string? group = null;
        void Add(PcSetting setting)
        {
            if (setting.Group != group)
            {
                group = setting.Group;
                PcRows.Children.Add(new TextBlock
                {
                    Text = group,
                    FontSize = 11,
                    FontWeight = StrongWeight,
                    Foreground = (Brush)FindResource("Secondary"),
                    Margin = new Thickness(8, PcRows.Children.Count == 0 ? 2 : 10, 0, 3),
                });
            }
            PcRows.Children.Add(PcRow(setting, _pcValues.GetValueOrDefault(setting)));
        }

        if (_pcTrial is not null) PcRows.Children.Add(PcKeepRow());
        if (_pcMessage is { } message)
            PcRows.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 12,
                Foreground = (Brush)FindResource("Orange"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 4, 8, 4),
            });

        foreach (var setting in PcSettings.Direct)
            if (_pcValues.GetValueOrDefault(setting) is not null && Found(setting)) Add(setting);
        if (words.Length > 0 || _pcAllPages)
            foreach (var page in PcSettings.Pages.Where(Found)) Add(page);
        else if (_pcValues.Count > 0)
        {
            var all = new Button
            {
                Style = (Style)FindResource("ChipButton"),
                Content = "Show all Windows settings",
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 4),
            };
            all.Click += (_, _) => { _pcAllPages = true; BuildPcSettings(); };
            PcRows.Children.Add(all);
        }

        PcEmpty.Text = _pcValues.Count == 0 ? "Reading your settings…" : "Nothing found";
        PcEmpty.Visibility = PcRows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PcScroller.ScrollToVerticalOffset(offset);
        if (IsLoaded && _state.IsExpanded && _page == ExpandedPage.PcSettings) Render();
    }

    private FrameworkElement PcRow(PcSetting setting, object? value)
    {
        var secondary = (Brush)FindResource("Secondary");
        var row = new Grid { MinHeight = 36, Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        void Place(UIElement element, int column)
        {
            Grid.SetColumn(element, column);
            row.Children.Add(element);
        }
        Place(new TextBlock { Style = (Style)FindResource("Glyph"), Text = setting.Glyph, FontSize = 14, Foreground = secondary }, 0);
        Place(new TextBlock
        {
            Text = setting.Name,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = setting is PcSlider ? 170 : 300, // an app's name can be very long
        }, 1);

        FrameworkElement result = row;
        switch (setting)
        {
            case PcToggle toggle when value is bool on:
                Place(PcSwitch(on), 2);
                OnPcClick(row, () =>
                {
                    // Shown at once; reading it back corrects it if Windows disagrees.
                    if (_pcValues.ContainsKey(setting)) _pcValues[setting] = !on;
                    BuildPcSettings();
                    ChangePcSetting(setting, () => toggle.Set(!on));
                });
                break;

            case PcChoice choice when value is ValueTuple<IReadOnlyList<PcOption>, string?> (var options, var current):
                Place(new TextBlock
                {
                    Text = options.FirstOrDefault(o => o.Id == current)?.Name ?? (options.Count == 0 ? "Search" : "Choose"),
                    FontSize = 12,
                    Foreground = secondary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 10, 0),
                }, 2);
                OnPcClick(row, () => OpenPcRow(setting));
                if (_pcOpen != setting) break;
                if (choice.Load is not null)
                {
                    if (_pcLoaded is null)
                    {
                        result = new StackPanel { Children = { row, PcNote("Searching…") } };
                        break;
                    }
                    (options, current) = _pcLoaded.Value;
                    if (options.Count == 0)
                    {
                        result = new StackPanel { Children = { row, PcNote("Nothing found nearby") } };
                        break;
                    }
                }
                var chips = new WrapPanel { Margin = new Thickness(30, 0, 0, 6) };
                foreach (var option in options)
                {
                    var chip = new Button
                    {
                        Style = (Style)FindResource("ChipButton"),
                        Content = new TextBlock { Text = option.Name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 330 }.WithEmoji(),
                        Margin = new Thickness(4, 2, 2, 4),
                    };
                    if (option.Id == current)
                    {
                        chip.Background = (Brush)FindResource("Blue");
                        chip.Foreground = Brushes.White;
                    }
                    chip.Click += (_, _) =>
                    {
                        if (choice.NeedsPassword?.Invoke(option.Id) == true)
                        {
                            _pcPassword = option.Id;
                            BuildPcSettings();
                            return;
                        }
                        _pcOpen = null;
                        ChangePcSetting(setting, () => choice.Set(option.Id));
                    };
                    chips.Children.Add(chip);
                }
                var opened = new StackPanel { Children = { row, chips } };
                if (_pcPassword is { } network) opened.Children.Add(PcPasswordRow(choice, network));
                result = opened;
                break;

            case PcList when value is IReadOnlyList<PcItem> items:
                Place(PcDetail(items.Count.ToString()), 2);
                OnPcClick(row, () => OpenPcRow(setting));
                if (_pcOpen != setting) break;
                var rows = new StackPanel { Children = { row } };
                foreach (var item in items)
                {
                    var child = PcRow(item.Setting, item.Value);
                    child.Margin = new Thickness(22, 0, 0, 0);
                    rows.Children.Add(child);
                }
                result = rows;
                break;

            case PcPicture picture:
                Place(PcDetail("Choose…"), 2);
                OnPcClick(row, () => ChoosePcPicture(picture));
                break;

            case PcSlider slider when value is int number:
                Place(PcBar(slider, number), 2);
                break;

            default: // a page of Windows Settings
                Place(new TextBlock
                {
                    Style = (Style)FindResource("Glyph"),
                    Text = "\uE8A7", // opens elsewhere
                    FontSize = 11,
                    Foreground = secondary,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 12, 0),
                }, 2);
                OnPcClick(row, () => LeaveFor(setting.Uri));
                break;
        }
        if (setting is not PcLink)
        {
            row.ToolTip = "Right-click for this page in Windows Settings";
            row.MouseRightButtonUp += (_, e) => { e.Handled = true; LeaveFor(setting.Uri); };
        }
        return result;
    }

    private TextBlock PcDetail(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = (Brush)FindResource("Secondary"),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(12, 0, 10, 0),
    };

    private TextBlock PcNote(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = (Brush)FindResource("Secondary"),
        Margin = new Thickness(34, 2, 0, 8),
    };

    // ---- rows that open

    private string? _pcMessage;   // why the last change didn't work
    private string? _pcPassword;  // the Wi-Fi network whose password is being asked for
    private (IReadOnlyList<PcOption> Options, string? Current)? _pcLoaded; // the open row's list, once found

    private async void OpenPcRow(PcSetting setting)
    {
        _pcOpen = _pcOpen == setting ? null : setting;
        _pcMessage = _pcPassword = null;
        _pcLoaded = null;
        BuildPcSettings();
        if (_pcOpen is not PcChoice { Load: { } load }) return;
        (IReadOnlyList<PcOption>, string?) found = (Array.Empty<PcOption>(), null);
        try { found = await Task.Run(load) ?? found; }
        catch (Exception ex) { App.LogError(ex); }
        if (_pcOpen != setting) return; // closed meanwhile
        _pcLoaded = found;
        BuildPcSettings();
    }

    private FrameworkElement PcPasswordRow(PcChoice choice, string network)
    {
        var box = new PasswordBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            FontSize = 13,
            MaxLength = 63,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var join = new Button { Style = (Style)FindResource("ChipButton"), Content = "Connect", Margin = new Thickness(6, 0, 0, 0) };
        void Connect()
        {
            if (box.Password.Length < 8) return; // the shortest a Wi-Fi password can be
            var password = box.Password;
            EndTyping(restoreFocus: true);
            _pcOpen = null;
            _pcPassword = null;
            _pcMessage = $"Connecting to {network}…";
            BuildPcSettings();
            _pcMessage = null;
            ChangePcSetting(choice, () => choice.SetWithPassword!(network, password));
        }
        box.PreviewMouseLeftButtonDown += (_, _) => BeginTyping(box);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Connect();
            else { _pcPassword = null; EndTyping(restoreFocus: true); BuildPcSettings(); }
        };
        box.Loaded += (_, _) => BeginTyping(box);
        join.Click += (_, _) => Connect();
        DockPanel.SetDock(join, Dock.Right);
        return new StackPanel
        {
            Margin = new Thickness(34, 0, 8, 8),
            Children =
            {
                new TextBlock { Text = $"Password for {network}", FontSize = 11, Foreground = (Brush)FindResource("Secondary"), Margin = new Thickness(0, 0, 0, 4) },
                new DockPanel { Children = { join, new Border { Style = (Style)FindResource("Tile"), CornerRadius = new CornerRadius(10), Height = 32, Padding = new Thickness(10, 0, 10, 0), Child = box } } },
            },
        };
    }

    private void ChoosePcPicture(PcPicture setting)
    {
        _hoverSuppressed = true;
        SetExpanded(false); // it would cover the dialog
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = setting.Name, Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog() == true) ChangePcSetting(setting, () => setting.Set(dialog.FileName));
    }

    // ---- a change that undoes itself unless it's kept (an unreadable screen mode can't be confirmed)

    private PcChoice? _pcTrial;
    private int _pcTrialSeconds;
    private System.Windows.Threading.DispatcherTimer? _pcTrialTimer;
    private TextBlock? _pcTrialText;

    private void AskToKeep(PcChoice setting)
    {
        _pcTrial = setting;
        _pcTrialSeconds = 15;
        if (_pcTrialTimer is null)
        {
            _pcTrialTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            _pcTrialTimer.Tick += (_, _) =>
            {
                if (--_pcTrialSeconds <= 0) EndTrial(keep: false);
                else if (_pcTrialText is not null) _pcTrialText.Text = PcTrialText;
            };
        }
        _pcTrialTimer.Start();
        if (_page == ExpandedPage.PcSettings) SetExpanded(true); // the new screen size may have moved it from under the pointer
        PcScroller.ScrollToTop();
    }

    private string PcTrialText => $"Keep this? Going back in {_pcTrialSeconds} s";

    private void EndTrial(bool keep)
    {
        _pcTrialTimer?.Stop();
        if (_pcTrial is not { } trial) return;
        _pcTrial = null;
        ChangePcSetting(trial with { Keep = null }, keep ? trial.Keep! : trial.Revert!);
    }

    private FrameworkElement PcKeepRow()
    {
        var keep = new Button { Style = (Style)FindResource("ChipButton"), Content = "Keep", Background = (Brush)FindResource("Blue"), Margin = new Thickness(6, 0, 0, 0) };
        var back = new Button { Style = (Style)FindResource("ChipButton"), Content = "Go back" };
        keep.Click += (_, _) => EndTrial(keep: true);
        back.Click += (_, _) => EndTrial(keep: false);
        DockPanel.SetDock(keep, Dock.Right);
        DockPanel.SetDock(back, Dock.Right);
        _pcTrialText = new TextBlock { Text = PcTrialText, FontSize = 13, FontWeight = StrongWeight, VerticalAlignment = VerticalAlignment.Center };
        return new DockPanel { Margin = new Thickness(8, 4, 8, 6), Children = { keep, back, _pcTrialText } };
    }

    private static void OnPcClick(Grid row, Action click)
    {
        row.Cursor = Cursors.Hand;
        row.MouseEnter += (_, _) => row.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
    }

    private FrameworkElement PcSwitch(bool on) => new Border
    {
        Width = 38,
        Height = 22,
        CornerRadius = new CornerRadius(11),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 10, 0),
        Background = on ? (Brush)FindResource("Green") : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
        Child = new Ellipse
        {
            Width = 18,
            Height = 18,
            Fill = Brushes.White,
            Margin = new Thickness(2),
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        },
    };

    private FrameworkElement PcBar(PcSlider slider, int value)
    {
        var scale = new ScaleTransform((value - slider.Min) / (double)(slider.Max - slider.Min), 1);
        var fill = new Border { CornerRadius = new CornerRadius(3), Background = Brushes.White, RenderTransform = scale };
        var hit = new Grid
        {
            Width = 170,
            Height = 28,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 12, 0),
            Children =
            {
                new Border
                {
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    ClipToBounds = true,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                    Child = fill,
                },
            },
        };
        var shown = value;
        AttachDragSlider(hit, f =>
        {
            shown = slider.Min + (int)Math.Round(f * (slider.Max - slider.Min));
            scale.ScaleX = (shown - slider.Min) / (double)(slider.Max - slider.Min);
        }, dragging =>
        {
            _pcSliding = dragging;
            if (!dragging && shown != value) ChangePcSetting(slider, () => slider.Set(shown)); // set once, on release
        });
        return hit;
    }

    private void OnPcSearchChanged(object sender, TextChangedEventArgs e)
    {
        PcPlaceholder.Visibility = PcSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        PcScroller.ScrollToTop();
        BuildPcSettings();
    }

    private void OnPcSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (PcSearch.Text.Length > 0) PcSearch.Clear();
        else EndTyping(restoreFocus: true);
    }

    private void OnPcFieldMouseDown(object sender, MouseButtonEventArgs e)
    {
        BeginTyping(PcSearch);
        e.Handled = true;
    }
}
