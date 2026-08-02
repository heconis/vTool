using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace VTool.TechnicalSpike;

internal readonly record struct RenderState(
    float AudioLevel,
    float Time,
    float Scale,
    float OffsetX,
    float OffsetY);

internal readonly record struct AlphaInspection(
    byte BackgroundAlpha,
    byte CharacterAlpha,
    int ContentWidth,
    int ContentHeight,
    double ContentAspectRatio,
    double WidthCoverage,
    double HeightCoverage)
{
    public bool Passed => BackgroundAlpha == 0
        && CharacterAlpha > 0
        && WidthCoverage is > 0.1 and < 0.9
        && HeightCoverage is > 0.2 and < 0.95
        && ContentAspectRatio is > 0.4 and < 1.5;
}

internal sealed class Direct3DOutputRenderer : IDisposable
{
    private const string ShaderSource = """
        cbuffer Scene : register(b0)
        {
            float4 animation; // audio level, time, scale, aspect
            float4 placement; // x, y, unused, unused
        };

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

        float ellipse(float2 position, float2 center, float2 radius)
        {
            return length((position - center) / radius) - 1.0;
        }

        float coverage(float distance)
        {
            return 1.0 - smoothstep(-0.012, 0.012, distance);
        }

        float4 over(float4 below, float4 above)
        {
            float alpha = above.a + below.a * (1.0 - above.a);
            float3 rgb = above.rgb * above.a + below.rgb * below.a * (1.0 - above.a);
            return alpha > 0.0 ? float4(rgb / alpha, alpha) : 0.0;
        }

        float4 PSMain(VertexOutput input) : SV_TARGET
        {
            float aspect = max(animation.w, 0.01);
            float2 location = input.uv - float2(0.5, 0.5);
            location.x *= aspect;
            location -= float2(placement.x * aspect, placement.y);
            location /= max(animation.z, 0.05);

            float bounce = sin(animation.y * 5.0) * (0.008 + animation.x * 0.025);
            location.y += bounce;

            float4 color = float4(0, 0, 0, 0);
            float body = coverage(ellipse(location, float2(0, 0.31), float2(0.25, 0.34)));
            color = over(color, float4(0.19, 0.67, 0.86, body));

            float head = coverage(ellipse(location, float2(0, -0.10), float2(0.29, 0.31)));
            color = over(color, float4(1.0, 0.84, 0.69, head));

            float hair = coverage(ellipse(location, float2(0, -0.22), float2(0.30, 0.23)));
            color = over(color, float4(0.17, 0.25, 0.34, hair));

            float face = coverage(ellipse(location, float2(0, -0.07), float2(0.25, 0.25)));
            color = over(color, float4(1.0, 0.84, 0.69, face));

            float leftEye = coverage(ellipse(location, float2(-0.095, -0.10), float2(0.025, 0.035)));
            float rightEye = coverage(ellipse(location, float2(0.095, -0.10), float2(0.025, 0.035)));
            color = over(color, float4(0.09, 0.12, 0.16, max(leftEye, rightEye)));

            float mouthHeight = 0.014 + animation.x * 0.07;
            float mouth = coverage(ellipse(location, float2(0, 0.025), float2(0.055, mouthHeight)));
            color = over(color, float4(0.45, 0.08, 0.12, mouth));
            return color;
        }
        """;

    private readonly nint _windowHandle;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGIFactory2 _factory;
    private readonly ID3D11VertexShader _vertexShader;
    private readonly ID3D11PixelShader _pixelShader;
    private readonly ID3D11Buffer _constantBuffer;
    private IDXGISwapChain1? _swapChain;
    private ID3D11Texture2D? _backBuffer;
    private ID3D11RenderTargetView? _renderTarget;
    private int _width;
    private int _height;

