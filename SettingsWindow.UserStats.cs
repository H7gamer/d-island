// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

#if DEBUG
using System.Windows;
using System.Windows.Controls;
using DIsland.Services;

namespace DIsland;

/// <summary>Settings > System > Users: the maintainer's estimate, in Debug builds only (<see cref="UserStats"/>).</summary>
public partial class SettingsWindow
{
    private void UserStatsSection()
    {
        var panel = Section("USERS (DEVELOPMENT BUILD ONLY)");
        var headline = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Text = "Asking GitHub…" };
        var details = new TextBlock { Foreground = Secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
        var table = new Grid { Margin = new Thickness(0, 2, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
        var refresh = new Button { Style = (Style)FindResource("ChipButton"), Content = "Refresh", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
        refresh.Click += async (_, _) => await Load(fresh: true);
        panel.Children.Add(headline);
        panel.Children.Add(details);
        panel.Children.Add(table);
        panel.Children.Add(refresh);
        Note(panel, "An estimate from GitHub's public download counts; D-Island itself reports nothing. The updater also fetches each " +
                    "installer's checksum file, so those count as updates and the rest as downloads by hand. Someone who downloads twice " +
                    "counts twice, and nobody can be seen leaving. Saved once a day in downloads.json, as GitHub keeps no history.");
        _ = Load(fresh: false);

        async Task Load(bool fresh)
        {
            refresh.IsEnabled = false;
            try { Show(await UserStats.GetAsync(fresh)); }
            catch (Exception ex)
            {
                if (ex is not (System.Net.Http.HttpRequestException or TaskCanceledException)) App.LogError(ex);
                headline.Text = "Couldn't get the numbers from GitHub";
                details.Text = ex.Message;
            }
            refresh.IsEnabled = true;
        }

        void Show(UserStats.Result result)
        {
            var now = result.Now;
            headline.Text = $"Up to {now.ByHand:N0} people have installed D-Island";
            details.Text = $"About {result.Updating:N0} installs were still updating in the last 60 days.\n" +
                           $"{now.Installers:N0} installer downloads in total: {now.ByHand:N0} by hand, {now.Updates:N0} updates.\n" +
                           (result.WeekAgo is { } then
                               ? $"Since {then.Date:d MMMM}: {now.ByHand - then.ByHand:+#,0;-#,0;0} by hand, {now.Updates - then.Updates:+#,0;-#,0;0} updates."
                               : $"Growth shows after a week of history (saved since {result.History[0].Date:d MMMM}).");
            table.Children.Clear();
            table.RowDefinitions.Clear();
            table.ColumnDefinitions.Clear();
            for (var i = 0; i < 4; i++) table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i == 0 ? 80 : 90) });
            Row("Version", "Released", "By hand", "Updates");
            foreach (var r in result.Releases) Row(r.Version, r.Published.ToLocalTime().ToString("d MMM"), r.ByHand.ToString("N0"), r.Updates.ToString("N0"));
        }

        void Row(params string[] cells)
        {
            var header = table.RowDefinitions.Count == 0;
            table.RowDefinitions.Add(new RowDefinition());
            for (var i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock { Text = cells[i], Margin = new Thickness(0, 2, 0, 2), TextAlignment = i > 1 ? TextAlignment.Right : TextAlignment.Left };
                if (header) cell.Foreground = Secondary;
                Grid.SetRow(cell, table.RowDefinitions.Count - 1);
                Grid.SetColumn(cell, i);
                table.Children.Add(cell);
            }
        }
    }
}
#endif
