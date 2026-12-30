// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

namespace DIsland.Services;

/// <summary>
/// The choices in a montage that depend on each other, made for the whole song at once: which scene plays when (a beam
/// search), and where a line is cut (dynamic programming). Deciding one line after the other, a scene for a small word
/// often left no room for the important one right after it. The numbers it aims at were measured in other people's
/// lyric edits (see "Music mode" in "development instructions.md").
/// </summary>
public static class MontagePlanner
{
    private const int Beam = 48; // plans kept at every point; more changed almost nothing

    /// <summary>A moment that may start a scene. <paramref name="Key"/>: the same for lines that are sung again.</summary>
    public sealed record Spot(double At, double Until, string Key, IReadOnlyList<(MontageBackground Scene, int Weight)> Wanted, double Strength, bool Opens);

    private sealed class Plan
    {
        public required MontageBackground Scene;
        public required double At, Cost;
        public required Plan? Before;   // the scene before this one
        public required byte[] Shown;   // the scene of every spot so far
        public double Strength; public int Spots;
    }

    /// <param name="length">How long a scene of middling strength should last.</param>
    /// <param name="least">No scene is shorter.</param>
    /// <param name="about">What the song as a whole sings about, with how much.</param>
    /// <param name="pool">Scenes of the style, for the rest.</param>
    public static List<(double At, MontageBackground Scene)> Scenes(IReadOnlyList<Spot> spots, double length, double least,
        IReadOnlyDictionary<MontageBackground, int> about, IReadOnlyList<MontageBackground> pool, Random random)
    {
        if (spots.Count == 0) return new() { (0, pool[0]) };
        var most = Math.Max(1, about.Count > 0 ? about.Values.Max() : 1);
        var taste = about.Keys.Concat(pool).Distinct().ToDictionary(s => s, s =>
            (about.TryGetValue(s, out var w) ? -1.2 * w / most : 0.6) + random.NextDouble() * 0.9); // another remix, another taste
        var first = new Dictionary<string, int>();
        for (var i = 0; i < spots.Count; i++) if (spots[i].Key.Length > 0) first.TryAdd(spots[i].Key, i);

        var plans = taste.Select(t => new Plan { Scene = t.Key, At = spots[0].At, Cost = t.Value + Fits(0, t.Key, null), Before = null, Shown = new[] { (byte)t.Key }, Strength = spots[0].Strength, Spots = 1 }).ToList();
        for (var i = 1; i < spots.Count; i++)
        {
            var spot = spots[i];
            var next = new List<(Plan From, MontageBackground Scene, bool Cut, double Cost, double Due)>();
            foreach (var plan in plans)
            {
                next.Add((plan, plan.Scene, false, plan.Cost + Fits(i, plan.Scene, plan) + (spot.Opens ? 1.6 : 0),
                    spot.Until - plan.At > Target(plan) ? Lasts(plan, spot.Until) : 0)); // what it will pay for its length; else plans that never cut look best until the end
                if (spot.At - plan.At < least) continue;
                var ended = plan.Cost + Lasts(plan, spot.At);
                foreach (var (scene, liked) in taste)
                    if (scene != plan.Scene) next.Add((plan, scene, true, ended + liked + Fits(i, scene, plan) + Again(plan, scene, spot.At), 0));
            }
            var kept = new List<Plan>();
            var same = new Dictionary<(MontageBackground, double), int>(); // plans that go on alike would crowd out the others
            foreach (var (from, scene, cut, cost, _) in next.OrderBy(n => n.Cost + n.Due))
            {
                var at = cut ? spot.At : from.At;
                same.TryGetValue((scene, at), out var alike);
                if (alike >= 3) continue;
                same[(scene, at)] = alike + 1;
                var shown = new byte[i + 1];
                from.Shown.CopyTo(shown, 0);
                shown[i] = (byte)scene;
                kept.Add(new Plan
                {
                    Scene = scene, At = at, Cost = cost, Before = cut ? from : from.Before, Shown = shown,
                    Strength = cut ? spot.Strength : from.Strength + spot.Strength, Spots = cut ? 1 : from.Spots + 1,
                });
                if (kept.Count == Beam) break;
            }
            plans = kept;
        }

        var best = plans.MinBy(p => p.Cost + Lasts(p, spots[^1].Until));
        var scenes = new List<(double, MontageBackground)>();
        for (var plan = best; plan is not null; plan = plan.Before) scenes.Add((plan.At, plan.Scene));
        scenes.Reverse();
        return scenes;

        // The words come first: showing what they name is worth more than anything else, and ignoring it costs.
        double Fits(int i, MontageBackground scene, Plan? plan)
        {
            var cost = 0.0;
            if (spots[i].Wanted.Count > 0)
            {
                var top = spots[i].Wanted.Max(w => w.Weight);
                var got = spots[i].Wanted.Where(w => w.Scene == scene).Select(w => w.Weight).DefaultIfEmpty(0).Max();
                cost += got > 0 ? -1.8 * got : 1.1 * top;
            }
            if (plan is not null && spots[i].Key.Length > 0 && first[spots[i].Key] is var j && j < i) cost += plan.Shown[j] == (byte)scene ? -1.3 : 0.7;
            return cost;
        }

        // Strong parts of a song are cut faster. In ratios, as half the length is as wrong as twice.
        double Lasts(Plan plan, double until)
        {
            var off = Math.Log(Math.Max(0.2, until - plan.At) / Target(plan));
            return 2.4 * off * off;
        }

        double Target(Plan plan) => length / (0.6 + 0.8 * plan.Strength / plan.Spots);

        static double Again(Plan plan, MontageBackground scene, double at)
        {
            var (cost, left) = (0.0, plan.At);
            for (var (p, back) = (plan.Before, 1); p is not null && back <= 4; (p, back) = (p.Before, back + 1))
            {
                if (p.Scene == scene) return at - left < 25 ? 2.2 / back + 0.4 : 0.4 / back;
                left = p.At;
            }
            return cost;
        }
    }

