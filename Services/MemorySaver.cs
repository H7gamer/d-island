// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;

namespace DIsland.Services;

/// <summary>
/// Keeps the process small. WPF's Direct3D session makes the graphics driver reserve about 100 MB in this
/// process, so the island's own content (text, buttons) is drawn by the CPU; the glass isn't affected,
/// Windows' compositor draws it on the GPU. And memory that is only cached goes back to Windows at rest.
/// </summary>
internal static class MemorySaver
{
    /// <summary>Call before the first window: once the driver is loaded, its memory stays until the app exits.</summary>
    public static void DrawInSoftware(bool software)
    {
        var mode = software ? RenderMode.SoftwareOnly : RenderMode.Default;
        if (RenderOptions.ProcessRenderMode != mode) RenderOptions.ProcessRenderMode = mode;
    }

    /// <summary>Returns unused .NET and native heap memory to Windows. Takes tens of milliseconds: only call it at rest.</summary>
    public static void ReturnUnused()
    {
        // Twice: the first pass finds objects that only their finalizers (COM objects, bitmaps) can free.
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        var info = new HeapOptimizeResources { Version = 1 };
        HeapSetInformation(IntPtr.Zero, HeapOptimizeResourcesClass, ref info, Marshal.SizeOf<HeapOptimizeResources>());
    }

    private const int HeapOptimizeResourcesClass = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct HeapOptimizeResources
    {
        public uint Version;
        public uint Flags;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool HeapSetInformation(IntPtr heap, int infoClass, ref HeapOptimizeResources info, nint length);
}
