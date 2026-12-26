// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Text;

namespace DIsland.Services;

internal static class SafeFile
{
    /// <summary>
    /// Replaces a file so that a crash or power cut leaves either the old or the new contents, never a part:
    /// a temporary file is written out to the disk itself, then swapped in.
    /// </summary>
    public static void WriteAllText(string path, string text)
    {
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(Encoding.UTF8.GetBytes(text));
            file.Flush(flushToDisk: true); // else the swap can reach the disk before the contents do
        }
        File.Move(temp, path, overwrite: true);
    }
}
