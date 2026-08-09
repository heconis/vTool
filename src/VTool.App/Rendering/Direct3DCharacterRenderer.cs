using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using VTool.Infrastructure.Assets;
using VTool.Core.Models;

using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace VTool.App.Rendering;

internal readonly record struct CharacterRenderState(
    float Scale,
    float OffsetX,
    float OffsetY,
    float ReactionBrightness,
    float ReactionOffsetY,
    BackgroundMode BackgroundMode,
    Vector4 BackgroundColor);

internal readonly record struct AlphaInspection(byte BackgroundAlpha, byte CharacterAlpha)
{
    public bool Passed => BackgroundAlpha == 0 && CharacterAlpha > 0;
}

internal sealed class Direct3DCharacterRenderer : IDisposable
{
    private const string ShaderSource = """
        cbuffer Scene : register(b0)
        {
            float4 placement; // offset x, offset y, scale, reaction y
            float4 image;     // image aspect, viewport aspect, brightness, unused
            float4 background; // rgb, transparent mode
        };

        Texture2D avatarTexture : register(t0);
        SamplerState avatarSampler : register(s0);

        struct VertexOutput
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        VertexOutput VSMain(uint vertexId : SV_VertexID)
        {
            VertexOutput output;
            float2 position = float2((vertexId << 1) & 2, vertexId & 2);
            output.uv = position;
            output.position = float4(position * float2(2, -2) + float2(-1, 1), 0, 1);
            return output;
        }

        float4 PSMain(VertexOutput input) : SV_TARGET
        {
            float baseHeight = 0.82;
            float baseWidth = baseHeight * image.x / max(image.y, 0.01);
            if (baseWidth > 0.88)
            {
                baseHeight *= 0.88 / baseWidth;
                baseWidth = 0.88;
            }

            float2 size = float2(baseWidth, baseHeight) * placement.z;
            float2 center = float2(
                0.5 + placement.x,
                0.96 - size.y * 0.5 + placement.y + placement.w);
            float2 uv = (input.uv - (center - size * 0.5)) / max(size, 0.0001);
            if (any(uv < 0.0) || any(uv > 1.0))
            {
                discard;
            }

            float4 color = avatarTexture.Sample(avatarSampler, uv);
            color.rgb *= image.z;
            if (background.w < 0.5)
            {
                // Avatar textures use premultiplied RGB so transparent source colors cannot
                // bleed into scaled edges. Composite them without multiplying alpha twice.
                return float4(background.rgb * (1.0 - color.a) + color.rgb, 1.0);
            }

            return color;
        }
        """;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIFactory2 _factory;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11Buffer _constantBuffer;
    private const int AvatarTextureCacheCapacity = 8;
    private readonly Dictionary<BitmapSource, AvatarTexture> _avatarTextures =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BitmapSource, LinkedListNode<BitmapSource>> _avatarTextureUsageNodes =
        new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<BitmapSource> _avatarTextureUsage = [];
    private readonly ID3D11SamplerState _sampler;
    private AvatarTexture _currentAvatar;
    private IDXGISwapChain1? _swapChain;
    private ID3D11Texture2D? _backBuffer;
    private ID3D11RenderTargetView? _renderTarget;
    private int _width;
    private int _height;

    public Direct3DCharacterRenderer(IntPtr windowHandle, BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _factory = CreateDXGIFactory1<IDXGIFactory2>();
        var featureLevels = new[]
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
            FeatureLevel.Level_10_1,
            FeatureLevel.Level_10_0,
        };
        D3D11CreateDevice(
            null,
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            featureLevels,
            out _device,
            out _,
            out _context).CheckError();

        var vertexBytecode = Compiler.Compile(ShaderSource, "VSMain", "vTool.Character.hlsl", "vs_5_0");
        var pixelBytecode = Compiler.Compile(ShaderSource, "PSMain", "vTool.Character.hlsl", "ps_5_0");
        _vertexShader = _device.CreateVertexShader(vertexBytecode.Span);
        _pixelShader = _device.CreatePixelShader(pixelBytecode.Span);
        _constantBuffer = _device.CreateConstantBuffer<ShaderConstants>();
        _currentAvatar = GetOrCreateAvatarTexture(image);
        _sampler = _device.CreateSamplerState(new SamplerDescription(
            Filter.MinMagMipLinear,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp,
            TextureAddressMode.Clamp));

