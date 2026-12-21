using System.Runtime.InteropServices;
using SkiaGameRendering.Core.OGL;
using SkiaGameRendering.Sdl3;
using SkiaSharp;

namespace SkiaGameRendering
{
    /// <summary>
    /// SDL's <c>opengl</c> renderer: Skia draws on the renderer's own GL context, into an FBO over each texture's GL
    /// texture. SDL's state cache is marked stale before each pass (SDL_FlushRenderer); what SDL never re-sets on its
    /// own (the bound framebuffer, vertex and pixel buffer bindings, vertex attribute arrays, the active texture unit)
    /// is put back after each pass.
    /// </summary>
    internal sealed class SdlGlBackend : ISdlSkiaBackend
    {
        const string TextureProperty = "SDL.texture.opengl.texture"; // SDL_PROP_TEXTURE_OPENGL_TEXTURE_NUMBER
        const string TargetProperty = "SDL.texture.opengl.target"; // SDL_PROP_TEXTURE_OPENGL_TEXTURE_TARGET_NUMBER
        const int GL_TEXTURE_2D = 0x0DE1;

        readonly IntPtr _renderer;
        readonly IntPtr _window;
        readonly IntPtr _glContext;
        readonly GlFunctions _gl;
        readonly RendererState _rendererState;
        GRContext? _grContext;

        public SdlGlBackend(IntPtr renderer)
        {
            // SDL makes its renderer's context current whenever it touches a texture, and does not expose it otherwise.
            var probe = Sdl3RendererNative.CreateTexture(renderer, Sdl3RendererNative.PixelFormatAbgr8888,
                Sdl3RendererNative.TextureAccessTarget, 1, 1);
            if (probe == IntPtr.Zero)
                throw new InvalidOperationException($"SDL_CreateTexture failed: {Sdl3Native.GetError()}");
            _glContext = Sdl3GlNative.GetCurrentContext();
            Sdl3RendererNative.DestroyTexture(probe);
            _renderer = renderer;
            _window = Sdl3RendererNative.GetRenderWindow(renderer);
            if (_glContext == IntPtr.Zero)
                throw new InvalidOperationException("SDL's opengl renderer left no GL context current.");

            var loader = new SdlProcLoader();
            _gl = GlFunctions.Load(loader);
            _rendererState = RendererState.Load(loader);
            _grContext = GlGrContextFactory.Create(_gl);
        }

        GRContext GrContext => _grContext ?? throw new ObjectDisposedException(nameof(SkiaSdlRendererContext));

        /// <summary>The app may have made another GL context current since SDL last ran; SDL switches back the same way.</summary>
        void MakeCurrent()
        {
            if (Sdl3GlNative.GetCurrentContext() != _glContext && !Sdl3GlNative.MakeCurrent(_window, _glContext))
                throw new InvalidOperationException($"SDL_GL_MakeCurrent failed: {Sdl3Native.GetError()}");
        }

        public ISdlSkiaTarget CreateTarget(IntPtr sdlTexture, int width, int height)
        {
            var props = Sdl3RendererNative.GetTextureProperties(sdlTexture);
            var texture = (int)Sdl3Properties.GetNumber(props, TextureProperty);
            var target = Sdl3Properties.GetNumber(props, TargetProperty);
            if (texture == 0)
                throw new InvalidOperationException($"The SDL texture has no {TextureProperty} property.");
            // SDL falls back to GL_TEXTURE_RECTANGLE only on a GL without non-power-of-two textures (before 2.0).
            if (target != GL_TEXTURE_2D)
                throw new NotSupportedException($"SDL created a GL texture of target 0x{target:X}; Skia needs GL_TEXTURE_2D.");
            MakeCurrent();
            return new Target(this, texture, width, height);
        }

        public ISdlSkiaDirect CreateDirect() => new Direct(this);

        public void Dispose()
        {
            var grContext = _grContext;
            if (grContext == null)
                return;
            _grContext = null;
            MakeCurrent();
            grContext.Dispose();
        }

