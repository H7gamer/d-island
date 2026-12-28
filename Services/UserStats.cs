// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

#if DEBUG // the maintainer's numbers: Release builds don't contain any of this
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace DIsland.Services;

/// <summary>
/// Estimates how many people use D-Island from GitHub's public download counts. The app itself reports nothing.
/// The updater fetches a release's .sha256 file along with its installer and people rarely do, so the .sha256
/// count stands for updates, and the rest of the installer's count for downloads by hand.
/// </summary>
public static class UserStats
{
    public sealed record Release(string Version, DateTime Published, int Installers, int Updates)
    {
        public int ByHand => Math.Max(0, Installers - Updates);
    }

    /// <summary>One day's totals. GitHub keeps no history, so this does.</summary>
    public sealed record Day(DateTime Date, int Installers, int Updates, int ByHand);

    public sealed record Result(IReadOnlyList<Release> Releases, IReadOnlyList<Day> History)
    {
        public Day Now => History[^1];

        /// <summary>The most installs seen updating to one release of the last 60 days: these still ran it then.</summary>
        public int Updating => Releases.Where(r => r.Published > DateTime.UtcNow.AddDays(-60)).Select(r => r.Updates).DefaultIfEmpty(0).Max();

        /// <summary>The latest saved day that is at least a week old, if there is one.</summary>
        public Day? WeekAgo => History.LastOrDefault(d => d.Date <= Now.Date.AddDays(-7));
    }

    private static readonly string HistoryFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "downloads.json");

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Result? _last;
    private static DateTime _lastAt;

    /// <summary>Saves today's numbers once a day, so the history has no gaps while Settings stays closed.</summary>
    public static async Task RecordTodayAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1)); // startup stays light
            if (LoadHistory().LastOrDefault()?.Date != DateTime.Today) await GetAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            // offline: the next start tries again
        }
    }

    /// <summary>Asks GitHub, at most every 10 minutes unless <paramref name="fresh"/> (60 requests an hour are allowed).</summary>
    public static async Task<Result> GetAsync(bool fresh = false)
    {
        await Gate.WaitAsync();
        try
        {
            if (!fresh && _last is not null && DateTime.UtcNow - _lastAt < TimeSpan.FromMinutes(10)) return _last;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"D-Island/{UpdateService.CurrentVersion}");
            var releases = Parse(await http.GetStringAsync("https://api.github.com/repos/H7gamer/d-island/releases?per_page=100"));

            var history = LoadHistory();
            history.RemoveAll(d => d.Date >= DateTime.Today);
            history.Add(new Day(DateTime.Today, releases.Sum(r => r.Installers), releases.Sum(r => r.Updates), releases.Sum(r => r.ByHand)));
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile)!);
            SafeFile.WriteAllText(HistoryFile, JsonSerializer.Serialize(history));
            _lastAt = DateTime.UtcNow;
            return _last = new Result(releases, history);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static List<Release> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var releases = new List<Release>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            int Count(string ending) => release.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("name").GetString()!.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
                .Sum(a => a.GetProperty("download_count").GetInt32());
            releases.Add(new Release(release.GetProperty("tag_name").GetString()!.TrimStart('v'),
                release.GetProperty("published_at").GetDateTime(), Count(".exe"), Count(".sha256")));
        }
        return releases;
    }

    private static List<Day> LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryFile)) return JsonSerializer.Deserialize<List<Day>>(File.ReadAllText(HistoryFile)) ?? new();
        }
        catch (JsonException ex)
        {
            App.LogError(ex);
            File.Copy(HistoryFile, HistoryFile + ".unreadable", overwrite: true); // it can't be fetched again
        }
        return new();
    }
}
#endif
