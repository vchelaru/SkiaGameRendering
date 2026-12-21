using SDL3;
using SkiaGameRendering;
using SkiaSharp;
using Tests.Shared;
using Xunit;
using Xunit.Abstractions;

namespace Tests.Sdl3.Renderer;

/// <summary>
/// Skia drawing into an SDL_Texture of an SDL_Renderer, composited by SDL with SDL_RenderTexture and read back with
/// SDL_RenderReadPixels (test-only). Runs once per renderer backend the platform has: direct3d11 on Windows (WARP),
/// opengl everywhere (Mesa llvmpipe in CI).
/// </summary>
public sealed class SdlRendererTests
{
    const int Size = 64;
    readonly ITestOutputHelper _output;

    public SdlRendererTests(ITestOutputHelper output) => _output = output;

    public static TheoryData<string> Drivers()
    {
        var drivers = new TheoryData<string> { "opengl" };
        if (OperatingSystem.IsWindows())
            drivers.Add("direct3d11");
        return drivers;
    }

    static (byte R, byte G, byte B, byte A) PixelAt(byte[] rgba, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    static void AssertNear((byte R, byte G, byte B, byte A) actual, (int R, int G, int B) expected, int tolerance, string what)
    {
        Assert.True(Math.Abs(actual.R - expected.R) <= tolerance && Math.Abs(actual.G - expected.G) <= tolerance
            && Math.Abs(actual.B - expected.B) <= tolerance,
            $"{what}: got {actual.R},{actual.G},{actual.B}, expected {expected.R},{expected.G},{expected.B} (±{tolerance}).");
    }

    /// <summary>
    /// Canvas row 0 lands at the top of what SDL draws, and SDL blends the texture as premultiplied alpha. The second
    /// pass checks Skia still draws after SDL's own GPU work.
    /// </summary>
    [Theory]
    [MemberData(nameof(Drivers))]
    public void Texture_CompositesUpright_WithPremultipliedAlpha(string driver)
    {
        using var harness = new SdlRendererHarness(driver, 128, 128);
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        Assert.Equal(driver, context.RendererName);
        using var target = new SkiaRenderTarget2D(context, Size, Size);

        target.Begin();
        target.Canvas.Clear(SKColors.Green);
        target.End();
        SDL.SetRenderDrawColor(harness.Renderer, 0, 0, 255, 255);
        SDL.RenderClear(harness.Renderer);
        SDL.RenderTexture(harness.Renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);

        target.Begin();
        using (var red = new SKPaint { Color = new SKColor(255, 0, 0) })
            target.Canvas.DrawRect(0, 0, Size / 2, Size / 2, red);
        using (var halfRed = new SKPaint { Color = new SKColor(255, 0, 0, 128) })
            target.Canvas.DrawRect(Size / 2, 0, Size / 2, Size / 2, halfRed);
        target.End();
        SDL.RenderClear(harness.Renderer);
        var dest = new SDL.FRect { X = 0, Y = 0, W = Size, H = Size };
        SDL.RenderTexture(harness.Renderer, target.Texture, IntPtr.Zero, in dest);

        var rgba = harness.Read();
        AssertNear(PixelAt(rgba, 128, Size / 4, Size / 4), (255, 0, 0), 0, "opaque red, top-left");
        AssertNear(PixelAt(rgba, 128, Size * 3 / 4, Size / 4), (128, 0, 127), 2, "half-transparent red over blue");
        AssertNear(PixelAt(rgba, 128, Size / 4, Size * 3 / 4), (0, 0, 255), 0, "transparent, bottom-left");
    }

    /// <summary>
    /// SDL's own drawing after a Skia pass lands where and how SDL means it to: a textured draw and a fill, into the
    /// target SDL had bound before the pass. Covers the GL state Skia leaves that SDL never sets itself.
    /// </summary>
    [Theory]
    [MemberData(nameof(Drivers))]
    public void SdlDrawing_AfterSkiaPass_IsUnaffected(string driver)
    {
        using var harness = new SdlRendererHarness(driver, 128, 128);
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        using var target = new SkiaRenderTarget2D(context, Size, Size);

        // An app texture SDL draws itself, uploaded before any Skia pass.
        var appTexture = SDL.CreateTexture(harness.Renderer, SDL.PixelFormat.ABGR8888, SDL.TextureAccess.Static, 8, 8);
        try
        {
            var yellow = new byte[8 * 8 * 4];
            for (var i = 0; i < yellow.Length; i += 4)
                (yellow[i], yellow[i + 1], yellow[i + 2], yellow[i + 3]) = (255, 255, 0, 255);
            unsafe
            {
                fixed (byte* pixels = yellow)
                    Assert.True(SDL.UpdateTexture(appTexture, IntPtr.Zero, (IntPtr)pixels, 8 * 4), SDL.GetError());
            }

            target.Begin();
            using (var paint = new SKPaint { Color = SKColors.Red })
                target.Canvas.DrawCircle(Size / 2f, Size / 2f, Size / 3f, paint);
            target.End();

            SDL.SetRenderDrawColor(harness.Renderer, 0, 0, 255, 255);
            SDL.RenderClear(harness.Renderer);
            var textureRect = new SDL.FRect { X = 70, Y = 70, W = 20, H = 20 };
            SDL.RenderTexture(harness.Renderer, appTexture, IntPtr.Zero, in textureRect);
            SDL.SetRenderDrawColor(harness.Renderer, 255, 255, 255, 255);
            var fill = new SDL.FRect { X = 100, Y = 10, W = 10, H = 10 };
            SDL.RenderFillRect(harness.Renderer, in fill);

            var rgba = harness.Read();
            AssertNear(PixelAt(rgba, 128, 80, 80), (255, 255, 0), 0, "SDL's own texture after a Skia pass");
            AssertNear(PixelAt(rgba, 128, 105, 15), (255, 255, 255), 0, "SDL fill after a Skia pass");
            AssertNear(PixelAt(rgba, 128, 5, 120), (0, 0, 255), 0, "SDL clear after a Skia pass");
        }
        finally
        {
            SDL.DestroyTexture(appTexture);
        }
    }

    /// <summary>
    /// The shared golden scene, composited by SDL. direct3d11 runs on WARP everywhere, so it always compares; opengl
    /// compares against the same golden only on CI's pinned Mesa and checks orientation elsewhere.
    /// </summary>
    [Theory]
    [MemberData(nameof(Drivers))]
    public void Scene_MatchesGolden(string driver)
    {
        using var harness = new SdlRendererHarness(driver, GoldenScene.Width, GoldenScene.Height);
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        using var target = new SkiaRenderTarget2D(context, GoldenScene.Width, GoldenScene.Height);
        target.Begin();
        GoldenScene.Draw(target.Canvas);
        target.End();
        SDL.SetRenderDrawColor(harness.Renderer, 0, 0, 0, 255);
        SDL.RenderClear(harness.Renderer);
        SDL.RenderTexture(harness.Renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);
        var rgba = harness.Read();

        if (driver == "direct3d11" || GoldenImage.PinnedRasterizerInUse)
            GoldenImage.AssertMatchesGolden(rgba, "sdl3-renderer-scene.png");
        else
        {
            GoldenImage.AssertSceneOrientation(rgba);
            _output.WriteLine("Golden comparison skipped: opengl ran on this machine's GL driver, not CI's pinned Mesa.");
        }
    }

    [Fact]
    public void UnsupportedRenderer_Throws_NamingTheSupportedOnes()
    {
        using var harness = new SdlRendererHarness("software", 16, 16);
        var e = Assert.Throws<NotSupportedException>(() => new SkiaSdlRendererContext(harness.Renderer));
        Assert.Contains("direct3d11, opengl", e.Message);
    }
}
