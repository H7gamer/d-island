// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DIsland.Services;

/// <summary>A picture for the scene that starts at <paramref name="At"/>. Words have room on <paramref name="Side"/> (l or r).</summary>
public sealed record AiStill(double At, string File, string Side);

/// <summary>
/// Pictures for music mode, made by an image model on Cloudflare Workers AI with the user's own free account. Opt-in.
/// The service gets a description of a scene ("a couple at the sea, at night"), never the lyrics, title or artist.
/// Pictures are kept on disk, and the same description gives the same picture, so later songs share them.
/// </summary>
public sealed partial class AiStills
{
    private const string Model = "@cf/black-forest-labs/flux-2-klein-4b";
    private const int Width = 1360, Height = 768;  // just under a megapixel: 104 of the 10,000 units that are free each day
    private const int PerDay = 90;                 // stays free, also on a paid Cloudflare plan
    private const int Kept = 400, Largest = 12 << 20;

    private static readonly string Data =
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_AI_DATA") ??
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland");
    public static readonly string Folder = Path.Combine(Data, "AiStills");
    private static readonly string KeyFile = Path.Combine(Data, "cloudflare.key"), CountFile = Path.Combine(Folder, "today.txt");
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = Largest * 2 };
    private static readonly HashSet<string> Refused = new(); // descriptions the service wouldn't draw, until the next start

    /// <summary>The last problem, in words for Settings; null when all is well.</summary>
    public static string? Problem { get; private set; }

    // ---------------------------------------------------------------- the key

    public static bool HasKey => File.Exists(KeyFile);

    /// <summary>Encrypted by Windows for this user account, and apart from the settings, which people share.</summary>
    public static void SaveKey(string account, string token)
    {
        Directory.CreateDirectory(Data);
        File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(account + "\n" + token), null, DataProtectionScope.CurrentUser));
        Problem = null;
    }

    public static void RemoveKey()
    {
        File.Delete(KeyFile);
        Problem = null;
    }

    public static bool LooksRight(string account, string token) => Account().IsMatch(account) && Token().IsMatch(token);

    [GeneratedRegex(@"\A[0-9a-fA-F]{32}\z")]
    private static partial Regex Account();

    [GeneratedRegex(@"\A[\x21-\x7E]{20,300}\z")]
    private static partial Regex Token();

    private static (string Account, string Token)? Key()
    {
        try
        {
            var parts = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)).Split('\n');
            return parts.Length == 2 && LooksRight(parts[0], parts[1]) ? (parts[0], parts[1]) : null;
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException) { return null; } // none, or from another PC
    }

    // ---------------------------------------------------------------- a song's pictures

    private sealed record Wanted(double At, string Prompt, string Side)
    {
        public string Name { get; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Model + Prompt)))[..32].ToLowerInvariant();
    }

    /// <summary>
    /// Hands over the pictures of a montage as they're there: saved ones at once, the others one by one, the scenes
    /// still to come first. Runs until all are made, <paramref name="cancel"/>, or a problem. Call it on the UI thread.
    /// </summary>
    public static async Task MakeAsync(Montage montage, Lyrics? lyrics, string title, double position, Action<AiStill> ready, CancellationToken cancel)
    {
        var missing = new List<Wanted>();
        foreach (var one in Describe(montage, lyrics, title))
            if (Saved(one.Name)) ready(new AiStill(one.At, one.Name, one.Side));
            else missing.Add(one);
        if (missing.Count == 0 || Key() is not { } key) return;

        await Task.Delay(5000, cancel); // someone skipping through songs doesn't need any
        var trouble = 0;
        foreach (var same in missing.GroupBy(w => w.Name).OrderBy(g => g.Max(w => w.At) < position + 10).ThenBy(g => g.First().At).ToArray())
        {
            cancel.ThrowIfCancellationRequested();
            lock (Refused) if (Refused.Contains(same.Key)) continue;
            if (!Saved(same.Key)) // another song may have made it by now
            {
                if (!Count()) { Problem = $"Today's {PerDay} free pictures are used up. More tomorrow; until then, the built-in photos play."; return; }
                // Not cancelled once sent: it's paid for from the day's free amount, so it's saved for next time.
                var result = await Task.Run(() => RequestAsync(key, same.First().Prompt, same.Key));
                if (result == Result.Stop || (result == Result.Failed && ++trouble == 3)) return;
                if (result != Result.Made) continue;
                trouble = 0;
            }
            cancel.ThrowIfCancellationRequested();
            foreach (var one in same) ready(new AiStill(one.At, one.Name, one.Side));
        }
    }

    private enum Result { Made, Failed, Stop }

    private static async Task<Result> RequestAsync((string Account, string Token) key, string prompt, string name)
    {
        try
        {
            var server = "https://api.cloudflare.com";
#if DEBUG
            if (Environment.GetEnvironmentVariable("DISLAND_AI_SERVER") is { } fake && fake.StartsWith("http://localhost:", StringComparison.Ordinal)) server = fake;
#endif
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{server}/client/v4/accounts/{key.Account}/ai/run/{Model}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Token);
            request.Content = new MultipartFormDataContent { { Field(prompt), "\"prompt\"" }, { Field($"{Width}"), "\"width\"" }, { Field($"{Height}"), "\"height\"" } };
            using var response = await Http.SendAsync(request).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Problem = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound => "Cloudflare didn't accept the account ID or token. Check both, and that the token is for Workers AI.",
                    HttpStatusCode.TooManyRequests => "Cloudflare's free amount for today is used up. It starts again at 00:00 UTC.",
                    _ => $"Cloudflare couldn't make a picture ({(int)response.StatusCode}).",
                };
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.TooManyRequests) return Result.Stop;
                if (response.StatusCode == HttpStatusCode.BadRequest) lock (Refused) Refused.Add(name);
                return Result.Failed;
            }
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement.TryGetProperty("result", out var inner) ? inner : json.RootElement;
            var bytes = Convert.FromBase64String(root.GetProperty("image").GetString()!);
            if (bytes.Length > Largest || TypeOf(bytes) is null) throw new FormatException("not a picture");
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, name);
            await File.WriteAllBytesAsync(path + ".new", bytes).ConfigureAwait(false);
            File.Move(path + ".new", path, overwrite: true);
            Problem = null;
            Trim();
            return Result.Made;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Problem = "Cloudflare couldn't be reached.";
            return Result.Failed;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException or ArgumentNullException or IOException or UnauthorizedAccessException)
        {
            App.LogError(new InvalidOperationException("AI picture: " + ex.Message)); // without the request, which holds the token
            Problem = "Cloudflare's answer couldn't be used.";
            return Result.Failed;
        }

        // Without a content type of its own, as a browser's form sends it.
        static StringContent Field(string text)
        {
            var field = new StringContent(text);
            field.Headers.ContentType = null;
            return field;
        }
    }

    /// <summary>One more picture today, if there's any left. Counted before asking, so failures count too.</summary>
    private static bool Count()
    {
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            Directory.CreateDirectory(Folder);
            var parts = File.Exists(CountFile) ? File.ReadAllText(CountFile).Split(' ') : Array.Empty<string>();
            var made = parts.Length == 2 && parts[0] == today && int.TryParse(parts[1], out var n) ? n : 0;
            if (made >= PerDay) return false;
            File.WriteAllText(CountFile, $"{today} {made + 1}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; } // can't count, so don't risk it
    }

    // ---------------------------------------------------------------- the saved pictures

    [GeneratedRegex(@"\A[0-9a-f]{32}\z")]
    private static partial Regex Name();

    private static bool Saved(string name) => File.Exists(Path.Combine(Folder, name));

    /// <summary>For the player's page: only pictures from this folder, by their name.</summary>
    public static (byte[] Bytes, string Type)? Read(string name)
    {
        if (!Name().IsMatch(name)) return null;
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(Folder, name));
            return TypeOf(bytes) is { } type ? (bytes, type) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? TypeOf(byte[] b) => b switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "image/webp",
        _ => null,
    };

    private static IEnumerable<FileInfo> Pictures() => Directory.Exists(Folder) ? new DirectoryInfo(Folder).EnumerateFiles().Where(f => Name().IsMatch(f.Name)) : Array.Empty<FileInfo>();

    public static (int Count, long Bytes) Size()
    {
        var files = Pictures().ToArray();
        return (files.Length, files.Sum(f => f.Length));
    }

    public static void DeleteAll()
    {
        foreach (var file in Pictures()) file.Delete();
    }

    private static void Trim()
    {
        foreach (var file in Pictures().OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept)) file.Delete();
    }

    // ---------------------------------------------------------------- the descriptions

    private static readonly Dictionary<MontageBackground, string> Places = new()
    {
        [MontageBackground.Sea] = "the open sea with gentle waves", [MontageBackground.Field] = "a wide field of sunflowers",
        [MontageBackground.Mountains] = "a mountain range", [MontageBackground.Forest] = "a misty forest", [MontageBackground.Autumn] = "a path through a wood in autumn colors",
        [MontageBackground.Blossom] = "cherry trees in blossom", [MontageBackground.Snow] = "a quiet snowy landscape with fir trees", [MontageBackground.Road] = "an empty road leading to the horizon",
        [MontageBackground.Night] = "a night sky full of stars over dark hills", [MontageBackground.Rain] = "a city street in the rain, reflections on the wet ground",
        [MontageBackground.City] = "a city skyline with lit windows", [MontageBackground.Clouds] = "a sea of clouds seen from above", [MontageBackground.Fire] = "a campfire with rising sparks",
        [MontageBackground.Desert] = "sand dunes in a desert", [MontageBackground.Stage] = "a concert crowd from behind, against the stage lights", [MontageBackground.Room] = "a quiet bedroom with light falling through the window",
        [MontageBackground.Couple] = "a couple far away, holding hands, seen from behind as silhouettes", [MontageBackground.Person] = "one person far away, seen from behind as a silhouette, looking into the distance",
        [MontageBackground.Umbrella] = "one person with an umbrella, seen from behind, in the rain", [MontageBackground.Dancers] = "a couple dancing, as distant silhouettes",
        [MontageBackground.House] = "a lonely old house with lit windows", [MontageBackground.Tree] = "one large old tree on a meadow", [MontageBackground.Car] = "a vintage car on a country road, seen from behind",
        [MontageBackground.Train] = "a train passing through the countryside", [MontageBackground.Boat] = "a small sailing boat on calm water", [MontageBackground.Ship] = "a ship on the horizon",
        [MontageBackground.Birds] = "a flock of birds in a wide sky", [MontageBackground.Balloon] = "a hot air balloon in a wide sky", [MontageBackground.Lanterns] = "paper lanterns rising into the night sky",
        [MontageBackground.Butterflies] = "butterflies over a flower meadow", [MontageBackground.Plane] = "a distant airplane in a wide sky", [MontageBackground.Moon] = "a full moon behind thin clouds",
    };

    /// <summary>What else can be in the picture. Other words the lyrics mention say nothing about how a place looks.</summary>
    private static readonly Dictionary<string, string> Details = new()
    {
        ["sea"] = "the sea", ["ocean"] = "the sea", ["beach"] = "a beach", ["island"] = "an island", ["river"] = "a river", ["lake"] = "a lake", ["mountain"] = "mountains", ["hill"] = "hills",
        ["forest"] = "a forest", ["tree"] = "trees", ["flower"] = "flowers", ["rose"] = "roses", ["garden"] = "a garden", ["snow"] = "snow", ["rain"] = "rain", ["road"] = "a road", ["city"] = "a city",
        ["street"] = "a street", ["bridge"] = "a bridge", ["house"] = "a house", ["bird"] = "birds", ["boat"] = "a boat", ["train"] = "a train", ["moon"] = "the moon", ["star"] = "stars", ["fire"] = "a fire", ["desert"] = "a desert",
        ["love"] = "a couple seen from behind", ["kiss"] = "a couple seen from behind",
    };

    private static readonly string[] Lights = { "at golden hour", "at blue hour", "just after sunset", "in soft morning mist" };

    private static IEnumerable<Wanted> Describe(Montage montage, Lyrics? lyrics, string title)
    {
        var lines = lyrics is { Synced: true, Instrumental: false } ? lyrics.Lines : Array.Empty<LyricLine>();
        var hits = SceneWords.Find(lines.Select(l => l.Text).Append(title).ToArray()).ToLookup(h => h.Line, h => h.What);
        for (var i = 0; i < montage.Scenes.Count; i++)
        {
            var scene = montage.Scenes[i];
            if (!Places.TryGetValue(scene.Background, out var place)) continue; // drawn by the shader
            var until = i + 1 < montage.Scenes.Count ? montage.Scenes[i + 1].At : double.MaxValue;
            var sung = Enumerable.Range(0, lines.Count).Where(k => lines[k].Start.TotalSeconds >= scene.At - 0.05 && lines[k].Start.TotalSeconds < until - 0.05).SelectMany(k => hits[k]).ToHashSet();
            var also = sung.Where(Details.ContainsKey).Select(w => Details[w]).Where(d => !place.Contains(d.Split(' ')[^1].TrimEnd('s')) && !(place.Contains("couple") && d.Contains("couple")))
                .Distinct().Order(StringComparer.Ordinal).Take(2).ToArray();
            var light = scene.Background is MontageBackground.Night or MontageBackground.Moon or MontageBackground.Lanterns or MontageBackground.Fire or MontageBackground.Stage || sung.Overlaps(new[] { "night", "moon", "star", "darkness" }) ? "at night"
                : sung.Overlaps(new[] { "morning", "sunrise" }) ? "at sunrise" : sung.Overlaps(new[] { "sunset", "evening" }) ? "at sunset" : Lights[scene.Seed % Lights.Length];
            var left = scene.Seed / Lights.Length % 2 == 0;
            yield return new Wanted(scene.At, $"Realistic cinematic photograph of {place}{(also.Length > 0 ? ", with " + string.Join(" and ", also) : "")}, {light}. Shot on a 35mm film camera, natural light and proportions, " +
                $"muted dark tones, wide shot. The main subject is in the lower {(left ? "right" : "left")} part; the upper {(left ? "left" : "right")} is calm, empty and dark. No text, no letters, no logos, no visible faces.", left ? "l" : "r");
        }
    }
}
