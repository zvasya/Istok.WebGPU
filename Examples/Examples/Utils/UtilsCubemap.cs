using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.Maths;
using SkiaSharp;

namespace Examples.Utils;

public static class UtilsCubemap
{
    /// From Henry J. Warren's "Hacker's Delight"
    private static float RadicalInverseVdC(uint bits)
    {
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return bits * 2.3283064365386963e-10f; // / 0x100000000
    }

    /// From http://holger.dammertz.org/stuff/notes_HammersleyOnHemisphere.html
    private static Vector2 Hammersley2d(uint i, uint n)
    {
        return new Vector2((float)i / n, RadicalInverseVdC(i));
    }

    private static Vector3 FaceCoordsToXYZ(int i, int j, int faceID, int faceSize)
    {
        float a = 2.0f * i / faceSize;
        float b = 2.0f * j / faceSize;

        return faceID switch
        {
            0 => new Vector3(-1.0f, a - 1.0f, b - 1.0f),
            1 => new Vector3(a - 1.0f, -1.0f, 1.0f - b),
            2 => new Vector3(1.0f, a - 1.0f, 1.0f - b),
            3 => new Vector3(1.0f - a, 1.0f, 1.0f - b),
            4 => new Vector3(b - 1.0f, a - 1.0f, 1.0f),
            5 => new Vector3(1.0f - b, a - 1.0f, -1.0f),
            _ => new Vector3()
        };
    }

    public static SKBitmap ConvertEquirectangularMapToCubeMapFaces(SKBitmap source)
    {
        RequireRgba16F(source);
        int faceSize = source.Width / 4;
        var result = new SKBitmap(source.Info.WithSize(faceSize, faceSize * 6));
        var sourceBytes = source.GetPixelSpan();
        var resultBytes = result.GetPixelSpan();
        ReadOnlySpan<Vector4D<Half>> halfPixels = MemoryMarshal.Cast<byte, Vector4D<Half>>(sourceBytes);
        Span<Vector4D<Half>> halfResult = MemoryMarshal.Cast<byte, Vector4D<Half>>(resultBytes);

        int sourceStride = source.RowBytes / source.BytesPerPixel;
        int resultStride = result.RowBytes / result.BytesPerPixel;

        // Projection indices for WebGPU face order (+X, -X, +Y, -Y, +Z, -Z).
        ReadOnlySpan<int> facesInGpuOrder = [3, 1, 4, 5, 2, 0];

        int clampW = source.Width - 1;
        int clampH = source.Height - 1;

        for (int face = 0; face != 6; face++)
        {
            int projectionFace = facesInGpuOrder[face];
            int faceStartRow = face * faceSize;
            bool rotate = face == 5;
            for (int y = 0; y != faceSize; y++)
            {
                for (int x = 0; x != faceSize; x++)
                {
                    int i = rotate ? faceSize - 1 - x : x;
                    int j = rotate ? faceSize - 1 - y : y;
                    Vector3 p = FaceCoordsToXYZ(i, j, projectionFace, faceSize);
                    float r = MathF.Sqrt(p.X * p.X + p.Y * p.Y);
                    float theta = MathF.Atan2(p.Y, p.X);
                    float phi = MathF.Atan2(p.Z, r);
                    // float point source coordinates
                    float uf = 2.0f * faceSize * (theta + MathF.PI) / MathF.PI;
                    float vf = 2.0f * faceSize * (MathF.PI / 2.0f - phi) / MathF.PI;
                    // 4-samples for bilinear interpolation
                    int u1 = Math.Clamp((int)MathF.Floor(uf), 0, clampW);
                    int v1 = Math.Clamp((int)MathF.Floor(vf), 0, clampH);
                    int u2 = Math.Clamp(u1 + 1, 0, clampW);
                    int v2 = Math.Clamp(v1 + 1, 0, clampH);
                    // fractional part
                    float s = uf - u1;
                    float t = vf - v1;
                    // fetch 4-samples
                    Vector4D<float> a = halfPixels[v1 * sourceStride + u1].As<float>();
                    Vector4D<float> b = halfPixels[v1 * sourceStride + u2].As<float>();
                    Vector4D<float> c = halfPixels[v2 * sourceStride + u1].As<float>();
                    Vector4D<float> d = halfPixels[v2 * sourceStride + u2].As<float>();
                    // bilinear interpolation
                    Vector4D<float> color = a * (1 - s) * (1 - t) + b * s * (1 - t) + c * (1 - s) * t + d * s * t;
                    int index = (faceStartRow + y) * resultStride + x;
                    halfResult[index] = color.As<Half>();
                }
            }
        }

        GC.KeepAlive(source);
        return result;
    }

