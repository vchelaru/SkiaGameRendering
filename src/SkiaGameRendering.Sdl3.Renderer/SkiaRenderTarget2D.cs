using SkiaGameRendering.Sdl3;
using SkiaSharp;

namespace SkiaGameRendering
{
    /// <summary>
    /// An <c>SDL_Texture</c> that SkiaSharp renders into on the GPU, with no CPU readback. Same shape as
    /// <c>SpriteBatch</c> and the other engines' <c>SkiaRenderTarget2D</c>:
    /// <code>
    /// target.Begin();
    /// target.Canvas.DrawCircle(100, 100, 100, paint);
    /// target.End();
    /// SDL.RenderTexture(renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);
    /// </code>
    /// <para>
    /// <see cref="Texture"/> is a render-target texture of the renderer in <c>SDL_PIXELFORMAT_ABGR8888</c>, holding
    /// premultiplied alpha, with its blend mode set to <c>SDL_BLENDMODE_BLEND_PREMULTIPLIED</c>. Canvas row 0 is the top
    /// of the texture. <see cref="Begin"/> runs SDL's queued render commands first (<c>SDL_FlushRenderer</c>), so
    /// Skia's draws land after everything the app drew before it, and SDL's later draws see the texture finished.
    /// </para>
    /// </summary>
    public sealed class SkiaRenderTarget2D : IDisposable
    {
        readonly SkiaSdlRendererContext _context;
        ISdlSkiaTarget? _target;
        IntPtr _texture;
        bool _hasBegun;

        public SkiaRenderTarget2D(SkiaSdlRendererContext context, int width, int height)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
            _context = context;
            Width = width;
            Height = height;

            _texture = Sdl3RendererNative.CreateTexture(context.Renderer, Sdl3RendererNative.PixelFormatAbgr8888,
                Sdl3RendererNative.TextureAccessTarget, width, height);
            if (_texture == IntPtr.Zero)
                throw new InvalidOperationException($"SDL_CreateTexture failed: {Sdl3Native.GetError()}");
            try
            {
                if (!Sdl3RendererNative.SetTextureBlendMode(_texture, Sdl3RendererNative.BlendModeBlendPremultiplied))
                    throw new InvalidOperationException($"SDL_SetTextureBlendMode failed: {Sdl3Native.GetError()}");
                _target = context.Backend.CreateTarget(_texture, width, height);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>The <c>SDL_Texture*</c>, valid until <see cref="Dispose"/>. Draw it with <c>SDL_RenderTexture</c>.</summary>
        public IntPtr Texture => _texture != IntPtr.Zero ? _texture : throw new ObjectDisposedException(nameof(SkiaRenderTarget2D));

        /// <summary>The canvas to draw on. Only valid between <see cref="Begin"/> and <see cref="End"/>.</summary>
        public SKCanvas Canvas => _hasBegun
            ? _target!.Surface.Canvas
            : throw new InvalidOperationException("Begin must be called before accessing Canvas.");

        /// <summary>Starts a Skia pass into the texture. <paramref name="clear"/> clears it to transparent.</summary>
        public void Begin(bool clear = true)
        {
            ObjectDisposedException.ThrowIf(_target == null, this);
            if (_hasBegun)
                throw new InvalidOperationException("Begin cannot be called again until End has been called.");

            if (!Sdl3RendererNative.FlushRenderer(_context.Renderer))
                throw new InvalidOperationException($"SDL_FlushRenderer failed: {Sdl3Native.GetError()}");
            _target.Begin();
            _hasBegun = true;
            if (clear)
                _target.Surface.Canvas.Clear();
        }

        /// <summary>Submits Skia's draws and gives SDL its GPU state back. The texture is ready to draw.</summary>
        public void End()
        {
            if (!_hasBegun)
                throw new InvalidOperationException("Begin must be called before calling End.");
            _hasBegun = false;
            _target!.End();
        }

        /// <summary>Call it after <see cref="End"/> and before disposing the context or the renderer.</summary>
        public void Dispose()
        {
            if (_hasBegun)
                throw new InvalidOperationException("Dispose cannot be called between Begin and End; call End first.");
            _target?.Dispose();
            _target = null;
            if (_texture != IntPtr.Zero)
            {
                Sdl3RendererNative.DestroyTexture(_texture);
                _texture = IntPtr.Zero;
            }
        }
    }
}
