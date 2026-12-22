using System.Net;
using System.Text;
using System.Text.Json;
using Ofag.ScreenMonitor.Security;

namespace Ofag.ScreenMonitor.Server;

/// <summary>
/// The watching end. Serves the latest masked frame, the recording list and a small viewer
/// page from the till itself over the shop's own network - no paid server, no cloud account,
/// no card. Every request is checked against the per-person watch permission before anything
/// is served, and every refusal is written to the audit file.
/// </summary>
public sealed class MonitorServer : IDisposable
{
    private readonly ScreenMonitorOptions _options;
    private readonly WatchPermissions _permissions;
    private readonly AuditLog _audit;
    private readonly Func<RawBitmap?> _latestFrame;
    private readonly Func<IReadOnlyList<string>> _listRecordings;

    private HttpListener? _listener;
    private Thread? _thread;
    private volatile bool _running;

    public MonitorServer(
        ScreenMonitorOptions options,
        WatchPermissions permissions,
        AuditLog audit,
        Func<RawBitmap?> latestFrame,
        Func<IReadOnlyList<string>> listRecordings)
    {
        _options = options;
        _permissions = permissions;
        _audit = audit;
        _latestFrame = latestFrame;
        _listRecordings = listRecordings;
    }

    public int Port => _options.Port;
    public string BaseUrl { get; private set; } = "";
    public string? StartNote { get; private set; }
    public int ServedRequests { get; private set; }
    public int RefusedRequests { get; private set; }

    public void Start()
    {
        var prefixes = new List<string>();
        if (_options.ListenOnLan) prefixes.Add($"http://+:{_options.Port}/");
        prefixes.Add($"http://127.0.0.1:{_options.Port}/");

        foreach (var prefix in prefixes)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            try
            {
                listener.Start();
                _listener = listener;
                BaseUrl = prefix;
                if (prefix.Contains("+:")) StartNote = "answering on the shop network (all interfaces)";
                else StartNote = "answering on this machine only (the all-interfaces prefix needs a one-off netsh urlacl)";
                break;
            }
            catch (Exception ex)
            {
                listener.Close();
                StartNote = $"prefix {prefix} unavailable: {ex.GetType().Name}";
            }
        }

        if (_listener == null) throw new InvalidOperationException("could not open the viewer port: " + StartNote);

        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "ofag-monitor-server" };
        _thread.Start();
    }

    private void Loop()
    {
        while (_running && _listener != null)
        {
            HttpListenerContext context;
            try { context = _listener.GetContext(); }
            catch { if (!_running) return; else continue; }
            try { Handle(context); }
            catch { try { context.Response.StatusCode = 500; context.Response.Close(); } catch { } }
        }
    }

    private void Handle(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;
        var path = request.Url?.AbsolutePath ?? "/";

        if (path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            WriteText(response, 200, "ok");
            return;
        }

        var key = request.Headers["X-Watch-Key"] ?? request.QueryString["key"];
        var user = _permissions.FindByKey(key);
        var decision = _permissions.Authorize(user?.Id);

        if (!decision.Allowed)
        {
            RefusedRequests++;
            _audit.Write("watch_denied", decision.UserId,
                $"{request.HttpMethod} {path} refused: {decision.Reason}");
            WriteText(response, 403, "refused: " + decision.Reason);
            return;
        }

        ServedRequests++;
        _audit.Write("watch_granted", decision.UserId, $"{request.HttpMethod} {path}");

        switch (path.TrimEnd('/'))
        {
            case "":
                WriteText(response, 200, ViewerHtml(user!.DisplayName));
                return;

            case "/frame.png":
            {
                var frame = _latestFrame();
                if (frame == null) { WriteText(response, 503, "no frame captured yet"); return; }
                var png = PngWriter.ToPngBytes(frame);
                response.StatusCode = 200;
                response.ContentType = "image/png";
                response.ContentLength64 = png.Length;
                response.OutputStream.Write(png, 0, png.Length);
                response.Close();
                return;
            }

            case "/api/recordings":
            {
                var files = _listRecordings();
                var payload = JsonSerializer.Serialize(new
                {
                    root = _options.RecordingsRoot,
                    retentionDays = _options.RetentionDays,
                    count = files.Count,
                    recordings = files.Select(f => new
                    {
                        file = Path.GetFileName(f),
                        bytes = new FileInfo(f).Length,
                        writtenUtc = File.GetLastWriteTimeUtc(f)
                    })
                });
                WriteText(response, 200, payload, "application/json");
                return;
            }

            default:
                WriteText(response, 404, "not found");
                return;
        }
    }

    private static void WriteText(HttpListenerResponse response, int status, string body, string contentType = "text/plain; charset=utf-8")
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        response.StatusCode = status;
        response.ContentType = contentType;
        response.ContentLength64 = bytes.Length;
        response.OutputStream.Write(bytes, 0, bytes.Length);
        response.Close();
    }

    private static string ViewerHtml(string displayName)
    {
        var html = """
        <!doctype html>
        <html><head><meta charset="utf-8"><title>Screen monitor</title>
        <style>
          body{font-family:Segoe UI,system-ui,sans-serif;background:#10151c;color:#e6edf3;margin:0;padding:16px}
          h1{font-size:18px;margin:0 0 12px}
          img{width:100%;max-width:1280px;border:1px solid #2b3542;border-radius:6px;background:#000}
          .row{display:flex;gap:16px;flex-wrap:wrap}
          .card{border:1px solid #2b3542;border-radius:6px;padding:10px;min-width:260px}
          code{color:#9ecbff}
        </style></head><body>
        <h1>Live screen - __DISPLAY_NAME__</h1>
        <div class="row">
          <div class="card"><div>Latest frame (password fields masked)</div>
            <img id="f" src="/frame.png?key=" alt="latest frame"></div>
          <div class="card"><div>Recordings on this till</div><pre id="r">loading...</pre></div>
        </div>
        <script>
          const key = new URLSearchParams(location.search).get('key') || '';
          document.getElementById('f').src = '/frame.png?key=' + encodeURIComponent(key);
          fetch('/api/recordings?key=' + encodeURIComponent(key))
            .then(r => r.json())
            .then(j => document.getElementById('r').textContent =
              j.count + ' frames, retention ' + j.retentionDays + ' days\n' + j.root)
            .catch(e => document.getElementById('r').textContent = 'error: ' + e);
          setInterval(() => {
            document.getElementById('f').src = '/frame.png?key=' + encodeURIComponent(key) + '&t=' + Date.now();
          }, 2000);
        </script>
        </body></html>
        """;
        return html.Replace("__DISPLAY_NAME__", displayName);
    }

    public void Stop()
    {
        _running = false;
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
    }

    public void Dispose() => Stop();
}
