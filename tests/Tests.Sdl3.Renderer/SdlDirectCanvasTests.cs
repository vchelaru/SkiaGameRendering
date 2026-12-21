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

    /// <summary>
    /// Under a 320x180 letterboxed logical presentation, a viewport and a clip rect, Skia's DrawRect of a rect lands on
    /// exactly the pixels SDL_RenderFillRect of the same rect does, including where the viewport and the clip cut it.
    /// </summary>
    [Theory]
    [MemberData(nameof(SdlRendererTests.Drivers), MemberType = typeof(SdlRendererTests))]
    public void DirectCanvas_FollowsSdlLogicalPresentationViewportAndClip(string driver)
    {
        const int Width = 640, Height = 480; // letterboxed: 320x180 scales by 2 to 640x360, 60 px bars top and bottom
        using var harness = new SdlRendererHarness(driver, Width, Height);
        harness.TargetWindow();
        using var context = new SkiaSdlRendererContext(harness.Renderer);
        using var direct = new SkiaDirectCanvas(context);
        var renderer = harness.Renderer;
        // Crosses the viewport's left and bottom edges and the clip rect's right edge.
        var rects = new[] { new SDL.FRect { X = -10, Y = 20, W = 50, H = 30 }, new SDL.FRect { X = 60, Y = 70, W = 120, H = 60 } };

        byte[] Draw(bool skia)
        {
            SDL.SetRenderLogicalPresentation(renderer, 0, 0, SDL.RendererLogicalPresentation.Disabled);
            SDL.SetRenderViewport(renderer, IntPtr.Zero);
            SDL.SetRenderClipRect(renderer, IntPtr.Zero);
            SDL.SetRenderDrawColor(renderer, 20, 30, 200, 255);
            SDL.RenderClear(renderer);

            SDL.SetRenderLogicalPresentation(renderer, 320, 180, SDL.RendererLogicalPresentation.Letterbox);
            var viewport = new SDL.Rect { X = 30, Y = 15, W = 200, H = 100 };
            SDL.SetRenderViewport(renderer, in viewport);
            var clip = new SDL.Rect { X = 0, Y = 0, W = 150, H = 100 };
            SDL.SetRenderClipRect(renderer, in clip);
            if (skia)
            {
                direct.Begin();
                using var paint = new SKPaint { Color = new SKColor(210, 50, 90) };
                foreach (var r in rects)
                    direct.Canvas.DrawRect(r.X, r.Y, r.W, r.H, paint);
                direct.End();
            }
            else
            {
                SDL.SetRenderDrawColor(renderer, 210, 50, 90, 255);
                foreach (var r in rects)
                    SDL.RenderFillRect(renderer, in r);
            }

            SDL.SetRenderLogicalPresentation(renderer, 0, 0, SDL.RendererLogicalPresentation.Disabled);
            SDL.SetRenderViewport(renderer, IntPtr.Zero);
            SDL.SetRenderClipRect(renderer, IntPtr.Zero);
            return harness.Read();
        }

        var bySdl = Draw(skia: false);
        var bySkia = Draw(skia: true);
        Assert.Equal(Width * Height * 4, bySdl.Length);
        // The SDL frame drew something inside the viewport and left the letterbox bar alone.
        Assert.Equal(((byte)210, (byte)50, (byte)90), PixelAt(bySdl, Width, 2 * (30 + 100), 60 + 2 * (15 + 80)));
        Assert.Equal(((byte)20, (byte)30, (byte)200), PixelAt(bySdl, Width, 100, 30));
        var differing = 0;
        for (var i = 0; i < bySdl.Length; i += 4)
            if (bySdl[i] != bySkia[i] || bySdl[i + 1] != bySkia[i + 1] || bySdl[i + 2] != bySkia[i + 2])
                differing++;
        Assert.True(differing == 0, $"{differing} pixels differ between SDL's and Skia's rects.");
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
