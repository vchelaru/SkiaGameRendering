using System.Runtime.InteropServices;
using SDL3;

/// <summary>
/// Test-only readback of the renderer's current target with SDL_RenderReadPixels, as RGBA bytes, row 0 at the top. The
/// library has no CPU readback path; samples and tests use this to check what SDL composited.
/// </summary>
static class SdlRendererReadback
{
    public static byte[] Read(IntPtr renderer)
    {
        var read = SDL.RenderReadPixels(renderer, null);
        if (read == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_RenderReadPixels failed: {SDL.GetError()}");
        var rgba = SDL.ConvertSurface(read, SDL.PixelFormat.ABGR8888);
        SDL.DestroySurface(read);
        if (rgba == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_ConvertSurface failed: {SDL.GetError()}");
        try
        {
            var surface = Marshal.PtrToStructure<SDL.Surface>(rgba);
            var bytes = new byte[surface.Width * surface.Height * 4];
            for (var y = 0; y < surface.Height; y++)
                Marshal.Copy(surface.Pixels + y * surface.Pitch, bytes, y * surface.Width * 4, surface.Width * 4);
            return bytes;
        }
        finally
        {
            SDL.DestroySurface(rgba);
        }
    }
}
