using System.Runtime.CompilerServices;

namespace SkiaGameRendering.Core.ANGLE
{
    /// <summary>
    /// Raw COM vtable calls for the D3D11.1 state-swap interop in <see cref="AngleSkiaSurfaceFactory"/>.
    /// No interop library (SharpDX, Vortice, TerraFX...) on either side of this class - see that
    /// class's MAINTENANCE NOTES for why a hard PackageReference to any of them is wrong here.
    ///
    /// Vtable slot indices are derived from each interface's inheritance chain and declaration
    /// order in d3d11.h / d3d11_1.h (every COM interface starts with IUnknown's QueryInterface(0),
    /// AddRef(1), Release(2)). An off-by-one calls a neighboring method with the wrong signature,
    /// which corrupts the stack instead of failing loudly, so every index and signature here was
    /// cross-checked against github.com/terrafx/terrafx.interop.windows (headers auto-generated
    /// from the Windows SDK) before use. <c>tests/Tests.Core.ANGLE/D3D11StateSwapTests.cs</c> pins
    /// the two D3D11.1 calls against WARP.
    ///
    /// Calls are <c>unmanaged[Stdcall]</c> rather than <c>unmanaged[MemberFunction]</c> because the
    /// netstandard2.1 (Unity) build has no <c>CallConvMemberFunction</c>. COM methods are __stdcall,
    /// and the two conventions only differ for methods returning a struct by value, which none here do.
    /// </summary>
    internal static unsafe class D3D11Com
    {
        internal static readonly Guid IID_ID3D11Device1 = new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686");
        internal static readonly Guid IID_ID3D11DeviceContext1 = new("bb2c6faa-b5fb-4082-8e6b-388b8cfa90e1");
        // Used by SkiaGameRendering.Fna.WindowsDX to check a pointer it read out of an FNA3D-internal
        // struct really is a texture before ANGLE is handed it - see SkiaAngleBackend.
        internal static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        const uint D3D11_SDK_VERSION = 7;
        const int D3D_FEATURE_LEVEL_11_0 = 0xb000;
        internal const uint D3D11_CREATE_DEVICE_SINGLETHREADED = 0x1;

