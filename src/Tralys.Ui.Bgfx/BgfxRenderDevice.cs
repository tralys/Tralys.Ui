using System.Runtime.CompilerServices;
using Tralys.Ui.Rendering;

namespace Tralys.Ui.Bgfx;

using BgfxNet;

/// <summary>What every <see cref="BgfxViewRenderer"/> on one bgfx device shares: the Tralys.Ui programs, the gradient
/// ramps and their texture, the textures a texture without pixels draws as, and the targets layers render into. The
/// host makes one after bgfx starts, calls <see cref="BeginFrame"/> once a frame before any view renders, and disposes
/// it after its renderers and before bgfx shuts down.</summary>
public sealed class BgfxRenderDevice : IDisposable
{
    const long EvictAfter = 600;

    readonly GradientRampAtlas _ramps;
    readonly ushort _maxTargetSize;
    VertexLayout _layout;
    LayerTarget[] _targets = new LayerTarget[4];
    int _targetCount;
    bool _disposed;

    /// <param name="rampRows">How many gradients one frame of every view together can draw.</param>
    /// <exception cref="NotSupportedException">No shaders ship for the running renderer.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused a program, uniform or texture it shares.</exception>
    public BgfxRenderDevice(int rampRows = GradientRampAtlas.DefaultRows)
    {
        _ramps = new GradientRampAtlas(rampRows);
        var rows = checked((ushort)rampRows);

        _layout
            .Begin(Bgfx.GetRendererType())
            .Add(Attrib.Position, 2, AttribType.Float)
            .Add(Attrib.TexCoord0, 4, AttribType.Float)
            .Add(Attrib.TexCoord1, 4, AttribType.Float)
            .Add(Attrib.TexCoord2, 4, AttribType.Float)
            .Add(Attrib.TexCoord3, 4, AttribType.Float)
            .Add(Attrib.TexCoord4, 4, AttribType.Float)
            .Add(Attrib.TexCoord5, 4, AttribType.Float)
            .Add(Attrib.TexCoord6, 4, AttribType.Float)
            .Add(Attrib.TexCoord7, 4, AttribType.Float)
            .Add(Attrib.Color2, 4, AttribType.Float)
            .Add(Attrib.Color0, 4, AttribType.Uint8, true)
            .Add(Attrib.Color1, 4, AttribType.Uint8, true)
            .Add(Attrib.Color3, 4, AttribType.Float)
            .Add(Attrib.Tangent, 3, AttribType.Float)
            .End();
        if (_layout.Stride != Unsafe.SizeOf<UiVertex>())
            throw new InvalidOperationException(
                $"The vertex layout is {_layout.Stride} bytes but UiVertex is {Unsafe.SizeOf<UiVertex>()}."
            );

        try
        {
            Program = CreateProgram("tralys");
            RareProgram = CreateProgram("tralys_rare");
            TextureSampler = Bgfx.CreateUniform("s_texture", UniformType.Sampler);
            RampSampler = Bgfx.CreateUniform("s_ramp", UniformType.Sampler);
            ArraySampler = Bgfx.CreateUniform("s_textureArray", UniformType.Sampler);
            GlyphSampler = Bgfx.CreateUniform("s_glyph", UniformType.Sampler);
            LayerSampler = Bgfx.CreateUniform("s_layer", UniformType.Sampler);
            PaintSampler = Bgfx.CreateUniform("s_paint", UniformType.Sampler);
            PaintArraySampler = Bgfx.CreateUniform("s_paintArray", UniformType.Sampler);
            LayerUniform = Bgfx.CreateUniform("u_layer", UniformType.Vec4);
            LayerRegionUniform = Bgfx.CreateUniform("u_layerRegion", UniformType.Vec4);
            _maxTargetSize = (ushort)Math.Clamp(Bgfx.GetCaps().Limits.MaxTextureSize, 64u, 16384u);

            White = Solid(255, 1);
            WhiteArray = Solid(255, BgfxTextureArray.MinLayers);
            Clear = Solid(0, 1);
            ClearArray = Solid(0, BgfxTextureArray.MinLayers);
            RampTexture = Bgfx.CreateTexture2D(
                GradientRampAtlas.Width,
                rows,
                false,
                1,
                TextureFormat.RGBA8,
                samplerFlags: SamplerFlags.UClamp | SamplerFlags.VClamp
            );
        }
        catch
        {
            DestroyShared();
            throw;
        }
    }

    internal long Frame { get; private set; }

    internal bool IsDisposed => _disposed;

    internal GradientRampAtlas Ramps => _ramps;

    internal ProgramHandle Program { get; }

    internal ProgramHandle RareProgram { get; }

    internal UniformHandle TextureSampler { get; }

    internal UniformHandle RampSampler { get; }

    internal UniformHandle ArraySampler { get; }

    internal UniformHandle GlyphSampler { get; }

    internal UniformHandle LayerSampler { get; }

    internal UniformHandle PaintSampler { get; }

    internal UniformHandle PaintArraySampler { get; }

    internal UniformHandle LayerUniform { get; }

    internal UniformHandle LayerRegionUniform { get; }

    internal TextureHandle White { get; }

    internal TextureHandle WhiteArray { get; }

    internal TextureHandle Clear { get; }

    internal TextureHandle ClearArray { get; }

    internal TextureHandle RampTexture { get; }

    internal ushort MaxTargetSize => _maxTargetSize;

