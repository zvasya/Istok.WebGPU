using Istok.WebGPU;
using Istok.WebGPU.LowLevel;
using SkiaSharp;

namespace Examples.Utils;

internal static class TextureBitmap
{
    public static SKBitmap Decode(byte[] encoded) => Decode(encoded, SKColorType.Rgba8888);

    public static SKBitmap DecodeRgba16F(byte[] encoded) => Decode(encoded, SKColorType.RgbaF16);

    private static SKBitmap Decode(byte[] encoded, SKColorType colorType)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Unsupported texture image.");
        // Keep the source channel values and straight alpha. The WebGPU format controls sRGB sampling.
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, colorType, SKAlphaType.Unpremul);
        return SKBitmap.Decode(codec, info) ?? throw new InvalidDataException("Could not decode the texture image.");
    }

    public static SKBitmap CreateSolid(SKColor color)
    {
        var bitmap = new SKBitmap(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(color);
        return bitmap;
    }

    public static unsafe void UploadRgba8(GPUDevice device, GPUTexture texture, SKBitmap bitmap)
    {
        device.Queue.WriteTexture(
            new WGPUTexelCopyTextureInfo { texture = texture, aspect = WGPUTextureAspect.All },
            (void*)bitmap.GetPixels(out var size), (nuint)size,
            new WGPUTexelCopyBufferLayout { bytesPerRow = (uint)bitmap.RowBytes, rowsPerImage = (uint)bitmap.Height },
            new WGPUExtent3D { width = (uint)bitmap.Width, height = (uint)bitmap.Height, depthOrArrayLayers = 1 });
        GC.KeepAlive(bitmap);
    }
}
