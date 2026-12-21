using SDL3;
using SkiaGameRendering;
using Tests.Shared;
using Xunit;
using Xunit.Abstractions;

namespace Tests.Sdl3.OGL;

/// <summary>
/// The SDL3 adapter: <see cref="SkiaGlContext"/>'s parameterless constructor finds SDL's current OpenGL context and
/// <c>SDL_GL_GetProcAddress</c> through the native SDL3 library. The render-target and direct-canvas code is shared with
/// Brutal.OGL and tested there. The golden was rendered by CI's Mesa llvmpipe on Linux, so the pixel comparison only runs
/// there under SKIAGAMERENDERING_PINNED_RASTERIZER; orientation is always checked. Needs a display (CI uses Xvfb on Linux).
/// </summary>
[Collection("Sdl3Window")]
public sealed class Sdl3OglTests
{
    readonly ITestOutputHelper _output;

    public Sdl3OglTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Scene_MatchesGolden_ThroughSdlGlContext()
    {
        using var window = new Sdl3GlWindow(GoldenScene.Width, GoldenScene.Height);
        using var context = new SkiaGlContext();
        using var target = new SkiaRenderTarget2D(context, GoldenScene.Width, GoldenScene.Height);
        target.Begin();
        GoldenScene.Draw(target.Canvas);
        target.End();

        var pixels = GlReadback.ReadTexture(Sdl3GlWindow.GetProc, target.GlTexture, GoldenScene.Width, GoldenScene.Height);

        GoldenImage.AssertSceneOrientation(pixels);
        if (GoldenImage.PinnedRasterizerInUse && OperatingSystem.IsLinux())
            GoldenImage.AssertMatchesGolden(pixels, "brutal-ogl-scene.png");
        else
            _output.WriteLine("Golden comparison skipped: the golden was rendered by CI's Mesa llvmpipe on Linux. Orientation was still checked.");
    }

    [Fact]
    public void ParameterlessConstructor_Throws_WhenNoSdlGlContextIsCurrent()
    {
        using var window = new Sdl3GlWindow(64, 64);
        Assert.True(SDL.GLMakeCurrent(IntPtr.Zero, IntPtr.Zero), SDL.GetError());

        var error = Assert.Throws<InvalidOperationException>(() => new SkiaGlContext());
        Assert.Contains("No SDL OpenGL context is current", error.Message);
    }
}
