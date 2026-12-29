// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DIsland.Services;

/// <summary>
/// Switches VLC's own control page on and off in its settings file (vlcrc): for this PC only, on a random port, with a random password.
/// VLC reads the file when it starts. What was there before is written down first and put back when the option goes off.
/// </summary>
public static class VlcControl
{
    public sealed record Address(int Port, string Password);

    private sealed record Change(string? Old, string New);

    private static readonly object Gate = new();

    private static string ConfigFile { get; } =
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_VLCRC") is { Length: > 0 } test ? test :
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "vlc", "vlcrc");

    private static string ChangesFile { get; } =
#if DEBUG
        Environment.GetEnvironmentVariable("DISLAND_VLCRC") is { Length: > 0 } test ? test + ".changes.json" :
#endif
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "vlc.json");

    /// <summary>VLC has been used on this PC (it makes its settings folder).</summary>
    public static bool Found => Directory.Exists(Path.GetDirectoryName(ConfigFile));

    /// <summary>Where VLC answers and with which password, or null if its control page isn't on.</summary>
    public static Address? Read()
    {
        try
        {
            if (!File.Exists(ConfigFile)) return null;
            var text = File.ReadAllText(ConfigFile);
            if (!HasPage(text) || Value(text, "http-password") is not { Length: > 0 } password) return null;
            return new Address(int.TryParse(Value(text, "http-port"), out var port) && port is > 0 and < 65536 ? port : 8080, password);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Switches the page on. If the user did so already, nothing is changed.</summary>
    public static void SwitchOn()
    {
        lock (Gate)
        {
            if (!Found) return;
            var had = File.Exists(ConfigFile);
            var bytes = had ? File.ReadAllBytes(ConfigFile) : Array.Empty<byte>();
            var text = had ? File.ReadAllText(ConfigFile) : "";
            var (page, locked) = (HasPage(text), Value(text, "http-password") is { Length: > 0 });
            if (page && locked) return;

            var changes = Load();
            if (!page)
            {
                var others = Value(text, "extraintf") ?? "";
                Set("extraintf", others.Length == 0 ? "http" : others + ":http");
                Set("http-host", "127.0.0.1"); // without it, the whole network could knock
            }
            else if (Value(text, "http-host") is not { Length: > 0 }) Set("http-host", "127.0.0.1");
            if (!locked)
            {
                Set("http-password", Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
                Set("http-port", RandomNumberGenerator.GetInt32(20000, 45000).ToString()); // 8080 is popular
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ChangesFile)!);
            SafeFile.WriteAllText(ChangesFile, JsonSerializer.Serialize(changes)); // before anything changes
            Save(text, bytes);

            void Set(string key, string value)
            {
                var line = Line(text, key);
                var old = changes.TryGetValue(key, out var earlier) ? earlier.Old : line?.Value;
                changes[key] = new Change(old, $"{key}={value}");
                text = line is null ? text + (text.Length == 0 || text.EndsWith('\n') ? "" : "\n") + $"{key}={value}\n" : Replace(text, line, $"{key}={value}");
            }
        }
    }

    /// <summary>Puts back what <see cref="SwitchOn"/> changed, except what the user has changed since.</summary>
    public static void Restore()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(ChangesFile)) return;
                if (File.Exists(ConfigFile))
                {
                    var (bytes, text) = (File.ReadAllBytes(ConfigFile), File.ReadAllText(ConfigFile));
                    foreach (var (key, change) in Load())
                    {
                        if (Line(text, key) is not { } line) continue;
                        if (line.Value == change.New) text = Replace(text, line, change.Old ?? $"#{key}=");
                        else if (key == "extraintf" && Value(text, key) is { } now) // more was added since: only ours goes
                            text = Replace(text, line, $"{key}={string.Join(":", Parts(now).Where(p => p != "http"))}");
                    }
                    Save(text, bytes);
                }
                File.Delete(ChangesFile);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
        }
    }

    private static Dictionary<string, Change> Load()
    {
        try { return File.Exists(ChangesFile) ? JsonSerializer.Deserialize<Dictionary<string, Change>>(File.ReadAllText(ChangesFile)) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    private static void Save(string text, byte[] before) =>
        SafeFile.WriteAllText(ConfigFile, (before.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) || before.Length == 0 ? "\uFEFF" : "") + text);

    private static string[] Parts(string list) => list.Split(new[] { ':', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool HasPage(string text) => Parts(Value(text, "extraintf") ?? "").Contains("http") || Value(text, "intf") == "http";

    /// <summary>The line that sets the option, else the one that names it as a comment ("#http-port=8080").</summary>
    private static Match? Line(string text, string key)
    {
        foreach (var start in new[] { "", "#" })
            if (Regex.Match(text, $@"^{start}{Regex.Escape(key)}=[^\r\n]*", RegexOptions.Multiline) is { Success: true } line) return line;
        return null;
    }

    private static string? Value(string text, string key) => Line(text, key) is { } line && line.Value[0] != '#' ? line.Value[(key.Length + 1)..].Trim() : null;

    private static string Replace(string text, Match line, string with) => text[..line.Index] + with + text[(line.Index + line.Length)..];
}