        sealed class Target : ISdlSkiaTarget
        {
            readonly SdlGlBackend _backend;
            GlFramebufferState? _framebuffer;
            GRBackendRenderTarget? _renderTarget;
            SKSurface? _surface;
            int _sdlFramebuffer;

            public Target(SdlGlBackend backend, int texture, int width, int height)
            {
                _backend = backend;
                var sdlFramebuffer = GlSkiaSurfaceFactory.QueryDrawTarget(backend._gl).FramebufferId;
                try
                {
                    // TopLeft: canvas row 0 lands in texel row 0, which SDL draws as the top of a texture.
                    (_surface, _renderTarget) = GlSkiaSurfaceFactory.CreateSurface(
                        backend.GrContext, backend._gl, texture, width, height, SKColorType.Rgba8888, out var framebuffer);
                    _framebuffer = framebuffer;
                    if (_surface == null)
                        throw new InvalidOperationException("SKSurface.Create failed for the SDL texture.");
                }
                catch
                {
                    Dispose();
                    throw;
                }
                finally
                {
                    Rebind(sdlFramebuffer);
                }
            }

            public SKSurface Surface => _surface ?? throw new ObjectDisposedException(nameof(SkiaRenderTarget2D));

            public void Begin()
            {
                _backend.MakeCurrent();
                _sdlFramebuffer = GlSkiaSurfaceFactory.QueryDrawTarget(_backend._gl).FramebufferId;
                // SDL changed GL state since Skia's last pass.
                _backend.GrContext.ResetContext();
                GlSkiaSurfaceFactory.BindForDrawing(_backend._gl, _framebuffer!);
            }

            public void End()
            {
                try
                {
                    Surface.Flush();
                }
                finally
                {
                    Rebind(_sdlFramebuffer);
                    _backend._rendererState.Restore();
                }
            }

            void Rebind(int framebuffer) =>
                GlSkiaSurfaceFactory.BindForDrawing(_backend._gl, new GlFramebufferState { FramebufferId = framebuffer });

            public void Dispose()
            {
                if (_surface == null && _framebuffer == null)
                    return;
                _backend.MakeCurrent();
                _surface?.Dispose();
                _renderTarget?.Dispose();
                _surface = null;
                _renderTarget = null;
                if (_framebuffer != null)
                {
                    var sdlFramebuffer = GlSkiaSurfaceFactory.QueryDrawTarget(_backend._gl).FramebufferId;
                    GlSkiaSurfaceFactory.DisposeRenderState(_backend._gl, _framebuffer, keepColor: true);
                    _framebuffer = null;
                    Rebind(sdlFramebuffer);
                }
            }
        }

        /// <summary>Draws into the window's default framebuffer on SDL's context; the surface is kept until the size changes.</summary>
        sealed class Direct : ISdlSkiaDirect
        {
            readonly SdlGlBackend _backend;
            readonly GlFramebufferState _sdlFramebufferState = new();
            SKSurface? _surface;
            GRBackendRenderTarget? _renderTarget;
            int _width;
            int _height;
            int _sdlFramebuffer;
            int _saveCount;

            public Direct(SdlGlBackend backend) => _backend = backend;

            public SKCanvas Begin()
            {
                if (!Sdl3RendererNative.GetRenderOutputSize(_backend._renderer, out var width, out var height))
                    throw new InvalidOperationException($"SDL_GetRenderOutputSize failed: {Sdl3Native.GetError()}");
                _backend.MakeCurrent();
                var gl = _backend._gl;
                _sdlFramebuffer = GlSkiaSurfaceFactory.QueryDrawTarget(gl).FramebufferId;
                // SDL changed GL state since Skia's last pass.
                _backend.GrContext.ResetContext();
                try
                {
                    if (_surface == null || _width != width || _height != height)
                    {
                        DisposeSurface();
                        (_surface, _renderTarget) = GlSkiaSurfaceFactory.CreateDefaultFramebufferSurface(
                            _backend.GrContext, gl, width, height, SKColorType.Rgba8888);
                        _width = width;
                        _height = height;
                    }
                    _saveCount = _surface.Canvas.Save();
                    return _surface.Canvas;
                }
                catch
                {
                    Restore();
                    throw;
                }
            }

