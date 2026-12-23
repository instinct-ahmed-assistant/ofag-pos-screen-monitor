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
    private System.Threading.Thread? _captureThread;
    private System.Threading.Timer? _sweepTimer;
    private volatile bool _running;
    private string _lastCaptureMethod = "";
    private int _consecutiveCaptureFailures;
    private string _lastCaptureFailure = "";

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

    /// <summary>Frames that failed in a row since the last frame that was stored. Reset to 0 by a stored frame.</summary>
    public int ConsecutiveCaptureFailures => System.Threading.Volatile.Read(ref _consecutiveCaptureFailures);

    /// <summary>The exception behind the first failure of the current run of failures, or empty.</summary>
    public string LastCaptureFailure => _lastCaptureFailure;

    /// <summary>When the last capture failure happened.</summary>
    public DateTime? LastCaptureFailureUtc { get; private set; }

    /// <summary>
    /// True when the recorder is running and its most recent capture attempts have failed. A reader that
    /// shows only "recording" is showing half the truth: this is the half that says the frames are not arriving.
    /// </summary>
    public bool Failing => _running && ConsecutiveCaptureFailures > 0;

    public void Start(IntPtr windowHandle)
    {
        if (_running) return;
        _running = true;
        var period = Math.Max(200, 1000 / Math.Max(1, _options.FramesPerSecond));
        // 23 December: capture runs on its own STA thread, not on a thread-pool timer. The window is read with GDI and then
        // scanned with UI Automation for password fields, and UI Automation calls made from a pool thread (MTA) block or fail
        // outright on some machines - measured on a Windows runner: a direct capture on the UI thread stored a frame, the same
        // capture from the timer stored none in 1.6 s, with no exception and no crash. The recorder's whole job is that timer,
        // so it gets a thread of its own with the apartment UI Automation expects.
        //
        // The wait is measured from the start of each cycle rather than run after the capture, so the rate stays the rate the
        // options asked for instead of the rate minus the capture time. At one frame per second the difference is small, but it
        // is the difference between a frame-count assertion passing and failing.
        _captureThread = new System.Threading.Thread(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (_running)
            {
                var cycleStarted = clock.ElapsedMilliseconds;
                try
                {
                    var frame = CaptureOnce(windowHandle);
                    if (frame == null) { NoteCaptureFailure(new InvalidOperationException("the window could not be read")); }
                    else { System.Threading.Interlocked.Exchange(ref _consecutiveCaptureFailures, 0); }
                }
                catch (Exception ex) { NoteCaptureFailure(ex); }
                var spent = (int)(clock.ElapsedMilliseconds - cycleStarted);
                var wait = Math.Max(0, period - spent);
                for (int waited = 0; waited < wait && _running; waited += 50) { System.Threading.Thread.Sleep(Math.Min(50, wait - waited)); }
            }
        });
        _captureThread.IsBackground = true;
        _captureThread.Name = "ofag-screen-capture";
        try { _captureThread.SetApartmentState(System.Threading.ApartmentState.STA); } catch { }
        _captureThread.Start();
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

    /// <summary>
    /// Records a capture failure without letting it kill the loop, and without hiding it: the first failure of
    /// a run of failures is written to the audit log with its exception, the count keeps rising while it lasts,
    /// and one stored frame resets it. A recorder that fails every frame and still says "recording" is the
    /// failure mode this exists to prevent.
    /// </summary>
    private void NoteCaptureFailure(Exception ex)
    {
        var n = System.Threading.Interlocked.Increment(ref _consecutiveCaptureFailures);
        _lastCaptureFailure = ex.GetType().Name + ": " + ex.Message;
        LastCaptureFailureUtc = DateTime.UtcNow;
        if (n == 1)
        {
            try { _audit.Write("capture_failed", "(system)", _lastCaptureFailure); } catch { }
        }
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
        try { _captureThread?.Join(2000); } catch { }
        _captureThread = null;
        _captureTimer?.Dispose();
        _sweepTimer?.Dispose();
    }

    public void Dispose() => Stop();
}
