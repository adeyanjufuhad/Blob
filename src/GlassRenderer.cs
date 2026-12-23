using System.Runtime.InteropServices;

namespace BlobApp;

/// <summary>
/// Draws the glass with Direct3D 11, which every supported PC already has, so there is nothing to bundle.
/// Direct3D is called through its function tables; the numbers are each function's position in d3d11.h,
/// dxgi1_2.h and dcomp.h. Use from one thread. With no window it draws to a picture (see tests/Shots).
/// </summary>
internal sealed unsafe class GlassRenderer : IDisposable
{
    public const int MaxShapes = 16, HeaderFloats = 12, ShapeFloats = 20, FrameFloats = HeaderFloats + MaxShapes * ShapeFloats;
    private const uint Bgra = 87, ShaderInput = 8, RenderTarget = 0x20, ConstantBuffer = 4;

    private readonly IntPtr _hwnd;
    private void* _device, _context, _vs, _blurX, _blurY, _glass, _constants, _sampler;
    private void* _swap, _composition, _target, _visual;
    private void* _back, _backView;                          // what we draw to
    private void* _shot, _shotView, _halfA, _halfAIn, _halfAOut, _halfB, _halfBIn, _halfBOut; // the blurred screen
    private void* _art, _artView, _card, _cardView;
    private int _size;
    public bool Software { get; private set; }

    /// <param name="software">Pretend there is no graphics chip, to see how the slowest PCs cope.</param>
    public GlassRenderer(IntPtr hwnd, bool software = false)
    {
        _hwnd = hwnd;
        try { CreateDevice(software); }
        catch { Dispose(); throw; }
    }

    private void CreateDevice(bool software)
    {
        void* device = null, context = null;
        uint* levels = stackalloc uint[] { 0xb000, 0xa100, 0xa000 };
        const uint bgraSupport = 0x20, sdk = 7, hardware = 1, warp = 5;
        var hr = software ? -1 : D3D11CreateDevice(null, hardware, 0, bgraSupport, levels, 3, sdk, &device, null, &context);
        if (hr < 0) { Software = true; hr = D3D11CreateDevice(null, warp, 0, bgraSupport, levels, 3, sdk, &device, null, &context); }
        Check(hr);
        _device = device; _context = context;

        _vs = Shader("VS", 12);
        _blurX = Shader("BlurX", 15);
        _blurY = Shader("BlurY", 15);
        _glass = Shader("Glass", 15);

        var buffer = new BufferDesc { ByteWidth = FrameFloats * 4, BindFlags = ConstantBuffer };
        void* made;
        Check(((delegate* unmanaged[Stdcall]<void*, BufferDesc*, void*, void**, int>)Fn(_device, 3))(_device, &buffer, null, &made));
        _constants = made;
        var sampler = new SamplerDesc { Filter = 0x15, U = 3, V = 3, W = 3, MaxAnisotropy = 1, Comparison = 1, MaxLod = float.MaxValue };
        Check(((delegate* unmanaged[Stdcall]<void*, SamplerDesc*, void**, int>)Fn(_device, 23))(_device, &sampler, &made));
        _sampler = made;
    }

    /// <summary>Shaders.targets compiled these from ui/glass.hlsl when Blob was built.</summary>
    private void* Shader(string name, int create)
    {
        using var stream = (UnmanagedMemoryStream)typeof(GlassRenderer).Assembly.GetManifestResourceStream(name + ".cso")!;
        void* shader;
        Check(((delegate* unmanaged[Stdcall]<void*, void*, nuint, void*, void**, int>)Fn(_device, create))(_device, stream.PositionPointer, (nuint)stream.Length, null, &shader));
        return shader;
    }

