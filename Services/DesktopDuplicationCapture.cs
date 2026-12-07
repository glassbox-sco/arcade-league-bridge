using System.Runtime.InteropServices;

namespace ArcadeLeagueBridge;

/// <summary>
/// GPU screen capture using the DXGI Desktop Duplication API (Windows 8+).
/// Unlike GDI BitBlt, this reads the frame the graphics card is actually scanning
/// out, so it captures fullscreen DirectX/OpenGL/Vulkan games and emulators that
/// GDI returns as solid black. This is the same API OBS "Display Capture" uses.
///
/// Implemented with raw COM vtable calls so no extra NuGet packages are needed.
/// Vtable slot numbers below follow the declaration order in dxgi.h, dxgi1_2.h
/// and d3d11.h (IUnknown occupies slots 0-2).
/// </summary>
internal static unsafe class DesktopDuplicationCapture
{
    private static readonly Guid IidDxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid IidDxgiOutput1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    private static readonly Guid IidD3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private const int DxgiErrorNotFound = unchecked((int)0x887A0002);
    private const int DxgiErrorWaitTimeout = unchecked((int)0x887A0027);
    private const uint D3D11SdkVersion = 7;
    private const int D3DDriverTypeUnknown = 0;
    private const uint DxgiFormatB8G8R8A8Unorm = 87;
    private const uint D3D11UsageStaging = 3;
    private const uint D3D11CpuAccessRead = 0x20000;
    private const uint D3D11MapRead = 1;

    private const uint RotationIdentity = 1;
    private const uint Rotation90 = 2;
    private const uint Rotation180 = 3;
    private const uint Rotation270 = 4;

