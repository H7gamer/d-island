// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DIsland.Services;

/// <summary>Something that can be pictured, such as "sea", sung at a character of a line.</summary>
public sealed record SceneHit(int Line, int At, string What);

/// <summary>
/// Finds what lyrics sing about, in any language and without the internet: a dictionary of about 120 things in every
/// language Wikidata names them in (CC0; tools/scenes/words.py makes SceneWords.txt), and Windows' own
/// language detection to know which part of it to read.
/// </summary>
public static class SceneWords
{
    private enum Script { Latin, Other, Unspaced }

    /// <summary>Languages that add endings to a word instead of changing it, so its beginning is enough to know it.</summary>
    private static readonly HashSet<string> Endings = new()
        { "tr", "az", "kk", "ky", "uz", "tk", "tt", "ug", "fi", "et", "hu", "eu", "ta", "te", "kn", "ml", "si", "ko", "ka", "hy", "mn" };

    /// <summary>Languages that change the end of a word: its stem, without the last vowel, is compared too.</summary>
    private static readonly HashSet<string> Stems = new()
        { "pl", "cs", "sk", "sl", "sr", "bg", "mk", "uk", "be", "ru", "lt", "lv", "ro", "el", "sq", "is", "la", "fi", "et", "bn", "mr", "gu", "pa", "ne", "ur", "hi", "sw", "ta", "te", "kn", "ml" };

    /// <summary>Small words written as one with the next: "and", "the", "in", …</summary>
    private static readonly Dictionary<string, string> Before = new() { ["ar"] = "وفبلك", ["he"] = "הובלמשכ", ["fa"] = "" };

    // Hindi and Tamil songs are often written in Latin letters, which no language detection knows.
    private static readonly Dictionary<string, HashSet<string>> Romanised = new()
    {
        ["en"] = Set("the you and i my me to in of is it we your on for all be that with don't i'm"),
        ["hi-latn"] = Set("hai hain main mein tu tum tera teri tere mera meri mere ka ki ke ko se na nahi nahin kya jo ye yeh woh wo hum ho aur bhi toh to"),
        ["ta-latn"] = Set("naan nan nee ni en un enna ennai unnai oru intha indha antha andha illai ille illa ennoda unnoda enakku unakku thaan than da di vaa poda yen naam namma "
            + "unna unnala naanum neeyum naane dhaan irukku iruku yedho edho engum enga inga anga enge engae konjam romba ippo ippa eppo podhum vandhu vanthu vantha sonna solla sollu avan aval undhan unthan enthan endhan "
            + "paathu paartha paarthu poren illamal ellam ellaam adhu athu idhu ithu yaaro yeno eppadi ippadi appadi kanna kannu kanne"),
    };

    // "Rose" alone is left out of the dictionary: "I rose" isn't a flower.
    private static readonly HashSet<string> BeforeRose = Set("a the my your her his this that one every single red white pink blue black yellow golden wild little sweet desert");

    // "Never gonna desert you" isn't about sand.
    private static readonly HashSet<string> AfterDesert = Set("you me us him her them ya");

    private static readonly string[] Particles =
        { "이", "가", "은", "는", "을", "를", "에", "의", "도", "와", "과", "로", "으로", "만", "들", "들이", "들은", "들을", "처럼", "에서", "에도", "에는", "이여", "아", "야", "보다", "까지", "부터", "마저", "같은", "같이" };

    private static Lazy<Dictionary<string, Dictionary<string, string>>> Words = new(Load);

    /// <summary>Reads the dictionary now (0.15 s), so the first song doesn't wait for it.</summary>
    public static void Prepare() => _ = Words.Value;

    /// <summary>Gives its memory back; it's read again when needed.</summary>
    public static void Forget() => Words = new(Load);

    /// <summary>The languages the lyrics are taken to be in, most used first. For tests and the log.</summary>
    public static IReadOnlyList<string> Languages(IReadOnlyList<string> lines) => Parts(lines).SelectMany(p => p.Languages).Distinct().ToArray();

