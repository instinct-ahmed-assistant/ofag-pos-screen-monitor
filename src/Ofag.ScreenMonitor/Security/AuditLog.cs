using System.Text.Json;

namespace Ofag.ScreenMonitor.Security;

/// <summary>
/// Append-only record of who tried to watch and what happened. A refusal that is not written
/// down is indistinguishable from a refusal that never happened.
/// </summary>
public sealed class AuditLog
{
    private readonly object _gate = new();

    public AuditLog(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        var dir = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    public string Path { get; }

    public void Write(string kind, string userId, string detail)
    {
        var entry = new AuditEntry
        {
            Utc = DateTime.UtcNow,
            Kind = kind,
            UserId = userId,
            Detail = detail
        };
        lock (_gate)
        {
            File.AppendAllText(Path, JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
    }

    public IReadOnlyList<AuditEntry> Read()
    {
        if (!File.Exists(Path)) return Array.Empty<AuditEntry>();
        var list = new List<AuditEntry>();
        lock (_gate)
        {
            foreach (var line in File.ReadAllLines(Path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try { list.Add(JsonSerializer.Deserialize<AuditEntry>(line)!); } catch { /* keep reading */ }
            }
        }
        return list;
    }

    public int CountOf(string kind, string userId) =>
        Read().Count(e => e.Kind == kind && e.UserId == userId);
}

public sealed class AuditEntry
{
    public DateTime Utc { get; set; }
    public string Kind { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Detail { get; set; } = "";
}