    // IDXGIFactory1
    private const int SlotFactoryEnumAdapters1 = 12;
    // IDXGIAdapter
    private const int SlotAdapterEnumOutputs = 7;
    // IDXGIOutput / IDXGIOutput1
    private const int SlotOutputGetDesc = 7;
    private const int SlotOutput1DuplicateOutput = 22;
    // IDXGIOutputDuplication
    private const int SlotDuplAcquireNextFrame = 8;
    private const int SlotDuplReleaseFrame = 14;
    // ID3D11Device
    private const int SlotDeviceCreateTexture2D = 5;
    // ID3D11Texture2D
    private const int SlotTextureGetDesc = 10;
    // ID3D11DeviceContext
    private const int SlotContextMap = 14;
    private const int SlotContextUnmap = 15;
    private const int SlotContextCopyResource = 47;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DxgiOutputDesc
    {
        public fixed char DeviceName[32];
        public Rect DesktopCoordinates;
        public int AttachedToDesktop;
        public uint Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DxgiOutduplFrameInfo
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public int PointerX;
        public int PointerY;
        public int PointerVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11Texture2DDesc
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11MappedSubresource
    {
        public IntPtr Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion,
        out IntPtr device, out int featureLevel, out IntPtr immediateContext);

    /// <summary>
    /// Captures the given monitor as top-down BGRA pixels in desktop orientation.
    /// Returns false (with a reason) when duplication is unavailable, so the caller
    /// can fall back to GDI.
    /// </summary>
    public static bool TryCapture(IntPtr monitor, out int width, out int height, out byte[]? pixels, out string? failure)
    {
        width = 0;
        height = 0;
        pixels = null;
        failure = null;
        if (!OperatingSystem.IsWindows()) { failure = "Not Windows."; return false; }

        IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero, output = IntPtr.Zero, output1 = IntPtr.Zero;
        IntPtr device = IntPtr.Zero, context = IntPtr.Zero, duplication = IntPtr.Zero, staging = IntPtr.Zero;
        try
        {
            var factoryIid = IidDxgiFactory1;
            var hr = CreateDXGIFactory1(ref factoryIid, out factory);
            if (hr < 0) { failure = $"CreateDXGIFactory1 failed (0x{hr:X8})."; return false; }

            // Find the adapter + output that drive this monitor. On hybrid-GPU laptops the
            // monitor may belong to a different adapter than the default one, and
            // duplication only works with a device created on the owning adapter.
            uint rotation = RotationIdentity;
            if (!FindOutput(factory, monitor, out adapter, out output, out rotation))
            {
                failure = "No graphics output matched the game's monitor.";
                return false;
            }

            var output1Iid = IidDxgiOutput1;
            hr = QueryInterface(output, ref output1Iid, out output1);
            if (hr < 0) { failure = $"IDXGIOutput1 unavailable (0x{hr:X8})."; return false; }

            hr = D3D11CreateDevice(adapter, D3DDriverTypeUnknown, IntPtr.Zero, 0, IntPtr.Zero, 0,
                D3D11SdkVersion, out device, out _, out context);
            if (hr < 0) { failure = $"D3D11CreateDevice failed (0x{hr:X8})."; return false; }

            hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(output1, SlotOutput1DuplicateOutput))
                (output1, device, &duplication);
            if (hr < 0) { failure = $"DuplicateOutput failed (0x{hr:X8})."; return false; }

            // The first frame after DuplicateOutput normally arrives immediately with the
            // full desktop image. Keep the latest copy; stop once a real presented frame
            // has been copied, or when the screen stops changing (timeout after a copy).
            var gotFrame = false;
            D3D11Texture2DDesc textureDesc = default;
            var deadline = Environment.TickCount64 + 1500;
            while (Environment.TickCount64 < deadline)
            {
                DxgiOutduplFrameInfo info;
                IntPtr resource = IntPtr.Zero;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, DxgiOutduplFrameInfo*, IntPtr*, int>)Slot(duplication, SlotDuplAcquireNextFrame))
                    (duplication, 100, &info, &resource);
                if (hr == DxgiErrorWaitTimeout)
                {
                    if (gotFrame) break;
                    continue;
                }
                if (hr < 0) { failure = $"AcquireNextFrame failed (0x{hr:X8})."; return false; }

                IntPtr texture = IntPtr.Zero;
                try
                {
                    var textureIid = IidD3D11Texture2D;
                    hr = QueryInterface(resource, ref textureIid, out texture);
                    if (hr < 0) { failure = $"Duplicated frame is not a texture (0x{hr:X8})."; return false; }

                    if (staging == IntPtr.Zero)
                    {
                        ((delegate* unmanaged[Stdcall]<IntPtr, D3D11Texture2DDesc*, void>)Slot(texture, SlotTextureGetDesc))
                            (texture, &textureDesc);
                        if (textureDesc.Format != DxgiFormatB8G8R8A8Unorm)
                        {
                            failure = $"Unsupported desktop format {textureDesc.Format}.";
                            return false;
                        }
                        var stagingDesc = textureDesc;
                        stagingDesc.MipLevels = 1;
                        stagingDesc.ArraySize = 1;
                        stagingDesc.SampleCount = 1;
                        stagingDesc.SampleQuality = 0;
                        stagingDesc.Usage = D3D11UsageStaging;
                        stagingDesc.BindFlags = 0;
                        stagingDesc.CpuAccessFlags = D3D11CpuAccessRead;
                        stagingDesc.MiscFlags = 0;
                        IntPtr created;
                        hr = ((delegate* unmanaged[Stdcall]<IntPtr, D3D11Texture2DDesc*, IntPtr, IntPtr*, int>)Slot(device, SlotDeviceCreateTexture2D))
                            (device, &stagingDesc, IntPtr.Zero, &created);
                        if (hr < 0) { failure = $"Could not create a staging texture (0x{hr:X8})."; return false; }
                        staging = created;
                    }

                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Slot(context, SlotContextCopyResource))
                        (context, staging, texture);
                    gotFrame = true;
                }
                finally
                {
                    Release(texture);
                    Release(resource);
                    _ = ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(duplication, SlotDuplReleaseFrame))(duplication);
                }

                if (info.LastPresentTime != 0) break;
            }

            if (!gotFrame) { failure = "No frame was delivered by the graphics driver."; return false; }

            D3D11MappedSubresource mapped;
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, D3D11MappedSubresource*, int>)Slot(context, SlotContextMap))
                (context, staging, 0, D3D11MapRead, 0, &mapped);
            if (hr < 0) { failure = $"Could not read the captured frame (0x{hr:X8})."; return false; }

            var textureWidth = (int)textureDesc.Width;
            var textureHeight = (int)textureDesc.Height;
            byte[] raw;
            try
            {
                raw = new byte[checked(textureWidth * textureHeight * 4)];
                var rowBytes = textureWidth * 4;
                fixed (byte* destination = raw)
                {
                    for (var y = 0; y < textureHeight; y++)
                    {
                        Buffer.MemoryCopy(
                            (byte*)mapped.Data + (long)y * mapped.RowPitch,
                            destination + (long)y * rowBytes,
                            rowBytes, rowBytes);
                    }
                }
            }
            finally
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Slot(context, SlotContextUnmap))(context, staging, 0);
            }

            // The alpha channel of the desktop image is undefined; force it opaque.
            for (var i = 3; i < raw.Length; i += 4) raw[i] = 255;

            pixels = RotateToDesktop(raw, textureWidth, textureHeight, rotation, out width, out height);
            return true;
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            return false;
        }
        finally
        {
            Release(staging);
            Release(duplication);
            Release(context);
            Release(device);
            Release(output1);
            Release(output);
            Release(adapter);
            Release(factory);
        }
    }

    private static bool FindOutput(IntPtr factory, IntPtr monitor, out IntPtr matchedAdapter, out IntPtr matchedOutput, out uint rotation)
    {
        matchedAdapter = IntPtr.Zero;
        matchedOutput = IntPtr.Zero;
        rotation = RotationIdentity;
        for (uint adapterIndex = 0; ; adapterIndex++)
        {
            IntPtr adapter;
            var hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(factory, SlotFactoryEnumAdapters1))
                (factory, adapterIndex, &adapter);
            if (hr == DxgiErrorNotFound || hr < 0) return false;

            for (uint outputIndex = 0; ; outputIndex++)
            {
                IntPtr output;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(adapter, SlotAdapterEnumOutputs))
                    (adapter, outputIndex, &output);
                if (hr == DxgiErrorNotFound || hr < 0) break;

                DxgiOutputDesc desc;
                hr = ((delegate* unmanaged[Stdcall]<IntPtr, DxgiOutputDesc*, int>)Slot(output, SlotOutputGetDesc))
                    (output, &desc);
                if (hr >= 0 && desc.Monitor == monitor)
                {
                    matchedAdapter = adapter;
                    matchedOutput = output;
                    rotation = desc.Rotation;
                    return true;
                }
                Release(output);
            }
            Release(adapter);
        }
    }

    /// <summary>
    /// Duplication frames are delivered in the panel's native orientation. Portrait
    /// (rotated) cabinet monitors must be turned back to match what the player sees.
    /// Mapping follows Microsoft's DXGI Desktop Duplication sample.
    /// </summary>
    private static byte[] RotateToDesktop(byte[] source, int textureWidth, int textureHeight, uint rotation, out int width, out int height)
    {
        if (rotation is not (Rotation90 or Rotation180 or Rotation270))
        {
            width = textureWidth;
            height = textureHeight;
            return source;
        }

        var swap = rotation is Rotation90 or Rotation270;
        width = swap ? textureHeight : textureWidth;
        height = swap ? textureWidth : textureHeight;
        var result = new byte[source.Length];
        ReadOnlySpan<uint> src = MemoryMarshal.Cast<byte, uint>(source.AsSpan());
        Span<uint> dst = MemoryMarshal.Cast<byte, uint>(result.AsSpan());
        for (var ty = 0; ty < textureHeight; ty++)
        {
            var row = ty * textureWidth;
            for (var tx = 0; tx < textureWidth; tx++)
            {
                int dx, dy;
                switch (rotation)
                {
                    case Rotation90: dx = width - 1 - ty; dy = tx; break;
                    case Rotation270: dx = ty; dy = height - 1 - tx; break;
                    default: dx = textureWidth - 1 - tx; dy = textureHeight - 1 - ty; break;
                }
                dst[dy * width + dx] = src[row + tx];
            }
        }
        return result;
    }

    private static void* Slot(IntPtr comObject, int slot) => (*(void***)comObject)[slot];

    private static int QueryInterface(IntPtr comObject, ref Guid iid, out IntPtr result)
    {
        IntPtr value;
        int hr;
        fixed (Guid* iidPointer = &iid)
        {
            hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(comObject, 0))(comObject, iidPointer, &value);
        }
        result = hr >= 0 ? value : IntPtr.Zero;
        return hr;
    }

    private static void Release(IntPtr comObject)
    {
        if (comObject == IntPtr.Zero) return;
        _ = ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(comObject, 2))(comObject);
    }
}
