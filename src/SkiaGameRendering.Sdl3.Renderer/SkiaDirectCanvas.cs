using SkiaGameRendering.Sdl3;
using SkiaSharp;

namespace SkiaGameRendering
{
    /// <summary>
    /// Draws with SkiaSharp straight into the renderer's window, with no intermediate texture and no
    /// <c>SDL_RenderTexture</c> composite. Same Begin/Canvas/End shape as <see cref="SkiaRenderTarget2D"/>, minus the
    /// size and the texture:
    /// <code>
    /// var skia = new SkiaDirectCanvas(context);
    /// // each frame:
    /// SDL.RenderClear(renderer);          // background
    /// skia.Begin();
    /// skia.Canvas.DrawCircle(100, 100, 50, paint);
    /// skia.End();
    /// SDL.RenderFillRect(renderer, rect); // on top
    /// SDL.RenderPresent(renderer);
    /// </code>
    /// <see cref="Begin"/> runs SDL's queued render commands first (<c>SDL_FlushRenderer</c>), so Skia's draws land on
    /// top of everything SDL drew before it and under everything after. It does not clear. Canvas coordinates are
    /// window pixels from the top left (<c>SDL_GetRenderOutputSize</c>); SDL's viewport, clip, scale and logical
    /// presentation are ignored. The renderer must be drawing to the window: with a target texture set
    /// (<c>SDL_SetRenderTarget</c>), <see cref="Begin"/> throws.
    /// </summary>
    public sealed class SkiaDirectCanvas : IDisposable
    {
        readonly SkiaSdlRendererContext _context;
        ISdlSkiaDirect? _direct;
        SKCanvas? _canvas;

        public SkiaDirectCanvas(SkiaSdlRendererContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            _context = context;
            _direct = context.Backend.CreateDirect();
        }

        /// <summary>The canvas to draw on. Only valid between <see cref="Begin"/> and <see cref="End"/>.</summary>
        public SKCanvas Canvas => _canvas ?? throw new InvalidOperationException("Begin must be called before accessing Canvas.");

        /// <summary>Starts a Skia pass into the window's back buffer. Does not clear.</summary>
        public void Begin()
        {
            ObjectDisposedException.ThrowIf(_direct == null, this);
            if (_canvas != null)
                throw new InvalidOperationException("Begin cannot be called again until End has been called.");
            if (Sdl3RendererNative.GetRenderTarget(_context.Renderer) != IntPtr.Zero)
                throw new InvalidOperationException(
                    "SkiaDirectCanvas draws into the window, but the renderer has a target texture set. Call " +
                    "SDL_SetRenderTarget(renderer, NULL) first, or draw into the texture with SkiaRenderTarget2D.");

            if (!Sdl3RendererNative.FlushRenderer(_context.Renderer))
                throw new InvalidOperationException($"SDL_FlushRenderer failed: {Sdl3Native.GetError()}");
            _canvas = _direct.Begin();
        }

        /// <summary>Submits Skia's draws and gives SDL its GPU state back.</summary>
        public void End()
        {
            if (_canvas == null)
                throw new InvalidOperationException("Begin must be called before calling End.");
            _canvas = null;
            _direct!.End();
        }

        /// <summary>Call it after <see cref="End"/> and before disposing the context or the renderer.</summary>
        public void Dispose()
        {
            if (_canvas != null)
                throw new InvalidOperationException("Dispose cannot be called between Begin and End; call End first.");
            _direct?.Dispose();
            _direct = null;
        }
    }
}
