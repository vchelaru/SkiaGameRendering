using System.Runtime.InteropServices;

namespace SkiaGameRendering.Sdl3
{
    /// <summary>SDL3's OpenGL context calls, shared by every SDL3 backend that draws on an SDL OpenGL context.</summary>
    internal static partial class Sdl3GlNative
    {
        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GL_GetCurrentContext")]
        internal static partial IntPtr GetCurrentContext();

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GL_MakeCurrent")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static partial bool MakeCurrent(IntPtr window, IntPtr context);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GL_GetProcAddress", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial IntPtr GetProcAddress(string proc);
    }
}
