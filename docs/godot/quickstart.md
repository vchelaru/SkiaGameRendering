# Godot quick start

Godot 4 is the first engine this library supports whose graphics device is reachable entirely
through public API: `RenderingDevice.GetDriverResource` hands out the raw Vulkan or D3D12 handles
and `RenderingServer.TextureGetNativeHandle` a GL texture, so `SkiaGameRendering.Godot` uses no
reflection at all. It is also the first engine here where one package covers several graphics APIs,
because Godot picks its renderer and driver at run time (project settings, a command-line switch,
or an automatic fallback), so the backend is chosen when the renderer initializes. Like the raylib and Stride adapters it does not go through
`SkiaBackend` - see [SkiaRenderTarget2D (Godot)](../documentation/SkiaRenderTarget2D.md#godot)
for how it is structured.

## Prerequisites

- Godot 4.7.2 or newer, the .NET build (this package references `GodotSharp` 4.7.2 as a floor, so
  restore fails with NU1605 on 4.7.0 and 4.7.1; a newer editor's own `Godot.NET.Sdk` unifies it upward)
- A C# Godot project targeting .NET 8 or newer
- Windows, Linux or macOS. Android and iOS are not supported, and Godot 4 cannot export C# games to the web.
- One of: the **Forward+** or **Mobile** renderer on the **Vulkan** driver (Windows, Linux), the
  **D3D12** driver (Windows) or the **Metal** driver (macOS, Godot's default there); or the
  **Compatibility** renderer on the native `opengl3` driver (Windows; Linux X11). Vulkan on macOS
  (MoltenVK) and the Compatibility renderer's ANGLE/Android/Wayland/macOS flavors are not supported
  (see "Known limitations").

## Add the package

```powershell
dotnet add package SkiaGameRendering.Godot
```

## Pick a supported driver

Godot 4.6+ configures **new** Windows projects for `d3d12`. D3D12, Vulkan and the Compatibility
renderer's `opengl3` all work with this package, so no setting needs changing on Windows or Linux.

`SkiaRenderer.Initialize` throws with this instruction on an unsupported driver.
`--rendering-driver vulkan` (or `d3d12`; or `--rendering-method gl_compatibility` for OpenGL) on the
command line overrides the settings for one run.

## Initialize and render

Godot has no user-owned `Draw()` loop. A node draws Skia content into a `SkiaRenderTarget2D`
in `_Process`, and the scene tree displays its `Texture` (a stock `Texture2DRD`, or an `ImageTexture` on the
Compatibility renderer) through any node
that takes a `Texture2D` - a `Sprite2D`, `TextureRect`, material, and so on. The same code runs on
every supported renderer:

```cs
using Godot;
using SkiaGameRendering;
using SkiaSharp;

public partial class SkiaOverlay : Node2D
{
    SkiaRenderTarget2D? _canvas;
    readonly SKPaint _paint = new() { Color = SKColors.Crimson, IsAntialias = true };

    public override void _Ready()
    {
        // Optional - the render target auto-initializes on first use. Calling this explicitly
        // fails fast if the project is not on a supported rendering driver.
        SkiaRenderer.Initialize();
        GD.Print($"Skia on {SkiaRenderer.Driver}"); // "vulkan", "d3d12", "metal" or "opengl3"

        var size = GetViewportRect().Size;
        _canvas = new SkiaRenderTarget2D((int)size.X, (int)size.Y);

        AddChild(new Sprite2D
        {
            Texture = _canvas.Texture,
            Centered = false,
            // Skia's output is premultiplied; Godot's default Mix blend expects straight alpha.
            // Only matters when the canvas has transparent areas.
            Material = SkiaRenderTarget2D.CreatePremultipliedAlphaMaterial(),
        });
    }

    public override void _Process(double delta)
    {
        _canvas!.Begin();                       // clears to transparent by default
        _canvas.Canvas.DrawCircle(100, 100, 80, _paint);
        _canvas.End();                          // submits; the Sprite2D shows the result this frame
    }

    public override void _ExitTree()
    {
        _canvas?.Dispose();          // dispose render targets before...
        SkiaRenderer.Dispose(); // ...tearing down the shared interop
        _paint.Dispose();
    }
}
```

`Begin`/`End`, the constructor, and `SkiaRenderer.Initialize` must run on Godot's render
thread. Under the default `rendering/driver/threads/thread_model` ("Safe") that is the main thread,
so `_Ready`, `_Process` and `_Draw` all qualify. Under "Separate" (experimental in Godot), wrap them
in `RenderingServer.CallOnRenderThread`; they throw with that instruction otherwise. `Dispose` can
be called from either thread.

Full member list and other remarks are documented on
[SkiaRenderTarget2D (Godot)](../documentation/SkiaRenderTarget2D.md#godot).

## Export

Exporting needs no setup for this package. Ship the `data_<project>_<platform>_<arch>` folder Godot writes
next to the executable (inside the `.app` on macOS): it holds the Skia native library.

Export for macOS on a Mac, with **Codesign** set to "Xcode codesign" (the default there). Godot 4.7.2's built-in
signer, the default on Windows and Linux, has [a bug](https://github.com/godotengine/godot/issues/124317) that
makes macOS 26 and later kill C# games at launch, with or without this package.

## Build and run the sample in this repo

`samples/Sample.Godot` is a complete Godot project (`project.godot`, `Main.tscn`, `Main.cs`). Build
it with the .NET SDK like any other sample, then open or run it with a Godot 4.7.2 or newer .NET editor
binary - this repo does not ship or download Godot:

```powershell
dotnet build samples\Sample.Godot\Sample.Godot.csproj -c Debug
<path-to>\Godot_v4.7.x-stable_mono_win64.exe --path samples\Sample.Godot --rendering-driver vulkan
<path-to>\Godot_v4.7.x-stable_mono_win64.exe --path samples\Sample.Godot --rendering-driver d3d12
<path-to>\Godot_v4.7.x-stable_mono_win64.exe --path samples\Sample.Godot --rendering-method gl_compatibility
```

Debug configuration matters: Godot loads the project assembly from `.godot/mono/temp/bin/Debug/`
when running a project outside an export. Passing `-- --screenshot out.png` makes the sample save
its fifth frame and quit, which is what `tests/Tests.Godot` uses, once per driver (set `GODOT_BIN`
to the Godot executable to enable that test; it skips otherwise).

## Known limitations

- **No `SkiaDirectCanvas`; use `SkiaRenderTarget2D` on every renderer.** The Compatibility renderer has no hook that runs while its target is bound. The RenderingDevice renderers (Vulkan, D3D12, Metal) defer every command into a graph that Godot submits at the end of the frame, `CompositorEffect` callbacks only record into that graph, and a native Skia queue submit cannot run in order inside it.
- **Vulkan and OpenGL are zero-copy; D3D12 is one GPU copy per frame.** Godot's D3D12 driver
  allocates every texture with a typeless format and Skia's D3D12 backend cannot render into
  those, so on D3D12 Skia draws into a typed texture this library owns and `End()` queues a
  `CopyResource` into Godot's texture. No CPU readback anywhere; `SkiaRenderer.IsZeroCopy`
  tells you which path is active.
- **Compatibility renderer: native `opengl3` on Windows (WGL) and Linux X11 (GLX) only, RGBA8
  only.** Godot's `opengl3_angle` (ANGLE on Windows/macOS), `opengl3_es` (Android), Wayland and
  macOS native GL use EGL or NSOpenGL contexts this library has no platform code for; web exports
  cannot P/Invoke GL at all. `TextureRid` is invalid there (no RenderingDevice).
- **macOS runs on Metal only.** SkiaSharp's macOS native library is built without Vulkan, so the
  `vulkan` driver (MoltenVK) is rejected. Metal is zero-copy, like Vulkan.
- **HDR 2D** (`rendering/viewport/hdr_2d`) is not compensated for: the texture is a plain UNORM
  format holding Skia's sRGB-encoded bytes, which is exactly right for Godot's default gamma-space
  2D pipeline.
- **On the RenderingDevice drivers, a one-time GPU stall per constructor, none per frame.** Godot
  tracks each texture's layout or state itself and SkiaSharp cannot be told which to leave a
  resource in, so the constructor runs a tiny fragment-shader pass and waits for it so Godot
  records the texture as sampled before Skia's first draw, and `End()` hands the texture back in
  that state with a small extra queue submission. Create targets up front, not per frame. See the
  documentation page for the full mechanism. (OpenGL has no layouts; none of this applies there.)
- **Vulkan without a dedicated transfer queue.** Godot submits texture uploads under a queue lock
  this library cannot take. When the GPU has no separate transfer queue (common on integrated,
  mobile and MoltenVK devices), those uploads share Skia's queue, and one made off the render thread
  (threaded resource loading) can race Skia's submit. `SkiaRenderer.Initialize` prints a Godot
  warning when that applies; avoid loading textures off the render thread while Skia draws there.
- **`TextureRid` is for fragment-shader sampling only.** Binding it in your own CanvasItem or
  spatial fragment shader is fine; copying to or from it, clearing it, or using it as a storage
  image through `RenderingDevice` moves it out of the state this library keeps it in. On D3D12
  without enhanced barriers, sampling it from a vertex or compute shader does too.
- Where each driver has run, under Godot 4.7.2:

  | Driver | GPU | CI, software rasterizer | Exported release build |
  |---|---|---|---|
  | Vulkan | Windows, NVIDIA | Windows and Linux (lavapipe) | CI: Windows, Linux |
  | D3D12 | Windows, NVIDIA | Windows (WARP) | CI: Windows |
  | OpenGL | Windows, NVIDIA | Linux X11 (llvmpipe) | CI: Linux X11 |
  | Metal | macOS, Apple silicon | | CI: macOS, Apple silicon |

  Not run: Linux on a real GPU, Intel Macs, and D3D12 on older runtimes without enhanced barriers.
