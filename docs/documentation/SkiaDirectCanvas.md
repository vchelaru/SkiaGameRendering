# SkiaDirectCanvas

On MonoGame DesktopGL, KNI DesktopGL, MonoGame and KNI Android, MonoGame and KNI iOS, KNI WebGL, MonoGame WindowsDX and WindowsDX12, KNI WindowsDX and FNA
(on its D3D11 or OpenGL driver), `SkiaDirectCanvas` draws into whatever the
engine is rendering to when `Begin()` is called, the back buffer or the bound `RenderTarget2D`, with
no intermediate texture and no `SpriteBatch` composite. It has the same `Begin`/`Canvas`/`End` shape as
`SkiaRenderTarget2D`, without the size or the texture:

```cs
_skia = new SkiaDirectCanvas(GraphicsDevice); // once, e.g. in LoadContent

spriteBatch.Begin(); /* background */ spriteBatch.End();
_skia.Begin();
_skia.Canvas.DrawCircle(100, 100, 50, paint);
_skia.End();
spriteBatch.Begin(); /* foreground */ spriteBatch.End();
```

`Begin()` does not clear; Skia draws on top of what is there. Coordinates are target pixels from the
top left; the engine's `Viewport` and scissor rectangle are ignored. Multisampled back buffers and render
targets work. Only one bound `RenderTarget2D` with `SurfaceFormat.Color` is supported; on the D3D11
platforms a back buffer whose texture has an sRGB format is refused too. `SkiaRenderer.SupportsDirectCanvas`
is false on every other platform, where the constructor throws `NotSupportedException`; use
`SkiaRenderTarget2D` there.

On KNI WebGL, Skia and KNI drive the one WebGL context, since WebGL cannot share objects between
contexts, and each pass resets KNI's cached GL state afterward; see the [WebGL quick start](../webgl/quickstart.md).

raylib on Windows and Linux (package `SkiaGameRendering.Raylib.OGL`) has a `SkiaDirectCanvas` of the same name, constructed with no arguments after
`Raylib.InitWindow`. Call `Begin`/`End` between `BeginDrawing` and `EndDrawing`, where it draws into the back
buffer, or inside `BeginTextureMode`, where it draws into that `RenderTexture2D` the right way up for raylib's
own drawing. `Begin` submits raylib's batched draws first. Skia's framebuffers for the back buffer and for up to
eight render textures are reused across passes; a render texture's color is attached again each pass, so a new one
that gets an unloaded one's GL names is drawn into correctly. Not on macOS
(`SkiaRenderer.SupportsDirectCanvas` is false there). Dispose it before `SkiaRenderer.Dispose`.

```cs
var skia = new SkiaDirectCanvas();

Raylib.BeginDrawing();
Raylib.ClearBackground(Color.Black);
skia.Begin();
skia.Canvas.DrawCircle(100, 100, 50, paint);
skia.End();
Raylib.DrawText("on top", 10, 10, 20, Color.White);
Raylib.EndDrawing();
```

BRUTAL on OpenGL (package `SkiaGameRendering.Brutal.OGL`) has a `SkiaDirectCanvas` too, constructed with the `SkiaGlContext`:
`new SkiaDirectCanvas(context)`. `Begin`/`End` draw into the draw framebuffer the app has bound, the back buffer or an
FBO of its own. The size is the current GL viewport, so set it to the whole target first. `End` restores only the draw
framebuffer binding; the rest of the GL state is undefined (Skia can leave `GL_SCISSOR_TEST` on after a clip), so the
app sets what its own GL calls need. The back buffer is assumed to be RGBA8, and an FBO's
color attachment must be a texture or renderbuffer, or `Begin` throws `NotSupportedException`. See the
[BRUTAL quick start](../brutal/quickstart.md).

