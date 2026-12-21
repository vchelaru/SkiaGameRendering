using System.Runtime.InteropServices;

namespace SkiaGameRendering.Sdl3
{
    /// <summary>
    /// SDL3's property getters, which is how SDL hands out its renderers' and textures' native graphics handles
    /// (<c>SDL_GetRendererProperties</c>, <c>SDL_GetTextureProperties</c>). Graphics-API-neutral.
    /// </summary>
    internal static partial class Sdl3Properties
    {
        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetPointerProperty", StringMarshalling = StringMarshalling.Utf8)]
        private static partial IntPtr SDL_GetPointerProperty(uint props, string name, IntPtr defaultValue);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetNumberProperty", StringMarshalling = StringMarshalling.Utf8)]
        private static partial long SDL_GetNumberProperty(uint props, string name, long defaultValue);

        /// <summary>The pointer property <paramref name="name"/>, or <see cref="IntPtr.Zero"/> when it is not set.</summary>
        internal static IntPtr GetPointer(uint props, string name) => SDL_GetPointerProperty(props, name, IntPtr.Zero);

        /// <summary>The number property <paramref name="name"/>, or <paramref name="defaultValue"/> when it is not set.</summary>
        internal static long GetNumber(uint props, string name, long defaultValue = 0) => SDL_GetNumberProperty(props, name, defaultValue);
    }
}
