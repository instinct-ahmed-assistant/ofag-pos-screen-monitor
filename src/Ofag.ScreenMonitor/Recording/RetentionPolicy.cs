namespace Ofag.ScreenMonitor.Recording;

/// <summary>
/// Retention the owner sets, from 1 to 365 days. Deletion is by the recording file's own
/// timestamp against the window, and the sweep reports exactly which files it removed, so
/// "deleted" can be checked against the disk rather than believed.
/// </summary>
public sealed class RetentionPolicy
{
    public const int MinDays = 1;
    public const int MaxDays = 365;

    public static void Validate(int retentionDays)
    {
        if (retentionDays < MinDays || retentionDays > MaxDays)
            throw new ArgumentOutOfRangeException(nameof(retentionDays),
                $"retention must be between {MinDays} and {MaxDays} days; got {retentionDays}");
    }

    public RetentionSweepResult Sweep(string recordingsRoot, DateTime utcNow, int retentionDays)
    {
        Validate(retentionDays);
        var result = new RetentionSweepResult { RetentionDays = retentionDays, UtcNow = utcNow };

        if (!Directory.Exists(recordingsRoot))
        {
            result.RootMissing = true;
            return result;
        }

        var cutoff = utcNow.AddDays(-retentionDays);
        result.CutoffUtc = cutoff;

        foreach (var file in Directory.EnumerateFiles(recordingsRoot, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            if (name.Equals("index.jsonl", StringComparison.OrdinalIgnoreCase)) continue;

            result.Scanned++;
            var written = File.GetLastWriteTimeUtc(file);
            if (written < cutoff)
            {
                try
                {
                    File.Delete(file);
                    result.Deleted.Add(file);
                }
                catch (Exception ex)
                {
                    result.Failed.Add(file + " :: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            else
            {
                result.Kept.Add(file);
            }
        }

        // Day folders that emptied out go too, so the till's disk does not fill with husks.
        foreach (var dir in Directory.EnumerateDirectories(recordingsRoot, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(dir).Any())
            {
                try { Directory.Delete(dir); result.DeletedFolders.Add(dir); } catch { /* not worth failing a sweep */ }
            }
        }

        return result;
    }
}

public sealed class RetentionSweepResult
{
    public int RetentionDays { get; set; }
    public DateTime UtcNow { get; set; }
    public DateTime CutoffUtc { get; set; }
    public bool RootMissing { get; set; }
    public int Scanned { get; set; }
    public List<string> Deleted { get; } = new();
    public List<string> Kept { get; } = new();
    public List<string> Failed { get; } = new();
    public List<string> DeletedFolders { get; } = new();
}