    /// <summary>Takes the picture of the screen (32-bit, top row first) and blurs it once. Drawing then only looks it up.</summary>
    public void SetBackdrop(IntPtr pixels, int size, float scale)
    {
        if (size != _size) Resize(size);
        Update(_shot, (void*)pixels, (uint)size * 4);
        var half = (size + 1) / 2;
        Span<float> frame = stackalloc float[FrameFloats];
        frame[0] = frame[1] = 1f / half;
        frame[2] = 7 * scale / 2;
        SetConstants(frame);
        Pass(_blurX, _halfAOut, new(0, 0, half, half), _shotView);
        Pass(_blurY, _halfBOut, new(0, 0, half, half), _halfAIn);
    }

    public void SetArt(ReadOnlySpan<byte> pixels, int width, int height) => Replace(ref _art, ref _artView, pixels, width, height);
    public void SetCard(ReadOnlySpan<byte> pixels, int width, int height) => Replace(ref _card, ref _cardView, pixels, width, height);

    /// <summary>Draws one frame and, with a window, waits for the screen's next refresh.</summary>
    public void Draw(ReadOnlySpan<float> frame)
    {
        SetConstants(frame);
        float* clear = stackalloc float[4];
        ((delegate* unmanaged[Stdcall]<void*, void*, float*, void>)Fn(_context, 50))(_context, _backView, clear);
        if (frame[3] > 0) Pass(_glass, _backView, Around(frame), _halfBIn, _artView, _cardView);
        if (_swap != null) Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)Fn(_swap, 8))(_swap, 1, 0));
    }

    /// <summary>The part of the window that has anything in it. Skipping the rest matters on PCs without a graphics chip.</summary>
    private Rectangle Around(ReadOnlySpan<float> frame)
    {
        float left = _size, top = _size, right = 0, bottom = 0, shadow = 40 * frame[2];
        for (var i = 0; i < (int)frame[3]; i++)
        {
            var s = frame[(HeaderFloats + i * ShapeFloats)..];
            float w = s[2] * s[5] + shadow, h = s[3] * s[6] + shadow;
            left = Math.Min(left, s[0] - w); right = Math.Max(right, s[0] + w);
            top = Math.Min(top, s[1] - h); bottom = Math.Max(bottom, s[1] + h);
        }
        return Rectangle.Intersect(new(0, 0, _size, _size), Rectangle.FromLTRB((int)left, (int)top, (int)right + 1, (int)bottom + 1));
    }

    /// <summary>Hands temporary graphics memory back to Windows while Blob is hidden.</summary>
    public void Trim()
    {
        ((delegate* unmanaged[Stdcall]<void*, void>)Fn(_context, 110))(_context);
        void* dxgi = Query(_device, new("6007896c-3244-4afd-bf18-a6d3beda5023"));
        ((delegate* unmanaged[Stdcall]<void*, void>)Fn(dxgi, 17))(dxgi);
        Release(ref dxgi);
    }

    private void Resize(int size)
    {
        ReleaseSized();
        var half = (size + 1) / 2;
        _shot = Texture(size, size, ShaderInput); _shotView = View(_shot, 7);
        _halfA = Texture(half, half, ShaderInput | RenderTarget); _halfAIn = View(_halfA, 7); _halfAOut = View(_halfA, 9);
        _halfB = Texture(half, half, ShaderInput | RenderTarget); _halfBIn = View(_halfB, 7); _halfBOut = View(_halfB, 9);
        if (_hwnd == IntPtr.Zero) _back = Texture(size, size, RenderTarget);
        else
        {
            if (_swap == null) CreateSwapChain(size);
            else Check(((delegate* unmanaged[Stdcall]<void*, uint, uint, uint, uint, uint, int>)Fn(_swap, 13))(_swap, 2, (uint)size, (uint)size, Bgra, 0));
            var iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            void* back;
            Check(((delegate* unmanaged[Stdcall]<void*, uint, Guid*, void**, int>)Fn(_swap, 9))(_swap, 0, &iid, &back));
            _back = back;
        }
        _backView = View(_back, 9);
        _size = size;
    }

    /// <summary>A see-through surface that Windows' compositor lays over the desktop: only the glass itself covers anything.</summary>
    private void CreateSwapChain(int size)
    {
        void* dxgi = Query(_device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c")), adapter = null, factory = null, made;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Fn(dxgi, 7))(dxgi, &adapter));
            var iid = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
            Check(((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Fn(adapter, 6))(adapter, &iid, &factory));
            var desc = new SwapChainDesc { Width = (uint)size, Height = (uint)size, Format = Bgra, SampleCount = 1, Usage = 0x20, Buffers = 2, SwapEffect = 3, AlphaMode = 1 };
            Check(((delegate* unmanaged[Stdcall]<void*, void*, SwapChainDesc*, void*, void**, int>)Fn(factory, 24))(factory, _device, &desc, null, &made));
            _swap = made;
            iid = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3");
            Check(DCompositionCreateDevice(dxgi, &iid, &made)); _composition = made;
            Check(((delegate* unmanaged[Stdcall]<void*, IntPtr, int, void**, int>)Fn(_composition, 6))(_composition, _hwnd, 1, &made)); _target = made;
            Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Fn(_composition, 7))(_composition, &made)); _visual = made;
            Check(((delegate* unmanaged[Stdcall]<void*, void*, int>)Fn(_visual, 15))(_visual, _swap));
            Check(((delegate* unmanaged[Stdcall]<void*, void*, int>)Fn(_target, 3))(_target, _visual));
            Check(((delegate* unmanaged[Stdcall]<void*, int>)Fn(_composition, 3))(_composition));
        }
        finally { Release(ref factory); Release(ref adapter); Release(ref dxgi); }
    }

    private void Pass(void* shader, void* output, Rectangle area, void* a, void* b = null, void* c = null)
    {
        void** none = stackalloc void*[3];
        void** inputs = stackalloc void*[] { a, b, c };
        var constants = _constants; var sampler = _sampler;
        var view = new Viewport { X = area.X, Y = area.Y, Width = area.Width, Height = area.Height, MaxDepth = 1 };
        ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Fn(_context, 8))(_context, 0, 3, none);
        ((delegate* unmanaged[Stdcall]<void*, uint, void**, void*, void>)Fn(_context, 33))(_context, 1, &output, null);
        ((delegate* unmanaged[Stdcall]<void*, uint, Viewport*, void>)Fn(_context, 44))(_context, 1, &view);
        ((delegate* unmanaged[Stdcall]<void*, uint, void>)Fn(_context, 24))(_context, 4); // a list of triangles
        ((delegate* unmanaged[Stdcall]<void*, void*, void**, uint, void>)Fn(_context, 11))(_context, _vs, null, 0);
        ((delegate* unmanaged[Stdcall]<void*, void*, void**, uint, void>)Fn(_context, 9))(_context, shader, null, 0);
        ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Fn(_context, 16))(_context, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Fn(_context, 10))(_context, 0, 1, &sampler);
        ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Fn(_context, 8))(_context, 0, 3, inputs);
        ((delegate* unmanaged[Stdcall]<void*, uint, uint, void>)Fn(_context, 13))(_context, 3, 0);
    }

    /// <summary>Copies the last frame out as 32-bit pixels. Only the tests need this.</summary>
    public byte[] Read()
    {
        var desc = new TextureDesc { Width = (uint)_size, Height = (uint)_size, Mips = 1, Array = 1, Format = Bgra, SampleCount = 1, Usage = 3, CpuAccess = 0x20000 };
        void* staging;
        Check(((delegate* unmanaged[Stdcall]<void*, TextureDesc*, void*, void**, int>)Fn(_device, 5))(_device, &desc, null, &staging));
        ((delegate* unmanaged[Stdcall]<void*, void*, void*, void>)Fn(_context, 47))(_context, staging, _back);
        SubresourceData map;
        Check(((delegate* unmanaged[Stdcall]<void*, void*, uint, uint, uint, SubresourceData*, int>)Fn(_context, 14))(_context, staging, 0, 1, 0, &map));
        var pixels = new byte[_size * _size * 4];
        for (var y = 0; y < _size; y++) new ReadOnlySpan<byte>((byte*)map.Data + y * map.Pitch, _size * 4).CopyTo(pixels.AsSpan(y * _size * 4));
        ((delegate* unmanaged[Stdcall]<void*, void*, uint, void>)Fn(_context, 15))(_context, staging, 0);
        Release(ref staging);
        return pixels;
    }

    private void Replace(ref void* texture, ref void* view, ReadOnlySpan<byte> pixels, int width, int height)
    {
        Release(ref view); Release(ref texture);
        texture = Texture(width, height, ShaderInput);
        view = View(texture, 7);
        fixed (byte* p = pixels) Update(texture, p, (uint)width * 4);
    }

    private void* Texture(int width, int height, uint bind)
    {
        var desc = new TextureDesc { Width = (uint)width, Height = (uint)height, Mips = 1, Array = 1, Format = Bgra, SampleCount = 1, Bind = bind };
        void* made;
        Check(((delegate* unmanaged[Stdcall]<void*, TextureDesc*, void*, void**, int>)Fn(_device, 5))(_device, &desc, null, &made));
        return made;
    }

    private void* View(void* texture, int create)
    {
        void* made;
        Check(((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)Fn(_device, create))(_device, texture, null, &made));
        return made;
    }

    private void SetConstants(ReadOnlySpan<float> frame) { fixed (float* p = frame) Update(_constants, p, 0); }

    private void Update(void* resource, void* data, uint pitch) =>
        ((delegate* unmanaged[Stdcall]<void*, void*, uint, void*, void*, uint, uint, void>)Fn(_context, 48))(_context, resource, 0, null, data, pitch, 0);

    private void ReleaseSized()
    {
        if (_context != null) ((delegate* unmanaged[Stdcall]<void*, void>)Fn(_context, 110))(_context); // let go of the old surface first
        Release(ref _backView); Release(ref _back); Release(ref _shotView); Release(ref _shot);
        Release(ref _halfAIn); Release(ref _halfAOut); Release(ref _halfA); Release(ref _halfBIn); Release(ref _halfBOut); Release(ref _halfB);
        _size = 0;
    }

    public void Dispose()
    {
        ReleaseSized();
        Release(ref _artView); Release(ref _art); Release(ref _cardView); Release(ref _card);
        Release(ref _visual); Release(ref _target); Release(ref _composition); Release(ref _swap);
        Release(ref _sampler); Release(ref _constants); Release(ref _glass); Release(ref _blurY); Release(ref _blurX); Release(ref _vs);
        Release(ref _context); Release(ref _device);
    }

    private static void* Fn(void* com, int index) => (*(void***)com)[index];
    private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    private static void* Query(void* com, Guid iid)
    {
        void* found;
        Check(((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Fn(com, 0))(com, &iid, &found));
        return found;
    }

    private static void Release(ref void* com)
    {
        if (com != null) ((delegate* unmanaged[Stdcall]<void*, uint>)Fn(com, 2))(com);
        com = null;
    }

    private struct BufferDesc { public uint ByteWidth, Usage, BindFlags, CpuAccess, Misc, Stride; }
    private struct TextureDesc { public uint Width, Height, Mips, Array, Format, SampleCount, SampleQuality, Usage, Bind, CpuAccess, Misc; }
    private struct SubresourceData { public void* Data; public uint Pitch, Slice; }
    private struct SamplerDesc { public uint Filter, U, V, W; public float LodBias; public uint MaxAnisotropy, Comparison; public float B0, B1, B2, B3, MinLod, MaxLod; }
    private struct Viewport { public float X, Y, Width, Height, MinDepth, MaxDepth; }
    private struct SwapChainDesc { public uint Width, Height, Format; public int Stereo; public uint SampleCount, SampleQuality, Usage, Buffers, Scaling, SwapEffect, AlphaMode, Flags; }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(void* adapter, uint driver, nint software, uint flags, uint* levels, uint count, uint sdk, void** device, uint* level, void** context);
    [DllImport("dcomp.dll")]
    private static extern int DCompositionCreateDevice(void* dxgi, Guid* iid, void** device);
}
