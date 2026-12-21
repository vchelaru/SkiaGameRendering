using SkiaGameRendering.Sdl3;

namespace SkiaGameRendering
{
    /// <summary>The SDL3 OpenGL calls the adapter needs: the current context and its proc-address function.</summary>
    internal static class Sdl3Gl
    {
        /// <summary>SDL's proc-address function, once an SDL OpenGL context is current on this thread.</summary>
        internal static Func<string, IntPtr> RequireCurrentContext()
        {
            if (Sdl3GlNative.GetCurrentContext() == IntPtr.Zero)
                throw new InvalidOperationException(
                    "No SDL OpenGL context is current on this thread. Create one with SDL_GL_CreateContext (or call " +
                    $"SDL_GL_MakeCurrent) before creating a SkiaGlContext. SDL_GetError: '{Sdl3Native.GetError()}'.");
            return Sdl3GlNative.GetProcAddress;
        }
    }

    public sealed partial class SkiaGlContext
    {
        /// <summary>
        /// Connects Skia to the SDL OpenGL context current on this thread (from <c>SDL_GL_CreateContext</c>), using
        /// <c>SDL_GL_GetProcAddress</c>. Works with any C# SDL3 binding, since it calls the SDL3 library the app
        /// already loaded. Throws <see cref="InvalidOperationException"/> when no SDL OpenGL context is current.
        /// </summary>
        public SkiaGlContext() : this(Sdl3Gl.RequireCurrentContext())
        {
        }
    }
}
