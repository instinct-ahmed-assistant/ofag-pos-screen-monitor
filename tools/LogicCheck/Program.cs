using System.Net.Http;
using Ofag.ScreenMonitor;
using Ofag.ScreenMonitor.Masking;
using Ofag.ScreenMonitor.Recording;
using Ofag.ScreenMonitor.Security;
using Ofag.ScreenMonitor.Server;

var failures = 0;

void Check(string name, bool ok, string detail)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL"),-5} {name} :: {detail}");
    if (!ok) failures++;
}

var work = Path.Combine(Path.GetTempPath(), "ofag-logiccheck-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
Console.WriteLine("work dir: " + work);
Console.WriteLine();

// 1. PNG writer produces a real PNG file.
{
    var bmp = new RawBitmap(200, 120);
    bmp.FillRect(0, 0, 200, 120, 30, 30, 30);
    bmp.FillRect(20, 20, 160, 40, 240, 240, 240);
    var path = Path.Combine(work, "png-check.png");
    PngWriter.Save(bmp, path);
    var bytes = File.ReadAllBytes(path);
    var signatureOk = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
    Check("png writer", signatureOk && bytes.Length > 200, $"{bytes.Length} bytes, signature={(signatureOk ? "png" : "wrong")}");
}

// 2. Masking: the region ends fully black, the rest of the frame does not.
{
    var frame = new RawBitmap(800, 500);
    frame.FillRect(0, 0, 800, 500, 200, 200, 200);          // bright window
    frame.FillRect(100, 200, 400, 40, 255, 255, 255);       // the password box
    frame.FillRect(110, 210, 120, 20, 20, 20, 20);          // text inside it
    var region = new MaskRegion { X = 100, Y = 200, Width = 400, Height = 40, Reason = "IsPassword=true" };
    var report = FrameMasker.Apply(frame, new[] { region });
    Check("mask paints the field fully black",
        report.EveryRegionFullyBlack && report.Regions[0].BlackPercentInside >= 100.0,
        $"inside black {report.Regions[0].BlackPercentInside:0.0}%");
    Check("mask leaves the rest of the frame alone",
        report.NonBlackPercentFrame > 90 && report.AnyRegionHeldTextBeforeMask,
        $"frame non-black {report.NonBlackPercentFrame:0.0}%, field held text before mask {report.AnyRegionHeldTextBeforeMask}");
}

// 3. Retention deletes by deletion, and refuses a window outside 1..365.
{
    var root = Path.Combine(work, "retention");
    var store = new RecordingStore(root);
    var now = DateTime.UtcNow;
    RawBitmap Frame() { var b = new RawBitmap(64, 48); b.FillRect(0, 0, 64, 48, 90, 90, 90); return b; }
    var old = store.WriteFrame(Frame(), now.AddDays(-3), "old");
    var kept = store.WriteFrame(Frame(), now.AddHours(-6), "kept");
    var sweep = new RetentionPolicy().Sweep(root, now, 1);
    Check("retention deletes the file older than the window",
        !File.Exists(old.Path) && sweep.Deleted.Count == 1, $"deleted {sweep.Deleted.Count}, old exists={File.Exists(old.Path)}");
    Check("retention keeps the file inside the window",
        File.Exists(kept.Path) && sweep.Kept.Count == 1, $"kept {sweep.Kept.Count}");
    var rejected = 0;
    foreach (var bad in new[] { 0, -1, 366, 1000 })
        try { RetentionPolicy.Validate(bad); } catch (ArgumentOutOfRangeException) { rejected++; }
    Check("retention window is 1..365 days", rejected == 4, $"{rejected}/4 out-of-range windows refused");
}

// 4. Watching: allowed person served, refused person refused and recorded.
{
    var auditPath = Path.Combine(work, "audit.jsonl");
    var audit = new AuditLog(auditPath);
    var permissions = new WatchPermissions()
        .WithUser(new WatchUser { Id = "owner", DisplayName = "Owner", CanWatch = true, WatchKey = "key-owner" })
        .WithUser(new WatchUser { Id = "cashier", DisplayName = "Cashier", CanWatch = false, WatchKey = "key-cashier" });
    var port = 47921;
    var options = new ScreenMonitorOptions { Port = port, ListenOnLan = false, RecordingsRoot = Path.Combine(work, "rec"), AuditPath = auditPath };
    var frame = new RawBitmap(320, 200);
    frame.FillRect(0, 0, 320, 200, 120, 120, 120);
    using var server = new MonitorServer(options, permissions, audit, () => frame, () => Array.Empty<string>());
    server.Start();

    using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    int Status(string path, string? key)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (key != null) req.Headers.Add("X-Watch-Key", key);
        using var res = http.SendAsync(req).GetAwaiter().GetResult();
        return (int)res.StatusCode;
    }

    var ownerStatus = Status("/api/recordings", "key-owner");
    var cashierStatus = Status("/api/recordings", "key-cashier");
    var anonymousStatus = Status("/api/recordings", null);
    var ownerFrame = Status("/frame.png", "key-owner");
    var refusals = audit.CountOf("watch_denied", "cashier");
    server.Stop();

    Check("the owner is served", ownerStatus == 200 && ownerFrame == 200, $"list {ownerStatus}, frame {ownerFrame}");
    Check("the cashier is refused", cashierStatus == 403, $"cashier {cashierStatus}");
    Check("no key is refused", anonymousStatus == 403, $"anonymous {anonymousStatus}");
    Check("the refusal is written down", refusals >= 1, $"{refusals} refusal(s) in {Path.GetFileName(auditPath)}");
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;
