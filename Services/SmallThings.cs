// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace DIsland.Services;

/// <summary>
/// Small things cut out of photos for music mode, which come to the words that name them: a feather, a shell, a paper lantern.
/// A few of each kind are inside the exe (MusicMode/things.zip), the rest in packs beside the photo packs (<see cref="PicturePack"/>).
/// They are made by tools/scenes/cutouts.py. No people among them, and no letters.
/// </summary>
public static class SmallThings
{
    /// <param name="F">The picture's name in the zip.</param>
    /// <param name="K">Its kind, such as shell.</param>
    /// <param name="D">The way it faces: -1 left, 1 right, 0 neither; twice that, or 3 for neither, in flight.</param>
    /// <param name="L">How light it is, 0 to 1.</param>
    /// <param name="H">Its colour on the wheel, 0 to 360; -1 for white, grey and black.</param>
    /// <param name="R">How round it is, 0 to 1.</param>
    /// <param name="T">What it shows, if its kind is a mixed one: "globe" or "case" (tricks.js: Shows).</param>
    public sealed record Thing(string F, string K, int D = 0, double L = 0.5, double H = -1, double R = 0, string? T = null)
    {
        internal string Pack { get; set; } = "";
    }

    private const string Own = "own"; // the "pack" inside the exe

    // What comes to a word, best first. Words for something that can't be held, such as dream, get what belongs to it.
    // It has to be plain why it came: an umbrella for thunder only puzzled people. Rather nothing than something far-fetched.
    private static readonly Dictionary<string, string[]> Kinds = new[]
    {
        "airplane airplane travel", "angel wings feather", "autumn leaf mushroom cone", "balloon balloon", "beach shell starfish", "bed bed moon", "bird bird feather", "boat boat ship", "bridge bridge", "butterfly butterfly",
        "candle candle", "car car", "city tower lantern", "cloud cloud balloon", "crying drop", "dance party music", "darkness moon candle lantern", "desert cactus", "dream moon feather jelly", "evening moon lantern",
        "field sunflower flower dragonfly", "fire flame candle", "flame flame candle", "flight bird airplane balloon", "flower flower", "forest tree mushroom cone leaf", "garden flower rose beetle", "heart heart rose", "hill tree flower",
        "home house key", "house house key", "ice snowflake", "island shell boat", "kiss kiss rose heart", "lake boat dragonfly fish", "lantern lantern", "leaf leaf", "light candle lantern", "lightning bolt", "love heart rose",
        "moon moon", "morning cup sunup flower bird", "mountain mountain", "music music", "night moon star lantern", "ocean fish jelly starfish", "party party balloon", "rain drop umbrella cloud", "rainbow rainbow", "river fish boat dragonfly",
        "road car travel", "rose rose", "sand shell starfish", "sea shell fish starfish", "ship ship boat", "sky cloud bird balloon airplane", "sleep moon bed", "snow snowflake", "song music bird", "spring flower butterfly bird",
        "star star", "storm bolt cloud", "street car lantern", "summer sun sunflower beetle shell", "sun sun", "sunflower sunflower", "sunrise sunup cloud bird", "sunset sundown cloud bird", "tear drop", "thunder bolt", "train train travel",
        "travel travel airplane train", "tree tree leaf cone", "umbrella umbrella", "water drop fish", "wave shell fish boat", "wind leaf feather", "wing wings feather butterfly bird", "winter snowflake cone",
        "window window", "time clock", "day calendar", "yesterday calendar",
        // Things without photos or scenes of their own (tools/scenes/objects.py).
        "eye eye", "phone phone", "money money gold", "gold gold", "diamond diamond ring", "ring ring", "crown crown", "mirror mirror", "door door", "key key", "letter letter", "book book", "photo photo camera", "camera camera photo", "radio radio", "record record",
        "guitar guitar", "piano piano", "violin violin", "drum drum", "bell bell", "gift gift", "cake cake", "wine wine", "coffee cup", "smoke smoke", "gun gun", "sword sword", "bomb bomb", "ghost ghost", "chain chain", "lock lock",
        "world globe", "feather feather", "fish fish", "shell shell", "bee bee", "kite kite", "lips kiss", "dice dice", "arrow arrow", "candy candy", "life life", "mind mind", "face face", "war war sword",
    }.Select(l => l.Split(' ')).ToDictionary(l => l[0], l => l[1..]);

