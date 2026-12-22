namespace Ofag.ScreenMonitor.Recording;

/// <summary>
/// Where recordings live: a folder on the till's own disk. Nothing here reaches a network
/// or a paid service - that is the whole reason the feature can be free.
/// </summary>
public sealed class RecordingStore
{
    private readonly object _gate = new();

    public RecordingStore(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("a recordings folder is required", nameof(rootDirectory));
        Root = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public string IndexPath => Path.Combine(Root, "index.jsonl");

    public RecordedFrame WriteFrame(RawBitmap frame, DateTime utcNow, string? note = null)
    {
        var day = utcNow.ToString("yyyy-MM-dd");
        var dir = Path.Combine(Root, day);
        Directory.CreateDirectory(dir);
        var name = utcNow.ToString("HHmmss_fff") + ".png";
        var path = Path.Combine(dir, name);

        PngWriter.Save(frame, path);
        File.SetLastWriteTimeUtc(path, utcNow);

        var record = new RecordedFrame
        {
            Path = path,
            RelativePath = Path.Combine(day, name),
            CapturedUtc = utcNow,
            Width = frame.Width,
            Height = frame.Height,
            Bytes = new FileInfo(path).Length,
            Note = note ?? ""
        };

        lock (_gate)
        {
            File.AppendAllText(IndexPath,
                System.Text.Json.JsonSerializer.Serialize(record) + Environment.NewLine);
        }
        return record;
    }

    public IReadOnlyList<string> ListRecordingFiles()
    {
        if (!Directory.Exists(Root)) return Array.Empty<string>();
        return Directory.EnumerateFiles(Root, "*.png", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
    }

    public long TotalBytes() => ListRecordingFiles().Sum(p => new FileInfo(p).Length);
}

public sealed class RecordedFrame
{
    public string Path { get; set; } = "";
    public string RelativePath { get; set; } = "";
    public DateTime CapturedUtc { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public long Bytes { get; set; }
    public string Note { get; set; } = "";
}
