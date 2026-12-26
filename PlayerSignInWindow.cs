// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DIsland.Services;
using Microsoft.Web.WebView2.Wpf;

namespace DIsland;

/// <summary>Spotify's or Apple's own sign-in page, for <see cref="PlayerLyrics"/>. It closes once the user has signed in.</summary>
public sealed class PlayerSignInWindow : Window
{
    private readonly WebView2 _web = new();
    private readonly TextBlock _address = new() { Margin = new Thickness(12, 8, 12, 8), Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromSeconds(1) };

    public bool SignedIn { get; private set; }

    public PlayerSignInWindow(LyricsPlayer player)
    {
        Title = $"Sign in to {PlayerLyrics.Name(player)} - D-Island";
        (Width, Height) = (520, 760);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x21));
        var panel = new DockPanel();
        DockPanel.SetDock(_address, Dock.Top); // so the user can see whose page asks for the password
        panel.Children.Add(_address);
        panel.Children.Add(_web);
        Content = panel;

        Loaded += async (_, _) =>
        {
            try
            {
                await _web.EnsureCoreWebView2Async(await PlayerLyrics.CreateEnvironmentAsync(player));
                _web.CoreWebView2.IsMuted = true;
                _web.CoreWebView2.SourceChanged += (_, _) => _address.Text = Uri.TryCreate(_web.CoreWebView2.Source, UriKind.Absolute, out var uri) ? $"{uri.Scheme}://{uri.Host}" : "";
                if (player == LyricsPlayer.AppleMusic) _web.CoreWebView2.NavigationCompleted += OnApplePage;
                _web.CoreWebView2.Navigate(PlayerLyrics.SignInPage(player));
                _check.Start();
            }
            catch (Exception ex)
            {
                App.LogError(ex);
                panel.Children.Remove(_web);
                _address.TextWrapping = TextWrapping.Wrap;
                _address.Text = "The sign-in page couldn't be opened. It needs Microsoft Edge WebView2, which is part of Windows 11.";
            }
        };
        _check.Tick += async (_, _) =>
        {
            _check.Stop();
            try
            {
                if (await PlayerLyrics.IsSignedInAsync(_web.CoreWebView2, player))
                {
                    await Task.Delay(1500); // let the page finish saving it
                    SignedIn = true;
                    Close();
                    return;
                }
                _check.Start();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or NullReferenceException or System.Runtime.InteropServices.COMException)
            {
                // closed meanwhile
            }
        };
        Closed += (_, _) =>
        {
            _check.Stop();
            _web.Dispose();
        };
    }

    /// <summary>Opens the sign-in on Apple's page, once; if its button has changed, the user can still find it.</summary>
    private async void OnApplePage(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
    {
        var web = _web.CoreWebView2;
        web.NavigationCompleted -= OnApplePage;
        try
        {
            await web.ExecuteScriptAsync("""
                (() => {
                  let tries = 0;
                  const timer = setInterval(() => {
                    const ready = window.MusicKit?.getInstance?.();
                    const button = document.querySelector('[data-testid="sign-in-button"]');
                    if (ready && button) button.click();
                    if ((ready && button) || ++tries > 40) clearInterval(timer);
                  }, 500);
                })()
                """);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // closed meanwhile
        }
    }
}