        /// <summary>IUnknown::QueryInterface, vtable slot 0. AddRefs on success.</summary>
        internal static IntPtr QueryInterface(IntPtr unknown, in Guid iid)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, void**, int>)(*(void***)unknown)[0];
            void* result;
            fixed (Guid* iidPtr = &iid)
            {
                int hr = fn(unknown, iidPtr, &result);
                if (hr < 0)
                    throw new InvalidOperationException($"QueryInterface({iid}) failed. HRESULT: 0x{hr:X8}");
            }
            return (IntPtr)result;
        }

        /// <summary>IUnknown::Release, vtable slot 2.</summary>
        internal static uint Release(IntPtr unknown)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(void***)unknown)[2];
            return fn(unknown);
        }

        /// <summary>
        /// ID3D11Device1::CreateDeviceContextState, vtable slot 47: IUnknown (0-2) + ID3D11Device's
        /// 40 methods (3-42) + GetImmediateContext1(43), CreateDeferredContext1(44),
        /// CreateBlendState1(45), CreateRasterizerState1(46), CreateDeviceContextState(47).
        ///
        /// Always requests feature level 11_0 and emulates ID3D11Device1 - the same fixed choice
        /// the SharpDX reflection this replaces made via <c>MakeGenericMethod(device1Type)</c>.
        /// A device created single-threaded (SDL's direct3d11 renderer, by default) refuses a state
        /// object without the matching flag (E_INVALIDARG), so the flag follows the device's.
        /// </summary>
        internal static IntPtr CreateDeviceContextState(IntPtr device1)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, int*, uint, uint, Guid*, int*, void**, int>)
                (*(void***)device1)[47];
            // D3D11_1_CREATE_DEVICE_CONTEXT_STATE_SINGLETHREADED has the value of D3D11_CREATE_DEVICE_SINGLETHREADED.
            var flags = GetCreationFlags(device1) & D3D11_CREATE_DEVICE_SINGLETHREADED;

            int featureLevel = D3D_FEATURE_LEVEL_11_0;
            var emulatedInterface = IID_ID3D11Device1;
            int chosenLevel;
            void* state;
            int hr = fn(device1, flags, &featureLevel, 1, D3D11_SDK_VERSION, &emulatedInterface, &chosenLevel, &state);
            if (hr < 0)
                throw new InvalidOperationException($"ID3D11Device1::CreateDeviceContextState failed. HRESULT: 0x{hr:X8}");
            return (IntPtr)state;
        }

        /// <summary>
        /// ID3D11DeviceContext1::SwapDeviceContextState, vtable slot 131: IUnknown (0-2) +
        /// ID3D11DeviceChild's 4 methods (3-6) + ID3D11DeviceContext's 108 methods (7-114) +
        /// ID3D11DeviceContext1's methods up to and including SwapDeviceContextState (115-131).
        /// Returns void on the native side - there is no HRESULT to check.
        /// </summary>
        internal static IntPtr SwapDeviceContextState(IntPtr context1, IntPtr newState)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void**, void>)(*(void***)context1)[131];
            void* previous;
            fn(context1, newState, &previous);
            return (IntPtr)previous;
        }

        /// <summary>
        /// ID3D11Device::GetImmediateContext, vtable slot 40: IUnknown (0-2) + ID3D11Device's first
        /// 37 methods (3-39, CreateBuffer..GetDeviceRemovedReason) + GetImmediateContext (40). Index
        /// cross-checked against github.com/terrafx/terrafx.interop.windows's ID3D11Device.cs.
        /// Returns void on the native side - there is no HRESULT to check. Per MSDN, this AddRefs
        /// the returned context - callers must Release it once done, same as any other
        /// QueryInterface-shaped result here.
        ///
        /// Added for the Stride adapter (<c>SkiaGameRendering.Stride.D3D11</c>): Stride's own immediate
        /// context accessor (<c>GraphicsDevice.NativeDeviceContext</c>) is not public, unlike
        /// <c>NativeDevice</c>, so the adapter asks the device for its context instead of reflecting
        /// a private Stride field.
        /// </summary>
        internal static IntPtr GetImmediateContext(IntPtr device)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, void**, void>)(*(void***)device)[40];
            void* context;
            fn(device, &context);
            return (IntPtr)context;
        }

        /// <summary>ID3D11Device::GetCreationFlags, vtable slot 38: the D3D11_CREATE_DEVICE_FLAG the device was created with.</summary>
        internal static uint GetCreationFlags(IntPtr device)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(void***)device)[38];
            return fn(device);
        }

        /// <summary>
        /// ID3D11DeviceChild::GetDevice, vtable slot 3: IUnknown (0-2) + GetDevice (3). Every D3D11
        /// resource is a device child. Returns void and AddRefs the device, like
        /// <see cref="GetImmediateContext"/>.
        ///
        /// Added for the Unity adapter: Unity's C# API exposes a texture's native pointer
        /// (<c>Texture.GetNativeTexturePtr</c>) but not the device, so the adapter asks the texture.
        /// </summary>
        internal static IntPtr GetDevice(IntPtr deviceChild)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, void**, void>)(*(void***)deviceChild)[3];
            void* device;
            fn(deviceChild, &device);
            return (IntPtr)device;
        }

        // --- Reading the engine's bound render target, for SkiaDirectCanvas ---

        /// <summary>D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT.</summary>
        internal const int SimultaneousRenderTargetCount = 8;

        /// <summary>
        /// ID3D11DeviceContext::OMGetRenderTargets, vtable slot 89: IUnknown (0-2) + ID3D11DeviceChild
        /// (3-6) + ID3D11DeviceContext's methods from VSSetConstantBuffers (7) through GSGetSamplers (88).
        /// Fills <paramref name="views"/> (length <see cref="SimultaneousRenderTargetCount"/>) with AddRef'd
        /// render target views, null for an empty slot. Returns void natively.
        /// </summary>
        internal static void OMGetRenderTargets(IntPtr context, IntPtr[] views)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr*, void>)(*(void***)context)[89];
            fixed (IntPtr* viewsPtr = views)
                fn(context, (uint)views.Length, viewsPtr, null);
        }

        /// <summary>
        /// ID3D11DeviceContext::OMSetRenderTargets(0, null, null), vtable slot 33: IUnknown (0-2) +
        /// ID3D11DeviceChild (3-6) + ID3D11DeviceContext's methods from VSSetConstantBuffers (7) through
        /// SetPredication (30), GSSetShaderResources (31), GSSetSamplers (32). Unbinds every render target
        /// and the depth buffer, dropping the references the context state holds on them.
        /// </summary>
        internal static void OMUnbindRenderTargets(IntPtr context)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)(*(void***)context)[33];
            fn(context, 0, null, IntPtr.Zero);
        }

        /// <summary>
        /// IDXGISwapChain::GetBuffer(0) as an ID3D11Texture2D, vtable slot 9: IUnknown (0-2) + IDXGIObject's
        /// SetPrivateData, SetPrivateDataInterface, GetPrivateData, GetParent (3-6) + IDXGIDeviceSubObject's
        /// GetDevice (7) + Present (8) + GetBuffer. AddRefs the texture.
        /// </summary>
        internal static IntPtr GetSwapChainBuffer(IntPtr swapChain)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, void**, int>)(*(void***)swapChain)[9];
            void* texture;
            var iid = IID_ID3D11Texture2D;
            int hr = fn(swapChain, 0, &iid, &texture);
            if (hr < 0)
                throw new InvalidOperationException($"IDXGISwapChain::GetBuffer failed. HRESULT: 0x{hr:X8}");
            return (IntPtr)texture;
        }

        /// <summary>
        /// ID3D11View::GetResource, vtable slot 7: IUnknown (0-2) + ID3D11DeviceChild (3-6) + GetResource.
        /// AddRefs the resource.
        /// </summary>
        internal static IntPtr GetViewResource(IntPtr view)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, void**, void>)(*(void***)view)[7];
            void* resource;
            fn(view, &resource);
            return (IntPtr)resource;
        }

        /// <summary>
        /// ID3D11RenderTargetView::GetDesc, vtable slot 8: IUnknown (0-2) + ID3D11DeviceChild (3-6) +
        /// ID3D11View::GetResource (7) + GetDesc.
        /// </summary>
        internal static RenderTargetViewDesc GetRenderTargetViewDesc(IntPtr renderTargetView)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, RenderTargetViewDesc*, void>)(*(void***)renderTargetView)[8];
            RenderTargetViewDesc desc;
            fn(renderTargetView, &desc);
            return desc;
        }

        /// <summary>
        /// ID3D11Texture2D::GetDesc, vtable slot 10: IUnknown (0-2) + ID3D11DeviceChild (3-6) +
        /// ID3D11Resource's GetType, SetEvictionPriority, GetEvictionPriority (7-9) + GetDesc.
        /// </summary>
        internal static Texture2DDesc GetTexture2DDesc(IntPtr texture2d)
        {
            var fn = (delegate* unmanaged[Stdcall]<IntPtr, Texture2DDesc*, void>)(*(void***)texture2d)[10];
            Texture2DDesc desc;
            fn(texture2d, &desc);
            return desc;
        }
    }

    /// <summary>D3D11_TEXTURE2D_DESC.</summary>
    internal struct Texture2DDesc
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public DxgiFormat Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
    }

    /// <summary>D3D11_RENDER_TARGET_VIEW_DESC: the format, the dimension, then a 12-byte union whose first field is always the mip slice (or, for a buffer, an element offset).</summary>
    internal struct RenderTargetViewDesc
    {
        public DxgiFormat Format;
        public RtvDimension ViewDimension;
        public uint MipSlice;
        public uint FirstArraySlice;
        public uint ArraySize;
    }

    /// <summary>The D3D11_RTV_DIMENSION values this library tells apart.</summary>
    internal enum RtvDimension : uint
    {
        Texture2D = 4,
        Texture2DMultisampled = 6,
    }

    /// <summary>The DXGI_FORMAT values <see cref="AngleSkiaSurfaceFactory"/> draws into directly, and their sRGB twins.</summary>
    internal enum DxgiFormat : uint
    {
        R8G8B8A8Typeless = 27,
        R8G8B8A8Unorm = 28,
        R8G8B8A8UnormSrgb = 29,
        B8G8R8A8Unorm = 87,
        B8G8R8A8Typeless = 90,
        B8G8R8A8UnormSrgb = 91,
    }
}
