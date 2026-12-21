using SDL3;
using Tests.Shared;

namespace Tests.Sdl3.Renderer;

/// <summary>
/// A hidden SDL window and an SDL_Renderer on the named backend, with an SDL target texture bound as the renderer's
/// target so readbacks never depend on a hidden window's back buffer. direct3d11 runs on WARP, so its pixels are the same
/// on every machine; opengl runs on the vendored Mesa when present (CI), else the machine's driver.
/// </summary>
sealed class SdlRendererHarness : IDisposable
{
    readonly IntPtr _window;
    readonly IntPtr _frame;

    public SdlRendererHarness(string driver, int width, int height)
    {
        VendoredOpenGl.PreloadIfPresent();
        SDL.SetHint(SDL.Hints.RenderDirect3D11Warp, "1");
        if (!SDL.Init(SDL.InitFlags.Video))
            throw new InvalidOperationException($"SDL_Init failed: {SDL.GetError()}");
        _window = SDL.CreateWindow("Tests.Sdl3.Renderer", width, height, SDL.WindowFlags.Hidden);
        if (_window == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL.GetError()}");
        Renderer = SDL.CreateRenderer(_window, driver);
        if (Renderer == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_CreateRenderer({driver}) failed: {SDL.GetError()}");
        _frame = SDL.CreateTexture(Renderer, SDL.PixelFormat.ABGR8888, SDL.TextureAccess.Target, width, height);
        if (_frame == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_CreateTexture failed: {SDL.GetError()}");
        SDL.SetRenderTarget(Renderer, _frame);
    }

    public IntPtr Renderer { get; }

    /// <summary>Points the renderer at the hidden window's back buffer instead of the frame texture.</summary>
    public void TargetWindow() => SDL.SetRenderTarget(Renderer, IntPtr.Zero);

    /// <summary>RGBA bytes of the renderer's current target (the frame texture unless <see cref="TargetWindow"/>), row 0 at the top.</summary>
    public byte[] Read() => SdlRendererReadback.Read(Renderer);

    public void Dispose()
    {
        SDL.SetRenderTarget(Renderer, IntPtr.Zero);
        SDL.DestroyTexture(_frame);
        SDL.DestroyRenderer(Renderer);
        SDL.DestroyWindow(_window);
        SDL.Quit();
    }
}
