# SDL3 quickstart

For an SDL3 app that renders through an OpenGL 3.3+ context from `SDL_GL_CreateContext`. Skia draws into a
`GL_TEXTURE_2D` (`SkiaRenderTarget2D`) or straight into the bound framebuffer (`SkiaDirectCanvas`). The package calls the
native SDL3 library directly, so it works with any C# binding: [SDL3-CS](https://www.nuget.org/packages/SDL3-CS) (used by
the sample), FNA's SDL3-CS, or another. SDL_GPU and SDL_Renderer are not supported yet.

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
