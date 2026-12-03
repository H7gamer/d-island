// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace DIsland;

/// <summary>
/// The Refractive Liquid Glass lens (Shaders/GlassLens.hlsl): edge refraction, colour fringing and a rim
/// highlight over the captured background. The shader is compiled once at runtime with D3DCompile, so
/// the build needs no fxc. See the HLSL file for the constants' layout.
/// </summary>
internal sealed class GlassLensEffect : ShaderEffect
{
    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty(nameof(Input), typeof(GlassLensEffect), 0);
    public static readonly DependencyProperty ShapeProperty = Constant(nameof(Shape), 0);
    public static readonly DependencyProperty BoxProperty = Constant(nameof(Box), 1);
    public static readonly DependencyProperty LensProperty = Constant(nameof(Lens), 2);
    public static readonly DependencyProperty LightProperty = Constant(nameof(Light), 3);
    public static readonly DependencyProperty InverseBoxProperty = Constant(nameof(InverseBox), 4);

    private static DependencyProperty Constant(string name, int register) =>
        DependencyProperty.Register(name, typeof(Point4D), typeof(GlassLensEffect),
            new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(register)));

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    /// <summary>c0: pill centre (x, y) and half size (w, h).</summary>
    public Point4D Shape { get => (Point4D)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    /// <summary>c1: lens box width and height, top radius, bottom radius.</summary>
    public Point4D Box { get => (Point4D)GetValue(BoxProperty); set => SetValue(BoxProperty, value); }
    /// <summary>c2: 1 / bezel width, refraction distance, top-edge factor, dispersion.</summary>
    public Point4D Lens { get => (Point4D)GetValue(LensProperty); set => SetValue(LensProperty, value); }
    /// <summary>c3: light direction (x, y), highlight strength, 1 / rim width.</summary>
    public Point4D Light { get => (Point4D)GetValue(LightProperty); set => SetValue(LightProperty, value); }
    /// <summary>c4: 1 / box width, 1 / box height.</summary>
    public Point4D InverseBox { get => (Point4D)GetValue(InverseBoxProperty); set => SetValue(InverseBoxProperty, value); }

    private GlassLensEffect(PixelShader shader)
    {
        PixelShader = shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(ShapeProperty);
        UpdateShaderValue(BoxProperty);
        UpdateShaderValue(LensProperty);
        UpdateShaderValue(LightProperty);
        UpdateShaderValue(InverseBoxProperty);
    }

    private static PixelShader? _shader;
    private static bool _failed;

    /// <summary>A new lens, or null when the shader can't be compiled here (logged once; the caller falls back to Classic).</summary>
    public static GlassLensEffect? TryCreate()
    {
        if (_failed) return null;
        if (_shader is null)
        {
            try
            {
                var bytecode = Compile();
                var shader = new PixelShader();
                shader.SetStreamSource(new MemoryStream(bytecode));
                shader.Freeze();
                _shader = shader;
            }
            catch (Exception ex)
            {
                _failed = true;
                App.LogError(ex);
                return null;
            }
        }
        return new GlassLensEffect(_shader);
    }

    // ---- runtime compilation

    private const string Resource = "DIsland.Shaders.GlassLens.hlsl";

    /// <summary>ps_2_0 first (the only model WPF's software renderer and RenderTargetBitmap run), then ps_3_0.</summary>
    private static byte[] Compile()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException($"Missing resource {Resource}");
        using var reader = new MemoryStream();
        stream.CopyTo(reader);
        var source = reader.ToArray();

        // d3dcompiler_47 ships with Windows; WPF carries its own copy as D3DCompiler_47_cor3.
        var wpfDir = Path.GetDirectoryName(typeof(Visual).Assembly.Location) ?? AppContext.BaseDirectory;
        var compile = LoadCompiler("d3dcompiler_47.dll") ?? LoadCompiler(Path.Combine(wpfDir, "D3DCompiler_47_cor3.dll"))
                      ?? throw new DllNotFoundException("No D3DCompiler_47 found");
        var errors = new StringBuilder();
        foreach (var target in new[] { "ps_2_0", "ps_3_0" })
        {
            var hr = compile(source, (IntPtr)source.Length, "GlassLens.hlsl", IntPtr.Zero, IntPtr.Zero, "main", target,
                OptimizationLevel3, 0, out var code, out var messages);
            try
            {
                if (hr >= 0 && code is not null) return ToArray(code);
                errors.Append(target).Append(": 0x").Append(hr.ToString("X8")).Append(' ')
                      .Append(messages is null ? "" : Encoding.ASCII.GetString(ToArray(messages))).Append(' ');
            }
            finally
            {
                if (code is not null) Marshal.ReleaseComObject(code);
                if (messages is not null) Marshal.ReleaseComObject(messages);
            }
        }
        throw new InvalidOperationException("GlassLens shader failed to compile: " + errors.ToString().Trim());
    }

    private const uint OptimizationLevel3 = 1 << 15; // D3DCOMPILE_OPTIMIZATION_LEVEL3

    private static byte[] ToArray(ID3DBlob blob)
    {
        var bytes = new byte[(int)blob.GetBufferSize()];
        Marshal.Copy(blob.GetBufferPointer(), bytes, 0, bytes.Length);
        return bytes;
    }

    private static D3DCompileFn? LoadCompiler(string dll)
    {
        if (!NativeLibrary.TryLoad(dll, typeof(GlassLensEffect).Assembly, DllImportSearchPath.SafeDirectories, out var module)
            || !NativeLibrary.TryGetExport(module, "D3DCompile", out var export))
            return null;
        return Marshal.GetDelegateForFunctionPointer<D3DCompileFn>(export);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate int D3DCompileFn(byte[] source, IntPtr sourceSize, string sourceName, IntPtr defines, IntPtr include,
        string entryPoint, string target, uint flags1, uint flags2, out ID3DBlob? code, out ID3DBlob? errors);

    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ID3DBlob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] IntPtr GetBufferSize();
    }
}