    /// <summary>Cuts a line into parts of about <paramref name="ideal"/> words and never more than <paramref name="most"/>: rather where the singer
    /// pauses or a clause ends, not so short that they can't be read, and without small words left hanging.</summary>
    public static List<(int From, int Count)> Phrases(IReadOnlyList<LyricWord> words, double until, double ideal, int most)
    {
        var n = words.Count;
        var cost = new double[n + 1];
        var from = new int[n + 1];
        for (var to = 1; to <= n; to++)
        {
            cost[to] = double.MaxValue;
            for (var start = Math.Max(0, to - most); start < to; start++)
            {
                var c = cost[start] + Part(start, to) + (to < n ? Break(to) : 0);
                if (c < cost[to]) (cost[to], from[to]) = (c, start);
            }
        }
        var parts = new List<(int, int)>();
        for (var to = n; to > 0; to = from[to]) parts.Add((from[to], to - from[to]));
        parts.Reverse();
        return parts;

        double Part(int start, int to)
        {
            var count = to - start;
            var lasts = (to < n ? words[to].Start.TotalSeconds : until) - words[start].Start.TotalSeconds;
            var off = Math.Log(count / ideal);
            return 1.5 * off * off + (lasts < 0.7 ? (0.7 - lasts) * 5 : 0) + (count == 1 && n > 1 && lasts < 1.1 ? 1.2 : 0);
        }

        double Break(int at)
        {
            var before = words[at - 1];
            var text = before.Text.Trim();
            var pause = Math.Clamp((words[at].Start - (before.End ?? before.Start)).TotalSeconds, 0, 1.5);
            var clause = text.Length > 0 && ",;.!?:)،、。؟।".Contains(text[^1]);
            var hangs = text.Length is > 0 and <= 3 && text.All(c => c < 0x0250); // "the", "de", "zu"; elsewhere length says little
            return 0.5 - 1.1 * pause - (clause ? 1.2 : 0) + (hangs && !clause ? 0.5 : 0);
        }
    }
}
