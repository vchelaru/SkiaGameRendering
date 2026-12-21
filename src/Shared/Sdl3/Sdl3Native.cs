using System.Runtime.InteropServices;

namespace SkiaGameRendering.Sdl3
{
    /// <summary>
    /// Calls into the native SDL3 library the app has already loaded, so every SDL3 backend works with any C# SDL3
    /// binding (the SDL3-CS NuGet package, FNA's SDL3-CS, or another): they all load the same library.
    /// Graphics-API-neutral; each SDL3 backend adds its own API's calls next to its adapter.
    /// </summary>
    internal static partial class Sdl3Native
    {
        // Resolves SDL3.dll, libSDL3.so and libSDL3.dylib.
        internal const string Library = "SDL3";

        [LibraryImport(Library, EntryPoint = "SDL_GetError")]
        private static partial IntPtr SDL_GetError();

        /// <summary>SDL's message for the last failed call on this thread.</summary>
        internal static string GetError() => Marshal.PtrToStringUTF8(SDL_GetError()) ?? "";
    }
}
