using SkiaGameRendering.Core.ANGLE;
using SkiaGameRendering.Sdl3;
using SkiaSharp;

namespace SkiaGameRendering
{
    /// <summary>
    /// SDL's <c>direct3d11</c> renderer: Skia draws through ANGLE on SDL's own <c>ID3D11Device</c>, straight into each
    /// texture's <c>ID3D11Texture2D</c>. ANGLE's D3D11 state swap hands SDL back exactly the state it had.
    /// </summary>
    internal sealed class SdlD3D11Backend : ISdlSkiaBackend
    {
        const string DeviceProperty = "SDL.renderer.d3d11.device"; // SDL_PROP_RENDERER_D3D11_DEVICE_POINTER
        const string TextureProperty = "SDL.texture.d3d11.texture"; // SDL_PROP_TEXTURE_D3D11_TEXTURE_POINTER
        const string SwapChainProperty = "SDL.renderer.d3d11.swap_chain"; // SDL_PROP_RENDERER_D3D11_SWAPCHAIN_POINTER

        readonly AngleSkiaSurfaceFactory _factory = new();
        readonly IntPtr _renderer;

        public SdlD3D11Backend(IntPtr renderer)
        {
            _renderer = renderer;
            var device = Sdl3Properties.GetPointer(Sdl3RendererNative.GetRendererProperties(renderer), DeviceProperty);
            if (device == IntPtr.Zero)
                throw new InvalidOperationException($"SDL's direct3d11 renderer has no {DeviceProperty} property.");

            // GetImmediateContext AddRefs; InitializeFromNative takes its own reference.
            var context = D3D11Com.GetImmediateContext(device);
            try
            {
                _factory.InitializeFromNative(device, context);
            }
            finally
            {
                D3D11Com.Release(context);
            }
        }

        public ISdlSkiaTarget CreateTarget(IntPtr sdlTexture, int width, int height)
        {
            var texture = Sdl3Properties.GetPointer(Sdl3RendererNative.GetTextureProperties(sdlTexture), TextureProperty);
            if (texture == IntPtr.Zero)
                throw new InvalidOperationException($"The SDL texture has no {TextureProperty} property.");
            var format = D3D11Com.GetTexture2DDesc(texture).Format;
            // SDL picks the sRGB format when the renderer's output color space is SDL_COLORSPACE_SRGB_LINEAR, where ANGLE
            // would encode Skia's writes; no other backend does that.
            if (format != DxgiFormat.R8G8B8A8Unorm)
                throw new NotSupportedException(
                    $"SkiaRenderTarget2D needs an R8G8B8A8_UNORM texture; SDL created DXGI format {(uint)format}. " +
                    "A renderer created with SDL_COLORSPACE_SRGB_LINEAR output is not supported.");
            return new Target(_factory, texture, width, height);
        }

        public ISdlSkiaDirect CreateDirect() => new Direct(this);

        public void Dispose() => _factory.Dispose();

        /// <summary>
        /// Draws into the swap chain's back buffer, read from SDL each pass: SDL binds its render target only while it
        /// draws, and recreates the swap chain when it resets the device.
        /// </summary>
        sealed class Direct : ISdlSkiaDirect
        {
            readonly SdlD3D11Backend _backend;
            AngleDirectPass? _pass;

            public Direct(SdlD3D11Backend backend) => _backend = backend;

            public SKCanvas Begin()
            {
                var swapChain = Sdl3Properties.GetPointer(
                    Sdl3RendererNative.GetRendererProperties(_backend._renderer), SwapChainProperty);
                if (swapChain == IntPtr.Zero)
                    throw new InvalidOperationException($"SDL's direct3d11 renderer has no {SwapChainProperty} property.");
                var canvas = _backend._factory.BeginDirectDraw(D3D11Com.GetSwapChainBuffer(swapChain), out var pass);
                _pass = pass;
                return canvas;
            }

            public void End()
            {
                var pass = _pass!;
                _pass = null;
                _backend._factory.EndDirectDraw(pass);
            }

            public void Dispose() { }
        }

        sealed class Target : ISdlSkiaTarget
        {
            readonly AngleSkiaSurfaceFactory _factory;
            readonly AngleTextureState _state;
            readonly GRBackendRenderTarget _renderTarget;
            SKSurface? _surface;

            public Target(AngleSkiaSurfaceFactory factory, IntPtr texture, int width, int height)
            {
                _factory = factory;
                factory.BeginDraw();
                try
                {
                    _state = factory.CreateTextureState(texture);
                    (_surface, _renderTarget) = factory.CreateSurface(_state, width, height, SKColorType.Rgba8888);
                }
                finally
                {
                    factory.EndDraw();
                }
            }

            public SKSurface Surface => _surface ?? throw new ObjectDisposedException(nameof(SkiaRenderTarget2D));

            public void Begin()
            {
                _factory.BeginDraw();
                try
                {
                    _factory.BindForDrawing(_state);
                }
                catch
                {
                    _factory.EndDraw();
                    throw;
                }
            }

            public void End()
            {
                try
                {
                    Surface.Flush();
                    _factory.UnbindAfterDrawing();
                }
                finally
                {
                    _factory.EndDraw();
                }
            }

            public void Dispose()
            {
                if (_surface == null)
                    return;
                _factory.DisposeSurface(_state, _surface, _renderTarget);
                _surface = null;
            }
        }
    }
}
