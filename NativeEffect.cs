// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using WinRT;

namespace DIsland;

/// <summary>
/// A Direct2D effect description as a hand-built COM object, so the compositor can use its effects without
/// shipping Win2D. Its three interfaces (IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectD2D1Interop)
/// are one vtable pointer each at the start of the object.
/// </summary>
internal sealed unsafe class NativeEffect
{
    static readonly Guid IUnk = new("00000000-0000-0000-C000-000000000046"), IInsp = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90"),
        IEffect = new("CB51C0CE-8FE6-4636-B202-861FAA07D8F3"), ISource = new("2D8F9DDC-4339-4EB9-9216-F9DEB75658A2"),
        IInterop = new("2FC57384-A068-44D7-A331-30982FCF7177"), IAgile = new("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),
        IPropVal = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
    static readonly nint* V0, V1, V2;
    [StructLayout(LayoutKind.Sequential)] struct Obj { public nint* A; public nint* B; public nint* C; public nint Handle; public int Ref; }

    readonly Guid _id; readonly object[] _props; readonly IGraphicsEffectSource[] _sources; string _name;
    readonly Obj* _o;

    static NativeEffect()
    {
        nint* Table(int n) => (nint*)NativeMemory.AllocZeroed((nuint)(n * sizeof(nint)));
        void Common(nint* v) { v[0] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&QI; v[1] = (nint)(delegate* unmanaged<nint, uint>)&AddRef; v[2] = (nint)(delegate* unmanaged<nint, uint>)&Release; }
        void Insp(nint* v) { Common(v); v[3] = (nint)(delegate* unmanaged<nint, uint*, nint*, int>)&GetIids; v[4] = (nint)(delegate* unmanaged<nint, nint*, int>)&GetClass; v[5] = (nint)(delegate* unmanaged<nint, int*, int>)&GetTrust; }
        V0 = Table(8); Insp(V0); V0[6] = (nint)(delegate* unmanaged<nint, nint*, int>)&GetName; V0[7] = (nint)(delegate* unmanaged<nint, nint, int>)&PutName;
        V1 = Table(6); Insp(V1);
        V2 = Table(9); Common(V2);
        V2[3] = (nint)(delegate* unmanaged<nint, Guid*, int>)&GetEffectId; V2[4] = (nint)(delegate* unmanaged<nint, char*, uint*, int*, int>)&GetNamed;
        V2[5] = (nint)(delegate* unmanaged<nint, uint*, int>)&GetPropCount; V2[6] = (nint)(delegate* unmanaged<nint, uint, nint*, int>)&GetProp;
        V2[7] = (nint)(delegate* unmanaged<nint, uint, nint*, int>)&GetSource; V2[8] = (nint)(delegate* unmanaged<nint, uint*, int>)&GetSourceCount;
    }

    /// <summary>Animatable properties: name, index and mapping (1 the value itself, 2–5 a vector's x, y, z, w).</summary>
    public (string Name, uint Index, int Mapping)[] Named = Array.Empty<(string, uint, int)>();

    public NativeEffect(string name, Guid id, object[] props, params IGraphicsEffectSource[] sources)
    {
        _name = name; _id = id; _props = props; _sources = sources;
        _o = (Obj*)NativeMemory.AllocZeroed((nuint)sizeof(Obj));
        _o->A = V0; _o->B = V1; _o->C = V2; _o->Ref = 1; _o->Handle = GCHandle.ToIntPtr(GCHandle.Alloc(this)); // never freed: a few per engine
        Effect = MarshalInterface<IGraphicsEffect>.FromAbi((nint)_o);
        Source = MarshalInterface<IGraphicsEffectSource>.FromAbi((nint)(&_o->B));
    }
    public IGraphicsEffect Effect { get; }
    public IGraphicsEffectSource Source { get; }

    static Obj* Base(nint p) { var v = *(nint**)p; return (Obj*)(v == V0 ? p : v == V1 ? p - sizeof(nint) : p - 2 * sizeof(nint)); }
    static NativeEffect Me(nint p) => (NativeEffect)GCHandle.FromIntPtr(Base(p)->Handle).Target!;
    [UnmanagedCallersOnly] static int QI(nint p, Guid* iid, nint* r)
    {
        var o = Base(p); *r = 0;
        if (*iid == IUnk || *iid == IInsp || *iid == IEffect || *iid == IAgile) *r = (nint)o;
        else if (*iid == ISource) *r = (nint)(&o->B);
        else if (*iid == IInterop) *r = (nint)(&o->C);
        else return unchecked((int)0x80004002);
        Interlocked.Increment(ref o->Ref); return 0;
    }
    [UnmanagedCallersOnly] static uint AddRef(nint p) => (uint)Interlocked.Increment(ref Base(p)->Ref);
    [UnmanagedCallersOnly] static uint Release(nint p) => (uint)Interlocked.Decrement(ref Base(p)->Ref);
    [UnmanagedCallersOnly] static int GetIids(nint p, uint* n, nint* i) { *n = 0; *i = 0; return 0; }
    [UnmanagedCallersOnly] static int GetClass(nint p, nint* h) { *h = 0; return 0; }
    [UnmanagedCallersOnly] static int GetTrust(nint p, int* t) { *t = 0; return 0; }
    [UnmanagedCallersOnly] static int GetName(nint p, nint* h) { *h = MarshalString.FromManaged(Me(p)._name); return 0; }
    [UnmanagedCallersOnly] static int PutName(nint p, nint h) { Me(p)._name = MarshalString.FromAbi(h); return 0; }
    [UnmanagedCallersOnly] static int GetEffectId(nint p, Guid* g) { *g = Me(p)._id; return 0; }
    [UnmanagedCallersOnly] static int GetNamed(nint p, char* name, uint* index, int* mapping)
    {
        var s = new string(name);
        foreach (var n in Me(p).Named) if (n.Name == s) { *index = n.Index; *mapping = n.Mapping; return 0; }
        return unchecked((int)0x80070057);
    }
    [UnmanagedCallersOnly] static int GetPropCount(nint p, uint* n) { *n = (uint)Me(p)._props.Length; return 0; }
    [UnmanagedCallersOnly] static int GetProp(nint p, uint i, nint* v)
    {
        var u = MarshalInspectable<object>.FromManaged(Me(p)._props[i]);
        var iid = IPropVal; var hr = Marshal.QueryInterface(u, ref iid, out var r); Marshal.Release(u); *v = r; return hr;
    }
    [UnmanagedCallersOnly] static int GetSource(nint p, uint i, nint* s)
    {
        *s = MarshalInterface<IGraphicsEffectSource>.FromManaged(Me(p)._sources[i]); return 0;
    }
    [UnmanagedCallersOnly] static int GetSourceCount(nint p, uint* n) { *n = (uint)Me(p)._sources.Length; return 0; }
}
