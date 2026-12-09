namespace RhinoSceneFlow.Core;

/// <summary>Composites coverage from independent direct light masks using the same opacity union as PSD.</summary>
public sealed class ShadowMaskTile(int width, int height, IPsdImage? sun, byte[]? native, byte[]? cutouts) : IPsdImage
{
    private static readonly ColorGroup[] Color = [new("Shadow", new(90, 90, 90))];

    public int Width => width;
    public int Height => height;
    public IReadOnlyList<ColorGroup> Groups => Color;

    public byte LayerAlpha(int group, int x, int y)
    {
        int index = y * width + x;
        int a = sun?.CompositeChannel(3, x, y) ?? 0;
        if (native is { Length: > 0 }) a = Union(a, native[index]);
        if (cutouts is { Length: > 0 }) a = Union(a, cutouts[index]);
        return (byte)a;
    }

    public byte CompositeChannel(int channel, int x, int y) => channel == 3 ? LayerAlpha(0, x, y) : (byte)90;

    public IReadOnlyList<LayerBounds> GetVisibleLayers(CancellationToken cancellation = default)
    {
        int left = width, top = height, right = 0, bottom = 0;
        for (int y = 0; y < height; y++)
        {
            cancellation.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                if (LayerAlpha(0, x, y) == 0) continue;
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }
        return right > left ? [new(0, left, top, right, bottom)] : [];
    }

    private static int Union(int a, int b) => a + ((255 - a) * b + 127) / 255;
}
