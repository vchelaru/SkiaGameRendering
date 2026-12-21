using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Tests.Core.ANGLE")]
// SkiaGameRendering.Stride.D3D11 needs D3D11Com.GetImmediateContext/Release directly: Stride's own
// immediate-context accessor isn't public (unlike its device), so the adapter asks the device for
// it over COM instead of reflecting a private Stride field - see SkiaStrideContext.Initialize.
[assembly: InternalsVisibleTo("SkiaGameRendering.Stride.D3D11")]
// SkiaGameRendering.Fna.WindowsDX needs D3D11Com.QueryInterface/Release/IID_ID3D11Texture2D: it reads
// the ID3D11Resource* out of an FNA3D-internal struct and sanity-checks it before use - see
// SkiaAngleBackend.CaptureTextureHandle.
[assembly: InternalsVisibleTo("SkiaGameRendering.Fna.WindowsDX")]
// The Unity adapter (unity/com.vchelaru.skiagamerendering, compiled by Unity from an asmdef of this
// name) needs D3D11Com.GetDevice/GetImmediateContext/Release: Unity exposes a texture's native
// pointer but not the device, so it asks the texture - see SkiaUnityRenderThread.
[assembly: InternalsVisibleTo("SkiaGameRendering.Unity")]
// SkiaGameRendering.Sdl3.Renderer needs D3D11Com.GetImmediateContext/Release/GetTexture2DDesc: SDL hands out its
// renderer's ID3D11Device and each texture's ID3D11Texture2D, but not the context, and the adapter checks the
// texture's format before wrapping it - see SdlD3D11Backend.
[assembly: InternalsVisibleTo("SkiaGameRendering.Sdl3.Renderer")]
