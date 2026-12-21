# SDL3 quickstart

For an SDL3 app that renders through an OpenGL 3.3+ context from `SDL_GL_CreateContext`. Skia draws into a
`GL_TEXTURE_2D` (`SkiaRenderTarget2D`) or straight into the bound framebuffer (`SkiaDirectCanvas`). The package calls the
native SDL3 library directly, so it works with any C# binding: [SDL3-CS](https://www.nuget.org/packages/SDL3-CS) (used by
the sample), FNA's SDL3-CS, or another. SDL_GPU is not supported yet; for SDL_Renderer see [below](#sdl_renderer).

Verified on Windows and Linux (X11). macOS is untested.

```
dotnet add package SkiaGameRendering.Sdl3.OGL
```

Create the `SkiaGlContext` once your SDL OpenGL context is current. The parameterless constructor finds it and
`SDL_GL_GetProcAddress` itself, and throws if no SDL OpenGL context is current:

```csharp
SDL.GLSetAttribute(SDL.GLAttr.ContextMajorVersion, 3);
SDL.GLSetAttribute(SDL.GLAttr.ContextMinorVersion, 3);
SDL.GLSetAttribute(SDL.GLAttr.ContextProfileMask, (int)SDL.GLProfile.Core);
var window = SDL.CreateWindow("My app", 800, 800, SDL.WindowFlags.OpenGL);
var glContext = SDL.GLCreateContext(window);

var context = new SkiaGlContext();
var target = new SkiaRenderTarget2D(context, 512, 512);

target.Begin();
target.Canvas.DrawCircle(256, 256, 200, paint);
target.End();

// Bind target.GlTexture and draw with it, or skip the texture with SkiaDirectCanvas:
var direct = new SkiaDirectCanvas(context);
direct.Begin(); // draws into the bound framebuffer, sized by the current viewport
direct.Canvas.DrawCircle(256, 256, 200, paint);
direct.End();
SDL.GLSwapWindow(window);
```

`new SkiaGlContext(SDL.GLGetProcAddress)` also works, with any binding's proc-address function.

Skia draws on your GL context, so set your own GL state again after `End()`. The API is shared with BRUTAL's OpenGL
package, and its contracts (state, texture format, multisampling, direct canvas) are in the
[BRUTAL OpenGL section](../brutal/quickstart.md#opengl).

`samples/Sample.Sdl3.OGL` is a complete example; `--smoke-test` checks the pixels and exits 0 if they are right, and
`--direct` draws through `SkiaDirectCanvas`. `Tests.Sdl3.OGL` runs the shared scene against a golden image in CI.

## SDL_Renderer

For apps that draw with SDL3's 2D API. Skia renders into an `SDL_Texture` on the GPU, and you draw it with
`SDL_RenderTexture` like any other texture. The package calls the SDL3 library your app already loads, so it works with
any C# binding ([SDL3-CS](https://www.nuget.org/packages/SDL3-CS), FNA's SDL3-CS, or another).

Supported renderers: `direct3d11` (SDL's default on Windows) and `opengl` (its default on Linux). Any other throws
`NotSupportedException`; pick one with `SDL_CreateRenderer(window, "opengl")` or the `SDL_RENDER_DRIVER` hint.

```powershell
dotnet add package SkiaGameRendering.Sdl3.Renderer
```

```cs
using SDL3;
using SkiaGameRendering;
using SkiaSharp;

SDL.Init(SDL.InitFlags.Video);
var window = SDL.CreateWindow("SDL3 + Skia", 800, 600, 0);
var renderer = SDL.CreateRenderer(window, null);

var skia = new SkiaSdlRendererContext(renderer);
var target = new SkiaRenderTarget2D(skia, 800, 600);
using var paint = new SKPaint { Color = SKColors.Crimson, IsAntialias = true };

// every frame
target.Begin();
target.Canvas.DrawCircle(400, 300, 100, paint);
target.End();

SDL.RenderClear(renderer);
SDL.RenderTexture(renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);
SDL.RenderPresent(renderer);

// shutdown: targets, then the context, then the renderer
target.Dispose();
skia.Dispose();
SDL.DestroyRenderer(renderer);
```

- The texture holds premultiplied alpha, and its blend mode is set to `SDL_BLENDMODE_BLEND_PREMULTIPLIED`.
- `Begin()` runs SDL's queued draws first (`SDL_FlushRenderer`), so Skia's pass lands in order with yours.
- A `direct3d11` renderer created with `SDL_COLORSPACE_SRGB_LINEAR` output is not supported.

To skip the texture and the `SDL_RenderTexture` pass, draw straight into the window with `SkiaDirectCanvas`:

```cs
var direct = new SkiaDirectCanvas(skia);

// every frame
SDL.RenderClear(renderer);
direct.Begin(); // runs SDL's queued draws first; does not clear
direct.Canvas.DrawCircle(400, 300, 100, paint);
direct.End();
SDL.RenderPresent(renderer);
```

- Canvas coordinates are SDL's render coordinates: `Begin()` applies SDL's logical presentation, render scale,
  viewport and clip rect, so a rect lands on the same pixels whether `SDL_RenderFillRect` or Skia draws it.
- It draws only into the window: `Begin()` throws while an SDL target texture is set (`SDL_SetRenderTarget`).
- Dispose it before the context.

`samples/Sample.Sdl3.Renderer` draws the shared scene; `--driver opengl` picks the renderer and `--direct` draws through
`SkiaDirectCanvas`.
