// BRUTAL + SkiaGameRendering.Brutal.OGL: a GLFW window with an OpenGL 3.3 core context (hidden unless interactive),
// running the shared GL sample body (samples/Shared/GlApp/GlAppSample.cs), which lists the flags.
using Brutal.GlfwApi;
using SampleShared;
using SkiaGameRendering;

if (!Glfw.Init())
{
    Console.WriteLine("glfwInit failed (no display?).");
    return 1;
}

Glfw.WindowHint(GlfwWindowHint.ContextVersionMajor, 3);
Glfw.WindowHint(GlfwWindowHint.ContextVersionMinor, 3);
Glfw.WindowHint(GlfwWindowHint.OpenGlProfile, 0x32001 /* GLFW_OPENGL_CORE_PROFILE */);
Glfw.WindowHint(GlfwWindowHint.Visible, GlAppSample.IsInteractive(args) ? 1 : 0);
var createInfo = new GlfwWindow.CreateInfo { Title = "Sample.Brutal.OGL", Size = new(Scene.Width, Scene.Height) };
using var window = Glfw.CreateWindow(in createInfo);
window.MakeContextCurrent();
return GlAppSample.Run(new GlfwAppWindow(window), args);

sealed class GlfwAppWindow(GlfwWindow window) : IGlAppWindow
{
    public IntPtr GetProc(string name) => Glfw.GetProcAddress(System.Text.Encoding.ASCII.GetBytes(name + "\0"));
    public SkiaGlContext CreateSkiaContext() => new(GetProc);
    public bool ShouldClose() => window.ShouldClose;
    public void PollEvents() => Glfw.PollEvents();
    public void SwapBuffers() => window.SwapBuffers();
    public void SetVSync() => Glfw.SwapInterval(1);
    public (int X, int Y) FramebufferSize() => (window.FramebufferSize.X, window.FramebufferSize.Y);
}
