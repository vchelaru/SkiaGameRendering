using SampleShared;
using SDL3;

/// <summary>
/// The graphics-API-neutral part of an SDL3 sample: SDL's video subsystem, an 800x800 window (hidden unless the sample
/// is interactive) and the event pump. Each SDL3 sample adds its API's window flags and context on top.
/// </summary>
sealed class Sdl3SampleWindow : IDisposable
{
    bool _quit;

    public Sdl3SampleWindow(string title, SDL.WindowFlags apiFlags, bool visible)
    {
        if (!SDL.Init(SDL.InitFlags.Video))
            throw new InvalidOperationException($"SDL_Init failed: {SDL.GetError()}");
        var flags = apiFlags | (visible ? 0 : SDL.WindowFlags.Hidden);
        Handle = SDL.CreateWindow(title, Scene.Width, Scene.Height, flags);
        if (Handle == IntPtr.Zero)
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL.GetError()}");
    }

    public IntPtr Handle { get; }

    public bool ShouldClose() => _quit;

    public void PollEvents()
    {
        while (SDL.PollEvent(out var e))
            if ((SDL.EventType)e.Type is SDL.EventType.Quit or SDL.EventType.WindowCloseRequested)
                _quit = true;
    }

    public (int X, int Y) FramebufferSize()
    {
        SDL.GetWindowSizeInPixels(Handle, out var width, out var height);
        return (width, height);
    }

    public void Dispose()
    {
        SDL.DestroyWindow(Handle);
        SDL.Quit();
    }
}