    private static void RequireRgba16F(SKBitmap source)
    {
        if (source.ColorType != SKColorType.RgbaF16)
            throw new ArgumentException("Expected an RGBA16F bitmap.", nameof(source));
    }

    /// <summary>
    /// Converts a vertical-cross layout image into the 6 cube map faces, stacked
    /// vertically into a single image of size (faceWidth, faceHeight * 6).
    /// </summary>
    public static SKBitmap ConvertVerticalCrossToCubeMapFaces(SKBitmap source)
    {
        RequireRgba16F(source);
        int faceWidth = source.Width / 3;
        int faceHeight = source.Height / 4;

        var cubemap = new SKBitmap(source.Info.WithSize(faceWidth, faceHeight * 6));
        var pixels = source.GetPixelSpan();
        var cubePixels = cubemap.GetPixelSpan();
        int bytesPerPixel = source.BytesPerPixel;
        int sourceStride = source.RowBytes;
        int cubeStride = cubemap.RowBytes;

        /*
            ------
            | +Y |
         ----------------
         | -X | -Z | +X |
         ----------------
            | -Y |
            ------
            | +Z |
            ------
        */

        for (int face = 0; face != 6; ++face)
        {
            for (int j = 0; j != faceHeight; ++j)
            {
                for (int i = 0; i != faceWidth; ++i)
                {
                    int x = 0;
                    int y = 0;

                    switch (face)
                    {
                        // CUBE_MAP_POSITIVE_X
                        case 0:
                            x = 2 * faceWidth + i;
                            y = 1 * faceHeight + j;
                            break;

                        // CUBE_MAP_NEGATIVE_X
                        case 1:
                            x = i;
                            y = faceHeight + j;
                            break;

                        // CUBE_MAP_POSITIVE_Y
                        case 2:
                            x = 1 * faceWidth + i;
                            y = j;
                            break;

                        // CUBE_MAP_NEGATIVE_Y
                        case 3:
                            x = 1 * faceWidth + i;
                            y = 2 * faceHeight + j;
                            break;

                        // CUBE_MAP_POSITIVE_Z
                        case 4:
                            x = faceWidth + i;
                            y = faceHeight + j;
                            break;

                        // CUBE_MAP_NEGATIVE_Z
                        case 5:
                            x = 2 * faceWidth - (i + 1);
                            y = source.Height - (j + 1);
                            break;
                    }

                    var pixel = pixels.Slice(y * sourceStride + x * bytesPerPixel, bytesPerPixel);
                    pixel.CopyTo(cubePixels.Slice((face * faceHeight + j) * cubeStride + i * bytesPerPixel, bytesPerPixel));
                }
            }
        }

        GC.KeepAlive(source);
        return cubemap;
    }

    public static void ConvolveLambertian(ReadOnlySpan<Vector3> data, int srcW, int srcH, int dstW, int dstH, Span<Vector3> output, int numMonteCarloSamples)
    {
        // only equirectangular maps are supported
        if (srcW != 2 * srcH)
            return;

        Vector3[] scratch = ResizeVec3(data, srcW, srcH, dstW, dstH);
        srcW = dstW;
        srcH = dstH;

        for (int y = 0; y != dstH; y++)
        {
            Console.WriteLine($"Line {y}...");
            float theta1 = (float)y / dstH * MathF.PI;
            for (int x = 0; x != dstW; x++)
            {
                float phi1 = (float)x / dstW * MathF.Tau;
                var v1 = new Vector3(MathF.Sin(theta1) * MathF.Cos(phi1), MathF.Sin(theta1) * MathF.Sin(phi1), MathF.Cos(theta1));
                var color = Vector3.Zero;
                float weight = 0.0f;
                for (int i = 0; i != numMonteCarloSamples; i++)
                {
                    Vector2 hh = Hammersley2d((uint)i, (uint)numMonteCarloSamples);
                    int x1 = (int)MathF.Floor(hh.X * srcW);
                    int y1 = (int)MathF.Floor(hh.Y * srcH);
                    float theta2 = (float)y1 / srcH * MathF.PI;
                    float phi2 = (float)x1 / srcW * MathF.Tau;
                    var v2 = new Vector3(MathF.Sin(theta2) * MathF.Cos(phi2), MathF.Sin(theta2) * MathF.Sin(phi2), MathF.Cos(theta2));
                    float dd = MathF.Max(0.0f, Vector3.Dot(v1, v2));
                    if (dd > 0.01f)
                    {
                        color += scratch[y1 * srcW + x1] * dd;
                        weight += dd;
                    }
                }
                output[y * dstW + x] = color / weight;
            }
        }
    }

