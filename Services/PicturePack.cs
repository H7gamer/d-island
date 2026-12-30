// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace DIsland.Services;

/// <summary>
/// Thousands of photos for music mode, which come apart from the app: zip files in one folder, each with an index.json that
/// says what is in every photo. They're read from the zip and never unpacked. Without a pack, the built-in photos play.
/// </summary>
public static class PicturePack
{
    /// <param name="F">The picture's name in the zip.</param>
    /// <param name="W">What it shows, in the words of <see cref="SceneWords"/>.</param>
    /// <param name="S">Its scene.</param>
    /// <param name="R">Where words have room: l, c or r.</param>
    /// <param name="M">The name of its motion map, if something in it moves (tools/scenes/automap.py).</param>
    /// <param name="N">How many of its words, from the first, a person checked; the others are from its title.</param>
    /// <param name="A">1: an animal is in it; 2: it fills the picture, or looks odd or funny.</param>
    /// <param name="K">Its look: the colours of 4 x 3 fields, 36 bytes in Base64.</param>
    public sealed record Photo(string F, string[] W, MontageBackground S, string R, string? M = null, int N = 1, string? K = null, int A = 0)
    {
        internal string Pack { get; set; } = "";
        internal byte[]? Look { get; } = LookOf(K);
        internal double Bright => _bright ??= Look is { } look ? BrightOf(look) : 0;
        private double? _bright;

        /// <summary>How bright and colourful it is, from 0 to 3.</summary>
        private static double BrightOf(byte[] look)
        {
            double light = 0, colour = 0;
            for (var i = 0; i < 36; i += 3)
            {
                light += look[i] + look[i + 1] + look[i + 2];
                colour += Math.Max(look[i], Math.Max(look[i + 1], look[i + 2])) - Math.Min(look[i], Math.Min(look[i + 1], look[i + 2]));
            }
            return light / 36 / 255 + 2 * colour / 12 / 255;
        }

        private static byte[]? LookOf(string? k)
        {
            var look = new byte[36];
            return k is { Length: 48 } && Convert.TryFromBase64String(k, look, out var n) && n == 36 ? look : null;
        }
    }

    private const int Largest = 8 << 20, LargestIndex = 32 << 20;

    public static readonly string Folder =
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_PICTURES") ??
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Pictures");

    private static readonly object Gate = new();
    private static (string Stamp, IReadOnlyList<Photo> Photos, IReadOnlyList<SmallThings.Thing> Things)? _known;

    /// <summary>Gives the lists' memory back; they're read again when needed.</summary>
    public static void Forget()
    {
        lock (Gate) _known = null;
    }

    /// <summary>Every photo of every pack. Read again only after the folder changed.</summary>
    public static IReadOnlyList<Photo> Photos() => Known().Photos;

    /// <summary>The small things of every pack (<see cref="SmallThings"/>).</summary>
    public static IReadOnlyList<SmallThings.Thing> Things() => Known().Things;

    private static (IReadOnlyList<Photo> Photos, IReadOnlyList<SmallThings.Thing> Things) Known()
    {
        lock (Gate)
        {
            var files = Files();
            var stamp = string.Join("|", files.Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}"));
            if (_known is { } known && known.Stamp == stamp) return (known.Photos, known.Things);
            var (photos, things) = (new List<Photo>(), new List<SmallThings.Thing>());
            foreach (var file in files)
            {
                try { var (own, small) = Index(file.FullName); photos.AddRange(own); things.AddRange(small); }
                catch (Exception ex) when (IsBroken(ex)) { App.LogError(new InvalidOperationException($"Picture pack {file.Name}: {ex.Message}")); }
            }
            _known = (stamp, photos, things);
            return (photos, things);
        }
    }

