// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Runtime.InteropServices;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace DIsland.Services;

/// <summary>
/// The sounds of alarms, timers, notifications and reminders. The built-in ones are worked out from notes when
/// they're played, so they need no files. Added ones are converted once to a WAV file in
/// %LocalAppData%\DIsland\Sounds. Settings store a built-in sound's name, an added one's file name ("x.wav"),
/// or "" for none. One sound plays at a time.
/// </summary>
public static class AlertSounds
{
    /// <summary>Of a longer file, the start: an alarm rings for a minute at most.</summary>
    public const int LongestSeconds = 60;
    private const int Rate = 44100;

    /// <summary>Repeat without a gap, for alarms and timers.</summary>
    public static readonly string[] Ringtones = { "Daybreak", "Marimba", "Chimes", "Pulse", "Classic" };
    /// <summary>Under two seconds, for notifications and reminders.</summary>
    public static readonly string[] Short = { "Ping", "Drop", "Pop", "Crystal", "Duo", "Chord" };

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Sounds");

    private static readonly object Gate = new();
    private static Task _queue = Task.CompletedTask;
    private static int _latest;
    private static IntPtr _playing; // Windows reads the sound from here while it plays

    // ---------------------------------------------------------------- playing

    /// <summary>Plays a sound in place of the current one. Returns at once; problems are only logged.</summary>
    /// <param name="seconds">Fades out after this long; 0 plays all of it.</param>
    public static void Play(string sound, double volume, bool loop, double seconds = 0)
    {
        if (sound.Length == 0) { Stop(); return; }
        Enqueue(turn =>
        {
            var wav = Wav(sound, volume, loop, seconds);
            if (turn != Volatile.Read(ref _latest)) return; // stopped or replaced meanwhile
            _playing = Marshal.AllocHGlobal(wav.Length);
            Marshal.Copy(wav, 0, _playing, wav.Length);
            if (!PlaySound(_playing, IntPtr.Zero, SndAsync | SndMemory | SndNoDefault | (loop ? SndLoop : 0)))
                App.LogError(new InvalidOperationException($"Windows couldn't play the sound {sound}"));
        });
    }

    public static void Stop() => Enqueue(_ => { });

    /// <summary>In order, away from the UI thread: opening the sound device can take a moment.</summary>
    private static void Enqueue(Action<int> next)
    {
        lock (Gate)
        {
            var turn = Interlocked.Increment(ref _latest);
            _queue = _queue.ContinueWith(_ =>
            {
                try
                {
                    PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
                    Marshal.FreeHGlobal(_playing);
                    _playing = IntPtr.Zero;
                    next(turn);
                }
                catch (Exception ex) { App.LogError(ex); }
            }, TaskScheduler.Default);
        }
    }

