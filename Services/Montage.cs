// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Text.Json.Serialization;

namespace DIsland.Services;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageStyle { Auto, Cinematic, Hype, Clean, Dreamy, Theatre, Cosmos, Collage }

/// <summary>
/// What is behind the words. All but the last row are whole photos (tools/scenes/photos.py), several of each; the
/// last row is drawn by a shader, Orbs and Seats with moons and seats before it. Nothing is ever pasted into a photo:
/// cut-out people looked wrong in every scene.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageBackground
{
    Sea, Field, Mountains, Forest, Autumn, Blossom, Snow, Road, Night, Rain, City, Clouds, Fire, Desert, Stage, Room,
    Couple, Person, Umbrella, Dancers, House, Tree, Car, Train, Boat, Ship, Birds, Balloon, Lanterns, Butterflies, Plane, Moon,
    Hall, Crowd, Pair, // Theatre
    Nebula, Galaxy, Earth, Planet, Aurora, Trails, // Cosmos
    Haze, Contours, Rays, Rings, Planes, Orbs, Seats,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageLayout
{
    Lead,   // the main word large and hand-lettered, the others small above and below it
    Slam,   // one huge word at a time
    Stack,  // a word per row
    Poster, // rows as wide as each other
    Split,  // words on both halves of the screen
    Echo,   // one phrase, repeated in outline
    Spread, // letters moving apart, for held words
    Drift,  // the line, floating
    Quiet,  // the line, small, in a corner
    Flight, // the words hang in space, and the camera flies from one to the next
    Block,  // words of different kinds locked into one block
    Reveal, // Theatre: one large word, uncovered along its letters, the rest in small handwriting below
    Stars,  // Cosmos: the main word, with a constellation drawn through its letters
    Orbit,  // Cosmos: the line along the path of a planet
    Sheet,  // Collage: the line printed on a poster of cut paper, inked as it is sung
    Title,  // no words: the song's name
    Empty,  // no words: only the background
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageEnter
{
    Cut, Punch, Whip, Fade,
    Through, // the words before rush past the camera, and these are behind them
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageEffect
{
    Shake,
    Ghost, // coloured copies that snap together
    Flash,
    Swap,  // dark words on a plane of the song's colour
}

/// <summary>A photo from a <see cref="PicturePack"/>, where words have room in it (l, c or r), its motion map, and whether it shows a light that may cast rays.</summary>
public sealed record MontagePhoto(string File, string Side, string? Move = null, bool Sunny = false);

/// <summary>A background, until the next scene. Times are in seconds of the song. <paramref name="Word"/>: what of the
/// scene's kind the lyrics name, such as a rose for Blossom. <paramref name="Part"/>: the part of the song, in styles with <see cref="MontageWorlds"/>. <paramref name="Names"/>: everything its own lines name,
/// and when. <paramref name="Strength"/>: how strong the song is there, 0 to 1. Without a <paramref name="Photo"/>, a built-in one plays.</summary>
public sealed record MontageScene(double At, MontageBackground Background, int Seed, string? Word = null, MontagePhoto? Photo = null, IReadOnlyList<MontageName>? Names = null, double Strength = 0.5, string? Part = null);

/// <summary>Something that can be pictured, in the line that starts at <paramref name="At"/>.</summary>
public sealed record MontageName(double At, string Word);

/// <summary>Words <paramref name="From"/> … of a line on screen. Without words, <paramref name="Line"/> is -1.
/// <paramref name="Impact"/>: how much its words stand out in the song, 0 to 1, for their size and effect; null if not known.
/// <paramref name="Lead"/>: the main word, for <see cref="MontageLayout.Lead"/>. <paramref name="Names"/>: what can be pictured among its words, for the way they move.
/// <paramref name="Things"/>: the same with their words, and what comes to them.</summary>
public sealed record MontageShot(double At, double Until, int Line, int From, int Count, MontageLayout Layout,
    MontageEnter Enter, IReadOnlyList<MontageEffect> Effects, int Seed, int Lead = 0, IReadOnlyList<string>? Names = null, double? Impact = null, IReadOnlyList<MontageThing>? Things = null);

/// <summary>Something small that comes to word <paramref name="Word"/> of the shot's line, which names <paramref name="What"/>. <see cref="SmallThings"/> chooses its
/// <paramref name="Kind"/> and picture. <paramref name="Faces"/>: -1 left, 1 right, 0 neither. <paramref name="Does"/>: what happens to it in
/// the line, <paramref name="Shows"/>: what the picture shows where a kind is a mixed one ("globe" of travel).</summary>
public sealed record MontageThing(int Word, string What, string Kind = "", string File = "", int Faces = 0, IReadOnlyList<string>? Does = null, string? Shows = null);

/// <summary>
/// An edit of one song. It points at the lyrics by line and word and never contains them, so it can be shared.
/// </summary>
public sealed record Montage(int Version, MontageStyle Style, bool Calm, IReadOnlyList<MontageScene> Scenes,
    IReadOnlyList<MontageShot> Shots);

/// <summary>
/// Makes a montage for any song by itself: from the times of its words if it has them, of its lines if not, and
/// without lyrics from the title. The pictures are of what the lyrics sing about (<see cref="SceneWords"/>).
/// The same song and seed always give the same montage.
/// </summary>
public static class MontageDirector
{
    private const double Gap = 4;        // without singing for this long: only the scene
    private const double Linger = 2.5;   // a line stays this long after its last word began
    private const double Bright = 1;     // at least this long between flashes and swaps: well under three a second (WCAG 2.3.1)

    /// <param name="Words">How many words a shot should have, and at most.</param>
    /// <param name="Scene">About how long a scene lasts, shorter where the song is strong.</param>
    /// <param name="Least">No scene is shorter.</param>
    /// <param name="Whole">How often a line stays in one piece, for the shots that travel along it.</param>
    /// <param name="Backgrounds">For songs, or parts of them, with nothing to picture.</param>
    private sealed record Taste(double Words, int Most, double Scene, double Least, double Whole, MontageBackground[] Backgrounds, MontageLayout[] Layouts, MontageEnter[] Enters);

    private static readonly Dictionary<MontageStyle, Taste> Tastes = new()
    {
        [MontageStyle.Cinematic] = new(2.6, 4, 9, 3, .3,
            new[] { MontageBackground.Field, MontageBackground.Clouds, MontageBackground.Mountains, MontageBackground.Road, MontageBackground.Sea, MontageBackground.Night },
            new[] { MontageLayout.Lead },
            new[] { MontageEnter.Fade }),
        [MontageStyle.Hype] = new(2.4, 5, 5, 2.2, .4,
            new[] { MontageBackground.Stage, MontageBackground.Rays, MontageBackground.City, MontageBackground.Rings, MontageBackground.Planes, MontageBackground.Road },
            new[] { MontageLayout.Slam, MontageLayout.Slam, MontageLayout.Poster, MontageLayout.Stack, MontageLayout.Split, MontageLayout.Echo, MontageLayout.Block },
            new[] { MontageEnter.Cut, MontageEnter.Punch, MontageEnter.Whip, MontageEnter.Through }),
        [MontageStyle.Clean] = new(4, 6, 10, 4, .3,
            new[] { MontageBackground.Planes, MontageBackground.Contours, MontageBackground.Desert, MontageBackground.Rings },
            new[] { MontageLayout.Poster, MontageLayout.Stack, MontageLayout.Drift, MontageLayout.Split, MontageLayout.Quiet, MontageLayout.Block },
            new[] { MontageEnter.Cut, MontageEnter.Cut, MontageEnter.Punch }),
        [MontageStyle.Dreamy] = new(7, 10, 13, 6, 0,
            new[] { MontageBackground.Haze, MontageBackground.Clouds, MontageBackground.Blossom, MontageBackground.Night },
            new[] { MontageLayout.Drift, MontageLayout.Drift, MontageLayout.Quiet, MontageLayout.Stack },
            new[] { MontageEnter.Fade }),
        [MontageStyle.Theatre] = new(2.3, 4, 8, 3.5, 0,
            new[] { MontageBackground.Hall }, // their places are in MontageWorlds
            new[] { MontageLayout.Reveal },
            new[] { MontageEnter.Cut }),
        [MontageStyle.Cosmos] = new(3, 5, 10, 4.5, .3,
            new[] { MontageBackground.Earth },
            new[] { MontageLayout.Stars, MontageLayout.Stars, MontageLayout.Orbit },
            new[] { MontageEnter.Fade }),
        [MontageStyle.Collage] = new(7, 10, 7, 3, 0,
            new[] { MontageBackground.Road, MontageBackground.City, MontageBackground.Sea, MontageBackground.Clouds, MontageBackground.Field, MontageBackground.Night },
            new[] { MontageLayout.Sheet },
            new[] { MontageEnter.Whip, MontageEnter.Whip, MontageEnter.Whip, MontageEnter.Through, MontageEnter.Punch, MontageEnter.Cut }), // a flight, a hole, another sheet on top, a tear
    };

    /// <param name="remix">Another number, another cut.</param>
    /// <param name="calm">Nothing sudden: no shaking, flashes or whips.</param>
    public static Montage Create(string title, string artist, double seconds, Lyrics? lyrics, MontageStyle style, int remix = 0, bool calm = false)
    {
        var random = new Random(Hash($"{title}\n{artist}") + remix * 7919);
        var lines = lyrics is { Synced: true, Instrumental: false } ? lyrics.Lines : Array.Empty<LyricLine>();
        if (style == MontageStyle.Auto) style = Suits(lines);
        var taste = TasteOf(style, calm);
        var shots = new List<MontageShot>();
        var held = calm ? null : WordTimes.Held(lines);
        var hits = SceneWords.Find(lines.Select(l => l.Text).Append(title).ToArray()); // the title counts as a last line
        var pictured = hits.Where(h => h.Line < lines.Count && Views.ContainsKey(h.What)).Select(h => (h.Line, Word: WordAt(lines[h.Line], h.At))).ToHashSet();
        var repeats = lines.Where(l => l.Text.Length > 0).GroupBy(l => Key(l.Text)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var remembered = new Dictionary<string, int>(); // a repeated line gets the same shots again
        if (!(seconds > 0) && lines.Count == 0) seconds = 600; // a live stream, or the player sends the length a moment later
        var end = Math.Max(seconds, lines.Count > 0 ? lines[^1].Start.TotalSeconds + Linger : 0);
        var at = 0.0;
        MontageLayout? last = null;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Text.Trim().Length == 0) continue;
            var start = line.Start.TotalSeconds;
            var next = i + 1 < lines.Count ? lines[i + 1].Start.TotalSeconds : end;
            if (start >= end) break;
            if (next - start < 0.05) continue; // a second voice at the same moment
            Without(at, start);

            var key = Key(line.Text);
            if (!remembered.TryGetValue(key, out var seed))
            {
                seed = random.Next();
                if (repeats.Contains(key)) remembered[key] = seed;
            }
            var own = new Random(seed);
            var lastWord = line.Words is { Count: > 0 } w ? Math.Max((w[^1].End ?? w[^1].Start).TotalSeconds, w[^1].Start.TotalSeconds) : start + 2;
            var until = next - lastWord > (line.Guessed ? Gap + 2 : Gap) ? Math.Min(lastWord + (line.Guessed ? Linger + 1.5 : Linger), next) : next; // it may be sung slower than estimated
            // Some lines stay whole, and the camera travels along them.
            var travels = !calm && line.Words is { Count: >= 3 and <= 8 } && until - start >= 1.4 && own.NextDouble() < taste.Whole && !(style == MontageStyle.Cosmos && last == MontageLayout.Flight);
            foreach (var (from, count) in travels ? new() { (0, line.Words!.Count) } : line.Words is { Count: > 0 } sung ? MontagePlanner.Phrases(sung, until, line.Guessed ? Math.Max(taste.Words, 5) : taste.Words, taste.Most) : new() { (0, 0) }) // fewer cuts that rest on an estimate
            {
                var begins = from == 0 ? start : line.Words![from].Start.TotalSeconds;
                var ends = line.Words is { } words && from + count < words.Count ? words[from + count].Start.TotalSeconds : until;
                if (ends - begins < 0.05) continue;
                var layout = travels ? style == MontageStyle.Cosmos ? MontageLayout.Flight : own.NextDouble() < (last == MontageLayout.Flight ? 0 : last == MontageLayout.Block ? 1 : .6) ? MontageLayout.Flight : MontageLayout.Block : Layout(line, from, count, ends - begins, taste, last, own, MontageWorlds.Has(style));
                last = layout;
                shots.Add(new MontageShot(begins, ends, i, from, count, layout, calm && style == MontageStyle.Collage ? MontageEnter.Fade : taste.Enters[own.Next(taste.Enters.Length)],
                    calm ? Array.Empty<MontageEffect>() : Effects(style, layout, own), own.Next(1 << 20), LeadWord(line, from, count, k => pictured.Contains((i, k)), held?[i]), Impact: ImpactOf(line, from, count)));
            }
            at = until;
        }
        Without(at, end);
        var scenes = Scenes();
        if (style == MontageStyle.Theatre && !calm) // a warm flash into each chorus, and sometimes to the moons
            for (var i = 1; i < scenes.Count; i++)
                if ((scenes[i].Part == MontageWorlds.Chorus && scenes[i - 1].Part != MontageWorlds.Chorus) || (scenes[i].Background == MontageBackground.Orbs && scenes[i].Seed % 2 == 0))
                    if (shots.FindIndex(s => Math.Abs(s.At - scenes[i].At) < 0.001) is >= 0 and var k) shots[k] = shots[k] with { Effects = new[] { MontageEffect.Flash } };
        LimitFlashes(shots);
        // Time, days and things such as a mirror have cutouts only: no photo shows them, and they don't count for the scenes.
        var things = hits.Where(h => h.Line < lines.Count && (Views.ContainsKey(h.What) || SmallThings.Has(h.What))).Select(h => (h.Line, Word: WordAt(lines[h.Line], h.At), h.What)).ToLookup(h => h.Line);
        for (var i = 0; i < shots.Count; i++)
        {
            if (shots[i] is not { Line: >= 0 } shot) continue;
            var own = things[shot.Line].Where(h => h.Word >= shot.From && h.Word < shot.From + shot.Count).ToArray();
            if (own.Length == 0) continue;
            var names = own.Select(h => h.What).Where(Views.ContainsKey).Distinct().ToArray();
            shots[i] = shot with { Names = names.Length > 0 ? names : shot.Names, Things = calm ? null : own.Select(h => new MontageThing(h.Word, h.What)).Distinct().ToArray() };
        }
        return new Montage(4, style, calm, scenes, shots);

        // Between the singing: the title at the start, and otherwise only the scene. (The album art used to come up
        // in these breaks, which looked random.)
        void Without(double from, double to)
        {
            if (to - from <= 0.05) return;
            if (to - from < 1.5 && shots.Count > 0) // too short for anything: the last words stay
            {
                shots[^1] = shots[^1] with { Until = to };
                return;
            }
            var count = Math.Max(1, (int)Math.Round((to - from) / 7));
            for (var n = 0; n < count; n++)
            {
                var layout = shots.Count == 0 || (lines.Count == 0 && n % 4 == 0) ? MontageLayout.Title : MontageLayout.Empty;
                shots.Add(new MontageShot(from + (to - from) * n / count, from + (to - from) * (n + 1) / count, -1, 0, 0, layout,
                    MontageEnter.Fade, Array.Empty<MontageEffect>(), random.Next(1 << 20)));
            }
        }

        // What the song sings about decides the pictures: a line's own words first, then what the rest of the song is about.
        List<MontageScene> Scenes()
        {
            var views = hits.Where(h => Views.ContainsKey(h.What)).ToLookup(h => h.Line, h => Views[h.What]);
            var about = views.SelectMany(g => g).GroupBy(v => v.Scene).ToDictionary(g => g.Key, g => g.Sum(v => v.Weight));
            var titled = views[lines.Count].Select(v => (v.Scene, v.Weight)).ToArray();
            // A scene never changes in the middle of a line.
            var starts = Enumerable.Range(0, shots.Count).Where(k => shots[k].Line < 0 || shots[k].From == 0).ToArray();
            var paces = starts.Select(Pace).ToArray();
            var usual = paces.Where(x => x > 0).DefaultIfEmpty(1).OrderBy(x => x).ToArray() is var sorted ? sorted[sorted.Length / 2] : 1;
            if (MontageWorlds.Has(style))
                return MontageWorlds.Scenes(style, starts.Select((s, k) => new MontageWorlds.Moment(shots[s].At, Until(k), shots[s].Line >= 0,
                    shots[s].Line >= 0 && Key(lines[shots[s].Line].Text) is { Length: > 3 } own && repeats.Contains(own), shots[s].Line < 0 ? 0.4 : Math.Clamp(0.5 + 0.25 * (paces[k] / usual - 1), 0.2, 1),
                    shots[s].Line < 0 ? Array.Empty<string>() : hits.Where(h => h.Line == shots[s].Line).Select(h => h.What).ToArray())).ToArray(), taste.Scene, taste.Least, random);
            // In the breaks, what the song is most about, but no animals: nobody sings of the one on screen. They're for the lines that name them.
            foreach (var animal in new[] { MontageBackground.Birds, MontageBackground.Butterflies }) if (about.ContainsKey(animal)) about[animal] = -about.Values.Max();
            var rest = about.Where(a => a.Value > 0).OrderByDescending(a => a.Value).ThenBy(a => a.Key).Take(4).Select(a => (a.Key, 1)).ToArray();
            var spots = new List<MontagePlanner.Spot>();
            for (var k = 0; k < starts.Length; k++)
            {
                var shot = shots[starts[k]];
                var key = shot.Line >= 0 ? Key(lines[shot.Line].Text) : "";
                var chorus = key.Length > 3 && repeats.Contains(key);
                var wanted = shot.Line >= 0 ? views[shot.Line].Select(v => (v.Scene, v.Weight)).ToArray() : k == 0 && titled.Length > 0 ? titled : rest;
                spots.Add(new(shot.At, Until(k), key, wanted,
                    shot.Line < 0 ? 0.4 : Math.Clamp(0.45 + 0.25 * (paces[k] / usual - 1) + (chorus ? 0.3 : 0), 0.2, 1),
                    chorus && !(k > 0 && spots[k - 1].Key is { Length: > 3 } before && repeats.Contains(before))));
            }
            var plan = MontagePlanner.Scenes(spots, taste.Scene, taste.Least, about, taste.Backgrounds, random);
            return plan.Select((s, i) =>
            {
                var to = i + 1 < plan.Count ? plan[i + 1].At : double.MaxValue;
                var own = shots.Where(x => x.Line >= 0 && x.At >= s.At - 0.001 && x.At < to - 0.001).Select(x => x.Line).ToHashSet();
                var named = hits.Where(h => own.Contains(h.Line) && Views.ContainsKey(h.What)).Select(h => new MontageName(shots.First(x => x.Line == h.Line).At, h.What)).Distinct().ToArray();
                return new MontageScene(s.At, s.Scene, random.Next(1 << 20), Named(s.Scene, own), null, named,
                    Math.Round(spots.Where(x => x.At >= s.At - 0.001 && x.At < to - 0.001).Select(x => x.Strength).DefaultIfEmpty(0.5).Average(), 2));
            }).ToList();

            // The word the scene is there for: from its own lines, else what the song names most of its kind.
            string? Named(MontageBackground scene, HashSet<int> own)
            {
                return hits.Where(h => Views.TryGetValue(h.What, out var v) && v.Scene == scene)
                    .GroupBy(h => h.What).OrderByDescending(g => g.Count(h => own.Contains(h.Line)) * 100 * Views[g.Key].Weight + g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault()?.Key;
            }

            double Until(int k) => k + 1 < starts.Length ? shots[starts[k + 1]].At : shots[^1].Until;
            double Pace(int shot, int k) => shots[shot].Line < 0 ? 0 : Math.Max(1, lines[shots[shot].Line].Words?.Count ?? 4) / Math.Max(0.4, Until(k) - shots[shot].At);
        }
    }

    /// <summary>The word a letter of the line belongs to, counted by spaces if the words have no times.</summary>
    private static int WordAt(LyricLine line, int letter)
    {
        if (line.Words is null) return line.Text[..letter].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var from = 0;
        for (var k = 0; k < line.Words.Count; k++)
        {
            var text = line.Words![k].Text.Trim();
            var at = line.Text.IndexOf(text, from, StringComparison.Ordinal);
            if (at < 0) break;
            from = at + text.Length;
            if (letter < from) return k;
        }
        return -1;
    }

    /// <summary>No scene of the montage should be shorter.</summary>
    internal static double Least(Montage montage) => TasteOf(montage.Style, montage.Calm).Least;

    /// <summary>In the calm version, the lively styles cut as Dreamy does.</summary>
    private static Taste TasteOf(MontageStyle style, bool calm) => Tastes[calm && style is MontageStyle.Hype or MontageStyle.Clean ? MontageStyle.Dreamy : style];

    internal static MontageBackground SceneOf(string word) => Views[word].Scene;

    /// <summary>What a word looks like. The heavier one wins within a line.</summary>
    private sealed record View(MontageBackground Scene, int Weight = 2);

    private static readonly Dictionary<string, View> Views = new()
    {
        ["sea"] = new(MontageBackground.Sea, 3), ["ocean"] = new(MontageBackground.Sea, 3), ["wave"] = new(MontageBackground.Sea), ["beach"] = new(MontageBackground.Sea), ["island"] = new(MontageBackground.Sea), ["river"] = new(MontageBackground.Sea), ["lake"] = new(MontageBackground.Sea), ["water"] = new(MontageBackground.Sea, 1), ["sunset"] = new(MontageBackground.Sea), ["evening"] = new(MontageBackground.Sea, 1), ["boat"] = new(MontageBackground.Boat, 4), ["ship"] = new(MontageBackground.Ship, 4),
        ["sky"] = new(MontageBackground.Clouds), ["cloud"] = new(MontageBackground.Clouds, 3), ["angel"] = new(MontageBackground.Clouds), ["rainbow"] = new(MontageBackground.Clouds), ["wind"] = new(MontageBackground.Clouds, 1), ["dream"] = new(MontageBackground.Clouds, 1), ["bird"] = new(MontageBackground.Birds, 3), ["wing"] = new(MontageBackground.Birds), ["flight"] = new(MontageBackground.Birds), ["balloon"] = new(MontageBackground.Balloon, 4), ["airplane"] = new(MontageBackground.Plane, 4),
        ["mountain"] = new(MontageBackground.Mountains, 3), ["hill"] = new(MontageBackground.Mountains), ["morning"] = new(MontageBackground.Mountains, 1), ["sunrise"] = new(MontageBackground.Mountains), ["forest"] = new(MontageBackground.Forest, 3), ["tree"] = new(MontageBackground.Tree), ["autumn"] = new(MontageBackground.Autumn, 3), ["leaf"] = new(MontageBackground.Autumn),
        ["spring"] = new(MontageBackground.Blossom), ["garden"] = new(MontageBackground.Blossom), ["flower"] = new(MontageBackground.Blossom), ["rose"] = new(MontageBackground.Blossom), ["butterfly"] = new(MontageBackground.Butterflies, 4), ["field"] = new(MontageBackground.Field), ["sunflower"] = new(MontageBackground.Field, 4), ["summer"] = new(MontageBackground.Field), ["sun"] = new(MontageBackground.Field),
        ["city"] = new(MontageBackground.City, 3), ["street"] = new(MontageBackground.City), ["bridge"] = new(MontageBackground.City), ["light"] = new(MontageBackground.City, 1), ["rain"] = new(MontageBackground.Rain, 3), ["umbrella"] = new(MontageBackground.Umbrella, 4), ["storm"] = new(MontageBackground.Rain), ["thunder"] = new(MontageBackground.Rain), ["lightning"] = new(MontageBackground.Rain), ["tear"] = new(MontageBackground.Person, 1), ["crying"] = new(MontageBackground.Person, 1),
        ["snow"] = new(MontageBackground.Snow, 3), ["winter"] = new(MontageBackground.Snow), ["ice"] = new(MontageBackground.Snow), ["road"] = new(MontageBackground.Road), ["travel"] = new(MontageBackground.Road), ["car"] = new(MontageBackground.Car, 3), ["train"] = new(MontageBackground.Train, 3), ["night"] = new(MontageBackground.Night), ["moon"] = new(MontageBackground.Moon, 3), ["star"] = new(MontageBackground.Night), ["darkness"] = new(MontageBackground.Night, 1), ["lantern"] = new(MontageBackground.Lanterns, 4),
        ["fire"] = new(MontageBackground.Fire), ["flame"] = new(MontageBackground.Fire), ["candle"] = new(MontageBackground.Fire), ["desert"] = new(MontageBackground.Desert, 3), ["sand"] = new(MontageBackground.Desert), ["dance"] = new(MontageBackground.Dancers), ["party"] = new(MontageBackground.Stage), ["music"] = new(MontageBackground.Stage, 1), ["song"] = new(MontageBackground.Stage, 1),
        ["window"] = new(MontageBackground.Room), ["sleep"] = new(MontageBackground.Room), ["bed"] = new(MontageBackground.Room), ["house"] = new(MontageBackground.House), ["home"] = new(MontageBackground.House), ["love"] = new(MontageBackground.Couple, 1), ["kiss"] = new(MontageBackground.Couple), ["heart"] = new(MontageBackground.Couple, 1),
    };

    /// <summary>Very fast singing suits hard cuts; hand-lettered words need time to appear.</summary>
    private static MontageStyle Suits(IReadOnlyList<LyricLine> lines)
    {
        double words = 0, time = 0;
        for (var i = 0; i + 1 < lines.Count; i++)
        {
            if (lines[i].Text.Length == 0) continue;
            var length = (lines[i + 1].Start - lines[i].Start).TotalSeconds;
            if (length is <= 0.05 or > 8) continue; // a break after it, so its length isn't known
            words += lines[i].Words?.Count ?? lines[i].Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            time += length;
        }
        return time > 0 && words / time >= 3 ? MontageStyle.Hype : MontageStyle.Cinematic;
    }

    private static MontageLayout Layout(LyricLine line, int from, int count, double length, Taste taste, MontageLayout? last, Random random, bool world)
    {
        if (taste.Layouts is [var only]) return only;
        if (line.Words is not { } words)
            return Pick(line.Text.Length < 14 ? new[] { MontageLayout.Drift } : new[] { MontageLayout.Drift, MontageLayout.Drift, MontageLayout.Quiet });

        var texts = Enumerable.Range(from, count).Select(k => words[k].Text.Trim()).ToArray();
        var letters = texts.Sum(t => t.Length);
        if (!world && count <= 2 && letters <= 14 && line.HeldUntil(from + count - 1) is not null && texts.All(CanSpread)) return MontageLayout.Spread;
        var fits = taste.Layouts.Where(layout => layout switch
        {
            // A word needs time to be read, and one alone on the screen most of all.
            MontageLayout.Slam => !line.Guessed && length / count >= 0.22 && texts.All(t => t.Length <= 12),
            MontageLayout.Block => count is >= 2 and <= 6 && texts.All(t => t.Length <= 14),
            MontageLayout.Stack or MontageLayout.Poster => count <= 6 && texts.All(t => t.Length <= 16),
            MontageLayout.Split => count is >= 2 and <= 6 && texts.All(t => t.Length <= 12),
            MontageLayout.Echo => count <= 3 && letters <= 16 && length >= 0.7,
            MontageLayout.Quiet => letters >= 14, // one small word in a corner looks lost
            MontageLayout.Orbit => count >= 2 && letters is >= 9 and <= 40 && length >= 1.2 && texts.All(CanBend),
            _ => true,
        }).ToArray();
        // Large layouts for what stands out, small ones for what is nearly whispered.
        if (ImpactOf(line, from, count) is { } impact && (impact >= 0.75 || impact <= 0.25)
            && fits.Where(l => (l is MontageLayout.Slam or MontageLayout.Poster or MontageLayout.Stack or MontageLayout.Echo) == (impact >= 0.75)).ToArray() is { Length: > 0 } suited) fits = suited;
        return fits.Length == 0 ? MontageLayout.Drift : Pick(fits);

        MontageLayout Pick(MontageLayout[] from)
        {
            var other = from.Where(l => l != last).ToArray();
            return other.Length > 0 ? other[random.Next(other.Length)] : from[random.Next(from.Length)];
        }
    }

    /// <summary>Mostly its strongest word, as that's the one people hear; null where that isn't known.</summary>
    private static double? ImpactOf(LyricLine line, int from, int count)
    {
        var words = line.Words?.Skip(from).Take(count).Select(w => w.Impact).OfType<double>().ToArray();
        return words is { Length: > 0 } ? Math.Round(0.7 * Math.Pow(words.Max(), words.Length) + 0.3 * words.Average(), 2) : null; // of more words, one is more likely to be strong
    }

    /// <summary>The word the user chose, else one that is held, the clear favourite of <see cref="BigWords"/>, the one that is pictured, or what its length and its letters say.</summary>
    private static int LeadWord(LyricLine line, int from, int count, Func<int, bool> pictured, double?[]? held)
    {
        if (line.Words is not { } words || count == 0)
        {
            var parts = line.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); // as the player does
            return parts.Length == 0 ? 0 : Enumerable.Range(0, parts.Length).MaxBy(k => Math.Min(parts[k].Length, 19) + (pictured(k) ? 20 : 0));
        }
        var loud = Enumerable.Range(from, count).Select(k => words[k].Impact ?? 0).OrderDescending().ToArray();
        var favourite = loud.Length > 1 && loud[0] >= 0.9 && loud[0] - loud[1] >= 0.4 ? loud[0] : 2;
        var chosen = words.All(w => w.Impact is 1 or 0.2) && words.Any(w => w.Impact is 1); // by the user (BigWords.Fill); the model's lowest is 0
        double Weight(int k)
        {
            var until = words[k].End ?? (k + 1 < words.Count ? words[k + 1].Start : words[k].Start);
            return Math.Clamp((until - words[k].Start).TotalSeconds, 0, 3) * 3 + Math.Min(words[k].Text.Trim().Length, 10) + 14 * (words[k].Impact ?? 0) + (pictured(k) ? 20 : 0)
                + (held?[k] is not null ? 34 : 0) + (words[k].Impact >= favourite ? 22 : 0) + (chosen && words[k].Impact is 1 ? 60 : 0);
        }
        return Enumerable.Range(from, count).MaxBy(Weight);
    }

    /// <summary>Letters of these scripts can stand apart; Arabic or Indic ones would fall to pieces.</summary>
    private static bool CanSpread(string text) => text.All(c => c < 0x0590 || c is >= '\u3040' and <= '\u30FF' or >= '\u4E00' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7A3' or '\u2019');

    /// <summary>Not right-to-left: browsers set that along a path letter by letter, in the wrong order.</summary>
    private static bool CanBend(string text) => !text.Any(c => c is >= '\u0590' and <= '\u08FF');

    private static MontageEffect[] Effects(MontageStyle style, MontageLayout layout, Random random)
    {
        if (style is MontageStyle.Dreamy or MontageStyle.Cinematic or MontageStyle.Collage || MontageWorlds.Has(style)) return Array.Empty<MontageEffect>();
        var effects = new List<MontageEffect>();
        var strong = layout is MontageLayout.Slam or MontageLayout.Poster or MontageLayout.Stack or MontageLayout.Echo;
        if (style == MontageStyle.Hype)
        {
            if (layout == MontageLayout.Slam || random.NextDouble() < 0.3) effects.Add(MontageEffect.Shake);
            if (strong && random.NextDouble() < 0.45) effects.Add(MontageEffect.Ghost);
            if (random.NextDouble() < 0.25) effects.Add(MontageEffect.Flash);
        }
        if (strong && random.NextDouble() < (style == MontageStyle.Hype ? 0.25 : 0.15)) effects.Add(MontageEffect.Swap);
        return effects.ToArray();
    }

    private static void LimitFlashes(List<MontageShot> shots)
    {
        var last = double.MinValue;
        for (var i = 0; i < shots.Count; i++)
        {
            var shot = shots[i];
            if (!shot.Effects.Any(e => e is MontageEffect.Flash or MontageEffect.Swap)) continue;
            // A swap changes the screen twice, so it also has to last; one of the two is enough.
            var swap = shot.Effects.Contains(MontageEffect.Swap) && shot.Until - shot.At >= Bright;
            var allowed = shot.At - last >= Bright;
            shots[i] = shot with { Effects = shot.Effects.Where(e => e switch
            {
                MontageEffect.Swap => allowed && swap,
                MontageEffect.Flash => allowed && !swap,
                _ => true,
            }).ToArray() };
            if (allowed) last = swap ? shot.Until : shot.At;
        }
    }

    private static string Key(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>The same in every run, unlike <see cref="string.GetHashCode()"/>.</summary>
    private static int Hash(string text)
    {
        var hash = 2166136261;
        foreach (var c in text) hash = (hash ^ c) * 16777619;
        return (int)(hash & 0x3FFFFFFF);
    }
}
