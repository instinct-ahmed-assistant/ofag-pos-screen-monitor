using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Ofag.ScreenMonitor.Capture;
using Ofag.ScreenMonitor.Masking;
using Ofag.ScreenMonitor.Recording;
using Ofag.ScreenMonitor.Security;
using Ofag.ScreenMonitor.Server;

namespace Ofag.ScreenMonitor.Proof;

/// <summary>
/// The four checks the rebuild is judged by, run against a real window on a real Windows
/// desktop: masking measured on stored frames, retention proved by a deleted file, watching
/// proved by a refusal, and the phone path reported honestly.
/// </summary>
public static class Proofs
{
    public static async Task<int> RunAsync(ProofWindow window, string outDir)
    {
        var doc = new ProofDocument { GeneratedUtc = DateTime.UtcNow };
        var hwnd = new WindowInteropHelper(window).Handle;

        DesktopCapture.TryGetWindowRect(hwnd, out var wx, out var wy, out var ww, out var wh);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        doc.Environment["os"] = Environment.OSVersion.VersionString;
        doc.Environment["screen"] = $"{SystemParameters.PrimaryScreenWidth}x{SystemParameters.PrimaryScreenHeight}";
        doc.Environment["windowRect"] = $"{wx},{wy} {ww}x{wh}";
        doc.Environment["windowMinWidth"] = window.MinWidth.ToString("0");
        doc.Environment["dpiScale"] = $"{dpi.DpiScaleX:0.###}";
        doc.Environment["runtime"] = Environment.Version.ToString();

        await Task.Delay(1500);
        window.Activate();
        window.Topmost = true;
        await Task.Delay(600);

        doc.Items.Add(await MaskingProof(window, hwnd, outDir));
        doc.Items.Add(RetentionProof(outDir));
        doc.Items.Add(await PermissionProof(outDir));
        doc.Items.Add(PhoneProof());

        var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outDir, "proof.json"), json);

        Console.WriteLine();
        Console.WriteLine("==== SUMMARY ====");
        foreach (var item in doc.Items)
            Console.WriteLine($"{item.Status.ToUpperInvariant(),-12} {item.Name} :: {item.Statement}");
        Console.WriteLine($"proof.json written to {Path.Combine(outDir, "proof.json")}");

        return doc.Items.Any(i => i.Status == "fail") ? 1 : 0;
    }

    // ---------------------------------------------------------------- masking

    private static async Task<ProofItem> MaskingProof(ProofWindow window, IntPtr hwnd, string outDir)
    {
        var item = new ProofItem
        {
            Name = "password fields are masked because they are password fields",
            Statement = "A real WPF PasswordBox in a real window: the mask came from UI Automation reporting IsPassword=true for the control, " +
                        "and the stored frame shows the field fully black while the rest of the frame is not."
        };

        var framesDir = Path.Combine(outDir, "frames");
        Directory.CreateDirectory(framesDir);

        var frames = new List<FrameRecord>();
        for (var i = 1; i <= 3; i++)
        {
            var capture = DesktopCapture.CaptureWindow(hwnd);
            var scan = PasswordFieldScanner.Scan(hwnd, capture.WindowX, capture.WindowY, capture.Width, capture.Height);

            var rawPath = Path.Combine(framesDir, $"frame-{i:00}-raw.png");
            PngWriter.Save(capture.Frame.Clone(), rawPath);

            var report = FrameMasker.Apply(capture.Frame, scan.Regions);
            var maskedPath = Path.Combine(framesDir, $"frame-{i:00}-masked.png");
            PngWriter.Save(capture.Frame, maskedPath);

            frames.Add(new FrameRecord
            {
                Index = i,
                CaptureMethod = capture.Method,
                ElementsInspected = scan.ElementsInspected,
                PropertyUsed = scan.PropertyUsed,
                Regions = scan.Regions.Count,
                MinBlackPercentInside = report.MinBlackPercentInside,
                NonBlackPercentFrame = report.NonBlackPercentFrame,
                NonBlackPercentFrameBeforeMask = report.NonBlackPercentFrameBeforeMask,
                HeldTextBeforeMask = report.AnyRegionHeldTextBeforeMask,
                EveryRegionFullyBlack = report.EveryRegionFullyBlack,
                RawFrame = rawPath,
                MaskedFrame = maskedPath,
                RegionsDetail = scan.Regions.Select(r => r.ToString()).ToList(),
                ScanError = scan.Error
            });

            await Task.Delay(400);
        }

        var worstBlack = frames.Min(f => f.MinBlackPercentInside);
        var lowestNonBlack = frames.Min(f => f.NonBlackPercentFrame);
        var anyHeldText = frames.Any(f => f.HeldTextBeforeMask);
        var allFullyBlack = frames.All(f => f.EveryRegionFullyBlack);
        var allFoundField = frames.All(f => f.Regions >= 1);

        item.Numbers["framesStored"] = frames.Count;
        item.Numbers["passwordRegionsPerFrame"] = frames[0].Regions;
        item.Numbers["minBlackPercentInsidePasswordField"] = Math.Round(worstBlack, 2);
        item.Numbers["minNonBlackPercentWholeFrame"] = Math.Round(lowestNonBlack, 2);
        item.Numbers["elementsInspectedPerFrame"] = frames[0].ElementsInspected;
        item.Numbers["captureMethod"] = frames[0].CaptureMethod;
        item.Evidence.AddRange(frames.Select(f =>
            $"frame {f.Index:00}: regions={f.Regions} insideBlack={f.MinBlackPercentInside:0.0}% " +
            $"frameNonBlack={f.NonBlackPercentFrame:0.0}% (before mask {f.NonBlackPercentFrameBeforeMask:0.0}%) " +
            $"heldTextBeforeMask={f.HeldTextBeforeMask} capture={f.CaptureMethod}"));
        foreach (var f in frames) item.Evidence.AddRange(f.RegionsDetail.Select(d => $"frame {f.Index:00} region: {d}"));
        if (frames[0].ScanError != null) item.Evidence.Add("scan error: " + frames[0].ScanError);

        item.Status = allFoundField && allFullyBlack && lowestNonBlack >= 90 && anyHeldText ? "pass" : "fail";
        if (item.Status == "fail" && !allFoundField) item.Evidence.Add("no password region was found at all");
        if (item.Status == "fail" && !anyHeldText) item.Evidence.Add("the password region held no visible text before masking, so the mask proved nothing");

        // Record through the real store too, so the frames that exist are recordings, not just files.
        var store = new RecordingStore(Path.Combine(outDir, "recordings"));
        var captureFinal = DesktopCapture.CaptureWindow(hwnd);
        var scanFinal = PasswordFieldScanner.Scan(hwnd, captureFinal.WindowX, captureFinal.WindowY, captureFinal.Width, captureFinal.Height);
        FrameMasker.Apply(captureFinal.Frame, scanFinal.Regions);
        var stored = store.WriteFrame(captureFinal.Frame, DateTime.UtcNow, "masking proof");
        item.Evidence.Add($"stored as a recording: {stored.RelativePath} ({stored.Bytes} bytes)");
        return item;
    }

    // -------------------------------------------------------------- retention

    private static ProofItem RetentionProof(string outDir)
    {
        var item = new ProofItem
        {
            Name = "retention deletes by deletion",
            Statement = "Real recording files on disk, a one-day window, and the file older than the window is gone afterwards - checked with File.Exists, not inferred."
        };

        var root = Path.Combine(outDir, "retention");
        if (Directory.Exists(root)) Directory.Delete(root, true);

        var store = new RecordingStore(root);
        var now = DateTime.UtcNow;
        var twoDaysOld = store.WriteFrame(SyntheticFrame(320, 200, 40), now.AddDays(-2), "older than the window");
        var twelveHoursOld = store.WriteFrame(SyntheticFrame(320, 200, 80), now.AddHours(-12), "inside the window");
        var fresh = store.WriteFrame(SyntheticFrame(320, 200, 120), now, "just written");

        var before = store.ListRecordingFiles();
        var sweep = new RetentionPolicy().Sweep(root, now, 1);
        var after = store.ListRecordingFiles();

        var oldGone = !File.Exists(twoDaysOld.Path);
        var midKept = File.Exists(twelveHoursOld.Path);
        var freshKept = File.Exists(fresh.Path);

        var rejectedZero = false;
        var rejected366 = false;
        try { RetentionPolicy.Validate(0); } catch (ArgumentOutOfRangeException) { rejectedZero = true; }
        try { RetentionPolicy.Validate(366); } catch (ArgumentOutOfRangeException) { rejected366 = true; }
        var acceptedOne = true;
        var accepted365 = true;
        try { RetentionPolicy.Validate(1); RetentionPolicy.Validate(365); } catch { acceptedOne = false; accepted365 = false; }

        item.Numbers["filesBeforeSweep"] = before.Count;
        item.Numbers["filesAfterSweep"] = after.Count;
        item.Numbers["deletedBySweep"] = sweep.Deleted.Count;
        item.Numbers["retentionDays"] = sweep.RetentionDays;
        item.Evidence.Add($"before: {string.Join(", ", before.Select(Path.GetFileName))}");
        item.Evidence.Add($"deleted: {string.Join(", ", sweep.Deleted.Select(Path.GetFileName))}");
        item.Evidence.Add($"kept: {string.Join(", ", sweep.Kept.Select(Path.GetFileName))}");
        item.Evidence.Add($"older-than-window file exists afterwards: {File.Exists(twoDaysOld.Path)}");
        item.Evidence.Add($"1 day accepted: {acceptedOne}; 365 days accepted: {accepted365}; 0 rejected: {rejectedZero}; 366 rejected: {rejected366}");

        item.Status = oldGone && midKept && freshKept && rejectedZero && rejected366 && acceptedOne && accepted365
                      && before.Count == 3 && sweep.Deleted.Count == 1 ? "pass" : "fail";
        return item;
    }

    // ------------------------------------------------------------ permissions

    private static async Task<ProofItem> PermissionProof(string outDir)
    {
        var item = new ProofItem
        {
            Name = "who may watch is proved by refusal",
            Statement = "Three staff accounts: the owner and manager may watch, the cashier may not. The cashier's request is refused with 403 and the refusal is written to the audit file."
        };

        var dir = Path.Combine(outDir, "server");
        Directory.CreateDirectory(dir);
        var auditPath = Path.Combine(dir, "watch-audit.jsonl");
        if (File.Exists(auditPath)) File.Delete(auditPath);
        var audit = new AuditLog(auditPath);

        var permissions = new WatchPermissions()
            .WithUser(new WatchUser { Id = "owner", DisplayName = "Owner", Role = "owner", CanWatch = true, WatchKey = "key-owner" })
            .WithUser(new WatchUser { Id = "manager", DisplayName = "Manager", Role = "manager", CanWatch = true, WatchKey = "key-manager" })
            .WithUser(new WatchUser { Id = "cashier", DisplayName = "Cashier", Role = "cashier", CanWatch = false, WatchKey = "key-cashier" });

        var port = 47811;
        var options = new ScreenMonitorOptions
        {
            RecordingsRoot = Path.Combine(outDir, "retention"),
            AuditPath = auditPath,
            RetentionDays = 30,
            Port = port,
            ListenOnLan = false
        };

        var latest = SyntheticFrame(640, 400, 90);
        var recordings = new List<string> { Path.Combine(outDir, "recordings") };
        using var server = new MonitorServer(options, permissions, audit, () => latest, () => recordings.SelectMany(d => Directory.Exists(d) ? Directory.GetFiles(d, "*.png", SearchOption.AllDirectories) : Array.Empty<string>()).ToList());
        server.Start();
        item.Evidence.Add($"server listening on {server.BaseUrl} ({server.StartNote})");

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(15) };

        async Task<(int Code, byte[] Bytes, string ContentType)> Get(string path, string? key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (key != null) request.Headers.Add("X-Watch-Key", key);
            using var response = await http.SendAsync(request);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            return ((int)response.StatusCode, bytes, response.Content.Headers.ContentType?.MediaType ?? "");
        }

        var ownerList = await Get("/api/recordings", "key-owner");
        var managerList = await Get("/api/recordings", "key-manager");
        var cashierList = await Get("/api/recordings", "key-cashier");
        var anonymousList = await Get("/api/recordings", null);
        var ownerFrame = await Get("/frame.png", "key-owner");
        var cashierFrame = await Get("/frame.png", "key-cashier");

        server.Stop();

        var cashierRefusals = audit.CountOf("watch_denied", "cashier");
        var auditEntries = audit.Read();

        item.Numbers["ownerStatus"] = ownerList.Code;
        item.Numbers["managerStatus"] = managerList.Code;
        item.Numbers["cashierStatus"] = cashierList.Code;
        item.Numbers["anonymousStatus"] = anonymousList.Code;
        item.Numbers["ownerFrameStatus"] = ownerFrame.Code;
        item.Numbers["cashierFrameStatus"] = cashierFrame.Code;
        item.Numbers["ownerFrameBytes"] = ownerFrame.Bytes.Length;
        item.Numbers["cashierRefusalsWritten"] = cashierRefusals;
        item.Numbers["auditEntries"] = auditEntries.Count;

        item.Evidence.Add($"owner /api/recordings -> {ownerList.Code}");
        item.Evidence.Add($"manager /api/recordings -> {managerList.Code}");
        item.Evidence.Add($"cashier /api/recordings -> {cashierList.Code} ({System.Text.Encoding.UTF8.GetString(cashierList.Bytes)})");
        item.Evidence.Add($"no key /api/recordings -> {anonymousList.Code}");
        item.Evidence.Add($"owner /frame.png -> {ownerFrame.Code}, {ownerFrame.ContentType}, {ownerFrame.Bytes.Length} bytes");
        item.Evidence.Add($"cashier /frame.png -> {cashierFrame.Code}");
        foreach (var entry in auditEntries.Take(8))
            item.Evidence.Add($"audit {entry.Utc:HH:mm:ss} {entry.Kind} {entry.UserId}: {entry.Detail}");

        item.Status = ownerList.Code == 200 && managerList.Code == 200 && cashierList.Code == 403 && anonymousList.Code == 403
                      && ownerFrame.Code == 200 && ownerFrame.ContentType == "image/png" && ownerFrame.Bytes.Length > 1000
                      && cashierFrame.Code == 403 && cashierRefusals >= 1 ? "pass" : "fail";
        return item;
    }

    // ------------------------------------------------------------------ phone

    private static ProofItem PhoneProof() => new()
    {
        Name = "the phone path",
        Status = "not-checked",
        Statement = "Not checked. No phone is paired to this machine, so nothing here says whether the shop owner's phone can open the viewer. " +
                    "The viewer is a plain web page on the till's own address, which a phone on the same network can open, but that has not been tried."
    };

    private static RawBitmap SyntheticFrame(int width, int height, byte grey)
    {
        var bitmap = new RawBitmap(width, height);
        bitmap.FillRect(0, 0, width, height, grey, grey, grey);
        var inner = (byte)Math.Max(0, grey - 40);
        bitmap.FillRect(12, 12, width - 24, height - 24, inner, inner, inner);
        bitmap.FillRect(24, 24, width - 48, 40, 250, 250, 250);
        return bitmap;
    }
}

public sealed class ProofDocument
{
    public DateTime GeneratedUtc { get; set; }
    public Dictionary<string, string> Environment { get; set; } = new();
    public List<ProofItem> Items { get; set; } = new();
}

public sealed class ProofItem
{
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string Statement { get; set; } = "";
    public Dictionary<string, object?> Numbers { get; set; } = new();
    public List<string> Evidence { get; set; } = new();
}

public sealed class FrameRecord
{
    public int Index { get; set; }
    public string CaptureMethod { get; set; } = "";
    public int ElementsInspected { get; set; }
    public string PropertyUsed { get; set; } = "";
    public int Regions { get; set; }
    public double MinBlackPercentInside { get; set; }
    public double NonBlackPercentFrame { get; set; }
    public double NonBlackPercentFrameBeforeMask { get; set; }
    public bool HeldTextBeforeMask { get; set; }
    public bool EveryRegionFullyBlack { get; set; }
    public string RawFrame { get; set; } = "";
    public string MaskedFrame { get; set; } = "";
    public List<string> RegionsDetail { get; set; } = new();
    public string? ScanError { get; set; }
}