    public static void ConvolveGGX(ReadOnlySpan<Vector3> data, int srcW, int srcH, int dstW, int dstH, Span<Vector3> output, int numMonteCarloSamples)
    {
        // only equirectangular maps are supported
        if (srcW != 2 * srcH)
            return;

        Vector3[] scratch = ResizeVec3(data, srcW, srcH, dstW, dstH);
        srcW = dstW;
        srcH = dstH;

        for (int y = 0; y != dstH; y++)
        {
            Console.WriteLine($"Line {y}...");
            float theta1 = (float)y / dstH * MathF.PI;
            for (int x = 0; x != dstW; x++)
            {
                float phi1 = (float)x / dstW * MathF.Tau;
                var v1 = new Vector3(MathF.Sin(theta1) * MathF.Cos(phi1), MathF.Sin(theta1) * MathF.Sin(phi1), MathF.Cos(theta1));
                var color = Vector3.Zero;
                float weight = 0.0f;
                for (int i = 0; i != numMonteCarloSamples; i++)
                {
                    Vector2 hh = Hammersley2d((uint)i, (uint)numMonteCarloSamples);
                    int x1 = (int)MathF.Floor(hh.X * srcW);
                    int y1 = (int)MathF.Floor(hh.Y * srcH);
                    float theta2 = (float)y1 / srcH * MathF.PI;
                    float phi2 = (float)x1 / srcW * MathF.Tau;
                    var v2 = new Vector3(MathF.Sin(theta2) * MathF.Cos(phi2), MathF.Sin(theta2) * MathF.Sin(phi2), MathF.Cos(theta2));
                    float dd = MathF.Max(0.0f, Vector3.Dot(v1, v2));
                    if (dd > 0.01f)
                    {
                        color += scratch[y1 * srcW + x1] * dd;
                        weight += dd;
                    }
                }
                output[y * dstW + x] = color / weight;
            }
        }
    }

    private static Vector3[] ResizeVec3(ReadOnlySpan<Vector3> data, int srcW, int srcH, int dstW, int dstH)
    {
        if (srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0 || data.Length < checked(srcW * srcH))
            throw new ArgumentException("Expected positive dimensions and a complete source image.");

        var result = new Vector3[checked(dstW * dstH)];
        float scaleX = (float)srcW / dstW;
        float scaleY = (float)srcH / dstH;
        for (int y = 0; y < dstH; y++)
        {
            float sourceY = Math.Clamp((y + 0.5f) * scaleY - 0.5f, 0, srcH - 1);
            int y0 = (int)sourceY;
            int y1 = Math.Min(y0 + 1, srcH - 1);
            var topRow = data.Slice(y0 * srcW, srcW);
            var bottomRow = data.Slice(y1 * srcW, srcW);

            for (int x = 0; x < dstW; x++)
            {
                float sourceX = Math.Clamp((x + 0.5f) * scaleX - 0.5f, 0, srcW - 1);
                int x0 = (int)sourceX;
                int x1 = Math.Min(x0 + 1, srcW - 1);
                var top = Vector3.Lerp(topRow[x0], topRow[x1], sourceX - x0);
                var bottom = Vector3.Lerp(bottomRow[x0], bottomRow[x1], sourceX - x0);
                result[y * dstW + x] = Vector3.Lerp(top, bottom, sourceY - y0);
            }
        }
        return result;
    }
}
