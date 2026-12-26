// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Windows.Media;

namespace DIsland.Services;

/// <summary>
/// Font files the user added for the island alone, without installing them in Windows. Each family has a
/// folder of its own under %LocalAppData%\DIsland\Fonts, so its weights are found together. Settings store
/// just the family's name, like an installed font's.
/// </summary>
public static class FontLibrary
{
    private const string Removed = ".removed"; // marks a folder to delete at the next start
    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "Fonts");
    private static readonly string[] Types = { ".ttf", ".otf", ".ttc" };
    private static Dictionary<string, string>? _families; // name → folder

    private static Dictionary<string, string> Families => _families ??= Load();

    /// <summary>Names of the added families.</summary>
    public static IEnumerable<string> Added => Families.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase);

    public static bool IsAdded(string name) => Families.ContainsKey(name);

    /// <summary>The font family by name, added or installed; Segoe UI stands in for missing fonts and characters.</summary>
    public static FontFamily Get(string name) => Families.TryGetValue(name, out var folder)
        ? new FontFamily(FolderUri(folder), $"./#{name}, Segoe UI")
        : new FontFamily($"{name}, Segoe UI");

    /// <summary>Copies font files in and returns the names of their families; files that aren't fonts end up in <paramref name="failed"/>.</summary>
    public static List<string> Add(IEnumerable<string> files, out List<string> failed)
    {
        failed = new List<string>();
        var byFamily = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var names = Types.Contains(Path.GetExtension(file).ToLowerInvariant()) ? NamesIn(file) : new List<string>();
            if (names.Count == 0) { failed.Add(Path.GetFileName(file)); continue; }
            foreach (var name in names)
            {
                if (!byFamily.TryGetValue(name, out var list)) byFamily[name] = list = new List<string>();
                list.Add(file);
            }
        }

        var added = new List<string>();
        foreach (var (name, sources) in byFamily)
        {
            // Always a new folder: WPF remembers what it found in one. A family's earlier files move along.
            var old = Families.GetValueOrDefault(name);
            var folder = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                foreach (var file in (old is null ? Enumerable.Empty<string>() : FontFiles(old)).Concat(sources))
                    File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                App.LogError(ex);
                failed.AddRange(sources.Select(f => Path.GetFileName(f)!));
                Discard(folder);
                continue;
            }
            if (old is not null) Discard(old);
            Families[name] = folder;
            added.Add(name);
        }
        return added;
    }

    public static void Remove(string name)
    {
        if (Families.Remove(name, out var folder)) Discard(folder);
    }

    private static Dictionary<string, string> Load()
    {
        var families = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(Folder)) return families;
            foreach (var folder in Directory.GetDirectories(Folder))
            {
                if (File.Exists(Path.Combine(folder, Removed))) { Delete(folder); continue; }
                // A collection file can hold several families, each with a folder: any of them will do.
                foreach (var name in FontFiles(folder).SelectMany(NamesIn)) families.TryAdd(name, folder);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
        return families;
    }

    private static IEnumerable<string> FontFiles(string folder) =>
        Directory.GetFiles(folder).Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant()));

    /// <summary>The families in a font file, or none if Windows can't read it.</summary>
    private static List<string> NamesIn(string file)
    {
        try
        {
            return Fonts.GetFontFamilies(new Uri(file).AbsoluteUri)
                .Select(f => f.Source[(f.Source.LastIndexOf('#') + 1)..])
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException or NotSupportedException or FormatException)
        {
            return new List<string>();
        }
    }

    private static Uri FolderUri(string folder) => new(folder.TrimEnd('\\') + "\\");

    /// <summary>
    /// Only marks the folder: WPF reads a font's tables when it first needs them, so text still drawn with a
    /// font fails once its files are gone, even if Windows lets them be deleted.
    /// </summary>
    private static void Discard(string folder)
    {
        try { if (Directory.Exists(folder)) File.WriteAllText(Path.Combine(folder, Removed), ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
    }

    private static void Delete(string folder)
    {
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { App.LogError(ex); }
    }
}