    /// <summary>Whether cutouts come to a thing the dictionary names.</summary>
    internal static bool Has(string what) => Kinds.ContainsKey(what);

    // What a mixed kind shows has a word of its own, too: a globe is one of the "travel" pictures.
    private static readonly HashSet<string> Within = new() { "globe", "guitar", "violin", "piano", "drum", "bell", "cake", "gift", "camera", "bee" };

    /// <summary>
    /// Things with parts that move by themselves, drawn by the page (MusicMode/drawn.js) instead of cut out of a photo: a clock whose hands
    /// spin, a calendar that loses its sheets. The name says how they look: kind-type-colour (0 to 359, or "w" for none). They come with the first pack.
    /// </summary>
    private static readonly Thing[] Drawn = new[]
    {
        (Kind: "clock", Name: "clock", Types: "alarm pocket wall station wood", Colours: "w 4 40 150 205 285"), (Kind: "calendar", Name: "calendar", Types: "block desk nail", Colours: "w 4 40 150 205 285"),
        (Kind: "sun", Name: "sun", Types: "day", Colours: "48 40 32"), (Kind: "sunup", Name: "sun", Types: "up", Colours: "46 38 30"), (Kind: "sundown", Name: "sun", Types: "down", Colours: "34 26 18"),
        (Kind: "kiss", Name: "kiss", Types: "full soft wide", Colours: "350 2 330 340"), (Kind: "wings", Name: "wings", Types: "pair", Colours: "w 45 205 330"), (Kind: "bridge", Name: "bridge", Types: "rope stone", Colours: "w 4 28 205 160"), (Kind: "mountain", Name: "mountain", Types: "one two three", Colours: "w 215 30 260"), (Kind: "tower", Name: "city", Types: "new old", Colours: "w 215 265 20"),
        (Kind: "window", Name: "window", Types: "night dawn day", Colours: "w 28 150 205"),
        // MusicMode/objects.js
        (Kind: "eye", Name: "eye", Types: "open", Colours: "205 28 150 w 265"), (Kind: "phone", Name: "phone", Types: "smart old", Colours: "w 4 205 150"), (Kind: "money", Name: "money", Types: "notes", Colours: "140 95 205 28"), (Kind: "gold", Name: "gold", Types: "coin bars", Colours: "44"),
        (Kind: "diamond", Name: "diamond", Types: "cut", Colours: "w 200 330 150 265"), (Kind: "ring", Name: "ring", Types: "gold silver", Colours: "w 350 215 150"), (Kind: "crown", Name: "crown", Types: "gold silver", Colours: "350 215 150"), (Kind: "mirror", Name: "mirror", Types: "hand", Colours: "44 w 340"),
        (Kind: "door", Name: "door", Types: "wood", Colours: "24 4 205 150 w"), (Kind: "letter", Name: "letter", Types: "love", Colours: "w 350 205 36"), (Kind: "book", Name: "book", Types: "open", Colours: "4 215 150 28"), (Kind: "photo", Name: "photo", Types: "sea hill", Colours: "24 340"),
        (Kind: "camera", Name: "camera", Types: "old", Colours: "w 4 205 24"), (Kind: "radio", Name: "radio", Types: "old", Colours: "24 4 180 340"), (Kind: "record", Name: "record", Types: "lp", Colours: "4 44 205 w 330"), (Kind: "gift", Name: "gift", Types: "box", Colours: "350 210 150 280"),
        (Kind: "wine", Name: "wine", Types: "glass", Colours: "345 w 20"), (Kind: "smoke", Name: "smoke", Types: "puff", Colours: "w 265 205"), (Kind: "gun", Name: "gun", Types: "old", Colours: "22 w"), (Kind: "sword", Name: "sword", Types: "long", Colours: "24 350 215"),
        (Kind: "bomb", Name: "bomb", Types: "round", Colours: "w 350"), (Kind: "ghost", Name: "ghost", Types: "sheet", Colours: "w 200 330"), (Kind: "chain", Name: "chain", Types: "steel", Colours: "w 44"), (Kind: "lock", Name: "lock", Types: "brass heart", Colours: "44 350 w"),
        (Kind: "kite", Name: "kite", Types: "paper", Colours: "350 205 50 280"), (Kind: "dice", Name: "dice", Types: "two", Colours: "w 4 215"), (Kind: "arrow", Name: "arrow", Types: "target", Colours: "2 215"), (Kind: "candy", Name: "candy", Types: "lolly sweet", Colours: "350 205 280 28"),
        // Cut out of paper, for words without a thing of their own.
        (Kind: "life", Name: "life", Types: "pulse", Colours: "350 205 280"), (Kind: "life", Name: "life", Types: "sprout", Colours: "24 205 w"), (Kind: "mind", Name: "mind", Types: "brain", Colours: "345 265 24"), (Kind: "face", Name: "face", Types: "smile love", Colours: "46"), (Kind: "war", Name: "war", Types: "swords", Colours: "24 215 w"),
    }.SelectMany(d => d.Types.Split(' ').SelectMany(type => d.Colours.Split(' ').Select(colour =>
        new Thing($"{d.Name}-{type}-{colour}", d.Kind, 0, 0.6, colour == "w" ? -1 : double.Parse(colour, System.Globalization.CultureInfo.InvariantCulture), type is "wall" or "station" ? 1 : 0.6, type) { Pack = "drawn" }))).ToArray();

