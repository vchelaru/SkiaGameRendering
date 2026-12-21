using System.Runtime.InteropServices;

namespace SkiaGameRendering.Sdl3
{
    /// <summary>The SDL_Renderer calls the adapter makes, straight into the SDL3 library the app already loaded.</summary>
    internal static partial class Sdl3RendererNative
    {
        internal const uint PixelFormatAbgr8888 = 0x16762004; // SDL_PIXELFORMAT_ABGR8888: R, G, B, A bytes in memory
        internal const int TextureAccessTarget = 2; // SDL_TEXTUREACCESS_TARGET
        internal const uint BlendModeBlendPremultiplied = 0x10; // SDL_BLENDMODE_BLEND_PREMULTIPLIED

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetRendererName")]
        private static partial IntPtr SDL_GetRendererName(IntPtr renderer);

        internal static string? GetRendererName(IntPtr renderer) => Marshal.PtrToStringUTF8(SDL_GetRendererName(renderer));

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetRendererProperties")]
        internal static partial uint GetRendererProperties(IntPtr renderer);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetTextureProperties")]
        internal static partial uint GetTextureProperties(IntPtr texture);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetRenderWindow")]
        internal static partial IntPtr GetRenderWindow(IntPtr renderer);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_CreateTexture")]
        internal static partial IntPtr CreateTexture(IntPtr renderer, uint format, int access, int width, int height);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_DestroyTexture")]
        internal static partial void DestroyTexture(IntPtr texture);

        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_SetTextureBlendMode")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static partial bool SetTextureBlendMode(IntPtr texture, uint blendMode);

        /// <summary>The renderer's target texture, or <see cref="IntPtr.Zero"/> while it draws to the window.</summary>
        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetRenderTarget")]
        internal static partial IntPtr GetRenderTarget(IntPtr renderer);

        /// <summary>The window's back buffer size in pixels, whatever target is set.</summary>
        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_GetRenderOutputSize")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static partial bool GetRenderOutputSize(IntPtr renderer, out int width, out int height);

        /// <summary>
        /// Runs SDL's queued render commands and marks its cached GPU state stale, so its next command sets everything
        /// again. SDL documents it for exactly this: mixing SDL_Renderer with direct graphics-API calls.
        /// </summary>
        [LibraryImport(Sdl3Native.Library, EntryPoint = "SDL_FlushRenderer")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static partial bool FlushRenderer(IntPtr renderer);
    }
}
