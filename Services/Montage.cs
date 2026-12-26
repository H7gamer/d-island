// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Text.Json.Serialization;

namespace DIsland.Services;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageStyle { Auto, Cinematic, Hype, Clean, Dreamy }

/// <summary>
/// What is behind the words. All but the last five are whole photos (tools/scenes/photos.py), several of each; the
/// last five are drawn by a shader. Nothing is ever pasted into a photo: cut-out people looked wrong in every scene.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageBackground
{
    Sea, Field, Mountains, Forest, Autumn, Blossom, Snow, Road, Night, Rain, City, Clouds, Fire, Desert, Stage, Room,
    Couple, Person, Umbrella, Dancers, House, Tree, Car, Train, Boat, Ship, Birds, Balloon, Lanterns, Butterflies, Plane, Moon,
    Haze, Contours, Rays, Rings, Planes,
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
    Title,  // no words: the song's name
    Empty,  // no words: only the background
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageEnter { Cut, Punch, Whip, Fade }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MontageEffect
{
    Shake,
    Ghost, // coloured copies that snap together
    Flash,
    Swap,  // dark words on a plane of the song's colour
}

/// <summary>A background, until the next scene. Times are in seconds of the song.</summary>
public sealed record MontageScene(double At, MontageBackground Background, int Seed);

/// <summary>Words <paramref name="From"/> … of a line on screen. Without words, <paramref name="Line"/> is -1.
/// <paramref name="Lead"/>: the main word, for <see cref="MontageLayout.Lead"/>.</summary>
public sealed record MontageShot(double At, double Until, int Line, int From, int Count, MontageLayout Layout,
    MontageEnter Enter, IReadOnlyList<MontageEffect> Effects, int Seed, int Lead = 0);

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

    /// <param name="Scene">Another scene after this long, if the words don't ask for one.</param>
    /// <param name="Least">No scene is shorter.</param>
    /// <param name="Backgrounds">For songs, or parts of them, with nothing to picture.</param>
    private sealed record Taste(int Words, double Scene, double Least, MontageBackground[] Backgrounds, MontageLayout[] Layouts, MontageEnter[] Enters);

    private static readonly Dictionary<MontageStyle, Taste> Tastes = new()
    {
        [MontageStyle.Cinematic] = new(3, 14, 3.5,
            new[] { MontageBackground.Field, MontageBackground.Clouds, MontageBackground.Mountains, MontageBackground.Road, MontageBackground.Sea, MontageBackground.Night },
            new[] { MontageLayout.Lead },
            new[] { MontageEnter.Fade }),
        [MontageStyle.Hype] = new(4, 8, 3,
            new[] { MontageBackground.Stage, MontageBackground.Rays, MontageBackground.City, MontageBackground.Rings, MontageBackground.Planes, MontageBackground.Road },
            new[] { MontageLayout.Slam, MontageLayout.Slam, MontageLayout.Poster, MontageLayout.Stack, MontageLayout.Split, MontageLayout.Echo },
            new[] { MontageEnter.Cut, MontageEnter.Punch, MontageEnter.Whip }),
        [MontageStyle.Clean] = new(5, 13, 5,
            new[] { MontageBackground.Planes, MontageBackground.Contours, MontageBackground.Desert, MontageBackground.Rings },
            new[] { MontageLayout.Poster, MontageLayout.Stack, MontageLayout.Drift, MontageLayout.Split, MontageLayout.Quiet },
            new[] { MontageEnter.Cut, MontageEnter.Cut, MontageEnter.Punch }),
        [MontageStyle.Dreamy] = new(9, 18, 8,
            new[] { MontageBackground.Haze, MontageBackground.Clouds, MontageBackground.Blossom, MontageBackground.Night },
            new[] { MontageLayout.Drift, MontageLayout.Drift, MontageLayout.Quiet, MontageLayout.Stack },
            new[] { MontageEnter.Fade }),
    };

    /// <param name="remix">Another number, another cut.</param>
    /// <param name="calm">Nothing sudden: no shaking, flashes or whips.</param>
    public static Montage Create(string title, string artist, double seconds, Lyrics? lyrics, MontageStyle style, int remix = 0, bool calm = false)
    {
        var random = new Random(Hash($"{title}\n{artist}") + remix * 7919);
        var lines = lyrics is { Synced: true, Instrumental: false } ? lyrics.Lines : Array.Empty<LyricLine>();
        if (style == MontageStyle.Auto) style = Suits(lines);
        var taste = Tastes[calm && style != MontageStyle.Cinematic ? MontageStyle.Dreamy : style];
        var shots = new List<MontageShot>();
        var hits = SceneWords.Find(lines.Select(l => l.Text).Append(title).ToArray()); // the title counts as a last line
        var pictured = hits.Where(h => h.Line < lines.Count && Views.ContainsKey(h.What)).Select(h => (h.Line, Word: WordAt(lines[h.Line], h.At))).ToHashSet();
        var repeats = lines.Where(l => l.Text.Length > 0).GroupBy(l => Key(l.Text)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var remembered = new Dictionary<string, int>(); // a repeated line gets the same shots again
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
            foreach (var (from, count) in Phrases(line, line.Guessed ? Math.Max(taste.Words, 5) : taste.Words)) // fewer cuts that rest on an estimate
            {
                var begins = from == 0 ? start : line.Words![from].Start.TotalSeconds;
                var ends = line.Words is { } words && from + count < words.Count ? words[from + count].Start.TotalSeconds : until;
                if (ends - begins < 0.05) continue;
                var layout = Layout(line, from, count, ends - begins, taste, last, own);
                last = layout;
                shots.Add(new MontageShot(begins, ends, i, from, count, layout, taste.Enters[own.Next(taste.Enters.Length)],
                    calm ? Array.Empty<MontageEffect>() : Effects(style, layout, own), own.Next(1 << 20), LeadWord(line, from, count, k => pictured.Contains((i, k)))));
            }
            at = until;
        }
        Without(at, end);
        LimitFlashes(shots);
        return new Montage(3, style, calm, Scenes(), shots);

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
            var count = Math.Max(1, (int)Math.Round((to - from) / 9));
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
            var about = views.SelectMany(g => g).GroupBy(v => v.Scene)
                .OrderByDescending(g => g.Sum(v => v.Weight)).Select(g => g.Key).ToArray();
            var pool = taste.Backgrounds.OrderBy(_ => random.Next()).ToArray();
            var scenes = new List<MontageScene>();
            var ofLine = new Dictionary<string, MontageBackground>(); // a chorus comes back with its scene
            var turn = 0;
            (MontageBackground Scene, double At)? missed = null; // wanted, but too soon after the last cut
            foreach (var shot in shots)
            {
                if (shot.Line >= 0 && shot.From > 0) continue; // never in the middle of a line
                var since = scenes.Count == 0 ? double.MaxValue : shot.At - scenes[^1].At;
                var wanted = shot.Line >= 0 ? Of(shot.Line) : null;
                if (wanted is null && missed is { } late && shot.At - late.At < 6) wanted = late.Scene;
                var key = shot.Line >= 0 ? Key(lines[shot.Line].Text) : "";
                if (wanted is null && key.Length > 0 && repeats.Contains(key) && ofLine.TryGetValue(key, out var before) && since >= taste.Scene / 2) wanted = before;

                if (scenes.Count == 0) Start(shot.At, wanted ?? Ahead(shot) ?? Of(lines.Count) ?? (about.Length > 0 ? about[0] : pool[turn++ % pool.Length]));
                else if (wanted is { } scene && scene != scenes[^1].Background)
                {
                    if (since >= taste.Least) Start(shot.At, scene);
                    else missed = (scene, shot.At);
                }
                else if (since >= (wanted is null ? taste.Scene : taste.Scene * 2)) Start(shot.At, Another());
                if (key.Length > 0) ofLine.TryAdd(key, scenes[^1].Background);
            }
            if (scenes.Count == 0) Start(0, pool[0]);
            return scenes;

            MontageBackground? Of(int line) => views[line].OrderByDescending(v => v.Weight).Select(v => (MontageBackground?)v.Scene).FirstOrDefault();

            MontageBackground? Ahead(MontageShot shot) => shots.Where(s => s.Line >= 0 && s.At - shot.At < 20).Select(s => Of(s.Line)).FirstOrDefault(s => s is not null);

            void Start(double at, MontageBackground background)
            {
                scenes.Add(new MontageScene(at, background, random.Next(1 << 20)));
                missed = null;
            }

            // Nothing to picture for a while: something else the song is about, or else a scene of the style.
            MontageBackground Another()
            {
                var known = about.Take(5).Where(b => b != scenes[^1].Background && (scenes.Count < 2 || b != scenes[^2].Background)).ToArray();
                if (known.Length > 0 && random.NextDouble() < 0.7) return known[random.Next(known.Length)];
                var background = pool[turn++ % pool.Length];
                return background == scenes[^1].Background ? pool[turn++ % pool.Length] : background;
            }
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

    /// <summary>Cuts a line where the singer pauses longest, until each part is short enough. Lines without word times stay whole.</summary>
    private static List<(int From, int Count)> Phrases(LyricLine line, int most)
    {
        var parts = new List<(int, int)>();
        if (line.Words is not { Count: > 0 } words)
        {
            parts.Add((0, 0));
            return parts;
        }
        Cut(0, words.Count);
        return parts;

        void Cut(int from, int count)
        {
            if (count <= most)
            {
                parts.Add((from, count));
                return;
            }
            var (best, longest) = (count / 2, double.MinValue);
            for (var k = 1; k < count; k++)
            {
                if (count > 3 && (k == 1 || k == count - 1)) continue; // no single words left over
                var pause = (words[from + k].Start - (words[from + k - 1].End ?? words[from + k - 1].Start)).TotalSeconds
                            - 0.15 * Math.Abs(k - count / 2.0) / count; // else near the middle
                if (pause > longest) (best, longest) = (k, pause);
            }
            Cut(from, best);
            Cut(from + best, count - best);
        }
    }

    private static MontageLayout Layout(LyricLine line, int from, int count, double length, Taste taste, MontageLayout? last, Random random)
    {
        if (taste.Layouts is [MontageLayout.Lead]) return MontageLayout.Lead;
        if (line.Words is not { } words)
            return Pick(line.Text.Length < 14 ? new[] { MontageLayout.Drift } : new[] { MontageLayout.Drift, MontageLayout.Drift, MontageLayout.Quiet });

        var texts = Enumerable.Range(from, count).Select(k => words[k].Text.Trim()).ToArray();
        var letters = texts.Sum(t => t.Length);
        if (count <= 2 && letters <= 14 && line.HeldUntil(from + count - 1) is not null && texts.All(CanSpread)) return MontageLayout.Spread;
        var fits = taste.Layouts.Where(layout => layout switch
        {
            // A word needs time to be read, and one alone on the screen most of all.
            MontageLayout.Slam => !line.Guessed && length / count >= 0.22 && texts.All(t => t.Length <= 12),
            MontageLayout.Stack or MontageLayout.Poster => count <= 6 && texts.All(t => t.Length <= 16),
            MontageLayout.Split => count is >= 2 and <= 6 && texts.All(t => t.Length <= 12),
            MontageLayout.Echo => count <= 3 && letters <= 16 && length >= 0.7,
            MontageLayout.Quiet => letters >= 14, // one small word in a corner looks lost
            _ => true,
        }).ToArray();
        return fits.Length == 0 ? MontageLayout.Drift : Pick(fits);

        MontageLayout Pick(MontageLayout[] from)
        {
            var other = from.Where(l => l != last).ToArray();
            return other.Length > 0 ? other[random.Next(other.Length)] : from[random.Next(from.Length)];
        }
    }

    /// <summary>The word that is pictured, else the one sung longest or with the most letters.</summary>
    private static int LeadWord(LyricLine line, int from, int count, Func<int, bool> pictured)
    {
        if (line.Words is not { } words || count == 0)
        {
            var parts = line.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); // as the player does
            return parts.Length == 0 ? 0 : Enumerable.Range(0, parts.Length).MaxBy(k => Math.Min(parts[k].Length, 19) + (pictured(k) ? 20 : 0));
        }
        double Weight(int k)
        {
            var until = words[k].End ?? (k + 1 < words.Count ? words[k + 1].Start : words[k].Start);
            return Math.Clamp((until - words[k].Start).TotalSeconds, 0, 3) * 3 + Math.Min(words[k].Text.Trim().Length, 10) + (pictured(k) ? 20 : 0);
        }
        return Enumerable.Range(from, count).MaxBy(Weight);
    }

    /// <summary>Letters of these scripts can stand apart; Arabic or Indic ones would fall to pieces.</summary>
    private static bool CanSpread(string text) => text.All(c => c < 0x0590 || c is >= '\u3040' and <= '\u30FF' or >= '\u4E00' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7A3' or '\u2019');

    private static MontageEffect[] Effects(MontageStyle style, MontageLayout layout, Random random)
    {
        if (style is MontageStyle.Dreamy or MontageStyle.Cinematic) return Array.Empty<MontageEffect>();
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