            public void End()
            {
                try
                {
                    _surface!.Canvas.RestoreToCount(_saveCount);
                    _surface.Flush();
                }
                finally
                {
                    Restore();
                }
            }

            void Restore()
            {
                _sdlFramebufferState.FramebufferId = _sdlFramebuffer;
                GlSkiaSurfaceFactory.BindForDrawing(_backend._gl, _sdlFramebufferState);
                _backend._rendererState.Restore();
            }

            void DisposeSurface()
            {
                _surface?.Dispose();
                _renderTarget?.Dispose();
                _surface = null;
                _renderTarget = null;
            }

            public void Dispose()
            {
                if (_surface == null)
                    return;
                _backend.MakeCurrent();
                DisposeSurface();
            }
        }

        sealed class SdlProcLoader : IGlFunctionLoader
        {
            public T Load<T>(string nativeName) where T : Delegate
            {
                var address = Sdl3GlNative.GetProcAddress(nativeName);
                if (address == IntPtr.Zero)
                    throw new EntryPointNotFoundException($"SDL_GL_GetProcAddress returned null for '{nativeName}'.");
                return Marshal.GetDelegateForFunctionPointer<T>(address);
            }
        }

        /// <summary>
        /// The GL state SDL's opengl renderer assumes and never sets itself, put back after Skia's pass. SDL draws from
        /// client-side vertex arrays, which read as buffer offsets while Skia's vertex array or array buffer stays bound,
        /// and reads and uploads pixels from client memory, which a bound pixel buffer redirects; and it binds ordinary
        /// textures on whatever unit is active, expecting unit 0.
        /// </summary>
        sealed class RendererState
        {
            const int GL_ARRAY_BUFFER = 0x8892;
            const int GL_PIXEL_PACK_BUFFER = 0x88EB;
            const int GL_PIXEL_UNPACK_BUFFER = 0x88EC;
            const int GL_TEXTURE0 = 0x84C0;
            const int GL_MAX_VERTEX_ATTRIBS = 0x8869;

            [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void BindVertexArrayDelegate(int array);
            [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void BindBufferDelegate(int target, int buffer);
            [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void ActiveTextureDelegate(int texture);
            [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void DisableVertexAttribArrayDelegate(int index);
            [UnmanagedFunctionPointer(CallingConvention.Winapi)] unsafe delegate void GetIntegervDelegate(int name, int* data);

            BindVertexArrayDelegate _bindVertexArray = null!;
            BindBufferDelegate _bindBuffer = null!;
            ActiveTextureDelegate _activeTexture = null!;
            DisableVertexAttribArrayDelegate _disableVertexAttribArray = null!;
            int _maxVertexAttribs;

            RendererState() { }

            public static unsafe RendererState Load(IGlFunctionLoader loader)
            {
                int maxVertexAttribs;
                loader.Load<GetIntegervDelegate>("glGetIntegerv")(GL_MAX_VERTEX_ATTRIBS, &maxVertexAttribs);
                return new()
                {
                    _bindVertexArray = loader.Load<BindVertexArrayDelegate>("glBindVertexArray"),
                    _bindBuffer = loader.Load<BindBufferDelegate>("glBindBuffer"),
                    _activeTexture = loader.Load<ActiveTextureDelegate>("glActiveTexture"),
                    _disableVertexAttribArray = loader.Load<DisableVertexAttribArrayDelegate>("glDisableVertexAttribArray"),
                    _maxVertexAttribs = maxVertexAttribs,
                };
            }

            public void Restore()
            {
                _bindVertexArray(0);
                // On a compatibility context Skia draws with vertex array 0, enabling generic attributes on it; attribute
                // 0 aliases the fixed-function vertex position SDL's glVertexPointer sets.
                for (var i = 0; i < _maxVertexAttribs; i++)
                    _disableVertexAttribArray(i);
                _bindBuffer(GL_ARRAY_BUFFER, 0);
                _bindBuffer(GL_PIXEL_PACK_BUFFER, 0);
                _bindBuffer(GL_PIXEL_UNPACK_BUFFER, 0);
                _activeTexture(GL_TEXTURE0);
            }
        }
    }
}
