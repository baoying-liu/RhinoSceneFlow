using StbImageSharp;
using StbImageWriteSharp;
using DecodeComponents = StbImageSharp.ColorComponents;
using EncodeComponents = StbImageWriteSharp.ColorComponents;

namespace RhinoSceneFlow.Core;

/// <summary>Decode straight RGBA from disk and write RGB or RGBA PNGs without a display backend.</summary>
public static class RasterFile
{
    public static (int Width, int Height) Dimensions(string path)
    {
        using var file = File.OpenRead(path);
        var header = Header(file);
        return (header.Width, header.Height);
    }

    public static RgbaTexture Read(string path, int maxSide, string? sizeError = null)
    {
        using var stream = File.OpenRead(path);
        var header = Header(stream);
        if (header.Width > maxSide || header.Height > maxSide)
            throw new InvalidDataException(sizeError ?? $"Image dimensions exceed {maxSide} pixels.");

        try
        {
            var image = ImageResult.FromStream(stream, DecodeComponents.RedGreenBlueAlpha);
            return new(image.Width, image.Height, image.Data);
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException("Unable to decode image pixels.", error);
        }
    }

    public static void WritePng(Stream stream, int width, int height, byte[] pixels, bool alpha = true)
    {
        var components = alpha ? EncodeComponents.RedGreenBlueAlpha : EncodeComponents.RedGreenBlue;
        new ImageWriter().WritePng(pixels, width, height, components, stream);
    }

    public static void WriteCropPng(Stream stream, RgbaTexture image, int left, int top, int width, int height)
    {
        int stride = width * 4;
        var pixels = new byte[height * stride];
        for (int y = 0; y < height; y++)
            Array.Copy(image.Pixels, ((top + y) * image.Width + left) * 4, pixels, y * stride, stride);
        WritePng(stream, width, height, pixels);
    }

    private static ImageInfo Header(Stream stream)
    {
        var header = ImageInfo.FromStream(stream);
        stream.Position = 0;
        return header is { Width: > 0, Height: > 0 } image ? image : throw new InvalidDataException("Unable to read image dimensions.");
    }
}