    /// <summary>The sound as a WAV file at this volume. A missing or damaged file falls back to a built-in sound: an alarm must ring.</summary>
    public static byte[] Wav(string sound, double volume, bool loop, double seconds)
    {
        var (samples, channels) = BuiltIn(sound) is { } notes ? (notes, 1) : Read(sound) ?? (BuiltIn(loop ? "Daybreak" : "Ping")!, 1);
        var length = seconds > 0 ? Math.Min(samples.Length, (int)(seconds * Rate) * channels) : samples.Length;
        var fade = length < samples.Length ? Math.Min(length, Rate / 2 * channels) : 0;
        var gain = Math.Pow(Math.Clamp(volume, 0, 1), 2); // closer to how loud it seems
        var wav = new MemoryStream(44 + length * 2);
        using var w = new BinaryWriter(wav);
        w.Write("RIFF"u8); w.Write(36 + length * 2); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)channels); w.Write(Rate); w.Write(Rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(length * 2);
        for (var i = 0; i < length; i++)
            w.Write((short)(samples[i] * gain * (i >= length - fade ? (length - i) / (double)fade : 1)));
        return wav.ToArray();
    }

    // ---------------------------------------------------------------- added sounds

    /// <summary>File names of the added sounds.</summary>
    public static string[] Added
    {
        get
        {
            try
            {
                return Directory.Exists(Folder)
                    ? Directory.GetFiles(Folder, "*.wav").Select(f => Path.GetFileName(f)!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray()
                    : Array.Empty<string>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); return Array.Empty<string>(); }
        }
    }

    public static bool IsAdded(string sound) => sound.EndsWith(".wav", StringComparison.OrdinalIgnoreCase);

    /// <summary>Converts any audio (or video) file Windows can read and returns its new name; null if it can't.</summary>
    public static async Task<string?> AddAsync(string file)
    {
        // Not ".wav" until it's whole, so a half-converted file is never offered.
        var part = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            Directory.CreateDirectory(Folder);
            var source = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(file));
            var folder = await StorageFolder.GetFolderFromPathAsync(Folder);
            var output = await folder.CreateFileAsync(Path.GetFileName(part), CreationCollisionOption.ReplaceExisting);
            var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.High);
            profile.Audio = AudioEncodingProperties.CreatePcm(Rate, 2, 16);
            var properties = await source.Properties.GetMusicPropertiesAsync();
            var length = properties.Duration > TimeSpan.Zero ? properties.Duration : (await source.Properties.GetVideoPropertiesAsync()).Duration;
            var transcoder = new MediaTranscoder();
            if (length > TimeSpan.FromSeconds(LongestSeconds)) transcoder.TrimStopTime = TimeSpan.FromSeconds(LongestSeconds);
            var prepared = await transcoder.PrepareFileTranscodeAsync(source, output, profile);
            if (!prepared.CanTranscode) return null;
            await prepared.TranscodeAsync();
            if (Load(part) is null) return null;

            var name = Path.GetFileNameWithoutExtension(file).Trim();
            if (name.Length > 60) name = name[..60].Trim();
            var free = name + ".wav";
            for (var n = 2; File.Exists(Path.Combine(Folder, free)); n++) free = $"{name} ({n}).wav";
            File.Move(part, Path.Combine(Folder, free));
            return free;
        }
        catch (Exception ex) // Windows' converter reports files it can't read with many kinds of errors
        {
            App.LogError(ex);
            return null;
        }
        finally
        {
            try { File.Delete(part); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
        }
    }

    public static void Remove(string sound)
    {
        try { if (IsAdded(sound)) File.Delete(Path.Combine(Folder, Path.GetFileName(sound))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
    }

    private static (short[], int)? Read(string sound)
    {
        try { return IsAdded(sound) ? Load(Path.Combine(Folder, Path.GetFileName(sound))) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { App.LogError(ex); return null; }
    }

    /// <summary>The samples of a WAV file in the one format <see cref="AddAsync"/> makes; null for anything else.</summary>
    private static (short[], int)? Load(string path)
    {
        if (new FileInfo(path) is not { Exists: true, Length: > 44 and < (LongestSeconds + 5) * Rate * 4 }) return null;
        var bytes = File.ReadAllBytes(path);
        if (!bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return null;
        var known = false;
        for (long at = 12; at + 8 <= bytes.Length;)
        {
            var id = bytes.AsSpan((int)at, 4);
            var size = Math.Min(BitConverter.ToUInt32(bytes, (int)at + 4), bytes.Length - at - 8);
            if (id.SequenceEqual("fmt "u8) && size >= 16)
                known = BitConverter.ToInt16(bytes, (int)at + 10) == 2 && BitConverter.ToInt32(bytes, (int)at + 12) == Rate
                        && BitConverter.ToInt16(bytes, (int)at + 22) == 16;
            else if (id.SequenceEqual("data"u8))
                return known && size >= 4 ? (MemoryMarshal.Cast<byte, short>(bytes.AsSpan((int)at + 8, (int)size / 4 * 4)).ToArray(), 2) : null;
            at += 8 + size + size % 2;
        }
        return null;
    }

    // ---------------------------------------------------------------- built-in sounds

    /// <summary>A note: when it starts and its pitch as a MIDI number (69 = 440 Hz).</summary>
    private readonly record struct Note(double At, double Pitch, double Gain = 1);

    private static short[]? BuiltIn(string name)
    {
        switch (name)
        {
            case "Daybreak": // a slow climb that opens up
                return Render(6.4, true, Bell, new(0, 62, .7), new(.4, 69, .6), new(.8, 74, .7), new(1.2, 78, .8), new(1.6, 81, .9), new(2.4, 78, .6),
                    new(3.2, 59, .7), new(3.6, 66, .6), new(4, 71, .7), new(4.4, 74, .8), new(4.8, 78, .9), new(5.6, 76, .7));
            case "Marimba":
                return Render(3.2, true, Wood, new(0, 72), new(.2, 76, .7), new(.4, 79, .9), new(.8, 84), new(1.2, 79, .7), new(1.4, 81, .8),
                    new(1.6, 77), new(1.8, 81, .7), new(2, 84, .9), new(2.4, 83), new(2.6, 79, .8), new(2.8, 74, .7));
            case "Chimes":
                return Render(5, true, Bell, new(0, 88), new(.55, 84, .9), new(1.1, 86, .9), new(1.65, 79), new(2.6, 79, .9), new(3.15, 86, .9), new(3.7, 88));
            case "Pulse":
                return Render(2.4, true, Synth, new(0, 64, .7), new(.15, 64, .8), new(.3, 71, .9), new(.6, 64, .8), new(.75, 71), new(1.2, 67, .7), new(1.35, 67, .8),
                    new(1.5, 74, .9), new(1.8, 67, .8), new(1.95, 74));
            case "Classic":
                return Render(1.4, true, Beep, new(0, 83), new(.16, 83), new(.32, 83), new(.48, 83));
            case "Ping": return Render(1.4, false, Bell, new Note(0, 84));
            case "Drop": return Render(.5, false, Water, new(0, 74), new(.11, 81, .7));
            case "Pop": return Render(.25, false, Water, new Note(0, 67));
            case "Crystal": return Render(1.6, false, Bell, new(0, 91, .8), new(.09, 96));
            case "Duo": return Render(.9, false, Wood, new(0, 76), new(.14, 83));
            case "Chord": return Render(1.8, false, Bell, new(0, 72, .8), new(.05, 76, .8), new(.1, 79, .8), new(.15, 84));
            default: return null;
        }
    }

    // Instruments: the sound of a note of frequency f, t seconds after it starts.
    private static double Sine(double f, double t) => Math.Sin(2 * Math.PI * f * t);
    private static double Bell(double f, double t) =>
        Sine(f, t) * Math.Exp(-3 * t) + .35 * Sine(f * 2.01, t) * Math.Exp(-5 * t) + .16 * Sine(f * 3.02, t) * Math.Exp(-9 * t) + .07 * Sine(f * 5.4, t) * Math.Exp(-18 * t);
    private static double Wood(double f, double t) =>
        Sine(f, t) * Math.Exp(-8 * t) + .3 * Sine(f * 3.93, t) * Math.Exp(-26 * t) + .1 * Sine(f * 9.2, t) * Math.Exp(-60 * t);
    private static double Synth(double f, double t) =>
        (Sine(f, t) + .5 * Sine(f * 2, t) + .3 * Sine(f * 3, t) + .15 * Sine(f * 4, t)) * Math.Exp(-7 * t);
    private static double Beep(double f, double t) =>
        t > .1 ? 0 : (Sine(f, t) + .3 * Sine(f * 3, t)) * Math.Min(1, (.1 - t) / .008);
    private static double Water(double f, double t) => // its pitch rises, as in a real drop
        Math.Sin(2 * Math.PI * f * (t + 2.2 * t * t)) * Math.Exp(-16 * t);

    private static short[] Render(double seconds, bool loop, Func<double, double, double> instrument, params Note[] notes)
    {
        var mix = new double[(int)(seconds * Rate)];
        foreach (var note in notes)
        {
            var f = 440 * Math.Pow(2, (note.Pitch - 69) / 12);
            var start = (int)(note.At * Rate);
            var length = loop ? Math.Min(mix.Length, Rate * 5 / 2) : mix.Length - start;
            for (var i = 0; i < length; i++)
            {
                var ends = Math.Min(1, Math.Min(i / (Rate * .003), (length - i) / (Rate * .05))); // no clicks
                mix[(start + i) % mix.Length] += instrument(f, i / (double)Rate) * note.Gain * ends; // a loop's last notes ring on over its start
            }
        }
        var peak = mix.Max(Math.Abs);
        return Array.ConvertAll(mix, v => (short)(v / peak * 29000));
    }

    private const uint SndAsync = 1, SndNoDefault = 2, SndMemory = 4, SndLoop = 8;

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(IntPtr sound, IntPtr module, uint flags);
}
