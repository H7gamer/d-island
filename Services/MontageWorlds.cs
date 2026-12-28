// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

namespace DIsland.Services;

/// <summary>
/// The scenes of the styles that play in one small world of their own instead of picturing each line: Theatre (a hall, red
/// seats under a blue sky, moons, a crowd) and Cosmos (night skies and space). Their places belong to parts of the
/// song: a chorus always brings its own back, with the same pictures.
/// </summary>
public static class MontageWorlds
{
    public const string Verse = "verse", Chorus = "chorus", Break = "break";

    /// <summary>A moment that may start a scene. <paramref name="Words"/>: what its line names.</summary>
    public sealed record Moment(double At, double Until, bool Sung, bool Repeated, double Strength, IReadOnlyList<string> Words);

    private sealed record Part(string Kind, int From, int To); // moments From … To, without To

    public static bool Has(MontageStyle style) => style is MontageStyle.Theatre or MontageStyle.Cosmos;

    /// <param name="length">How long a scene of a verse should last; shorter in a chorus.</param>
    /// <param name="least">No scene is shorter.</param>
    public static List<MontageScene> Scenes(MontageStyle style, IReadOnlyList<Moment> moments, double length, double least, Random random)
    {
        var song = random.Next(1 << 20);
        var scenes = new List<MontageScene>();
        if (moments.Count == 0) return new() { new(0, style == MontageStyle.Theatre ? MontageBackground.Hall : MontageBackground.Earth, song, Part: Break) };
        var parts = Parts(moments);
        var verses = 0;
        var breaks = 0;
        for (var p = 0; p < parts.Count; p++)
        {
            var part = parts[p];
            var places = Places(style, part.Kind, part.Kind == Verse ? verses++ : part.Kind == Break ? breaks++ : 0, p == 0, p == parts.Count - 1);
            var usual = part.Kind == Chorus ? length * 0.75 : length;
            var end = moments[part.To - 1].Until;
            var turn = 0;
            for (var i = part.From; i < part.To; turn++)
            {
                var at = moments[i].At;
                var to = i + 1;
                // Up to the moment nearest to the usual length, but no short rest at the end of a part.
                while (to < part.To && (moments[to].At - at < least || end - moments[to].At < least || Math.Abs(moments[to].Until - at - usual) < Math.Abs(moments[to].At - at - usual))) to++;
                var own = moments.Skip(i).Take(to - i).ToArray();
                MontageBackground? before = scenes.Count > 0 ? scenes[^1].Background : null; // never the same place twice running
                if (places[turn % places.Length] == before) turn++;
                var place = places[turn % places.Length];
                if (style == MontageStyle.Cosmos && part.Kind != Chorus && own.SelectMany(m => m.Words).Select(Sky).FirstOrDefault(s => s is not null && s != before) is { } named) place = named;
                // The same picture whenever this part of the song comes back.
                var seed = (song + (int)place * 7919 + (part.Kind == Chorus ? 0 : verses * 31 + breaks * 57) + turn / places.Length * 101) & 0xFFFFF;
                var strength = Math.Round(own.Average(m => m.Strength), 2);
                scenes.Add(new MontageScene(at, place, seed, Strength: strength, Part: part.Kind));
                i = to;
            }
        }
        return scenes;
    }

    /// <summary>Verses, choruses and breaks. A line that comes back alone in a verse isn't a chorus yet.</summary>
    private static List<Part> Parts(IReadOnlyList<Moment> moments)
    {
        var parts = new List<Part>();
        for (var i = 0; i < moments.Count; i++) Add(new(!moments[i].Sung ? Break : moments[i].Repeated ? Chorus : Verse, i, i + 1));
        for (var again = true; again;)
        {
            again = false;
            for (var k = 0; k < parts.Count && !again; k++)
            {
                var least = parts[k].Kind switch { Chorus => 6, Verse => 4, _ => 5 };
                if (parts.Count == 1 || Lasts(parts[k]) >= least) continue;
                // Too short for a part of its own: it goes on with the one before it.
                var old = parts.ToArray();
                old[k] = old[k] with { Kind = old[k > 0 ? k - 1 : 1].Kind };
                parts.Clear();
                foreach (var part in old) Add(part);
                again = true;
            }
        }
        // Without a chorus, or with nothing else, the same places for minutes would be dull.
        var split = new List<Part>();
        var chorus = parts.Any(p => p.Kind == Chorus) && parts.Any(p => p.Kind == Verse);
        foreach (var part in parts)
        {
            if (part.Kind == Break || (chorus && Lasts(part) < 60) || Lasts(part) < 34) { split.Add(part); continue; }
            var (from, kind) = (part.From, part.Kind);
            for (var i = part.From + 1; i < part.To; i++)
            {
                if (moments[i].At - moments[from].At < (kind == Chorus ? 18 : 26) || moments[part.To - 1].Until - moments[i].At < 12) continue;
                split.Add(new(kind, from, i));
                (from, kind) = (i, kind == Chorus ? Verse : Chorus);
            }
            split.Add(new(kind, from, part.To));
        }
        return split;

        double Lasts(Part part) => moments[part.To - 1].Until - moments[part.From].At;
        void Add(Part part)
        {
            if (parts.Count > 0 && parts[^1].Kind == part.Kind) parts[^1] = parts[^1] with { To = part.To };
            else parts.Add(part);
        }
    }

    private static MontageBackground[] Places(MontageStyle style, string kind, int turn, bool first, bool last) => style == MontageStyle.Theatre
        ? kind switch
        {
            Chorus => new[] { MontageBackground.Crowd, MontageBackground.Orbs },
            Break => first || turn % 2 == 0 && !last ? new[] { MontageBackground.Hall, MontageBackground.Orbs, MontageBackground.Seats, MontageBackground.Pair } : new[] { MontageBackground.Pair, MontageBackground.Hall, MontageBackground.Orbs, MontageBackground.Seats },
            _ => turn % 2 == 0 ? new[] { MontageBackground.Seats, MontageBackground.Orbs, MontageBackground.Pair, MontageBackground.Orbs } : new[] { MontageBackground.Orbs, MontageBackground.Pair, MontageBackground.Seats },
        }
        : kind switch
        {
            Chorus => new[] { MontageBackground.Nebula, MontageBackground.Galaxy },
            Break => first || last ? new[] { MontageBackground.Earth, MontageBackground.Planet, MontageBackground.Galaxy, MontageBackground.Moon, MontageBackground.Aurora, MontageBackground.Nebula } : new[] { MontageBackground.Planet, MontageBackground.Earth, MontageBackground.Aurora, MontageBackground.Galaxy },
            _ => (turn % 3) switch
            {
                0 => new[] { MontageBackground.Night, MontageBackground.Moon, MontageBackground.Trails },
                1 => new[] { MontageBackground.Aurora, MontageBackground.Night, MontageBackground.Planet },
                _ => new[] { MontageBackground.Trails, MontageBackground.Aurora, MontageBackground.Moon },
            },
        };

    /// <summary>What a sung word is in the night sky, if it's anything.</summary>
    private static MontageBackground? Sky(string word) => word switch
    {
        "moon" => MontageBackground.Moon,
        "star" => MontageBackground.Trails,
        "night" or "darkness" or "sleep" or "sky" => MontageBackground.Night,
        "sun" or "sunrise" or "morning" or "sunset" => MontageBackground.Earth,
        "snow" or "ice" or "winter" or "mountain" or "forest" => MontageBackground.Aurora,
        "dream" or "angel" or "fire" => MontageBackground.Nebula,
        _ => null,
    };
}