    public static IReadOnlyList<SceneHit> Find(IReadOnlyList<string> lines)
    {
        var parts = Parts(lines);
        var hits = new List<SceneHit>();
        foreach (var part in parts)
        {
            var books = part.Languages.Where(Words.Value.ContainsKey).Select(l => (Name: l, Words: Words.Value[l])).ToArray();
            for (var i = 0; i < part.Tokens.Count; i++)
            {
                var (line, at, text) = part.Tokens[i];
                if (text == "rose" && i > 0 && part.Tokens[i - 1].Line == line && part.Languages.Contains("en") && BeforeRose.Contains(part.Tokens[i - 1].Text))
                {
                    hits.Add(new SceneHit(line, at, "rose"));
                    continue;
                }
                if (text == "desert" && i + 1 < part.Tokens.Count && part.Tokens[i + 1].Line == line && part.Languages.Contains("en") && AfterDesert.Contains(part.Tokens[i + 1].Text)) continue;
                // Words of several parts first: "guarda-chuva" isn't rain, and "air mata" isn't water.
                if (part.Script != Script.Unspaced && Phrase(books, part.Tokens, i) is { } phrase)
                {
                    // "La porte": what comes to it belongs to the door, not to "la".
                    if (phrase.What != "none") hits.Add(new SceneHit(line, part.Tokens.Skip(i).Take(phrase.Parts).MaxBy(t => t.Text.Length).At, phrase.What));
                    i += phrase.Parts - 1;
                    continue;
                }
                foreach (var (name, words) in books)
                {
                    var before = hits.Count;
                    if (part.Script == Script.Unspaced) Inside(words, text, (what, k) => hits.Add(new SceneHit(line, at + k, what)));
                    else if (Match(words, name, text) is { } what)
                    {
                        if (what is "time" or "day" && !MeansTime(name, part.Tokens, i)) break;
                        if (what == "ring" && name == "en" && !IsRing(part.Tokens, i)) break;
                        if (what == "none") break; // known, but nothing to picture: "not" begins like "house" in Tamil
                        hits.Add(new SceneHit(line, at, what));
                    }
                    if (hits.Count > before) break;
                }
            }
        }
        return hits.OrderBy(h => h.Line).ThenBy(h => h.At).ToArray();
    }