    private static readonly object Gate = new();
    private static IReadOnlyList<Thing>? _own;

    /// <summary>Everything there is, from the exe and the packs.</summary>
    public static IReadOnlyList<Thing> All()
    {
        lock (Gate) _own ??= ReadOwn();
        var packs = PicturePack.Things();
        return packs.Count == 0 ? _own : _own.Concat(Drawn).Concat(packs).ToList();
    }

    /// <summary>
    /// Gives the shots of a montage their small things, planned for the whole song: which words get one, so that the ones that
    /// matter do and they don't come one after the other, then for each the one that fits best: the colour the line sings of, the
    /// season, a round one for a word with an O, light enough to be seen, unlike the last ones. Nothing comes twice before the others
    /// of its kind were there, but a line that comes again brings its own again. The same montage always gets the same ones.
    /// </summary>
    public static Montage Choose(Montage montage, IReadOnlyList<Thing> all, Lyrics? lyrics = null)
    {
        if (montage.Shots.All(s => s.Things is null)) return montage;
        // Without a picture nothing may be left over, or the page asks for one without a name.
        if (montage.Calm || all.Count == 0) return montage with { Shots = montage.Shots.Select(s => s.Things is null ? s : s with { Things = null }).ToList() };
        // The cups have a heart in their foam (but for the ones marked "plain"), so they are hearts as well as something for the morning.
        // Cartoon lightning belongs on cut paper and stickers, real lightning everywhere else.
        var toon = (montage.Style is MontageStyle.Collage or MontageStyle.Hype) && all.Any(t => t.K == "toon");
        var shelves = all.Where(t => t.K != (toon ? "bolt" : "toon")).OrderBy(t => t.F, StringComparer.Ordinal)
            .SelectMany(t => t.K == "cup" && t.T != "plain" ? new[] { (Kind: "cup", Thing: t), (Kind: "heart", Thing: t) } : t.T is { } shows && shows != t.K && Within.Contains(shows) ? new[] { (Kind: t.K, Thing: t), (Kind: shows, Thing: t) } : new[] { (Kind: t.K == "toon" ? "bolt" : t.K, Thing: t) }).ToLookup(t => t.Kind, t => t.Thing);
        var languages = lyrics is null ? Array.Empty<string>() : SceneWords.Languages(lyrics.Lines.Select(l => l.Text).ToArray());
        var plan = Plan(montage, shelves, lyrics, languages);
        var used = new Dictionary<string, int>();
        var known = new Dictionary<(int, string), Thing>(); // a repeated line has the same seeds
        var last = new Queue<Thing>();
        var shots = new List<MontageShot>(montage.Shots.Count);
        for (var i = 0; i < montage.Shots.Count; i++)
        {
            var shot = montage.Shots[i];
            if (plan[i] is not { } ways) { shots.Add(shot.Things is null ? shot : shot with { Things = null }); continue; }
            var things = new List<MontageThing>();
            foreach (var way in ways)
            {
            if (!known.TryGetValue((shot.Seed, way.Thing.What), out var best))
            {
                var random = new Random(HashCode(shot.Seed, way.Thing.Word));
                var deeds = Deeds(shot, way.Thing.Word, lyrics, languages);
                var sung = Colour(shot, way.Thing.Word, lyrics);
                var season = Tones.GetValueOrDefault(way.Thing.What) ?? (shot.Names ?? Array.Empty<string>()).Concat(way.Scene?.Names?.Select(n => n.Word) ?? Array.Empty<string>()).Select(n => Tones.GetValueOrDefault(n)).OfType<Func<Thing, bool>>().FirstOrDefault();
                var ring = Array.IndexOf(Rings, way.Kind) >= 0 && Text(shot, way.Thing.Word, lyrics) is { } text && text.IndexOfAny(new[] { 'o', 'O', '0' }) >= 0;
                var round = ring ? 0.5 * Math.Min(1, shelves[way.Kind].Count(t => t.R > 0.8) / 12.0) : 0; // with only a few round ones, the same few would come in every song
                var most = double.MinValue;
                foreach (var one in shelves[way.Kind])
                {
                    var score = -3.0 * used.GetValueOrDefault(Name(one)) + 0.6 * random.NextDouble() + 0.5 * Math.Min(one.L, 0.6);
                    if (one.K != way.Kind && one.K != "toon" && deeds.Count > 0) score -= 1; // a cup with a heart in it can't break as a heart does
                    if (sung is not null) score += sung(one) ? 2 : 0;
                    else if (season is not null && season(one)) score += 0.5;
                    if (one.R > 0.8) score += round;
                    foreach (var before in last) if (Alike(one, before)) score -= 0.35;
                    if (score > most) (best, most) = (one, score);
                }
                used[Name(best!)] = used.GetValueOrDefault(Name(best!)) + 1;
                known[(shot.Seed, way.Thing.What)] = best!;
            }
            last.Enqueue(best!);
            if (last.Count > 3) last.Dequeue();
            things.Add(way.Thing with { Kind = best!.K, File = Name(best), Faces = best.D, Shows = best.T ?? (best.K == "moon" ? best.R > 0.86 ? "full" : best.R < 0.6 ? "crescent" : null : null), Does = Deeds(shot, way.Thing.Word, lyrics, languages) is { Count: > 0 } does ? does : null });
            }
            shots.Add(shot with { Things = things });
        }
        return montage with { Shots = shots };
    }

