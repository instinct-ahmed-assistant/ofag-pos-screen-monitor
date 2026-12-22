using Ofag.ScreenMonitor.Capture;
using Ofag.ScreenMonitor.Masking;
using Ofag.ScreenMonitor.Recording;
using Ofag.ScreenMonitor.Security;

namespace Ofag.ScreenMonitor;

/// <summary>
/// Ties the parts together for the host program: capture the till window on a timer, mask
/// what the accessibility tree says is a password field, store the frame on local disk,
/// keep the newest masked frame for the viewer, and sweep retention on its own schedule.
/// </summary>
public sealed class ScreenMonitorService : IDisposable
{
    private readonly ScreenMonitorOptions _options;
    private readonly RecordingStore _store;
    private readonly AuditLog _audit;
    private readonly WatchPermissions _permissions;
    private readonly object _frameGate = new();

    private RawBitmap? _latestMasked;
    private System.Threading.Timer? _captureTimer;
    private System.Threading.Timer? _sweepTimer;
    private volatile bool _running;
    private string _lastCaptureMethod = "";

    public ScreenMonitorService(ScreenMonitorOptions options, WatchPermissions permissions, AuditLog? audit = null)
    {
        options.Validate();
        _options = options;
        _permissions = permissions;
        _store = new RecordingStore(options.RecordingsRoot);
        _audit = audit ?? new AuditLog(options.AuditPath);
    }

    public RecordingStore Store => _store;
    public AuditLog Audit => _audit;
    public WatchPermissions Permissions => _permissions;
    public int FramesStored { get; private set; }
    public int MaskRegionsApplied { get; private set; }
    public string LastCaptureMethod => _lastCaptureMethod;
    public DateTime? LastFrameUtc { get; private set; }

    public void Start(IntPtr windowHandle)
    {
        if (_running) return;
        _running = true;
        var period = Math.Max(200, 1000 / Math.Max(1, _options.FramesPerSecond));
        _captureTimer = new System.Threading.Timer(_ => CaptureOnce(windowHandle), null, 0, period);
        _sweepTimer = new System.Threading.Timer(_ => Sweep(), null,
            TimeSpan.FromMinutes(_options.SweepMinutes), TimeSpan.FromMinutes(_options.SweepMinutes));
    }

    /// <summary>One capture cycle. Returns the frame it stored, or null if the window could not be read.</summary>
    public RecordedFrame? CaptureOnce(IntPtr windowHandle)
    {
        CaptureResult capture;
        try { capture = DesktopCapture.CaptureWindow(windowHandle); }
        catch { return null; }

        var scan = PasswordFieldScanner.Scan(windowHandle, capture.WindowX, capture.WindowY, capture.Width, capture.Height);
        FrameMasker.Apply(capture.Frame, scan.Regions);

        lock (_frameGate)
        {
            _latestMasked = capture.Frame;
        }

        var stored = _store.WriteFrame(capture.Frame, DateTime.UtcNow,
            $"regions={scan.Regions.Count};capture={capture.Method}");
        FramesStored++;
        MaskRegionsApplied += scan.Regions.Count;
        LastFrameUtc = stored.CapturedUtc;
        _lastCaptureMethod = capture.Method;
        return stored;
    }

    public RawBitmap? LatestMaskedFrame()
    {
        lock (_frameGate) return _latestMasked;
    }

    public RetentionSweepResult Sweep()
    {
        var result = new RetentionPolicy().Sweep(_store.Root, DateTime.UtcNow, _options.RetentionDays);
        _audit.Write("retention_sweep", "(system)",
            $"window={_options.RetentionDays}d scanned={result.Scanned} deleted={result.Deleted.Count} kept={result.Kept.Count}");
        return result;
    }

    public Server.MonitorServer StartServer() 
    {
        var server = new Server.MonitorServer(_options, _permissions, _audit, LatestMaskedFrame, () => _store.ListRecordingFiles());
        server.Start();
        return server;
    }

    public void Stop()
    {
        _running = false;
        _captureTimer?.Dispose();
        _sweepTimer?.Dispose();
    }

    public void Dispose() => Stop();
}
