// SDL3 (the SDL3-CS binding) + SkiaGameRendering.Sdl3.Renderer: Skia draws into an SDL_Texture, which SDL_Renderer then
// draws with SDL_RenderTexture. --driver <name> picks SDL's renderer backend (direct3d11, opengl); SDL's default otherwise.
// With no flags it opens a window that redraws the shared Scene every frame.
// --screenshot <path> composites the Scene into an 800x800 SDL target texture and saves it to a PNG.
// --smoke-test checks composited pixels read back with SDL_RenderReadPixels (exit 0 = pass). The readback is test-only
// verification; the library has no CPU readback path.
using System.Runtime.InteropServices;
using SampleShared;
using SDL3;
using SkiaGameRendering;
using SkiaSharp;

var driverAt = Array.IndexOf(args, "--driver");
var driver = driverAt >= 0 && driverAt + 1 < args.Length ? args[driverAt + 1] : null;
var shotAt = Array.IndexOf(args, "--screenshot");
var shotPath = shotAt >= 0 && shotAt + 1 < args.Length ? args[shotAt + 1] : null;
var smokeTest = args.Contains("--smoke-test");
var interactive = !smokeTest && shotPath == null;

using var window = new Sdl3SampleWindow("Sample.Sdl3.Renderer", 0, interactive);
var renderer = SDL.CreateRenderer(window.Handle, driver);
if (renderer == IntPtr.Zero)
{
    Console.WriteLine($"SDL_CreateRenderer failed: {SDL.GetError()}");
    return 1;
}

try
{
    using var context = new SkiaSdlRendererContext(renderer);
    Console.WriteLine($"SDL renderer: {context.RendererName}");
    return interactive ? RunInteractive(context) : RunHeadless(context);
}
finally
{
    SDL.DestroyRenderer(renderer);
}

int RunInteractive(SkiaSdlRendererContext context)
{
    using var scene = new SkiaRenderTarget2D(context, Scene.Width, Scene.Height);
    SDL.SetRenderVSync(renderer, 1);
    while (!window.ShouldClose())
    {
        window.PollEvents();
        scene.Begin();
        scene.Canvas.Clear(Scene.Background);
        Scene.Draw(scene.Canvas);
        scene.End();
        SDL.SetRenderDrawColor(renderer, Scene.Background.Red, Scene.Background.Green, Scene.Background.Blue, 255);
        SDL.RenderClear(renderer);
        SDL.RenderTexture(renderer, scene.Texture, IntPtr.Zero, IntPtr.Zero);
        SDL.RenderPresent(renderer);
    }
    return 0;
}

int RunHeadless(SkiaSdlRendererContext context)
{
    // Everything is composited into an SDL target texture, not the hidden window, so the readback never depends on a
    // hidden window's back buffer. It also makes Skia's passes run while SDL has its own target bound.
    var frame = SDL.CreateTexture(renderer, SDL.PixelFormat.ABGR8888, SDL.TextureAccess.Target, Scene.Width, Scene.Height);
    if (frame == IntPtr.Zero)
    {
        Console.WriteLine($"SDL_CreateTexture failed: {SDL.GetError()}");
        return 1;
    }
    try
    {
        SDL.SetRenderTarget(renderer, frame);
        if (shotPath != null)
        {
            var rgba = CompositeScene(context);
            using var bitmap = new SKBitmap(new SKImageInfo(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
            using var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(shotPath, png.ToArray());
            Console.WriteLine($"Wrote {shotPath}");
            return 0;
        }
        return SmokeTest(context);
    }
    finally
    {
        SDL.SetRenderTarget(renderer, IntPtr.Zero);
        SDL.DestroyTexture(frame);
    }
}

byte[] CompositeScene(SkiaSdlRendererContext context)
{
    using var scene = new SkiaRenderTarget2D(context, Scene.Width, Scene.Height);
    scene.Begin();
    scene.Canvas.Clear(Scene.Background);
    Scene.Draw(scene.Canvas);
    scene.End();
    SDL.SetRenderDrawColor(renderer, Scene.Background.Red, Scene.Background.Green, Scene.Background.Blue, 255);
    SDL.RenderClear(renderer);
    SDL.RenderTexture(renderer, scene.Texture, IntPtr.Zero, IntPtr.Zero);
    return SdlRendererReadback.Read(renderer);
}

int SmokeTest(SkiaSdlRendererContext context)
{
    const int Size = 64;
    var failures = 0;
    void Check(string what, byte[] rgba, int x, int y, (int R, int G, int B) expected, int tolerance = 2)
    {
        var i = (y * Scene.Width + x) * 4;
        var pass = Math.Abs(rgba[i] - expected.R) <= tolerance && Math.Abs(rgba[i + 1] - expected.G) <= tolerance
            && Math.Abs(rgba[i + 2] - expected.B) <= tolerance;
        Console.WriteLine($"{what} ({x},{y}) = {rgba[i]},{rgba[i + 1]},{rgba[i + 2]} (expected {expected.R},{expected.G},{expected.B}) {(pass ? "PASS" : "FAIL")}");
        if (!pass)
            failures++;
    }

    using (var target = new SkiaRenderTarget2D(context, Size, Size))
    {
        // Two passes, so the second checks that SDL's GL or D3D11 work between them does not break Skia.
        target.Begin();
        target.Canvas.Clear(SKColors.Green);
        target.End();
        SDL.SetRenderDrawColor(renderer, 0, 0, 255, 255);
        SDL.RenderClear(renderer);
        SDL.RenderTexture(renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);

        // Top-left quadrant opaque red, top-right half-transparent red, bottom half transparent: checks orientation and
        // that SDL blends the texture as premultiplied alpha.
        target.Begin();
        using (var red = new SKPaint { Color = new SKColor(255, 0, 0) })
            target.Canvas.DrawRect(0, 0, Size / 2, Size / 2, red);
        using (var halfRed = new SKPaint { Color = new SKColor(255, 0, 0, 128) })
            target.Canvas.DrawRect(Size / 2, 0, Size / 2, Size / 2, halfRed);
        target.End();
        SDL.RenderClear(renderer);
        var dest = new SDL.FRect { X = 0, Y = 0, W = Size, H = Size };
        SDL.RenderTexture(renderer, target.Texture, IntPtr.Zero, in dest);
        // SDL's own drawing after a Skia pass must still land where and how SDL means it to.
        SDL.SetRenderDrawColor(renderer, 255, 255, 255, 255);
        var rect = new SDL.FRect { X = 100, Y = 0, W = 10, H = 10 };
        SDL.RenderFillRect(renderer, in rect);
        var rgba = SdlRendererReadback.Read(renderer);
        Check("opaque red, top-left", rgba, Size / 4, Size / 4, (255, 0, 0));
        Check("half red over blue, top-right", rgba, Size * 3 / 4, Size / 4, (128, 0, 127));
        Check("transparent, bottom", rgba, Size / 4, Size * 3 / 4, (0, 0, 255));
        Check("SDL fill after Skia", rgba, 105, 5, (255, 255, 255), 0);
    }

    var scene = CompositeScene(context);
    Check("antialiased clip, inside", scene, Scene.ClipCenter, Scene.ClipCenter, (Scene.ClipColor.Red, Scene.ClipColor.Green, Scene.ClipColor.Blue), 60);
    Check("antialiased clip, outside", scene, Scene.ClippedOutX, Scene.ClippedOutY, (Scene.Background.Red, Scene.Background.Green, Scene.Background.Blue), 0);

    Console.WriteLine(failures == 0 ? "PASS" : $"FAIL ({failures})");
    return failures == 0 ? 0 : 1;
}