    // "Time" is in nearly every song, but mostly in "one more time" or "every time", where a clock says nothing. By language: the words before it that make it so ("the" and the
    // like are looked past, "_" joins two), after it, and the endings before it that make it mean "when" ("sirikkum neram": when you laugh).
    private static readonly Dictionary<string, (HashSet<string> Before, HashSet<string> After, string[] Endings)> NotTime = new[]
    {
        "en|only this every each next last first second third another any some same one more many few both two three four five ten hundred thousand all_the at_the big good bad hard old great best worst part prime full half show dinner party summer winter fall spring night day bed christmas long about by as of_the_day all|after two three four five ten and_again again_and out_of_ten x|",
        "es|cada este esta otra otro mismo todo_el de primer último buen|loco_|", "pt|cada este outro mesmo de primeiro último bom o_tempo|todo|", "fr|tout_le même en_même de chaque autre premier dernier bon ce|en_temps|", "it|stesso ogni altro primo ultimo tutto_il di quel|fa|",
        "de|jede jedes jeder letzte erste nächste andere gleiche gleichen zur dieser alle ganze|lang|", "nl|elke iedere deze laatste eerste zelfde altijd hele|geleden|", "sv|varje denna sista första samma hela alla|sedan|",
        "ru|каждый каждое все всё это последний первый другой одно то какое|назад|", "uk|кожен весь цей останній перший інший той|тому|", "pl|każdy cały ten ostatni pierwszy inny tym|temu|", "tr|her bu o son ilk başka ne hiçbir|önce|", "id|setiap ini itu sama sepanjang|ini itu|",
        "hi|हर इस उस जिस किस एक_ही सारे पूरे|पहले|", "hi-latn|har is us jis kis saare poore|pehle|", "mr|प्रत्येक या त्या ज्या||", "bn|সব প্রতি এই সেই যে||", "pa|ਹਰ ਇਸ ਉਸ ਜਿਸ||", "ur|ہر اس جس کس|پہلے|",
        "ta|எந்த அந்த இந்த எல்லா ஒவ்வொரு அதே||கும் டும் றும் லும் ரும் யும் வும் ணும் னும் ளும் ிற ுற ந்த த்த ிய ாத ாக", "ta-latn|entha antha andha intha indha ella ovvoru adhe||kkum dum rum lum yum vum num kira kura ndha ntha tha aadha aatha",
        "te|ప్రతి ఈ ఆ ఏ అన్ని||ిన ని ే", "ml|ഓരോ ഈ ആ എല്ലാ ഒരേ||ുന്ന ന്ന ിയ ാത്ത", "kn|ಪ್ರತಿ ಈ ಆ ಎಲ್ಲಾ||ುವ ಿದ ದ", "ar|كل هذا نفس اي هال|ما|", "fa|هر این آن همان همه|که|", "he|כל אותו הזה כמה|הזה|", "el|κάθε όλη την_ίδια αυτή||",
    }.Select(l => l.Split('|')).ToDictionary(l => l[0], l => (l[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(), l[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(), l[3].Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    private static readonly HashSet<string> Passed = new() { "the", "a", "an", "of" };
    // Units and names say what they are, whatever stands before them: "every hour", "last Sunday". Only the plain words for time and day depend on it.
    private static readonly HashSet<string> PlainTime = "time day tiempo día dia tempo temps jour jours giorno giorni zeit tag tijd dag tid время день час czas dzień zaman gün waktu hari वक़्त वक्त समय दिन waqt vaqt samay din வேளை நேரம் காலம் நாள் neram kaalam naal సమయం కాలం రోజు സമയം നേരം കാലം ദിവസം നാൾ ಸಮಯ ಕಾಲ ದಿನ وقت الوقت يوم زمان روز دن זמן יום ώρα μέρα"
        .Split(' ').Select(w => Normal(w)).ToHashSet();

    // "Ring the bell" and "the phone rings" bring no ring for a finger; "a ring", "your golden ring" and "rings on my fingers" do.
    private static readonly HashSet<string> Owner = new("a the my your her his our their this one no two these those diamond golden gold silver wedding engagement promise".Split(' ')), Sounds = new("phone phones telephone bell bells doorbell alarm ears church".Split(' '));

    private static bool IsRing(List<(int Line, int At, string Text)> tokens, int i)
    {
        if (tokens[i].Text is not ("ring" or "rings")) return true;
        string Word(int k) => k >= 0 && k < tokens.Count && tokens[k].Line == tokens[i].Line ? tokens[k].Text : "";
        var (one, two, next) = (Word(i - 1), Word(i - 2), Word(i + 1));
        return !Sounds.Contains(one) && (Owner.Contains(one) || Owner.Contains(two) || next == "on");
    }

    /// <summary>Whether a word for time or day is meant as such: "out of time", but not "times two", "every time" or "clear as day".</summary>
    private static bool MeansTime(string language, List<(int Line, int At, string Text)> tokens, int i)
    {
        if (!NotTime.TryGetValue(language, out var not)) return true;
        var (line, _, text) = tokens[i];
        string Word(int k) => k >= 0 && k < tokens.Count && tokens[k].Line == line ? tokens[k].Text : "";
        var day = text is "day" or "today" or "dia" or "día" or "jour" or "giorno" or "tag" or "naal" or "நாள்";
        if (!PlainTime.Contains(text)) return true;
        var (one, two) = (Word(i - 1), Word(i - 2));
        // "Another day", "one day", "every day": days that pass are what a calendar is for.
        if (day && one is not ("as" or "by" or "of" or "de" or "all")) return !(Word(i + 1) is "and" or "y" or "e" or "et" && Word(i + 2) is "night" or "noche" or "noite" or "nuit" or "notte") && !(two is "night" && one is "and");
        if (not.Before.Contains(one) || not.Before.Contains(two + "_" + one) || Passed.Contains(one) && not.Before.Contains(two) && two.Length > 0) return false;
        if (not.After.Contains(Word(i + 1)) || not.After.Contains(Word(i + 1) + "_" + Word(i + 2))) return false;
        return one.Length < 3 || Still.Contains(one) || !not.Endings.Any(e => one.Length > e.Length && one.EndsWith(e, StringComparison.Ordinal));
    }

    private static readonly HashSet<string> Still = new() { "இன்னும்", "innum", "innu", "நல்ல" }; // "still time"

    private static (string What, int Parts)? Phrase((string Name, Dictionary<string, string> Words)[] books, List<(int Line, int At, string Text)> tokens, int i)
    {
        for (var parts = 3; parts > 1; parts--)
        {
            if (i + parts > tokens.Count || tokens[i + parts - 1].Line != tokens[i].Line) continue;
            var text = string.Join(' ', tokens.Skip(i).Take(parts).Select(t => t.Text));
            foreach (var book in books)
                if (book.Words.TryGetValue(text, out var what)) return (what, parts);
        }
        return null;
    }

    private static string? Match(Dictionary<string, string> words, string language, string text)
    {
        if (words.TryGetValue(text, out var what) || words.TryGetValue("!" + text, out what)) return what; // with "!": only this form, as its beginning is also another word's
        if (language == "ko")
            foreach (var particle in Particles)
                if (text.Length > particle.Length && text.EndsWith(particle, StringComparison.Ordinal) && (words.TryGetValue(text[..^particle.Length], out what) || words.TryGetValue("!" + text[..^particle.Length], out what))) return what;
        if (Before.TryGetValue(language, out var before))
        {
            var rest = text;
            for (var k = 0; k < 2 && rest.Length > (language == "he" ? 2 : 3) && before.Contains(rest[0]); k++)
                if (words.TryGetValue(rest = rest[1..], out what)) return what;
            if (rest.Length > 4 && rest.StartsWith("ال", StringComparison.Ordinal) && words.TryGetValue(rest[2..], out what)) return what;
            if (rest.Length > 3 && rest.StartsWith("لل", StringComparison.Ordinal) && words.TryGetValue(rest[2..], out what)) return what;
        }
        if (Stems.Contains(language))
            for (var length = text.Length; length >= Math.Max(4, text.Length - 3); length--)
                if (words.TryGetValue(text[..length] + "~", out what)) return what;
        if (!Endings.Contains(language) && !Stems.Contains(language)) return null;
        var least = language == "ko" ? 2 : text[0] < 0x250 ? 4 : 3;
        for (var length = text.Length - 1; length >= Math.Max(least, text.Length - (Endings.Contains(language) ? 6 : 2)); length--)
            if (words.TryGetValue(text[..length], out what)) return what;
        return null;
    }

    /// <summary>Chinese, Japanese and Thai don't write spaces: the longest known word at each place.</summary>
    private static void Inside(Dictionary<string, string> words, string text, Action<string, int> found)
    {
        for (var at = 0; at < text.Length; at++)
        {
            for (var length = Math.Min(14, text.Length - at); length > 0; length--)
            {
                if (!words.TryGetValue(text.Substring(at, length), out var what)) continue;
                if (what != "none") found(what, at); // "know" is written with the sign for "road"
                at += length - 1;
                break;
            }
        }
    }

    private sealed record Part(Script Script, IReadOnlyList<string> Languages, List<(int Line, int At, string Text)> Tokens);

    /// <summary>The words by script, as many songs mix two languages, and the languages of each.</summary>
    private static List<Part> Parts(IReadOnlyList<string> lines)
    {
        var scripts = new Dictionary<string, (Script Script, List<(int, int, string)> Tokens)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            for (var at = 0; at < line.Length;)
            {
                if (!char.IsLetter(line[at])) { at++; continue; }
                var (script, block) = ScriptOf(line[at]);
                var end = at + 1;
                while (end < line.Length && (IsMark(line[end]) || char.IsLetter(line[end]) && ScriptOf(line[end]).Block == block || line[end] is '\'' or '’' && end + 1 < line.Length && char.IsLetter(line[end + 1]))) end++;
                if (!scripts.TryGetValue(block, out var part)) scripts[block] = part = (script, new());
                part.Tokens.Add((i, at, Normal(line[at..end])));
                at = end;
            }
        }
        return scripts.OrderByDescending(s => s.Value.Tokens.Count).Select(s => new Part(s.Value.Script, LanguagesOf(s.Key, s.Value.Script, s.Value.Tokens.Select(t => t.Item3).ToList()), s.Value.Tokens)).ToList();
    }

    private static IReadOnlyList<string> LanguagesOf(string block, Script script, List<string> tokens)
    {
        if (block == "han") return tokens.Any(t => t.Any(IsKana)) ? new[] { "ja" } : new[] { "zh" };
        if (block == "hangul") return new[] { "ko" };
        var different = tokens.Distinct().ToArray();
        int Known(string language) => script == Script.Unspaced
            ? different.Count(t => { var any = false; Inside(Words.Value[language], t, (_, _) => any = true); return any; })
            : different.Count(t => Match(Words.Value[language], language, t) is not null);
        var english = script == Script.Latin && tokens.Count(Romanised["en"].Contains) is var small && small >= Math.Max(2, tokens.Count * 0.06);

        if (script == Script.Latin)
        {
            // "Hai" is also Italian: a romanised language has to be clearly more likely than chance.
            var (best, share) = Romanised.Where(r => r.Key != "en").Select(r => (r.Key, Share: tokens.Count(r.Value.Contains) / (double)tokens.Count)).MaxBy(r => r.Share);
            if (share >= 0.12) return english ? new[] { best, "en" } : new[] { best };
        }
        var detected = DetectLanguage(string.Join(' ', tokens)) is { } name && Words.Value.ContainsKey(name) ? name : null;
        if (detected is not null && (detected == "en" ? english : Known(detected) > 0)) return english && detected != "en" ? new[] { detected, "en" } : new[] { detected };
        if (english) return new[] { "en" };
        // Windows doesn't know the language, or the text is too short to tell: the one that knows most of the words, and
        // by enough that it isn't chance.
        var guess = Words.Value.Keys.Where(l => !l.EndsWith("-latn", StringComparison.Ordinal)).Select(l => (Language: l, Count: Known(l)))
            .OrderByDescending(g => g.Count).ThenByDescending(g => g.Language == "en").ThenBy(g => g.Language, StringComparer.Ordinal).First();
        var least = script != Script.Latin || different.Length < 5 ? 1 : 3;
        return guess.Count >= least && guess.Count >= different.Length * 0.04 ? new[] { guess.Language } : Array.Empty<string>();
    }

    private static bool IsVowel(char c) => "aeiouyąęáéíóúýěůāēīōūăâîаеиіїоуыэюяьαάεέηήιίοόυύωώς".Contains(c) || IsMark(c);
    private static bool IsKana(char c) => c is >= '\u3040' and <= '\u30FF';
    private static bool IsMark(char c) => c is '\u200C' or '\u200D' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static (Script Script, string Block) ScriptOf(char c) => c switch
    {
        < '\u0250' or >= '\u1E00' and <= '\u1EFF' or >= '\uFF21' and <= '\uFF5A' => (Script.Latin, "latin"),
        >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or '\u3005' => (Script.Unspaced, "han"), // Japanese mixes both
        >= '\uAC00' and <= '\uD7A3' or >= '\u1100' and <= '\u11FF' => (Script.Other, "hangul"),
        >= '\u0E00' and <= '\u0EFF' or >= '\u0F00' and <= '\u0FFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF' => (Script.Unspaced, (c >> 7).ToString()),
        < '\u0600' => (Script.Other, (c < '\u0400' ? "greek" : c < '\u0530' ? "cyrillic" : c < '\u0590' ? "armenian" : "hebrew")),
        < '\u0780' => (Script.Other, "arabic"),
        _ => (Script.Other, (c >> 7).ToString()), // the Indic scripts and most others have 128 places each
    };

    /// <summary>Written the same as in the dictionary (words.py does this too).</summary>
    private static string Normal(string text)
    {
        var result = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
        {
            if (c is >= '\u064B' and <= '\u065F' or '\u0670' or '\u0640' or >= '\u0591' and <= '\u05C7' or '\u200C' or '\u200D') continue; // vowel signs few people write
            result.Append(c switch { '’' => '\'', 'أ' or 'إ' or 'آ' => 'ا', 'ى' => 'ي', 'ё' => 'е', _ => c });
        }
        return result.ToString();
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        var all = new Dictionary<string, Dictionary<string, string>>();
        using var reader = new StreamReader(typeof(SceneWords).Assembly.GetManifestResourceStream("DIsland.SceneWords.txt")!, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var parts = line.Split('\t'); // language, then thing=word|word
            var words = all[parts[0]] = new();
            foreach (var part in parts.Skip(1))
            {
                var cut = part.IndexOf('=');
                var thing = part[..cut]; // one for all its words
                foreach (var word in part[(cut + 1)..].Split('|'))
                {
                    words.TryAdd(word, thing);
                    if (word.Length > 4 && word[0] != '!' && Stems.Contains(parts[0]) && !char.IsHighSurrogate(word[^2]) && IsVowel(word[^1])) words.TryAdd(word[..^1] + "~", thing);
                }
            }
        }
        return all;
    }

    // ---- Windows' Extended Linguistic Services: which language a text is in, worked out on this PC

    private static string? DetectLanguage(string text)
    {
        if (text.Length > 4000) text = text[..4000];
        var id = Marshal.AllocHGlobal(16);
        var services = IntPtr.Zero;
        try
        {
            Marshal.StructureToPtr(new Guid("CF7E00B1-909B-4d95-A8F4-611F7C377702"), id, false);
            var options = new EnumOptions { Size = Marshal.SizeOf<EnumOptions>(), Guid = id };
            if (MappingGetServices(ref options, out services, out var count) != 0 || count == 0) return null;
            var bag = new PropertyBag { Size = Marshal.SizeOf<PropertyBag>() };
            if (MappingRecognizeText(services, text, text.Length, 0, IntPtr.Zero, ref bag) != 0) return null;
            try
            {
                if (bag.RangeCount == 0) return null;
                var range = Marshal.PtrToStructure<ResultRange>(bag.Ranges);
                var name = range.Data == IntPtr.Zero ? null : Marshal.PtrToStringUni(range.Data); // a list, best first
                return string.IsNullOrEmpty(name) ? null : name.Split('-')[0] switch { "nb" or "nn" => "no", "hr" or "bs" => "sr", "fil" => "tl", var other => other };
            }
            finally { MappingFreePropertyBag(ref bag); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; } // some Windows editions leave it out
        finally
        {
            if (services != IntPtr.Zero) MappingFreeServices(services);
            Marshal.FreeHGlobal(id);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumOptions
    {
        public nint Size;
        public IntPtr Category, InputLanguage, OutputLanguage, InputScript, OutputScript, InputContentType, OutputContentType, Guid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyBag
    {
        public nint Size;
        public IntPtr Ranges;
        public uint RangeCount;
        public IntPtr ServiceData;
        public uint ServiceDataSize;
        public IntPtr CallerData;
        public uint CallerDataSize;
        public IntPtr Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ResultRange
    {
        public uint Start, End;
        public IntPtr Description;
        public uint DescriptionLength;
        public IntPtr Data;
        public uint DataSize;
        public IntPtr ContentType, ActionIds;
        public uint ActionCount;
        public IntPtr ActionNames;
    }

    [DllImport("elscore.dll")] private static extern int MappingGetServices(ref EnumOptions options, out IntPtr services, out uint count);
    [DllImport("elscore.dll")] private static extern int MappingFreeServices(IntPtr services);
    [DllImport("elscore.dll", CharSet = CharSet.Unicode)] private static extern int MappingRecognizeText(IntPtr service, string text, int length, int index, IntPtr options, ref PropertyBag bag);
    [DllImport("elscore.dll")] private static extern int MappingFreePropertyBag(ref PropertyBag bag);

    private static HashSet<string> Set(string words) => words.Split(' ').ToHashSet();
}
