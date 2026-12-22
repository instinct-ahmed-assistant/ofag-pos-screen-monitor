using System.IO.Compression;

namespace Ofag.ScreenMonitor;

/// <summary>
/// Minimal PNG encoder (RGBA, 8 bit, no interlace). Hand-rolled so a stored frame is a
/// real PNG that any viewer opens, without pulling an imaging package into the module.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void Save(RawBitmap bitmap, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var stream = File.Create(path);
        stream.Write(Signature, 0, Signature.Length);

        var ihdr = new byte[13];
        WriteBigEndian(ihdr, 0, (uint)bitmap.Width);
        WriteBigEndian(ihdr, 4, (uint)bitmap.Height);
        ihdr[8] = 8;   // bit depth
        ihdr[9] = 6;   // colour type: truecolour with alpha
        ihdr[10] = 0;  // deflate
        ihdr[11] = 0;  // adaptive filtering
        ihdr[12] = 0;  // no interlace
        WriteChunk(stream, "IHDR", ihdr);

        var rowLength = bitmap.Stride + 1;
        var raw = new byte[rowLength * bitmap.Height];
        for (var y = 0; y < bitmap.Height; y++)
        {
            raw[y * rowLength] = 0; // filter: none
            Buffer.BlockCopy(bitmap.Pixels, y * bitmap.Stride, raw, y * rowLength + 1, bitmap.Stride);
        }

        var compressed = Zlib(raw);
        WriteChunk(stream, "IDAT", compressed);
        WriteChunk(stream, "IEND", Array.Empty<byte>());
    }

    public static byte[] ToPngBytes(RawBitmap bitmap)
    {
        var path = Path.Combine(Path.GetTempPath(), "ofag-" + Guid.NewGuid().ToString("N") + ".png");
        Save(bitmap, path);
        var bytes = File.ReadAllBytes(path);
        File.Delete(path);
        return bytes;
    }

    private static byte[] Zlib(byte[] raw)
    {
        using var output = new MemoryStream();
        output.WriteByte(0x78); // CMF: deflate, 32K window
        output.WriteByte(0x01); // FLG: no dictionary, fastest
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(raw, 0, raw.Length);
        var adler = Adler32(raw);
        output.WriteByte((byte)(adler >> 24));
        output.WriteByte((byte)(adler >> 16));
        output.WriteByte((byte)(adler >> 8));
        output.WriteByte((byte)adler);
        return output.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        stream.Write(length, 0, 4);

        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes, 0, 4);
        if (data.Length > 0) stream.Write(data, 0, data.Length);

        var crc = Crc32(typeBytes, 0, typeBytes.Length);
        crc = Crc32(data, 0, data.Length, crc);
        var crcBytes = new byte[4];
        WriteBigEndian(crcBytes, 0, crc);
        stream.Write(crcBytes, 0, 4);
    }

    private static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(byte[] data, int offset, int count, uint seed = 0xFFFFFFFFu)
    {
        var c = seed;
        for (var i = offset; i < offset + count; i++) c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
        return c;
    }

    private static uint Adler32(byte[] data)
    {
        uint a = 1, b = 0;
        foreach (var t in data)
        {
            a = (a + t) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }
}
