namespace Ofag.ScreenMonitor;

/// <summary>
/// Everything the owner can set. Retention is 1..365 days; the rest keeps the recorder
/// free to run: a folder on the till's disk and a port on the shop's own network.
/// </summary>
public sealed class ScreenMonitorOptions
{
    /// <summary>Folder on the till's own disk. Defaults under %LOCALAPPDATA%.</summary>
    public string RecordingsRoot { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OFAG-POS", "recordings");

    /// <summary>Audit file for watch attempts, next to the recordings.</summary>
    public string AuditPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OFAG-POS", "watch-audit.jsonl");

    /// <summary>Owner-set retention window, in days, 1..365.</summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>Frames captured per second while recording. One is enough for review.</summary>
    public int FramesPerSecond { get; set; } = 1;

    /// <summary>Local port for the viewer.</summary>
    public int Port { get; set; } = 47800;

    /// <summary>True to answer on the shop network, false to answer on this machine only.</summary>
    public bool ListenOnLan { get; set; } = true;

    /// <summary>Minutes between retention sweeps.</summary>
    public int SweepMinutes { get; set; } = 60;

    public void Validate()
    {
        Recording.RetentionPolicy.Validate(RetentionDays);
        if (FramesPerSecond < 1 || FramesPerSecond > 30) throw new ArgumentOutOfRangeException(nameof(FramesPerSecond));
        if (Port < 1024 || Port > 65535) throw new ArgumentOutOfRangeException(nameof(Port));
    }
}
