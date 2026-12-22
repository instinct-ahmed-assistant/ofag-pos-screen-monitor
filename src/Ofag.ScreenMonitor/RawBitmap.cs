namespace Ofag.ScreenMonitor;

/// <summary>
/// A 32-bit BGRA bitmap held in managed memory. Deliberately not System.Drawing: the
/// recorder must run with no extra dependency and its masking maths must be testable
/// without a display. Pixels are top-down, stride = Width * 4, byte order B,G,R,A.
/// </summary>
public sealed class RawBitmap
{
    public RawBitmap(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "bitmap must have a positive size");
        Width = width;
        Height = height;
        Pixels = new byte[checked(width * 4 * height)];
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;
    public byte[] Pixels { get; }

    public static RawBitmap FromBgra(byte[] source, int width, int height, int sourceStride)
    {
        var bmp = new RawBitmap(width, height);
        if (sourceStride == bmp.Stride)
        {
            Buffer.BlockCopy(source, 0, bmp.Pixels, 0, bmp.Pixels.Length);
            return bmp;
        }
        for (var y = 0; y < height; y++)
            Buffer.BlockCopy(source, y * sourceStride, bmp.Pixels, y * bmp.Stride, bmp.Stride);
        return bmp;
    }

    public RawBitmap Clone()
    {
        var copy = new RawBitmap(Width, Height);
        Buffer.BlockCopy(Pixels, 0, copy.Pixels, 0, Pixels.Length);
        return copy;
    }

    /// <summary>Paints a solid rectangle. Coordinates are clipped to the bitmap.</summary>
    public void FillRect(int x, int y, int width, int height, byte b, byte g, byte r)
    {
        var x0 = Math.Max(0, x);
        var y0 = Math.Max(0, y);
        var x1 = Math.Min(Width, x + width);
        var y1 = Math.Min(Height, y + height);
        for (var row = y0; row < y1; row++)
        {
            var offset = row * Stride + x0 * 4;
            for (var col = x0; col < x1; col++)
            {
                Pixels[offset] = b;
                Pixels[offset + 1] = g;
                Pixels[offset + 2] = r;
                Pixels[offset + 3] = 255;
                offset += 4;
            }
        }
    }

    /// <summary>Paints a solid black rectangle - the mask a password field gets.</summary>
    public void FillRectBlack(int x, int y, int width, int height) => FillRect(x, y, width, height, 0, 0, 0);

    /// <summary>True when every pixel in the rectangle is pure black (0,0,0).</summary>
    public bool IsRectFullyBlack(int x, int y, int width, int height)
    {
        var m = MeasureRect(x, y, width, height);
        return m.Pixels > 0 && m.BlackPixels == m.Pixels;
    }

    public RectMeasure MeasureRect(int x, int y, int width, int height)
    {
        var x0 = Math.Max(0, x);
        var y0 = Math.Max(0, y);
        var x1 = Math.Min(Width, x + width);
        var y1 = Math.Min(Height, y + height);
        long pixels = 0, black = 0;
        for (var row = y0; row < y1; row++)
        {
            var offset = row * Stride + x0 * 4;
            for (var col = x0; col < x1; col++)
            {
                pixels++;
                if (Pixels[offset] == 0 && Pixels[offset + 1] == 0 && Pixels[offset + 2] == 0) black++;
                offset += 4;
            }
        }
        return new RectMeasure(pixels, black);
    }

    public RectMeasure MeasureWhole()
    {
        long pixels = 0, black = 0;
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            pixels++;
            if (Pixels[i] == 0 && Pixels[i + 1] == 0 && Pixels[i + 2] == 0) black++;
        }
        return new RectMeasure(pixels, black);
    }

    /// <summary>True when every pixel is black - the signature of a capture that returned nothing.</summary>
    public bool IsAllBlack() => MeasureWhole().BlackPixels == MeasureWhole().Pixels;
}

public readonly record struct RectMeasure(long Pixels, long BlackPixels)
{
    public double BlackPercent => Pixels == 0 ? 0 : BlackPixels * 100.0 / Pixels;
    public double NonBlackPercent => Pixels == 0 ? 0 : (Pixels - BlackPixels) * 100.0 / Pixels;
}
