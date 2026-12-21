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
    /// top of everything SDL drew before it and under everything after. It does not clear. Canvas coordinates are SDL's
    /// render coordinates at <see cref="Begin"/>: SDL's logical presentation, scale and viewport set the canvas matrix,
    /// and its viewport and clip rect clip it, so a point lands on the same pixel whether SDL or Skia draws it. The
    /// renderer must be drawing to the window: with a target texture set (<c>SDL_SetRenderTarget</c>),
    /// <see cref="Begin"/> throws.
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
            var canvas = _direct.Begin();
            _canvas = canvas;
            try
            {
                ApplySdlCoordinates(canvas);
            }
            catch
            {
                End();
                throw;
            }
        }

        /// <summary>
        /// Maps SDL's render coordinates to back buffer pixels the way SDL_render.c does (UpdateLogicalPresentation,
        /// UpdatePixelViewport, UpdatePixelClipRect): pixel = viewport origin + point * current scale, where the current
        /// scale is the render scale times the logical presentation's scale. The backend's Begin saved the canvas, and
        /// its End restores it.
        /// </summary>
        void ApplySdlCoordinates(SKCanvas canvas)
        {
            var renderer = _context.Renderer;
            Sdl3RendererNative.GetRenderLogicalPresentation(renderer, out var logicalW, out var logicalH, out var mode);
            Sdl3RendererNative.GetRenderLogicalPresentationRect(renderer, out var dst);
            Sdl3RendererNative.GetRenderScale(renderer, out var scaleX, out var scaleY);
            Sdl3RendererNative.GetRenderViewport(renderer, out var viewport);

            float logicalScaleX = 1, logicalScaleY = 1, offsetX = 0, offsetY = 0;
            if (mode != Sdl3RendererNative.LogicalPresentationDisabled)
            {
                logicalScaleX = logicalW > 0 ? dst.W / logicalW : 0;
                logicalScaleY = logicalH > 0 ? dst.H / logicalH : 0;
                offsetX = dst.X;
                offsetY = dst.Y;
            }
            var currentX = scaleX * logicalScaleX;
            var currentY = scaleY * logicalScaleY;

            var pixelX = (int)MathF.Floor(viewport.X * currentX + offsetX);
            var pixelY = (int)MathF.Floor(viewport.Y * currentY + offsetY);
            int pixelW, pixelH;
            if (Sdl3RendererNative.RenderViewportSet(renderer))
            {
                pixelW = (int)MathF.Ceiling(viewport.W * currentX);
                pixelH = (int)MathF.Ceiling(viewport.H * currentY);
            }
            else if (mode != Sdl3RendererNative.LogicalPresentationDisabled)
            {
                pixelW = (int)dst.W;
                pixelH = (int)dst.H;
            }
            else if (!Sdl3RendererNative.GetRenderOutputSize(renderer, out pixelW, out pixelH))
                throw new InvalidOperationException($"SDL_GetRenderOutputSize failed: {Sdl3Native.GetError()}");
            canvas.ClipRect(new SKRect(pixelX, pixelY, pixelX + pixelW, pixelY + pixelH));

            if (Sdl3RendererNative.RenderClipEnabled(renderer))
            {
                Sdl3RendererNative.GetRenderClipRect(renderer, out var clip);
                var clipX = pixelX + (int)MathF.Floor(clip.X * currentX);
                var clipY = pixelY + (int)MathF.Floor(clip.Y * currentY);
                canvas.ClipRect(new SKRect(clipX, clipY,
                    clipX + (int)MathF.Ceiling(clip.W * currentX), clipY + (int)MathF.Ceiling(clip.H * currentY)));
            }

            canvas.Translate(pixelX, pixelY);
            canvas.Scale(currentX, currentY);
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
