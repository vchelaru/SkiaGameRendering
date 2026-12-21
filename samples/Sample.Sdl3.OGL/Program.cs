// SDL3 (the SDL3-CS binding) + SkiaGameRendering.Sdl3.OGL: an SDL window with an OpenGL 3.3 core context (hidden unless
// interactive), running the shared GL sample body (samples/Shared/GlApp/GlAppSample.cs), which lists the flags.
using SDL3;
using SkiaGameRendering;

SDL.GLSetAttribute(SDL.GLAttr.ContextMajorVersion, 3);
SDL.GLSetAttribute(SDL.GLAttr.ContextMinorVersion, 3);
SDL.GLSetAttribute(SDL.GLAttr.ContextProfileMask, (int)SDL.GLProfile.Core);
using var window = new Sdl3SampleWindow("Sample.Sdl3.OGL", SDL.WindowFlags.OpenGL, GlAppSample.IsInteractive(args));
var glContext = SDL.GLCreateContext(window.Handle);
if (glContext == IntPtr.Zero)
{
    Console.WriteLine($"SDL_GL_CreateContext failed: {SDL.GetError()}");
    return 1;
}

try
{
    return GlAppSample.Run(new Sdl3GlAppWindow(window), args);
}
finally
{
    SDL.GLDestroyContext(glContext);
}

sealed class Sdl3GlAppWindow(Sdl3SampleWindow window) : IGlAppWindow
{
    public IntPtr GetProc(string name) => SDL.GLGetProcAddress(name);
    // The parameterless constructor finds SDL's current GL context and SDL_GL_GetProcAddress itself.
    public SkiaGlContext CreateSkiaContext() => new();
    public bool ShouldClose() => window.ShouldClose();
    public void PollEvents() => window.PollEvents();
    public void SwapBuffers() => SDL.GLSwapWindow(window.Handle);
    public void SetVSync() => SDL.GLSetSwapInterval(1);
    public (int X, int Y) FramebufferSize() => window.FramebufferSize();
}