    private static FileInfo[] Files()
    {
        try { return new DirectoryInfo(Folder) is { Exists: true } d ? d.GetFiles("*.zip").OrderBy(f => f.Name, StringComparer.Ordinal).ToArray() : Array.Empty<FileInfo>(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<FileInfo>(); }
    }

    /// <summary>What is in a pack: photos (index.json), small things (things.json) or both.</summary>
    private static (List<Photo> Photos, List<SmallThings.Thing> Things) Index(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var things = SmallThings.Index(zip, Path.GetFileName(path), Largest);
        if (zip.GetEntry("index.json") is not { } entry) return things.Count > 0 ? (new(), things) : throw new InvalidDataException("no index.json");
        if (entry.Length > LargestIndex) throw new InvalidDataException("index.json is too large");
        using var stream = entry.Open();
        var all = JsonSerializer.Deserialize<List<Photo>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        var there = zip.Entries.Where(e => e.Length is > 0 and <= Largest).Select(e => e.FullName).ToHashSet();
        var name = Path.GetFileName(path);
        var good = all.Where(p => p is { F: not null, W: not null, R: "l" or "c" or "r" } && there.Contains(p.F)).ToList();
        good = good.Select(p => p.M is { } map && !there.Contains(map) ? p with { M = null } : p).ToList();
        foreach (var photo in good) photo.Pack = name;
        return (good, things);
    }

    // What can stand in for a word that has few photos of its own, best first.
    private static readonly Dictionary<string, string[]> Kin = new[]
    {
        "thunder lightning storm", "lightning thunder storm", "storm thunder lightning rain", "rain storm umbrella", "umbrella rain", "kiss love heart", "love kiss heart", "heart love kiss",
        "angel wing cloud sky", "dance party song", "party dance song", "music song party", "song music party", "tear crying rain", "crying tear rain", "bed sleep", "sleep bed", "dream cloud sky",
        "fire flame", "flame fire candle", "candle flame lantern", "lantern candle light", "light lantern city", "home house window", "house home", "window home rain",
        "morning sunrise", "sunrise morning sun", "sun sunrise summer", "sunset evening", "evening sunset", "sea ocean wave", "ocean sea wave", "wave ocean sea", "beach sea sand", "island sea beach",
        "river water lake", "lake water river", "water river lake wave", "night star moon", "star night moon", "darkness night", "moon night star", "snow winter ice", "winter snow ice", "ice winter snow",
        "road travel", "travel road", "car road", "train travel", "sky cloud", "cloud sky", "wind field cloud", "bird wing flight", "wing bird flight", "flight bird airplane", "airplane flight", "balloon flight sky",
        "boat ship lake", "ship boat sea", "mountain hill", "hill mountain field", "forest tree", "tree forest leaf", "autumn leaf tree", "leaf autumn tree", "spring flower garden", "garden flower spring",
        "flower garden spring", "rose flower", "sunflower flower field", "butterfly flower garden", "field hill summer", "summer sun beach field", "city street light", "street city road", "bridge river city",
        "desert sand", "sand desert beach",
    }.Select(l => l.Split(' ')).ToDictionary(l => l[0], l => l[1..]);

    // Things that can't be in one picture. A song about snow gets no sunflowers.
    private static readonly (HashSet<string> One, HashSet<string> Other)[] Clashes =
    {
        (Set("night moon star darkness"), Set("morning sun sunrise summer sunflower rainbow")),
        (Set("snow winter ice"), Set("summer spring sunflower flower rose butterfly beach desert autumn")),
        (Set("autumn"), Set("spring summer")),
        (Set("rain storm thunder lightning"), Set("sun summer desert")),
    };

    private static readonly HashSet<string> Lights = Set("sun sunrise sunset morning evening moon light music party song"); // rays from a white swan look odd

    private static readonly HashSet<string> Creatures = Set("bird wing flight butterfly");

    private static HashSet<string> Set(string words) => words.Split(' ').ToHashSet();

    private static readonly HashSet<string> Earthly = Set("city street house home bridge airplane flight boat ship car train candle party music light tear");

    /// <summary>For Cosmos: real night skies and moons, with nothing of the town in them. The same seed, the same photo.</summary>
    private static Montage Skies(Montage montage, IReadOnlyList<Photo> photos)
    {
        Photo[] Of(string word) => photos.Where(p => p.A == 0 && p.W.Length > 1 && p.W[0] == word && p.W.Any(w => w is "sky" or "night") && !p.W.Any(Earthly.Contains))
            .OrderBy(p => p.F, StringComparer.Ordinal).ToArray();
        var (stars, moons) = (Of("star"), Of("moon"));
        return montage with
        {
            Scenes = montage.Scenes.Select(scene => (scene.Background switch { MontageBackground.Night => stars, MontageBackground.Moon => moons, _ => Array.Empty<Photo>() }) is { Length: > 0 } fits
                ? scene with { Photo = On(fits[new Random(scene.Seed).Next(fits.Length)]) } : scene).ToList(),
        };
    }

    private static MontagePhoto On(Photo photo) => new($"{photo.Pack}/{photo.F}", photo.R, photo.M is null ? null : $"{photo.Pack}/{photo.M}", photo.W.Any(Lights.Contains));

    /// <summary>
    /// Gives every scene the photo that suits it best: what its word names, what else its lines name, nothing that contradicts
    /// them or the song, nothing that looks like a photo the song already had. Among the best ones chance decides, so that
    /// another remix gets others. The same montage always gets the same ones. A scene whose later lines name something its
    /// photo doesn't show is cut there: with thousands of photos there is one for that too.
    /// </summary>
    public static Montage Choose(Montage montage, IReadOnlyList<Photo> photos)
    {
        if (photos.Count == 0 || montage.Style == MontageStyle.Theatre) return montage;
        if (montage.Style == MontageStyle.Cosmos) return Skies(montage, photos);
        var byWord = photos.SelectMany(p => p.W.Distinct().Select(w => (w, p))).ToLookup(x => x.w, x => x.p);
        var byScene = photos.ToLookup(p => p.S);
        var used = new HashSet<Photo>(ReferenceEqualityComparer.Instance);
        var looks = new List<byte[]>();
        var about = montage.Scenes.SelectMany(Words).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        var wrong = Wrong(about.Keys, w => about[w]);
        var least = MontageDirector.Least(montage);
        var scenes = new List<MontageScene>();
        for (var i = 0; i < montage.Scenes.Count; i++)
        {
            var end = i + 1 < montage.Scenes.Count ? montage.Scenes[i + 1].At : montage.Shots.Count > 0 ? montage.Shots[^1].Until : montage.Scenes[i].At;
            for (MontageScene? rest = montage.Scenes[i]; rest is { } scene;)
            {
                rest = null;
                var names = scene.Names ?? Array.Empty<MontageName>();
                // Its word may only be sung much later, and by then there may be another photo.
                if (names.Count > 0 && names[0].At < scene.At + least && !names.Any(n => n.Word == scene.Word && n.At < scene.At + 2 * least)) scene = scene with { Word = names[0].Word, Background = MontageDirector.SceneOf(names[0].Word) };
                if (Best(scene) is not { } photo) { scenes.Add(scene); break; }
                used.Add(photo);
                if (photo.Look is { } look) looks.Add(look);
                var cut = names.Where(n => n.At >= scene.At + least && n.At <= end - least).GroupBy(n => n.At)
                    .FirstOrDefault(line => !line.Any(n => Shows(photo, n.Word) > 0 || Kin.TryGetValue(n.Word, out var k) && Shows(photo, k[0]) == 1) && line.Any(n => byWord[n.Word].Any()));
                if (cut is not null)
                {
                    var word = cut.First(n => byWord[n.Word].Any()).Word;
                    rest = scene with { At = cut.Key, Word = word, Background = MontageDirector.SceneOf(word), Seed = (scene.Seed * 31 + 7) & 0xFFFFF, Names = names.Where(n => n.At >= cut.Key).ToArray() };
                    scene = scene with { Names = names.Where(n => n.At < cut.Key).ToArray() };
                }
                scenes.Add(scene with { Photo = On(photo) });
            }
        }
        return montage with { Scenes = scenes };

        static IEnumerable<string> Words(MontageScene scene) => (scene.Names ?? Array.Empty<MontageName>()).Select(n => n.Word);

        Photo? Best(MontageScene scene)
        {
            var kin = scene.Word is { } word && Kin.TryGetValue(word, out var k) ? k : Array.Empty<string>();
            var random = new Random(scene.Seed);
            var named = Words(scene).Where(w => w != scene.Word).Distinct().ToArray();
            var here = scene.Word is null ? named : named.Prepend(scene.Word).ToArray();
            var wrongHere = Wrong(here, _ => 1);
            Photo? best = null;
            var most = double.MinValue;
            foreach (var photo in byScene[scene.Background].Concat(scene.Word is null ? Enumerable.Empty<Photo>() : kin.Prepend(scene.Word).SelectMany(w => byWord[w])).Distinct())
            {
                var score = Meaning(photo, scene, kin) + random.NextDouble() - (used.Contains(photo) ? 50 : 0);
                score += Math.Min(3, named.Sum(w => 1.6 * Shows(photo, w)));
                if (photo.A > 0) score -= here.Any(Creatures.Contains) ? 2.5 * (photo.A - 1) : 3 * photo.A - (named.Length > 0 ? 1 : 0); // a goose says nothing about a broken heart
                score -= 3 * Contradicts(photo, wrongHere) + 1.5 * Contradicts(photo, wrong);
                if (score + 1 > most) score += Look(photo, scene); // slower, and never worth more than 1
                if (score > most) (best, most) = (photo, score);
            }
            return best;
        }

        static double Meaning(Photo photo, MontageScene scene, string[] kin)
        {
            var score = photo.S == scene.Background ? 2.0 : 0;
            if (scene.Word is not { } word) return score;
            if (photo.W.Length > 0 && photo.W[0] == word) return score + 8;
            var shows = Shows(photo, word);
            if (shows == 1) return score + 6; // checked by a person, but not what the photo is mostly about
            for (var i = 0; i < kin.Length; i++)
                if (Shows(photo, kin[i]) == 1) return score + 3 - i * 0.6 + shows;
            return score + 7 * shows; // only its title says so: a fire at night is no night
        }

        double Look(Photo photo, MontageScene scene)
        {
            if (photo.Look is not { } look) return 0;
            var alike = 0.0;
            foreach (var other in looks) alike = Math.Max(alike, 1 - Apart(other, look) / 16); // the same place from another side
            var mood = (scene.Strength - 0.5) * (photo.Bright - 0.9); // strong moments are brighter and more colourful
            if (scene.Word is "sun" or "sunrise" or "summer" or "rainbow") mood += photo.Bright - 1.2; // a sun one can't see
            return Math.Clamp(mood * 1.2, -1, 0.5) - 5 * alike;
        }
    }

    /// <summary>1: a person saw it in the photo; half: its title says so; 0: no.</summary>
    private static double Shows(Photo photo, string word) => Array.IndexOf(photo.W, word) is var at && at < 0 ? 0 : at < Math.Max(1, photo.N) ? 1 : 0.5;

    /// <summary>What contradicts these words, what would excuse it, and how much it matters, from 0 to 1. Words that contradict each other cancel out.</summary>
    private static List<(HashSet<string> Wrong, HashSet<string> Right, double Much)> Wrong(IReadOnlyCollection<string> words, Func<string, int> times)
    {
        var all = new List<(HashSet<string>, HashSet<string>, double)>();
        foreach (var (one, other) in Clashes)
        {
            var (a, b) = (words.Where(one.Contains).Sum(times), words.Where(w => !one.Contains(w) && other.Contains(w)).Sum(times));
            if (a != b) all.Add(a > b ? (other, one, (a - b) / (double)(a + b)) : (one, other, (b - a) / (double)(a + b)));
        }
        return all;
    }

    private static double Contradicts(Photo photo, List<(HashSet<string> Wrong, HashSet<string> Right, double Much)> all)
    {
        var worst = 0.0;
        foreach (var (wrong, right, much) in all)
            if (much > worst && Array.Exists(photo.W, wrong.Contains) && !Array.Exists(photo.W, right.Contains)) worst = much;
        return worst;
    }

    private static double Apart(byte[] a, byte[] b)
    {
        var sum = 0;
        for (var i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return sum / (double)a.Length;
    }

    /// <summary>A picture by the name <see cref="Choose"/> gave it, for the player's page.</summary>
    public static byte[]? Read(string name)
    {
        var cut = name.IndexOf('/');
        if (cut <= 0) return null;
        var pack = Files().FirstOrDefault(f => f.Name == name[..cut]); // only files that are in the folder
        if (pack is null) return null;
        try
        {
            using var zip = ZipFile.OpenRead(pack.FullName);
            if (zip.GetEntry(name[(cut + 1)..]) is not { Length: > 0 and <= Largest } entry) return null;
            using var stream = entry.Open();
            var bytes = new byte[entry.Length];
            stream.ReadExactly(bytes);
            return IsWebp(bytes) ? bytes : null;
        }
        catch (Exception ex) when (IsBroken(ex)) { return null; }
    }

    /// <summary>The page with all the packs. Its release must never be GitHub's "latest", which the updater reads.</summary>
    public const string Page = $"https://github.com/{UpdateService.Repository}/releases/tag/packs-1";

    /// <summary>Copies a pack into the folder, if it is one; returns how many pictures it has. Not for the UI thread: a pack has hundreds of MB.</summary>
    public static int Add(string path)
    {
        var (photos, things) = Index(path);
        var count = photos.Count + things.Count;
        if (count == 0) throw new InvalidDataException("no pictures");
        Directory.CreateDirectory(Folder);
        var to = Path.Combine(Folder, Path.GetFileName(path));
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) return count;
        File.Copy(path, to + ".new", overwrite: true);
        File.Move(to + ".new", to, overwrite: true);
        return count;
    }

    public static void Remove()
    {
        foreach (var file in Files()) file.Delete();
    }

    public static bool IsBroken(Exception ex) => ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or NotSupportedException;

    private static bool IsWebp(ReadOnlySpan<byte> b) => b.Length > 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8);
}
