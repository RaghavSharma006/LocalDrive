using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace LocalDrive;

/// <summary>
/// Captures a narrowly filtered, path-free view of rclone/WinFsp truncate activity.
/// Enable only for a diagnostic session with LOCALDRIVE_DEBUG_FUSE=1.
/// </summary>
internal static class FuseTraceDiagnostics
{
    private static readonly object Gate = new();
    private static readonly Queue<string> Events = new();
    private static readonly string TracePath = Path.Combine(Program.Home, "fuse-trace.txt");
    private const int MaxEvents = 200;

    internal static bool Enabled =>
        string.Equals(Environment.GetEnvironmentVariable("LOCALDRIVE_DEBUG_FUSE"), "1", StringComparison.Ordinal);

    internal static void Reset()
    {
        if (!Enabled) return;
        lock (Gate)
        {
            Events.Clear();
            try { if (File.Exists(TracePath)) File.Delete(TracePath); } catch { }
        }
    }

    internal static void Record(string line)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(line)) return;

        string text = line.ToLowerInvariant();
        string category;
        if (text.Contains("writefilehandle") && text.Contains("truncate"))
            category = "write-handle-truncate";
        else if (text.Contains("vfs cache") && text.Contains("truncate"))
            category = "cache-truncate";
        else if (text.Contains("openrw") && (text.Contains("fail") || text.Contains("error")))
            category = "vfs-openrw-failed";
        else if (text.Contains("ftruncate"))
            category = "fuse-ftruncate";
        else if (text.Contains("truncate"))
            category = "fuse-truncate";
        else
            return;

        var fields = new List<string> { category };
        AddNumericField(fields, line, "size", @"\bsize\s*[=: ]\s*(\d+)");
        AddNumericField(fields, line, "errc", @"\berrc\s*[=: ]\s*(-?\d+)");
        AddNumericField(fields, line, "errno", @"\berr(?:no)?\s*[=: ]\s*(-?\d+)");

        string errorCategory =
            text.Contains("access is denied") || text.Contains("permission denied") || text.Contains("access denied") ? "access-denied" :
            text.Contains("operation not permitted") ? "operation-not-permitted" :
            text.Contains("no space left") ? "no-space" :
            text.Contains("file closed") || text.Contains("closed file") ? "closed-handle" :
            text.Contains("can't change size") ? "write-handle-size-rejected" :
            text.Contains("not open") ? "cache-handle-not-open" :
            "";
        if (errorCategory.Length != 0) fields.Add("error=" + errorCategory);

        string entry = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) + " " + string.Join(" ", fields);
        lock (Gate)
        {
            Events.Enqueue(entry);
            while (Events.Count > MaxEvents) Events.Dequeue();
            try { File.WriteAllLines(TracePath, Events); } catch { }
        }
    }

    private static void AddNumericField(List<string> fields, string line, string name, string pattern)
    {
        Match match = Regex.Match(line, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Success) fields.Add(name + "=" + match.Groups[1].Value);
    }
}