SDL3 SDL_Renderer (package `SkiaGameRendering.Sdl3.Renderer`, `direct3d11` and `opengl` renderers) has a
`SkiaDirectCanvas` constructed with the `SkiaSdlRendererContext`. `Begin` runs SDL's queued draws first
(`SDL_FlushRenderer`) and draws into the window's back buffer in SDL's render coordinates: its logical presentation,
render scale, viewport and clip rect apply to the canvas. It throws while an SDL target texture is set. `End` gives SDL its state back, so SDL's later draws need nothing set again. See the
[SDL3 quick start](../sdl3/quickstart.md#sdl_renderer).

Stride on Direct3D 11 has the same thing as `SkiaDirectCanvas`. `Begin` takes the
`GraphicsContext`, where Stride keeps its current target, and `End` takes nothing; or set
`SkiaSceneRenderer.DirectCanvas` (see the [Stride quick start](../stride/quickstart.md)). Inside the compositor that target
is the back buffer. In Stride's default Linear color space the back buffer is an sRGB view of an
8-bit texture: Skia writes into it without encoding, so an `SKColor` shows as that color, and Skia
blends in sRGB space while Stride blends in linear. One bound 8-bit RGBA or BGRA target is supported;
sRGB-format textures and HDR targets throw `NotSupportedException`.

Stride on Direct3D 12 has `SkiaDirectCanvas`, used the same way, with the same color
handling, and with single-sample targets only (a multisampled one throws `NotSupportedException`).
`Begin` submits whatever Stride has recorded on the command list so far and starts a new recording,
because Skia's work reaches the GPU when `End` runs and would otherwise land under Stride's earlier
draws. That makes each pass cost a submission, so draw it once per frame rather than once per widget.
Stride on Vulkan has `SkiaDirectCanvas` too, used the same way, with the same per-pass submission cost.
Vulkan has no bound-target query, so `Begin` takes the target from the `GraphicsContext`'s command list, moves
its image to `COLOR_ATTACHMENT_OPTIMAL` through Stride's own barrier and hands it back the same way. Unlike
D3D11 and D3D12, sRGB-format targets work: Skia cannot wrap an sRGB-format `VkImage`, so the default Linear
swap chain image is wrapped as its UNORM twin (Stride creates it without the mutable-format flag, which
drivers accept for same-size formats but the validation layer reports, [#304](https://github.com/vchelaru/SkiaGameRendering/issues/304), upstream [stride#3695](https://github.com/stride3d/stride/issues/3695)). If a driver or validation layer rejects that image, draw through a `SkiaRenderTarget2D` set as the `Canvas` of a `SkiaSceneRenderer` instead; it composites onto the back buffer and never touches it.
BRUTAL on Vulkan (package `SkiaGameRendering.Brutal`) has a `SkiaDirectCanvas` too, constructed with the `SkiaVulkanContext`.
BRUTAL has no renderer type, so `Begin` takes the target explicitly: the `VkImage` (typically the swapchain image), its
`VkFormat`, width, height and current layout. `End` moves it to the layout you name (`finalLayout`, for example
`PRESENT_SRC_KHR`), or back to the one it came in. The image needs `COLOR_ATTACHMENT` usage (Skia also insists on seeing
`TRANSFER_SRC | TRANSFER_DST`, and is told they are there), must be single-sample (else `NotSupportedException`) and be 8-bit RGBA
or BGRA; an sRGB-format image is wrapped as its UNORM twin, with the same validation-layer caveat as Stride. Skia submits
inside `End`, so submit your earlier work on the context's queue before `Begin` and your later work after `End`; each
pass costs three small queue submits (two layout moves and Skia's). `new SkiaDirectCanvas(context, cacheSurfaces: true)` wraps
each image once instead of every pass; call `ReleaseCachedSurfaces()` when you recreate the swapchain (see the
[BRUTAL quick start](../brutal/quickstart.md#skiadirectcanvas-vulkan)). On macOS (MoltenVK) Skia draws through Metal into the
image's exported `MTLTexture`, with two extra rules for a swapchain image. See the [BRUTAL quick start](../brutal/quickstart.md#macos).

MonoGame's native WindowsDX12 has `SkiaDirectCanvas` too, with the Stride D3D12 limits (single-sample targets, no
multisampled back buffer) and the same per-pass submission cost, and no drawing with MonoGame between `Begin`
and `End`. MonoGame gives no way to get its current target's `ID3D12Resource` or to submit what it has recorded,
so this reads MonoGame's native objects by offset and is only enabled for a `mgruntime.dll` whose layout has
been verified (3.8.6); on any other build `SkiaRenderer.SupportsDirectCanvas` is false and
`SkiaRenderTarget2D` still works.

Unity on Direct3D 11, Direct3D 12, Vulkan and OpenGL (Windows), Metal (macOS) and OpenGL ES 3 (Android) has `SkiaDirectCanvas`, constructed with no arguments. Call `Begin`/`End` from the
main thread while a camera renders, for example in `Camera.onPostRender` or a `MonoBehaviour.OnPostRender`
(built-in render pipeline; URP and HDRP never raise those, so subscribe `RenderPipelineManager.endCameraRendering` there, see the [Unity quick start](../unity/quickstart.md#render-pipelines)). Skia then draws onto the target that camera has bound, after what the camera drew so
far and before anything drawn later, such as a camera with a higher depth. `Canvas` records on the main thread and
the drawing is played back on Unity's render thread. The size is the active `RenderTexture`, or the screen when
there is none. The camera must not be HDR (`Camera.allowHDR = false`): a 16-bit float target throws on the render
thread, which logs it. On Direct3D 12, Vulkan and Metal the target must also be single-sample (set `QualitySettings.antiAliasing`
to 0, or the camera's `allowMSAA` to false; a multisampled back buffer or texture logs a `NotSupportedException` from the render thread and draws nothing) and 8-bit RGBA or BGRA (Vulkan and Metal also take the sRGB formats a Linear project renders into); Skia's draw runs once Unity has submitted everything it
recorded, which splits Unity's command list (and, on Vulkan and Metal, its render pass) at each `End`. Metal was verified on an Apple M5 Pro with Unity 6000.6.3f1 on the built-in render pipeline and URP (Gamma and Linear) and HDRP (Linear); under URP and HDRP the camera renders into the multisampled back buffer itself, so a project with MSAA refuses the back buffer as well as a multisampled `targetTexture`. On every other Unity graphics API the constructor throws `NotSupportedException`; use
`SkiaRenderTarget2D` there.
