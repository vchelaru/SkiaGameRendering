using SkiaSharp;

namespace SkiaGameRendering
{
    /// <summary>The graphics-API half of <see cref="SkiaSdlRendererContext"/>: one per SDL_Renderer backend.</summary>
    internal interface ISdlSkiaBackend : IDisposable
    {
        /// <summary>Wraps a target-access SDL_Texture of this renderer for Skia.</summary>
        ISdlSkiaTarget CreateTarget(IntPtr sdlTexture, int width, int height);

        /// <summary>Skia's view of the renderer's window back buffer, for <see cref="SkiaDirectCanvas"/>.</summary>
        ISdlSkiaDirect CreateDirect();
    }

    /// <summary>Skia drawing into the window's back buffer. Begin and End run after SDL's queue is flushed.</summary>
    internal interface ISdlSkiaDirect : IDisposable
    {
        /// <summary>Makes Skia's context draw into the back buffer and returns the canvas over it.</summary>
        SKCanvas Begin();

        /// <summary>Submits Skia's draws and gives the renderer its GPU state back.</summary>
        void End();
    }

    /// <summary>Skia's view of one SDL_Texture. Begin and End run after SDL's queue is flushed.</summary>
    internal interface ISdlSkiaTarget : IDisposable
    {
        SKSurface Surface { get; }

        /// <summary>Makes Skia's context draw into the texture.</summary>
        void Begin();

        /// <summary>Submits Skia's draws and gives the renderer its GPU state back.</summary>
        void End();
    }
}
