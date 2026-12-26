---
name: headless-gpu-testing
description: Getting real D3D11/OpenGL contexts in CI without a GPU or window. Triggers: windows-latest has no GPU, WARP, llvmpipe, mesa-dist-win, Tests.Core.ANGLE, Tests.Core.OGL, headless rendering test.
---

# Headless GPU Testing

`Core.ANGLE` and `Core.OGL` take their D3D11/GL context from the caller, so a test can create its
own instead of needing a real GPU, a window, or a running sample - see
`tests/Tests.Core.ANGLE/WarpDevice.cs` and `AngleSkiaPixelReadbackTests.cs` for the established
D3D11 pattern.

## D3D11 - WARP

`D3D11CreateDevice` with `D3D_DRIVER_TYPE_WARP` gets Microsoft's software D3D11 rasterizer, bundled
with every Windows install (including GitHub's `windows-latest` runners) - no vendoring needed.
`WarpDevice.cs` is the reusable helper; `D3D11StateSwapTests.cs` and `AngleSkiaPixelReadbackTests.cs`
are the usage examples (a state-swap round-trip, and a full draw-then-read-pixels-back test).

## D3D12 - WARP

WARP has a D3D12 device too; `tests/Tests.Core.D3D12` and `tests/Tests.Stride.D3D12` use it
(`STRIDE_GRAPHICS_SOFTWARE_RENDERING=1` makes Stride pick it, see `WarpStrideDevice.cs`).

**WARP renders correct pixels even when resource barriers are wrong, so pixel tests cannot catch a
broken state handoff.** Only the D3D12 debug layer with GPU-based validation reports it;
`tests/Tests.Stride.D3D12/StrideD3D12BarrierValidationTests.cs` is the pattern. A resource moving
between an engine using enhanced barriers and Skia's legacy barriers must be in the COMMON layout
when it crosses (see `SkiaStrideD3D12Context`).

## OpenGL - WGL context + llvmpipe

Windows has nothing like WARP for OpenGL. `tests/Tests.Core.OGL/WglContext.cs` gets a real context
the standard way: a hidden window (created without `WS_VISIBLE`, never shown) backing a real
`wglCreateContext`. `WglFunctionLoader.cs` resolves entry points via `wglGetProcAddress`, falling
back to `GetProcAddress` on `opengl32.dll` for the pre-1.1 core functions `wglGetProcAddress` can't
resolve - watch for its failure sentinels, which are 0, 1, 2, 3 and -1, not just `NULL`.
`WglSkiaPixelReadbackTests.cs` drives the real `GlSkiaSurfaceFactory` path through it and reads
pixels back with `glReadPixels` (bound-framebuffer-relative, unlike D3D11's `CopyResource` - so the
readback has to happen before unbinding the FBO, not after).

GitHub's `windows-latest` runner has no GPU, and its default driver only exposes OpenGL 1.1 (no
FBOs) - a dev box with a real GPU exercises the WGL/loader plumbing but not that gap.
[pal1000/mesa-dist-win](https://github.com/pal1000/mesa-dist-win)'s `release-msvc` archive ships a
software rasterizer (Mesa llvmpipe, GL 4.6, full FBO support) built for exactly this. `x64/opengl32.dll`
in that archive is a thin loader - it needs `x64/libgallium_wgl.dll` (~59MB) alongside it to actually
render, which is why `master.yml`'s "Download Mesa llvmpipe and lavapipe for headless GPU tests" step
fetches them into `tests/mesa-vendor/` at CI time instead of vendoring them into the repo (too large
to check in). `tests/MesaVendor.props`, imported by every test project that ends up on a GL context,
copies them into the test output directory - conditionally, so their absence on a dev box is a silent
no-op, not a build error.

### Landmines

- **A vendored `opengl32.dll` next to the test binary is not enough by itself.** GDI's
  `ChoosePixelFormat`/`SetPixelFormat` resolve their own internal `opengl32.dll` reference
  independently of any `DllImport` in test code, and on modern Windows that resolution is hardened to
  always come from System32 - so `wglCreateContext` fails against a pixel format GDI picked from the
  real driver's tables while WGL calls go to Mesa's. The fix, `VendoredOpenGl.PreloadIfPresent`,
  exploits the one loophole: Windows reuses an already-loaded module that matches by file name
  regardless of where it came from, so explicitly `LoadLibrary`-ing the vendored DLL's full path
  *before* anything else touches `opengl32.dll` makes those later resolutions land on the same module.
  SDL loads its GL library the same way, so the DesktopGL tests need the identical call before the
  `Game` starts.
- **Mesa's gallium WGL loader prefers a D3D12-backed driver over llvmpipe whenever a D3D12 adapter is
  enumerable (WARP included), and only falls back to llvmpipe when none exists.** That makes the
  software path non-deterministic across machines, and that D3D12 driver crashes the test host on a
  laptop with an NVIDIA GPU plus an AMD iGPU. `VendoredOpenGl.PreloadIfPresent` sets
  `GALLIUM_DRIVER=llvmpipe` when it is unset and the vendored Mesa is present; `master.yml` also sets it.
- **llvmpipe and a dev box's real driver can both pass a test for a bug that only one driver has.**
  `ReusedTargetGame` (stale shared texture) passes on llvmpipe and on this dev box's own GL driver even with
  `SkiaSharedGlBackend.RefreshEngineView` disabled, so a pass there does not prove the refresh is needed.
  To run on the real driver, delete `opengl32.dll` and `libgallium_wgl.dll` from the test's output directory.
- **Mesa and NVIDIA share FBO names across shared contexts, though GL says FBOs are per context.** A test that
  relies on Skia's and the engine's FBO names colliding passes on both even when Skia frees its FBO on the
  wrong context. `tests/Shared/SkiaTeardownCheck.cs` instead checks that an engine target bound across the
  teardown still takes a clear, since a delete on the engine's context also rebinds its framebuffer.
- **`dotnet test` runs the assembly inside a vstest `testhost` process.** `AppContext.BaseDirectory`
  there is still the test assembly's own output directory (not some shared vstest install location),
  so app-local DLL probing works the same as any other .NET Core host - this was checked directly,
  not assumed.

## raylib - GLX + Xvfb on Linux, WGL + llvmpipe on Windows

`tests/Tests.Raylib.OGL` opens a real (hidden) raylib window. `master.yml`'s `raylib-linux` job runs
the project directly (`dotnet test tests/Tests.Raylib.OGL/Tests.Raylib.OGL.csproj`, not through
`Tests.proj`) under `xvfb-run`, with `LIBGL_ALWAYS_SOFTWARE=1`/`GALLIUM_DRIVER=llvmpipe` forcing Mesa's
software path - `ubuntu-latest` ships Mesa already. On Windows it goes through `Tests.proj` like the
other OpenGL projects, on the vendored Mesa from `MesaVendor.props` and `VendoredOpenGl.PreloadIfPresent`
(called before `InitWindow`; GLFW loads `opengl32.dll` the way SDL does).

- `RaylibGoldenImageTests` is Linux-only (`LinuxOnlyFactAttribute`): it exercises `SkiaRaylibContext`'s
  GLX path (`Glx.cs`) and compares against a golden rendered on Linux llvmpipe.
- `RaylibOnScreenOrientationTests` runs on both. **The golden test reads the texture back, so it cannot
  see a vertical flip on screen**; this one composites with `End()` and reads the window framebuffer
  with `LoadImageFromScreen`. Call `Rlgl.DrawRenderBatchActive()` first, or the read is all black
  (`DrawTexture` is still queued in raylib's batch). `TopLeft` in `SkiaRaylibContext.CreateSurface` is
  what it guards.

## Vulkan - lavapipe

`tests/Tests.Core.VK/VulkanTestDevice.cs` creates a real, minimal `VkInstance`/`VkPhysicalDevice`/
`VkDevice`/`VkQueue` via raw P/Invoke against the system Vulkan loader (`VulkanTestNative.cs`) - no
validation layers, no extensions. `VkSkiaPixelReadbackTests.cs` allocates a host-owned `VkImage`,
wraps it with `SkiaGameRendering.Core.VK`'s `VkSkiaSurfaceFactory`, draws, then reads it back via a
staging-buffer copy. Same shape as the WARP/WGL tests above, one Vulkan analog down.

Unlike WARP, Windows has no first-party software Vulkan implementation, and unlike WGL, there is no
baseline driver to fall back to at all - a Vulkan-less machine enumerates zero physical devices and
the test just fails (no graceful skip). Mesa lavapipe (`vulkan_lvp.dll` + `lvp_icd.x86_64.json`) plays
the same role llvmpipe plays for GL, from the exact same
[pal1000/mesa-dist-win](https://github.com/pal1000/mesa-dist-win) `release-msvc` archive already used
above (`x64/lvp_icd.x86_64.json`, `x64/vulkan_lvp.dll`) - confirmed by downloading the archive and
running the real test against it that, unlike the GL path, it's self-contained: no
`libgallium_wgl.dll` dependency needed. They come down in the same `master.yml` download step as the
GL pair, into `tests/mesa-vendor/`.

**`VK_ICD_FILENAMES` does not work on `windows-latest` - use the registry instead.** The obvious
approach (point `VK_ICD_FILENAMES` at the vendored json's absolute path, the Vulkan equivalent of
`GALLIUM_DRIVER=llvmpipe`) fails silently: `windows-latest` runs its steps as an elevated
(administrator) process, and the Vulkan loader deliberately ignores `VK_ICD_FILENAMES` - along with
`VK_DRIVER_FILES`, `VK_ADD_DRIVER_FILES`, and the layer-path variables - for elevated processes. This
is documented Vulkan-Loader anti-privilege-escalation hardening (an elevated process trusting an
unprivileged env var to load an arbitrary DLL would be an escalation vector), not a bug, and it gives
no build-time warning - `vkCreateInstance` just returns `VK_ERROR_INCOMPATIBLE_DRIVER` (-9) as if no
driver existed at all. Confirmed directly against the runner (not assumed) via a temporary
`VK_LOADER_DEBUG=all` diagnostic step, which logged `Loader is running with elevated permissions.
Environment variable VK_ICD_FILENAMES will be ignored`, immediately followed by `Registry lookup
failed to get ICD manifest files. Possibly missing Vulkan driver?` and `Found no drivers!`. The
registry-based driver-registration path is exempt (writing `HKLM` already requires admin, so the
loader trusts it - the same mechanism a real GPU driver installer uses), so `master.yml`'s "Register
Mesa lavapipe as a Vulkan ICD" step writes the vendored json's absolute path as a `DWORD 0` value
under `HKLM:\SOFTWARE\Khronos\Vulkan\Drivers` instead of setting an environment variable. No
conditional MSBuild copy is needed the way `MesaVendor.props` does for the GL DLLs: the ICD
json's `library_path` (`.\vulkan_lvp.dll`) resolves relative to the json itself, not to the test
binary's output directory. Locally, with no registry entry added, the test just uses whatever real
Vulkan driver is already on the machine.

**Stride's own Vulkan device goes through the same loader, so one ICD registration covers it too.**
`GraphicsDevice.New()` enumerates adapters through the standard loader rather than its own logic, so
the lavapipe registry entry `master.yml` writes for `Tests.Core.VK` also gets `Tests.Stride.VK` a
device - no extra CI wiring. Stride requires Vulkan 1.3: a dev box on an older driver fails device
creation outright (`NotSupportedException`, no graceful skip), so those tests need vendored lavapipe
locally as well.

**Linux CI coverage does not exist for this or for Core.OGL.** The only job running
`dotnet test tests/Tests.proj` is `desktop-and-core` on `windows-latest`; the `ubuntu-latest` job
(`webgl-functional`) is a Playwright suite unrelated to either, and `raylib-linux` (see the GLX
section above) runs a single project directly rather than through `Tests.proj`. `apt-get install
mesa-vulkan-drivers` installing `lvp_icd.x86_64.json` under `/usr/share/vulkan/icd.d/` would be the
Linux equivalent if a Core.VK Linux test job is ever added, but this is unverified - no such job
runs today.

### Landmines

- **Skia's Vulkan backend unconditionally requires BOTH `VK_IMAGE_USAGE_TRANSFER_SRC_BIT` and
  `VK_IMAGE_USAGE_TRANSFER_DST_BIT` on any wrapped image, texture or render target, regardless of
  whether the host ever uses them** (`check_image_info` in Skia's `GrVkGpu.cpp`) - omit either and
  `SKSurface.Create` just returns `null`, with nothing indicating which check failed. `GRContext`
  creation, `GetMaxSurfaceSampleCount`, and a fully Skia-managed (non-wrapped) Vulkan surface all
  still work fine in this state, which rules out most other causes before this one. No Vulkan
  validation layer was available on the dev box that found this, so tracing the actual Skia source
  (`GrVkGpu.cpp`'s `check_image_info`/`check_rt_image_info`) was the only way to find it -
  `VkSkiaSurfaceFactory.CreateTextureState` now checks for both bits itself and throws a specific
  `ArgumentException` instead of letting a caller hit the opaque `SKSurface.Create` failure.
- **SkiaSharp 3.119.4 has no way to query or steer the `VkImageLayout` Skia leaves a wrapped image in
  after a draw.** No `gr_backendrendertarget_get_vk_imageinfo` native entry point (unlike the GL path)
  and no `GrBackendSurfaceMutableState` binding either - verified by listing the actual `SkiaApi`
  P/Invoke surface, not assumed. See `VkSkiaSurfaceFactory.EndDraw`'s doc comment for the resulting
  design: the post-draw layout is a documented ASSUMPTION (`VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL`
  for a color-attachment image), not a value this library can report back.
- **A P/Invoke array-of-struct parameter (e.g. `VkQueueFamilyProperties[]`) needs an explicit
  `[In, Out]` attribute to round-trip through `vkGetPhysicalDeviceQueueFamilyProperties`.** Without
  it, the call appears to succeed (no exception, correct count) but every element comes back zeroed -
  the native writes never make it back into the managed array. An `IntPtr[]` (as used for
  `vkEnumeratePhysicalDevices`) round-trips fine without the attribute; a custom struct array does not.
- **Lavapipe, like WARP, renders correct pixels with wrong image layouts, so pixel tests cannot catch a
  broken handoff.** Only `VK_LAYER_KHRONOS_validation` reports it;
  `tests/Tests.Stride.VK/StrideVulkanLayoutValidationTests.cs` is the pattern, and skips when the layer
  is absent unless `SKIAGAMERENDERING_REQUIRE_VK_VALIDATION=1` (CI sets it). On a dev box the Vulkan
  SDK installs without admin via
  `vulkansdk.exe --root <dir> --accept-licenses --default-answer --confirm-command install copy_only=1`;
  then set `VK_ADD_LAYER_PATH=<dir>\Bin`. CI runs elevated, so `master.yml` registers the layer under
  `HKLM\SOFTWARE\Khronos\Vulkan\ExplicitLayers` instead, like lavapipe.
- **A Vulkan test project that creates an instance per test must not run test classes in parallel.** The loader's
  `vkGetDeviceProcAddr` walks every instance's device list (`loader_get_icd_and_device`), so a device being created
  on one thread while another thread destroys its instance segfaults the test host inside `libvulkan`, with no
  validation message and no test result. Link `tests/Shared/VulkanTestParallelism.cs` into the project.

## Metal - the real device

`tests/Tests.Core.Metal/MetalTestDevice.cs` uses `MTLCreateSystemDefaultDevice`; `macos-latest` has
a virtualized Metal device, so nothing is vendored. It runs in `master.yml`'s `metal-macos` job
and skips elsewhere via `MacOnlyFactAttribute`.

## Godot - a real window or nothing

Godot's `--headless` gives the dummy driver, so `src/SkiaGameRendering.Godot`
has no in-process GPU test. `tests/Tests.Godot/GodotSampleTests.cs` launches
the binary named by `GODOT_BIN` against `samples/Sample.Godot` once per
rendering driver and skips without it; `master.yml` runs it on Windows (vulkan, d3d12), Linux
(vulkan under validation, opengl3) and macOS (metal).

`GodotExportTests.cs` in the same project exports the sample as a release build against the packed NuGet and
runs the result, which is the only check that native libraries reach an exported game.
`eng/setup-godot-export.sh` packs the NuGets and installs the export template first.

Godot's `--gpu-validation` on d3d12 turns on the plain D3D12 debug layer but prints none of its
messages; `samples/Sample.Godot/D3D12DebugMessages.cs` reads the layer's `ID3D12InfoQueue` from
Godot's device instead. GPU-based validation is not usable with Godot: its renderers fail
root-signature creation (E_OUTOFMEMORY) under it.

## Engine glue - headless GraphicsDevice

MonoGame and KNI both build a WindowsDX `GraphicsDevice` from a bare window handle, with no `Game`
and no game loop - `tests/Shared/HeadlessGraphicsDevice.cs` over `tests/Shared/HiddenWindow.cs`
(created without `WS_VISIBLE`, never shown, and what `WglContext` runs on too).
`tests/Shared/EngineSkiaGolden.cs` draws `GoldenScene` through `SkiaRenderTarget2D` and reads it back
with the engine's own `GetData`, so one file serves both engines.

Both engines can be asked for a WARP device, so these goldens need no environment gate. The knob sits
in a different place in each - `GraphicsAdapter.UseDriverType` (MonoGame) against
`PresentationParameters.UseDriverType` (KNI) - which is why
`HeadlessGraphicsDevice.PinToSoftwareRasterizer` is a partial method each test project implements.

DesktopGL has no such shortcut: MonoGame's GL `PlatformSetup` takes its context from
`SdlGameWindow.Instance`, which only a running `Game` creates. So `tests/Shared/OneFrameGame.cs` pays
for a real game loop, running `Game.RunOneFrame()` and reading back inside `Draw`, on llvmpipe. Skia
resources have to be created and disposed inside that one frame - the backend's `GRContext` belongs
to the GL context the window owns and cannot outlive it. **Every game in a test process must run on
the same thread:** MonoGame fixes its UI thread once per process and throws `NoSuitableGraphicsDeviceException`
("Operation not called on UI thread") on any other, so `OneFrameGame.Render` queues all games onto one
dedicated thread. That thread is not the process main thread, which macOS's SDL requires, so these tests only run on Windows.

**FNA3D's OpenGL readbacks have two quirks of their own, both reproduced with no Skia drawing.**
`GetBackBufferData` with a rectangle takes its Y from the bottom, and `GetData` on a multisampled
target just unbound can read the multisampled FBO and fail with `GL_INVALID_OPERATION`.
`tests/Tests.Fna.OGL/FnaOglDirectDrawTests.cs` shows the workarounds.

## Per-frame leak checks

`tests/Shared/FrameLeakCheck.cs` (and `EngineFrameLeak.cs` for MonoGame/KNI/FNA) warms up, then
compares two equal frame windows: private memory, handles, and exact reference counts where the API
exposes them. `SKIAGAMERENDERING_LEAK_FRAMES=N` runs longer windows locally. The leak tests share one
xUnit collection that runs after the parallel tests, so other devices can't move the numbers.

- **Stride grows ~240 KB a frame on its own without `GraphicsDevice.Begin/End` each frame**, with no
  Skia code running. A leak harness must call them, the way a `Game` does.
- **Vulkan and D3D12 grow when the CPU never waits for the GPU**, because Skia keeps queuing work.
  That's a harness artifact, not a leak; wait for the GPU every few frames.

## MonoGame native samples (WindowsDX12, DesktopVK)

`master.yml`'s `monogame-native-windows` job runs each sample's `--smoke-test` (`samples/Sample.MonoGame.DesktopGL/Game1.cs`) with a per-frame leak check, and under the validation layer: Khronos for Vulkan, and for D3D12 the debug layer `samples/Sample.MonoGame.WindowsDX12/D3D12DebugLayer.cs` turns on (windows-latest has Graphics Tools). **MonoGame's `GetBackBufferData` hangs the next frame on lavapipe**, so the DesktopVK run reads Skia's own surface with `SkiaRenderTarget2D.ReadPixels` mid-draw instead, which leaves the image in `TRANSFER_SRC_OPTIMAL` (a read-back target is only good for the rest of that frame).

## KNI WebGL - Playwright against the samples

`tests/Tests.Kni.WebGL` drives `Sample.Kni.WebGL` and `Sample.Gum.Kni.WebGL` in Chromium (four device pixel
ratios), Firefox and WebKit, in `master.yml`'s `webgl-functional` job. `tests/direct-layout.js` and
`scene-direct.spec.js` show the pattern: the sample draws known squares, and the test reads canvas pixels
inside a `requestAnimationFrame` that runs after the sample's own draw.

- **KNI clears the back buffer on `SetRenderTarget(null)`** (the default `DiscardContents` usage, to purple 68,34,136), so
  a frame that draws render targets after back-buffer content loses the content. Draw the targets first.
- **Playwright's Firefox does not launch on the Windows dev box** (`spawn UNKNOWN`) and its WebKit does not start the
  sample there, so CI is the only Playwright check of those two. Stock Firefox runs the same checks over WebDriver BiDi
  (`firefox.exe --remote-debugging-port=N -headless`, then `script.evaluate`).

## Native crashes

**A native crash in the test host leaves a managed stack that stops at the P/Invoke.** The Windows
Application event log's "Application Error" entry names the faulting module and offset (e.g.
`libGLESv2.dll+0x2B973A`), which is what actually locates the crash.

## Golden images

`tests/Shared/GoldenScene.cs` (one scene, drawn by every backend) and `tests/Shared/GoldenImage.cs`
(tolerance comparison against a checked-in PNG in each test project's `goldens/`) are linked into
every project that renders the scene, the way `EngineReflectionPin.cs` is. A failing run writes the render and
a magenta diff to `golden-failures/` next to the test binary, which `master.yml` uploads as an
artifact. `SKIAGAMERENDERING_UPDATE_GOLDENS=1` rewrites a golden instead of comparing, and fails the
test so the update cannot read as a pass.

### Landmines

- **An OpenGL or Vulkan golden is only valid if Mesa rendered it.** Those backends use whatever
  driver the machine has, so one generated on a dev box's GPU will not match CI. They compare only
  when `SKIAGAMERENDERING_PINNED_RASTERIZER=1` (set in `master.yml`) and otherwise check the render's
  orientation alone; regenerating locally means copying Mesa into `tests/mesa-vendor/` first and
  running under `GALLIUM_DRIVER=llvmpipe` or `VK_ICD_FILENAMES`. The WindowsDX goldens need no gate,
  since those tests pin themselves to WARP.
- **`VK_ICD_FILENAMES` works on a dev box**, the mirror of the elevated-CI case above: an unelevated
  shell is exactly what the Vulkan loader still honors it for.
