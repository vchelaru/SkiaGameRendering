using SDL3;
using Tests.Shared;

namespace Tests.Sdl3.OGL;

/// <summary>A hidden SDL3 window with an OpenGL 3.3 core context current on the calling thread, as an SDL3 app has.</summary>
sealed class Sdl3GlWindow : IDisposable
{
    readonly IntPtr _window;
    readonly IntPtr _context;

    public Sdl3GlWindow(int width, int height)
    {
        // SDL loads opengl32.dll the way GLFW does; on Windows the vendored Mesa has to be loaded first.
        VendoredOpenGl.PreloadIfPresent();
        if (!SDL.Init(SDL.InitFlags.Video))
            throw new InvalidOperationException($"SDL_Init failed (no display?): {SDL.GetError()}");
        SDL.GLSetAttribute(SDL.GLAttr.ContextMajorVersion, 3);
        SDL.GLSetAttribute(SDL.GLAttr.ContextMinorVersion, 3);
        SDL.GLSetAttribute(SDL.GLAttr.ContextProfileMask, (int)SDL.GLProfile.Core);
        _window = SDL.CreateWindow("Tests.Sdl3.OGL", width, height, SDL.WindowFlags.OpenGL | SDL.WindowFlags.Hidden);
        if (_window == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL.GetError()}");
        _context = SDL.GLCreateContext(_window);
        if (_context == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_GL_CreateContext failed: {SDL.GetError()}");
    }

    public static IntPtr GetProc(string name) => SDL.GLGetProcAddress(name);

    public void Dispose()
    {
        SDL.GLDestroyContext(_context);
        SDL.DestroyWindow(_window);
        SDL.Quit();
    }
}