    private sealed record Way(MontageThing Thing, string Kind, double Worth, MontageScene? Scene, double At);

    /// <summary>What comes to which shot: nothing, one thing, or two if their words are sung apart ("the moon is full, my bed is empty"). Going through the song once, it keeps for each choice the best way to have got there (dynamic programming).</summary>
    private static List<Way>?[] Plan(Montage montage, ILookup<string, Thing> shelves, Lyrics? lyrics, IReadOnlyList<string> languages)
    {
        var pause = montage.Style switch { MontageStyle.Hype => 1.8, MontageStyle.Collage => 3, MontageStyle.Clean => 6, MontageStyle.Theatre or MontageStyle.Cosmos => 5, MontageStyle.Cinematic => 12, _ => 3.5 };
        var least = montage.Style == MontageStyle.Cinematic ? pause : pause * 0.4; // Cinematic lives from its photos: a cutout is rare there (maintainer)
        var shots = montage.Shots;
        var again = shots.GroupBy(s => s.Seed).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var ways = new List<(int Shot, Way Way, double Sum, int From, bool Second)>();
        var sung = shots.SelectMany(s => (s.Things ?? Array.Empty<MontageThing>()).Where(t => Kinds.TryGetValue(t.What, out var k) && k[0] == t.What).Select(t => (Kind: t.What, t.What, s.At))).Distinct().ToArray(); // things named by their own word
        var scene = 0;
        var (end, endSum) = (-1, 0.0);
        for (var i = 0; i < shots.Count; i++)
        {
            var shot = shots[i];
            while (scene + 1 < montage.Scenes.Count && montage.Scenes[scene + 1].At <= shot.At + 0.01) scene++;
            var room = shot.Until - shot.At;
            if (shot.Things is null || room < 0.7) continue;
            var behind = montage.Scenes.Count > 0 ? montage.Scenes[scene] : null;
            var random = new Random(shot.Seed);
            var first = ways.Count;
            double Sung(MontageThing t) => lyrics is not null && shot.Line >= 0 && shot.Line < lyrics.Lines.Count && lyrics.Lines[shot.Line].Words is { } said && t.Word < said.Count ? Math.Max(shot.At, said[t.Word].Start.TotalSeconds) : shot.At;
            foreach (var thing in shot.Things.DistinctBy(t => (t.Word, t.What)).OrderBy(Sung))
            {
                var at = Sung(thing);
                if (shot.Until - at < 0.6) continue; // gone before one sees it
                if (!Kinds.TryGetValue(thing.What, out var kinds)) continue;
                var deeds = Deeds(shot, thing.Word, lyrics, languages);
                var own = kinds.Where(k => shelves[k].Any()).Select(k =>
                {
                    var rank = Array.IndexOf(kinds, k);
                    // Nearly every song sings of time and days, eyes and the world: whatever else is named comes first.
                    var worth = (thing.What is "time" or "day" or "yesterday" ? -0.3 : thing.What is "eye" or "world" or "life" or "mind" ? -0.2 : 0) + (rank == 0 ? k == thing.What ? 1.2 : 1 : 0.85 - 0.15 * rank) + (thing.Word == shot.Lead ? 0.45 : 0) + 0.12 * Math.Min(room, 3) + 0.3 * (shot.Impact ?? behind?.Strength ?? 0.5) + 0.25 * random.NextDouble() - 0.7;
                    // "Tonight" shouldn't bring a moon when "moonlight" is sung three seconds later.
                    if (k != thing.What && Array.Exists(sung, s => s.Kind == k && s.What != thing.What && Math.Abs(s.At - shot.At) is > 0 and < 7)) worth -= 0.6;
                    // What the photo behind it shows already looks pasted in front of it: then rather something that belongs to it. (Collage's posters mostly don't show the scene's photo.)
                    if (montage.Style != MontageStyle.Collage && behind?.Photo is not null && behind.Word == k) worth -= 0.45;
                    // What something happens to matters more, and the one that shows it best: a night that falls is a shooting star rather than a lantern.
                    foreach (var deed in deeds.Take(3))
                    {
                        var weight = deed[0] == '~' ? 0.35 : ThingDeeds.IsWeak(deed) ? 0.5 : 1;
                        worth += weight * (0.12 + (Suits.TryGetValue(deed.TrimStart('~'), out var best) && best.Contains(k) ? 0.6 : 0));
                    }
                    return new Way(thing, k, worth, behind, at);
                }).OrderByDescending(w => w.Worth).ToList();
                if (again.Contains(shot.Seed)) own = own.Take(1).ToList(); // a line that comes again brings the same
                foreach (var way in own)
                {
                    var (best, from, second) = (0.0, -1, false);
                    for (var b = ways.Count - 1; b >= 0; b--)
                    {
                        var before = ways[b];
                        var gap = at - before.Way.At;
                        var same = b >= first;
                        if (same && (before.Second || before.Way.Kind == way.Kind || gap < 0.8)) continue; // two at most, and the first is seen before the second comes
                        if (gap > 40 && from >= 0) break;
                        if (gap < least) continue;
                        var sum = before.Sum - (gap < pause ? (same ? 0.75 : 1.5) * (1 - gap / pause) : 0) - (before.Way.Kind == way.Kind ? 0.7 * Math.Exp(-gap / 14) : 0);
                        if (sum > best || from < 0 && sum > 0) (best, from, second) = (sum, b, same);
                    }
                    ways.Add((i, way, best + way.Worth, from, second));
                    if (best + way.Worth > endSum) (end, endSum) = (ways.Count - 1, best + way.Worth);
                }
            }
        }
        var plan = new List<Way>?[shots.Count];
        for (; end >= 0; end = ways[end].From) (plan[ways[end].Shot] ??= new()).Insert(0, ways[end].Way);
        return plan;
    }

