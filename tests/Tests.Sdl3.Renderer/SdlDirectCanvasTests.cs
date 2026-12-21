using SDL3;
using SkiaGameRendering;
using SkiaSharp;
using Tests.Shared;
using Xunit;

namespace Tests.Sdl3.Renderer;

/// <summary>
/// SkiaDirectCanvas drawing straight into the hidden window's back buffer between SDL's own draws, read back with
/// SDL_RenderReadPixels (test-only). Same drivers as <see cref="SdlRendererTests"/>.
/// </summary>
public sealed class SdlDirectCanvasTests
{
    const int Size = 128;

    static (byte R, byte G, byte B) PixelAt(byte[] rgba, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    /// <summary>
    /// An SDL fill before, a Skia rect, an SDL fill after: each probe is covered by a known set of layers, so a flip, a
    /// channel swap or Skia landing out of order fails a specific probe. Two passes, so the second reuses what the first
    /// cached.
    /// </summary>
    [Theory]
    [MemberData(nameof(SdlRendererTests.Drivers), MemberType = typeof(SdlRendererTests))]
    public void DirectCanvas_LandsBetweenSdlDraws_Upright(string driver)
    {
        using var harness = new SdlRendererHarness(driver, Size, Size);
        harness.TargetWindow();
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        using var direct = new SkiaDirectCanvas(context);
        var renderer = harness.Renderer;

        for (var i = 0; i < 2; i++)
        {
            SDL.SetRenderDrawColor(renderer, 20, 30, 200, 255);
            SDL.RenderClear(renderer);
            // Before: the top-left quadrant.
            SDL.SetRenderDrawColor(renderer, 30, 180, 40, 255);
            var before = new SDL.FRect { X = 0, Y = 0, W = Size / 2, H = Size / 2 };
            SDL.RenderFillRect(renderer, in before);

            // Skia: a strip along the top, across the middle half.
            direct.Begin();
            using (var paint = new SKPaint { Color = new SKColor(210, 50, 90) })
                direct.Canvas.DrawRect(Size / 4, 0, Size / 2, Size / 4, paint);
            direct.End();

            // After: the right half, from 1/8 down to 1/2.
            SDL.SetRenderDrawColor(renderer, 240, 220, 10, 255);
            var after = new SDL.FRect { X = Size / 2, Y = Size / 8, W = Size / 2, H = Size * 3 / 8 };
            SDL.RenderFillRect(renderer, in after);
        }

        var rgba = harness.Read();
        Assert.Equal(((byte)30, (byte)180, (byte)40), PixelAt(rgba, Size, 8, Size / 2 - 8));         // before only
        Assert.Equal(((byte)210, (byte)50, (byte)90), PixelAt(rgba, Size, Size * 3 / 8, 8));         // Skia over before
        Assert.Equal(((byte)210, (byte)50, (byte)90), PixelAt(rgba, Size, Size * 5 / 8, 4));         // Skia, above after
        Assert.Equal(((byte)240, (byte)220, (byte)10), PixelAt(rgba, Size, Size * 5 / 8, Size / 4 - 4)); // after over Skia
        Assert.Equal(((byte)20, (byte)30, (byte)200), PixelAt(rgba, Size, 8, Size - 8));             // background
    }

    /// <summary>The shared golden scene drawn direct matches the same scene drawn into a texture and composited.</summary>
    [Theory]
    [MemberData(nameof(SdlRendererTests.Drivers), MemberType = typeof(SdlRendererTests))]
    public void Scene_DrawnDirect_MatchesRenderTarget(string driver)
    {
        using var harness = new SdlRendererHarness(driver, GoldenScene.Width, GoldenScene.Height);
        harness.TargetWindow();
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        var renderer = harness.Renderer;

        using (var target = new SkiaRenderTarget2D(context, GoldenScene.Width, GoldenScene.Height))
        {
            target.Begin();
            GoldenScene.Draw(target.Canvas);
            target.End();
            SDL.SetRenderDrawColor(renderer, 0, 0, 0, 255);
            SDL.RenderClear(renderer);
            SDL.RenderTexture(renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);
        }
        var composited = harness.Read();

        using var direct = new SkiaDirectCanvas(context);
        SDL.RenderClear(renderer);
        direct.Begin();
        GoldenScene.Draw(direct.Canvas);
        direct.End();
        var drawnDirect = harness.Read();

        GoldenImage.AssertSceneOrientation(drawnDirect);
        var differing = 0;
        for (var i = 0; i < composited.Length; i += 4)
            if (Math.Abs(composited[i] - drawnDirect[i]) > 2 || Math.Abs(composited[i + 1] - drawnDirect[i + 1]) > 2
                || Math.Abs(composited[i + 2] - drawnDirect[i + 2]) > 2)
                differing++;
        Assert.True(differing < composited.Length / 4 / 200, $"{differing} pixels differ between direct and composited.");
    }

    [Theory]
    [MemberData(nameof(SdlRendererTests.Drivers), MemberType = typeof(SdlRendererTests))]
    public void Begin_WithTargetTextureSet_Throws(string driver)
    {
        using var harness = new SdlRendererHarness(driver, 16, 16); // binds its frame texture as the target
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        using var direct = new SkiaDirectCanvas(context);
        var e = Assert.Throws<InvalidOperationException>(direct.Begin);
        Assert.Contains("SDL_SetRenderTarget(renderer, NULL)", e.Message);
    }
}
