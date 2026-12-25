// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using Vortice.DirectComposition;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace DIsland;

/// <summary>Creates the "interop" compositor (undocumented) that is also a DirectComposition device.</summary>
internal static unsafe class CompositionInterop
{
    private static readonly Guid InteropCompositorFactoryPartner = new("22118ADF-23F1-4801-BCFA-66CBF48CC51B");
    private static readonly Guid ICompositor = new("B403CA50-7F8C-4E83-985F-CC45060036D8");
    private static readonly Guid ICompositorDesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");

    private static IntPtr _queue; // the thread's dispatcher queue, which a compositor needs; lives as long as the app

    public static Compositor CreateCompositor(out IntPtr dcompDevice)
    {
        if (_queue == IntPtr.Zero)
        {
            var options = new DispatcherQueueOptions { Size = sizeof(DispatcherQueueOptions), ThreadType = 2 /* current */ };
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out _queue));
        }

        const string name = "Windows.UI.Composition.Compositor";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var className));
        IntPtr factory;
        try
        {
            var iid = InteropCompositorFactoryPartner;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(className, ref iid, out factory));
        }
        finally
        {
            WindowsDeleteString(className);
        }

        // Slot 6: CreateInteropCompositor(renderingDevice, callback, iid, out compositor).
        var iidCompositor = ICompositor;
        IntPtr compositor;
        var hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, Guid*, IntPtr*, int>)(*(IntPtr**)factory)[6])(
            factory, IntPtr.Zero, IntPtr.Zero, &iidCompositor, &compositor);
        Marshal.Release(factory);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            var iidDevice = typeof(IDCompositionDesktopDevice).GUID;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(compositor, ref iidDevice, out dcompDevice));
            return Compositor.FromAbi(compositor);
        }
        finally
        {
            Marshal.Release(compositor);
        }
    }

    public static DesktopWindowTarget CreateTarget(Compositor compositor, IntPtr hwnd)
    {
        var iid = ICompositorDesktopInterop;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((WinRT.IWinRTObject)compositor).NativeObject.ThisPtr, ref iid, out var interop));
        // Slot 3: CreateDesktopWindowTarget(hwnd, isTopmost, out target).
        IntPtr target;
        var hr = ((delegate* unmanaged<IntPtr, IntPtr, int, IntPtr*, int>)(*(IntPtr**)interop)[3])(interop, hwnd, 1, &target);
        Marshal.Release(interop);
        Marshal.ThrowExceptionForHR(hr);
        try
        {
            return DesktopWindowTarget.FromAbi(target);
        }
        finally
        {
            Marshal.Release(target);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int Size;
        public int ThreadType;
        public int ApartmentType;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr className, ref Guid iid, out IntPtr factory);
}
