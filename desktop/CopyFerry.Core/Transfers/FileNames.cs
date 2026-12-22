namespace CopyFerry.Core.Transfers;

/// <summary>Safe names for received files (SPEC section 7): no paths outside the save folder, no reserved names.</summary>
public static class FileNames
{
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };
    static readonly char[] Invalid = ['<', '>', ':', '"', '|', '?', '*'];

    /// <summary>
    /// Turns a sender's relative path ("photos/beach.jpg") into safe Windows segments.
    /// Drops "..", ".", drive letters and empty parts; never returns an empty path.
    /// </summary>
    public static string SanitizeRelative(string? relativePath)
    {
        var parts = (relativePath ?? "").Split('/', '\\')
            .Select(Segment)
            .Where(p => p.Length > 0)
            .TakeLast(16) // deep trees are kept, but bounded
            .ToList();
        if (parts.Count == 0) parts.Add("file");
        return Path.Combine([.. parts]);
    }

    static string Segment(string s)
    {
        var chars = s.Where(c => !char.IsControl(c) && Array.IndexOf(Invalid, c) < 0).ToArray();
        var t = new string(chars).Trim().TrimEnd('.', ' ');
        if (t is "" or "." or "..") return "";
        if (Reserved.Contains(Path.GetFileNameWithoutExtension(t))) t = "_" + t;
        if (t.Length <= 120) return t;
        var ext = Path.GetExtension(t) is { Length: <= 20 } e ? e : ""; // keep a normal extension when shortening
        return t[..(120 - ext.Length)] + ext;
    }

    /// <summary>Full path inside <paramref name="root"/>. Throws if it would land outside (defence in depth).</summary>
    public static string Inside(string root, string safeRelative)
    {
        var full = Path.GetFullPath(Path.Combine(root, safeRelative));
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("Path outside the save folder");
        return full;
    }

    /// <summary>"name.ext", or "name (1).ext", "name (2).ext"... when taken (SPEC section 9, keep both).</summary>
    public static string Unique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 1; ; i++)
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    static readonly Dictionary<string, string> Mimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".gif"] = "image/gif",
        [".webp"] = "image/webp", [".heic"] = "image/heic", [".bmp"] = "image/bmp",
        [".mp4"] = "video/mp4", [".mov"] = "video/quicktime", [".mkv"] = "video/x-matroska", [".webm"] = "video/webm", [".avi"] = "video/x-msvideo",
        [".mp3"] = "audio/mpeg", [".m4a"] = "audio/mp4", [".wav"] = "audio/wav", [".ogg"] = "audio/ogg", [".flac"] = "audio/flac",
        [".pdf"] = "application/pdf", [".txt"] = "text/plain", [".csv"] = "text/csv", [".zip"] = "application/zip",
        [".doc"] = "application/msword", [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel", [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".ppt"] = "application/vnd.ms-powerpoint", [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".apk"] = "application/vnd.android.package-archive",
    };

    public static string MimeOf(string path) => Mimes.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");
}