        var description = new SwapChainDescription1
        {
            Width = 1,
            Height = 1,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
        };
        _swapChain = _factory.CreateSwapChainForHwnd(_device, windowHandle, description);
        _factory.MakeWindowAssociation(windowHandle, WindowAssociationFlags.IgnoreAltEnter);
    }

    public string? LastError { get; private set; }

    public long FrameCount { get; private set; }

    public void UpdateAvatarImage(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _currentAvatar = GetOrCreateAvatarTexture(image);
    }

    public void Resize(int width, int height)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        if (_width == width && _height == height)
        {
            return;
        }

        _context.OMSetRenderTargets(Array.Empty<ID3D11RenderTargetView>());
        _renderTarget?.Dispose();
        _renderTarget = null;
        _backBuffer?.Dispose();
        _backBuffer = null;
        _swapChain!.ResizeBuffers(2, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.None);
        _backBuffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        _renderTarget = _device.CreateRenderTargetView(_backBuffer);
        _width = width;
        _height = height;
    }

    public void Render(CharacterRenderState state)
    {
        if (_renderTarget is null || _swapChain is null || _width < 1 || _height < 1)
        {
            return;
        }

        try
        {
            var clear = state.BackgroundMode == BackgroundMode.Transparent
                ? Vector4.Zero
                : new Vector4(
                    state.BackgroundColor.X,
                    state.BackgroundColor.Y,
                    state.BackgroundColor.Z,
                    1);
            _context.ClearRenderTargetView(
                _renderTarget,
                new Color4(clear.X, clear.Y, clear.Z, clear.W));
            UpdateConstants(new ShaderConstants
            {
                Placement = new Vector4(
                    state.OffsetX,
                    state.OffsetY,
                    state.Scale,
                    state.ReactionOffsetY),
                Image = new Vector4(
                    _currentAvatar.Aspect,
                    (float)_width / _height,
                    state.ReactionBrightness,
                    0),
                Background = new Vector4(
                    state.BackgroundColor.X,
                    state.BackgroundColor.Y,
                    state.BackgroundColor.Z,
                    state.BackgroundMode == BackgroundMode.Transparent ? 1 : 0),
            });
            _context.OMSetRenderTargets(_renderTarget);
            _context.RSSetViewport(0, 0, _width, _height);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            _context.VSSetShader(_vertexShader);
            _context.PSSetShader(_pixelShader);
            _context.VSSetConstantBuffer(0, _constantBuffer);
            _context.PSSetConstantBuffer(0, _constantBuffer);
            _context.PSSetShaderResource(0, _currentAvatar.View);
            _context.PSSetSampler(0, _sampler);
            _context.Draw(3, 0);
            _swapChain.Present(0, PresentFlags.None);
            FrameCount++;
            LastError = null;
        }
        catch (Exception exception)
        {
            LastError = exception.Message;
        }
    }

    public unsafe AlphaInspection? InspectAlpha()
    {
        if (_backBuffer is null || _width < 2 || _height < 2)
        {
            return null;
        }

        var description = _backBuffer.Description;
        description.Usage = ResourceUsage.Staging;
        description.BindFlags = BindFlags.None;
        description.CPUAccessFlags = CpuAccessFlags.Read;
        description.MiscFlags = ResourceOptionFlags.None;
        using var staging = _device.CreateTexture2D(description);
        _context.CopyResource(staging, _backBuffer);
        var mapped = _context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            byte minimumAlpha = byte.MaxValue;
            byte maximumAlpha = byte.MinValue;
            for (var y = 0; y < _height; y++)
            {
                var row = (byte*)mapped.DataPointer + y * mapped.RowPitch;
                for (var x = 0; x < _width; x++)
                {
                    var alpha = row[(x * 4) + 3];
                    minimumAlpha = Math.Min(minimumAlpha, alpha);
                    maximumAlpha = Math.Max(maximumAlpha, alpha);
                }
            }

            return new AlphaInspection(minimumAlpha, maximumAlpha);
        }
        finally
        {
            _context.Unmap(staging, 0);
        }
    }

    public void Dispose()
    {
        _context.ClearState();
        _renderTarget?.Dispose();
        _backBuffer?.Dispose();
        _swapChain?.Dispose();
        _sampler.Dispose();
        foreach (var avatar in _avatarTextures.Values)
        {
            avatar.Dispose();
        }
        _avatarTextures.Clear();
        _avatarTextureUsageNodes.Clear();
        _avatarTextureUsage.Clear();
        _constantBuffer.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
        _context.Dispose();
        _device.Dispose();
        _factory.Dispose();
    }

    private AvatarTexture GetOrCreateAvatarTexture(BitmapSource source)
    {
        if (_avatarTextures.TryGetValue(source, out var existing))
        {
            MarkAvatarTextureUsed(source);
            return existing;
        }

        var created = CreateAvatarTexture(source);
        _avatarTextures.Add(source, created);
        MarkAvatarTextureUsed(source);
        TrimAvatarTextureCache();
        return created;
    }

    private void MarkAvatarTextureUsed(BitmapSource source)
    {
        if (_avatarTextureUsageNodes.TryGetValue(source, out var existingNode))
        {
            _avatarTextureUsage.Remove(existingNode);
            _avatarTextureUsage.AddLast(existingNode);
            return;
        }

        var node = _avatarTextureUsage.AddLast(source);
        _avatarTextureUsageNodes.Add(source, node);
    }

    private void TrimAvatarTextureCache()
    {
        while (_avatarTextures.Count > AvatarTextureCacheCapacity)
        {
            var leastRecentlyUsed = _avatarTextureUsage.First!;
            _avatarTextureUsage.RemoveFirst();
            _avatarTextureUsageNodes.Remove(leastRecentlyUsed.Value);
            if (_avatarTextures.Remove(leastRecentlyUsed.Value, out var texture))
            {
                texture.Dispose();
            }
        }
    }

    private AvatarTexture CreateAvatarTexture(
        BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = checked(converted.PixelWidth * 4);
        var pixels = new byte[checked(stride * converted.PixelHeight)];
        converted.CopyPixels(pixels, stride, 0);
        AlphaPixelPreprocessor.PremultiplyBgra(pixels);
        var description = new Texture2DDescription
        {
            Width = (uint)converted.PixelWidth,
            Height = (uint)converted.PixelHeight,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.Write,
        };
        var texture = _device.CreateTexture2D(description);
        var mapped = _context.Map(texture, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try
        {
            for (var row = 0; row < converted.PixelHeight; row++)
            {
                Marshal.Copy(
                    pixels,
                    row * stride,
                    IntPtr.Add(mapped.DataPointer, checked(row * (int)mapped.RowPitch)),
                    stride);
            }
        }
        finally
        {
            _context.Unmap(texture, 0);
        }

        return new AvatarTexture(
            texture,
            _device.CreateShaderResourceView(texture),
            (float)converted.PixelWidth / converted.PixelHeight);
    }

    private unsafe void UpdateConstants(ShaderConstants constants)
    {
        var mapped = _context.Map(
            _constantBuffer,
            0,
            MapMode.WriteDiscard,
            Vortice.Direct3D11.MapFlags.None);
        try
        {
            *(ShaderConstants*)mapped.DataPointer = constants;
        }
        finally
        {
            _context.Unmap(_constantBuffer, 0);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShaderConstants
    {
        public Vector4 Placement;
        public Vector4 Image;
        public Vector4 Background;
    }

    private sealed record AvatarTexture(
        ID3D11Texture2D Texture,
        ID3D11ShaderResourceView View,
        float Aspect) : IDisposable
    {
        public void Dispose()
        {
            View.Dispose();
            Texture.Dispose();
        }
    }
}
