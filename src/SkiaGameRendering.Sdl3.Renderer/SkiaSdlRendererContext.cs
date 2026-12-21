using SkiaGameRendering.Sdl3;

namespace SkiaGameRendering
{
    /// <summary>
    /// Skia's connection to an SDL3 <c>SDL_Renderer</c>. Create one after <c>SDL_CreateRenderer</c>, on the thread that
    /// renders:
    /// <code>
    /// var renderer = SDL.CreateRenderer(window, null);
    /// var context = new SkiaSdlRendererContext(renderer);
    /// </code>
    /// SDL picks the renderer's graphics API at runtime. Supported: <c>direct3d11</c> (SDL's default on Windows) and
    /// <c>opengl</c> (its default on Linux). Any other throws <see cref="NotSupportedException"/>; ask SDL for a supported
    /// one with <c>SDL_CreateRenderer(window, "opengl")</c> or the <c>SDL_RENDER_DRIVER</c> hint. Works with any C# SDL3
    /// binding, since it calls the SDL3 library the app already loaded. Dispose every
    /// <see cref="SkiaRenderTarget2D"/> first, then this, then the renderer.
    /// </summary>
    public sealed class SkiaSdlRendererContext : IDisposable
    {
        ISdlSkiaBackend? _backend;

        /// <param name="renderer">The <c>SDL_Renderer*</c>.</param>
        public SkiaSdlRendererContext(IntPtr renderer)
        {
            if (renderer == IntPtr.Zero)
                throw new ArgumentNullException(nameof(renderer));
            Renderer = renderer;
            RendererName = Sdl3RendererNative.GetRendererName(renderer)
                ?? throw new InvalidOperationException($"SDL_GetRendererName failed: {Sdl3Native.GetError()}");
            _backend = RendererName switch
            {
                "direct3d11" => new SdlD3D11Backend(renderer),
                "opengl" => new SdlGlBackend(renderer),
                _ => throw new NotSupportedException(
                    $"SDL renderer '{RendererName}' is not supported. Supported: direct3d11, opengl. Create the renderer " +
                    "with SDL_CreateRenderer(window, \"direct3d11\") or \"opengl\", or set the SDL_RENDER_DRIVER hint."),
            };
        }

        /// <summary>The <c>SDL_Renderer*</c> this context draws for.</summary>
        public IntPtr Renderer { get; }

        /// <summary>SDL's name for the renderer's backend (<c>SDL_GetRendererName</c>), e.g. <c>direct3d11</c>.</summary>
        public string RendererName { get; }

        internal ISdlSkiaBackend Backend => _backend ?? throw new ObjectDisposedException(nameof(SkiaSdlRendererContext));

        public void Dispose()
        {
            _backend?.Dispose();
            _backend = null;
        }
    }
}
