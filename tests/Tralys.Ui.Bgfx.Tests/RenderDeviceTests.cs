namespace Tralys.Ui.Bgfx.Tests;

using BgfxNet;

[NotInParallel(GpuDevice.Key)]
public sealed class RenderDeviceTests
{
    [Test]
    public async Task ADeviceRefusedItsSecondProgram_LeavesNoProgramOrShaderOfItsOwn()
    {
        Bgfx.RenderFrame(0);
        Bgfx.Init(new Init { Type = RendererType.Noop });

        var shaders = new List<ShaderHandle>();
        var programs = new List<ProgramHandle>();
        (ushort Programs, ushort Shaders) before;
        (ushort Programs, ushort Shaders) after;
        BgfxRefusal reason;
        try
        {
            TakeEveryProgramButOne(shaders, programs);
            before = Live();
            reason = Assert.Throws<BgfxRefusedException>(() => new BgfxRenderDevice()).Reason;
            after = Live();
        }
        finally
        {
            foreach (var program in programs)
                Bgfx.Destroy(program);
            foreach (var shader in shaders)
                Bgfx.Destroy(shader);
            Bgfx.Shutdown();
        }

        await Assert.That(reason).IsEqualTo(BgfxRefusal.HandleLimit);
        await Assert.That(after).IsEqualTo(before);
    }

    // Trailing bytes give each copy of a shipped shader a hash of its own, so every pair makes a new program.
    static void TakeEveryProgramButOne(List<ShaderHandle> shaders, List<ProgramHandle> programs)
    {
        var vertex = Shipped("vs_tralys.bin");
        var fragment = Shipped("fs_tralys.bin");
        var free = (int)Bgfx.GetCaps().Limits.MaxPrograms - Live().Programs - 1;
        var fragments = new List<ShaderHandle>();
        for (byte f = 0; f < 16; f++)
            fragments.Add(Bgfx.CreateShader([.. fragment, f]));
        shaders.AddRange(fragments);

        for (var v = 0; programs.Count < free; v++)
        {
            var copy = Bgfx.CreateShader([.. vertex, .. BitConverter.GetBytes(v)]);
            shaders.Add(copy);
            foreach (var paired in fragments)
            {
                if (programs.Count == free)
                    break;
                programs.Add(Bgfx.CreateProgram(copy, paired));
            }
        }
    }

    static (ushort Programs, ushort Shaders) Live()
    {
        Bgfx.Frame();
        var stats = Bgfx.GetStats();
        return (stats.NumPrograms, stats.NumShaders);
    }

    static byte[] Shipped(string name)
    {
        using var stream =
            typeof(BgfxRenderDevice).Assembly.GetManifestResourceStream($"spirv/{name}")
            ?? throw new InvalidOperationException($"spirv/{name} is not embedded.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