    private static readonly string[] Rings = { "moon", "flower", "rose", "sunflower", "shell", "snowflake", "umbrella", "balloon", "candle", "clock" }; // as Round in keepsakes.js

    private static bool Alike(Thing a, Thing b) => Math.Abs(a.L - b.L) < 0.15 && (a.H < 0 ? b.H < 0 : b.H >= 0 && Apart(a.H, b.H) < 25);
    private static double Apart(double a, double b) => Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b));
    private static Func<Thing, bool> Hue(double from, double to) => t => t.H >= 0 && (from <= to ? t.H >= from && t.H < to : t.H >= from || t.H < to);
    private static int HashCode(int a, int b) => unchecked(a * 486187739 + b); // not .NET's, which differs from run to run

    // The colours of a season or a place.
    private static readonly Dictionary<string, Func<Thing, bool>> Tones = new()
    {
        ["autumn"] = Hue(5, 50), ["winter"] = t => t.H < 0 || t.H is > 180 and < 260, ["snow"] = t => t.H < 0 && t.L > 0.5, ["ice"] = t => t.H < 0 || t.H is > 180 and < 260, ["spring"] = Hue(280, 20),
        ["fire"] = Hue(345, 50), ["sunset"] = Hue(330, 50), ["sunrise"] = Hue(330, 60), ["ocean"] = Hue(170, 260), ["love"] = Hue(325, 15), ["kiss"] = Hue(325, 15), ["summer"] = Hue(25, 65),
    };

    // Colours as they're sung beside a thing, in the languages with the most songs: "a blue butterfly", "mariposa azul".
    private static readonly Dictionary<string, Func<Thing, bool>> Colours = new (string Words, Func<Thing, bool> Is)[]
    {
        ("red crimson scarlet rojo roja rouge rot rote roten vermelho vermelha rosso rossa красный красная красные kırmızı merah लाल laal சிவப்பு sivappu 赤 赤い 红 红色 빨간 붉은 أحمر حمراء", Hue(342, 16)),
        ("orange naranja laranja arancione оранжевый turuncu 橙", Hue(14, 42)),
        ("yellow golden gold amarillo amarilla dorado dorada jaune doré gelb gelbe goldene amarelo dourado giallo gialla жёлтый желтый золотой sarı altın kuning पीला peela सुनहरा மஞ்சள் manjal தங்க thanga 黄色い 金色 黄色 노란 أصفر ذهبي", Hue(36, 68)),
        ("green verde verdes vert verte grün grüne зелёный зеленый зелёная yeşil hijau हरा hara பச்சை pachai 緑 绿 绿色 초록 푸른 أخضر خضراء", Hue(68, 170)),
        ("blue azul azules bleu bleue blau blaue blauen blu azzurro синий синяя голубой mavi biru नीला neela neeli நீல neela 青 青い 蓝 蓝色 파란 أزرق زرقاء", Hue(178, 255)),
        ("purple violet morado morada púrpura violette lila roxo viola фиолетовый mor ungu बैंगनी ஊதா oodha 紫 紫色 보라 بنفسجي", Hue(250, 320)),
        ("pink rosa rosado rosada розовый pembe गुलाबी gulabi இளஞ்சிவப்பு ピンク 粉色 분홍 وردي", Hue(310, 352)),
        ("white silver blanco blanca blanche blanc weiß weiße weißen branco branca bianco bianca белый белая белые beyaz putih सफ़ेद safed வெள்ளை vellai 白 白い 白色 하얀 흰 أبيض بيضاء", t => t.H < 0 && t.L > 0.55),
        ("black negro negra noir noire schwarz schwarze preto preta nero nera чёрный черный чёрная siyah hitam काला kaala kaali கருப்பு karuppu 黒 黒い 黑 黑色 검은 까만 أسود سوداء", t => t.L < 0.22),
    }.SelectMany(c => c.Words.Split(' ').Distinct().Select(w => (w, c.Is))).DistinctBy(c => c.w).ToDictionary(c => c.w, c => c.Is);

    private static string? Text(MontageShot shot, int word, Lyrics? lyrics) =>
        shot.Line >= 0 && lyrics?.Lines is { } lines && shot.Line < lines.Count && lines[shot.Line].Words is { } words && word >= 0 && word < words.Count ? words[word].Text : null;

    /// <summary>Which kinds show best what happens in a line.</summary>
    private static readonly Dictionary<string, string[]> Suits = new[]
    {
        "break heart cup shell candle clock", "beat heart music", "fall star leaf feather snowflake rose flower drop", "blow leaf feather candle umbrella flower tree snowflake", "burn flame candle rose star lantern", "shine sun star moon sunflower candle lantern",
        "rise moon balloon lantern sunflower cloud bird", "fly wings bird butterfly airplane feather balloon dragonfly", "spin umbrella star sunflower flower leaf snowflake", "dance music party butterfly flower flame", "shake leaf candle key tree",
        "sleep moon bed", "run car train clock", "leave calendar clock airplane boat ship train balloon bird", "come car train boat bird", "lose clock calendar feather balloon leaf key", "grow flower rose tree sunflower mushroom moon", "cold snowflake", "jump fish mushroom", "swim fish jelly boat shell starfish",
        "open window key flower umbrella shell butterfly", "close window key shell", "hit bolt music", "laugh sunflower balloon party", "hold heart rose", "big heart moon balloon", "small beetle shell star", "slow leaf feather cloud clock",
    }.Select(l => l.Split(' ')).ToDictionary(l => l[0], l => l[1..]);

    /// <summary>What happens to it, nearest first: in its own line, then with a "~" in the lines around it. Its cutout then does one of them.</summary>
    private static IReadOnlyList<string> Deeds(MontageShot shot, int word, Lyrics? lyrics, IReadOnlyList<string> languages)
    {
        if (shot.Line < 0 || lyrics?.Lines is not { } lines || shot.Line >= lines.Count) return Array.Empty<string>();
        var found = Around(shot.Line, word).Take(3).ToList();
        foreach (var other in new[] { shot.Line - 1, shot.Line + 1 })
            if (other >= 0 && other < lines.Count && Math.Abs((lines[other].Start - lines[shot.Line].Start).TotalSeconds) < 7)
                found.AddRange(Around(other, other < shot.Line ? int.MaxValue : 0).Where(d => !ThingDeeds.IsWeak(d) && !found.Contains(d)).Take(1).Select(d => "~" + d));
        return found;
        IEnumerable<string> Around(int line, int at)
        {
            var words = lines[line].Words?.Select(w => w.Text).ToArray();
            return ThingDeeds.All(lines[line].Text, words, Math.Min(at, (words?.Length ?? 1) - 1), languages);
        }
    }

    /// <summary>The colour sung right beside a thing, up to two words away.</summary>
    private static Func<Thing, bool>? Colour(MontageShot shot, int word, Lyrics? lyrics)
    {
        foreach (var beside in new[] { -1, 1, -2, 2 })
            if (Text(shot, word + beside, lyrics) is { } text && Colours.TryGetValue(text.Trim().Trim(',', '.', '!', '?', ';', ':', '"', '\'', '(', ')').ToLowerInvariant(), out var colour)) return colour;
        return null;
    }

    /// <summary>A picture by the name <see cref="Choose"/> gave it.</summary>
    public static byte[]? Read(string name)
    {
        if (!name.StartsWith(Own + "/", StringComparison.Ordinal)) return PicturePack.Read(name);
        try
        {
            using var zip = OpenOwn();
            if (zip?.GetEntry(name[(Own.Length + 1)..]) is not { } entry) return null;
            using var stream = entry.Open();
            var bytes = new byte[entry.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception ex) when (PicturePack.IsBroken(ex)) { return null; }
    }

    /// <summary>The list in a zip, without the pictures it names but doesn't hold. Empty if it has none.</summary>
    internal static List<Thing> Index(ZipArchive zip, string pack, int largest)
    {
        if (zip.GetEntry("things.json") is not { } entry) return new();
        if (entry.Length > 8 << 20) throw new InvalidDataException("things.json is too large");
        using var stream = entry.Open();
        var all = JsonSerializer.Deserialize<List<Thing>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        var there = zip.Entries.Where(e => e.Length > 0 && e.Length <= largest).Select(e => e.FullName).ToHashSet();
        var good = all.Where(t => t is { F: not null, K: not null } && there.Contains(t.F)).ToList();
        foreach (var thing in good) thing.Pack = pack;
        return good;
    }

    private static string Name(Thing thing) => $"{thing.Pack}/{thing.F}";

    private static ZipArchive? OpenOwn() =>
        typeof(SmallThings).Assembly.GetManifestResourceStream("DIsland.MusicMode.things.zip") is { } stream ? new ZipArchive(stream) : null;

    private static IReadOnlyList<Thing> ReadOwn()
    {
        try
        {
            using var zip = OpenOwn();
            return zip is null ? Array.Empty<Thing>() : Index(zip, Own, 1 << 20);
        }
        catch (Exception ex) when (PicturePack.IsBroken(ex)) { App.LogError(ex); return Array.Empty<Thing>(); }
    }
}