    public Direct3DOutputRenderer(nint windowHandle)
    {
        _windowHandle = windowHandle;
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

        using var dxgiDevice = _device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        using var adapter1 = adapter.QueryInterface<IDXGIAdapter1>();
        AdapterName = adapter1.Description1.Description;

        var vertexBytecode = Compiler.Compile(ShaderSource, "VSMain", "vTool.ProceduralAvatar.hlsl", "vs_5_0");
        var pixelBytecode = Compiler.Compile(ShaderSource, "PSMain", "vTool.ProceduralAvatar.hlsl", "ps_5_0");
        _vertexShader = _device.CreateVertexShader(vertexBytecode.Span);
        _pixelShader = _device.CreatePixelShader(pixelBytecode.Span);
        _constantBuffer = _device.CreateConstantBuffer<ShaderConstants>();
    }

    public long FrameCount { get; private set; }

    public string? LastError { get; private set; }

    public string AdapterName { get; }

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

        if (_swapChain is null)
        {
            var description = new SwapChainDescription1
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = Format.B8G8R8A8_UNorm,
                Stereo = false,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore,
            };
            _swapChain = _factory.CreateSwapChainForHwnd(_device, _windowHandle, description);
            _factory.MakeWindowAssociation(_windowHandle, WindowAssociationFlags.IgnoreAltEnter);
        }
        else
        {
            _swapChain.ResizeBuffers(2, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.None);
        }

        _backBuffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        _renderTarget = _device.CreateRenderTargetView(_backBuffer);
        _width = width;
        _height = height;
    }

    public void Render(RenderState state)
    {
        if (_swapChain is null || _renderTarget is null)
        {
            return;
        }

        try
        {
            var constants = new ShaderConstants
            {
                Animation = new Vector4(state.AudioLevel, state.Time, state.Scale, (float)_width / _height),
                Placement = new Vector4(state.OffsetX, state.OffsetY, 0, 0),
            };
            UpdateConstants(constants);
            _context.OMSetRenderTargets(_renderTarget);
            _context.RSSetViewport(0, 0, _width, _height);
            _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            _context.VSSetShader(_vertexShader);
            _context.PSSetShader(_pixelShader);
            _context.VSSetConstantBuffer(0, _constantBuffer);
            _context.PSSetConstantBuffer(0, _constantBuffer);
            _context.Draw(3, 0);
            // The WPF dispatcher already paces this loop. Waiting for another v-sync here
            // turns a nominal 16 ms timer into roughly 32 ms on a 60 Hz display.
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
        if (_backBuffer is null || _width < 1 || _height < 1)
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
            var backgroundAlpha = Marshal.ReadByte(mapped.DataPointer, 3);
            var centerOffset = checked((int)((_height / 2 * mapped.RowPitch) + (_width / 2 * 4) + 3));
            var characterAlpha = Marshal.ReadByte(mapped.DataPointer, centerOffset);
            var left = _width;
            var top = _height;
            var right = -1;
            var bottom = -1;

            for (var y = 0; y < _height; y++)
            {
                var row = (byte*)mapped.DataPointer + (y * mapped.RowPitch);
                for (var x = 0; x < _width; x++)
                {
                    if (row[(x * 4) + 3] <= 8)
                    {
                        continue;
                    }

                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }

            var contentWidth = right >= left ? right - left + 1 : 0;
            var contentHeight = bottom >= top ? bottom - top + 1 : 0;
            return new AlphaInspection(
                backgroundAlpha,
                characterAlpha,
                contentWidth,
                contentHeight,
                contentHeight == 0 ? 0 : Math.Round((double)contentWidth / contentHeight, 3),
                Math.Round((double)contentWidth / _width, 3),
                Math.Round((double)contentHeight / _height, 3));
        }
        finally
        {
            _context.Unmap(staging, 0);
        }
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

    public void Dispose()
    {
        _context.ClearState();
        _renderTarget?.Dispose();
        _backBuffer?.Dispose();
        _swapChain?.Dispose();
        _constantBuffer.Dispose();
        _pixelShader.Dispose();
        _vertexShader.Dispose();
        _context.Dispose();
        _device.Dispose();
        _factory.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShaderConstants
    {
        public Vector4 Animation;
        public Vector4 Placement;
    }
}