    internal ref VertexLayout Layout => ref _layout;

    /// <summary>Starts a frame: the gradient rows and layer targets the views drew with before it are free for the views
    /// that render after it, which a view whose list is resubmitted as it was takes back first.</summary>
    [FramePath]
    public void BeginFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Frame++;
        _ramps.BeginFrame();
        for (var i = _targetCount - 1; i >= 0; i--)
        {
            ref var target = ref _targets[i];
            target.Busy = false;
            if (Frame - target.LastUse < EvictAfter)
                continue;

            target.Surface.Dispose();
            target = _targets[--_targetCount];
            _targets[_targetCount] = default;
        }
    }

    static TextureHandle Solid(byte value, ushort layers)
    {
        Span<byte> texels = stackalloc byte[4 * layers];
        texels.Fill(value);
        return Bgfx.CreateTexture2D(
            1,
            1,
            false,
            layers,
            TextureFormat.RGBA8,
            TextureFlags.None,
            SamplerFlags.None,
            texels
        );
    }

    static ProgramHandle CreateProgram(string name)
    {
        var profile = Bgfx.GetRendererType() switch
        {
            RendererType.Vulkan or RendererType.Noop => "spirv",
            RendererType.Direct3D11 => "s_5_0",
            RendererType.Metal => "metal",
            RendererType.WebGPU => "wgsl",
            var renderer => throw new NotSupportedException(
                $"Tralys.Ui ships no shaders for the {renderer} renderer."
            ),
        };
        var vertex = Bgfx.CreateShader(ShippedShader(profile, $"vs_{name}.bin"));
        var fragment = default(ShaderHandle);
        try
        {
            fragment = Bgfx.CreateShader(ShippedShader(profile, $"fs_{name}.bin"));
            return Bgfx.CreateProgram(vertex, fragment, true);
        }
        catch
        {
            // bgfx takes the shaders over only with a program it made.
            DestroyIfValid(fragment);
            Bgfx.Destroy(vertex);
            throw;
        }
    }

    static byte[] ShippedShader(string profile, string name)
    {
        using var stream =
            typeof(BgfxRenderDevice).Assembly.GetManifestResourceStream($"{profile}/{name}")
            ?? throw new InvalidOperationException($"{profile}/{name} is not embedded.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    [FramePath]
    internal void UploadRamps()
    {
        if (!_ramps.TryTakeDirtyRows(out var firstRow, out var rowCount))
            return;

        const int rowBytes = GradientRampAtlas.Width * 4;
        var texels = _ramps.Pixels.Slice(firstRow * rowBytes, rowCount * rowBytes);
        Bgfx.UpdateTexture2D(
            RampTexture,
            0,
            0,
            0,
            (ushort)firstRow,
            GradientRampAtlas.Width,
            (ushort)rowCount,
            texels,
            rowBytes
        );
    }

    internal BgfxRenderTarget Target(int index) => _targets[index].Surface;

    // Taken until the next frame: another renderer's layer views may run before this renderer's view samples it.
    [FramePath]
    internal int AcquireTarget(int width, int height)
    {
        if (width > _maxTargetSize || height > _maxTargetSize)
            return -1;

        var best = -1;
        var smallest = int.MaxValue;
        for (var i = 0; i < _targetCount; i++)
        {
            var surface = _targets[i].Surface;
            if (_targets[i].Busy || surface.Width < width || surface.Height < height)
                continue;
            var area = surface.Width * surface.Height;
            if (area < smallest)
            {
                best = i;
                smallest = area;
            }
        }

        if (best < 0)
        {
            const int Step = 64;
            var w = (ushort)Math.Min(_maxTargetSize, (width + Step - 1) / Step * Step);
            var h = (ushort)Math.Min(_maxTargetSize, (height + Step - 1) / Step * Step);
            if (BgfxRenderTarget.TryCreate(w, h) is not { } created)
                return -1;

            if (_targetCount == _targets.Length)
                Array.Resize(ref _targets, _targets.Length * 2);
            best = _targetCount++;
            _targets[best] = new LayerTarget { Surface = created };
        }

        ref var chosen = ref _targets[best];
        chosen.Busy = true;
        chosen.LastUse = Frame;
        return best;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        for (var i = 0; i < _targetCount; i++)
            _targets[i].Surface.Dispose();
        _targetCount = 0;
        DestroyShared();
    }

    void DestroyShared()
    {
        DestroyIfValid(RampTexture);
        DestroyIfValid(ClearArray);
        DestroyIfValid(Clear);
        DestroyIfValid(WhiteArray);
        DestroyIfValid(White);
        DestroyIfValid(LayerRegionUniform);
        DestroyIfValid(LayerUniform);
        DestroyIfValid(PaintArraySampler);
        DestroyIfValid(PaintSampler);
        DestroyIfValid(LayerSampler);
        DestroyIfValid(GlyphSampler);
        DestroyIfValid(ArraySampler);
        DestroyIfValid(RampSampler);
        DestroyIfValid(TextureSampler);
        DestroyIfValid(RareProgram);
        DestroyIfValid(Program);
    }

    static void DestroyIfValid<THandle>(THandle handle)
        where THandle : struct, IBgfxHandle<THandle>
    {
        if (handle.IsValid)
            THandle.Destroy(handle);
    }

    struct LayerTarget
    {
        public BgfxRenderTarget Surface;
        public bool Busy;
        public long LastUse;
    }
}
