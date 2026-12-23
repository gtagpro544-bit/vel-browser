using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vel;

public sealed class HistoryItem
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public int Visits { get; set; }
    public DateTime Last { get; set; }
}

public sealed class Session
{
    public List<Link> Tabs { get; set; } = [];
    public int Active { get; set; }
}

/// <summary>Bookmarks, history, the last session and site icons.</summary>
public static class Library
{
    const int MaxHistory = 8000;

    static Dictionary<string, HistoryItem> _history = new();
    static readonly SavedFile HistoryFile = new("history.json", () => JsonSerializer.Serialize(_history.Values, Store.Json));
    static readonly SavedFile BookmarkFile = new("bookmarks.json", () => JsonSerializer.Serialize(Bookmarks, Store.Json));
    static readonly SavedFile SessionFile = new("session.json", () => JsonSerializer.Serialize(LastSession, Store.Json));

    public static List<Link> Bookmarks { get; private set; } = [];
    public static Session LastSession { get; private set; } = new();
    public static event Action? BookmarksChanged;

    public static void Load()
    {
        _history = (Read<List<HistoryItem>>(HistoryFile) ?? []).Where(h => !string.IsNullOrEmpty(h.Url)).DistinctBy(h => h.Url).ToDictionary(h => h.Url);
        Bookmarks = Read<List<Link>>(BookmarkFile) ?? [];
        LastSession = Read<Session>(SessionFile) ?? new();
    }

    static T? Read<T>(SavedFile file) where T : class
    {
        try { return file.Read() is { } text ? JsonSerializer.Deserialize<T>(text, Store.Json) : null; }
        catch (JsonException) { file.KeepBroken(); return null; }
    }

    public static void Flush() { HistoryFile.Flush(); BookmarkFile.Flush(); SessionFile.Flush(); }

    // ---- history ----

    public static void Visit(string url, string title)
    {
        if (!Store.Current.KeepHistory) return;
        if (!_history.TryGetValue(url, out var h)) _history[url] = h = new HistoryItem { Url = url };
        if (title.Length > 0) h.Title = title;
        h.Visits++;
        h.Last = DateTime.Now;
        if (_history.Count > MaxHistory)
            foreach (var old in _history.Values.OrderBy(x => x.Last).Take(MaxHistory / 10).ToList()) _history.Remove(old.Url);
        HistoryFile.Queue();
    }

    public static void Retitle(string url, string title)
    {
        if (title.Length == 0 || !_history.TryGetValue(url, out var h) || h.Title == title) return;
        h.Title = title;
        HistoryFile.Queue();
    }

    public static IEnumerable<HistoryItem> SearchHistory(string words)
    {
        var parts = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return _history.Values.Where(h => Matches(parts, h.Title, h.Url));
    }

    public static bool Matches(string[] words, string title, string url) =>
        words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase) || url.Contains(w, StringComparison.OrdinalIgnoreCase));

    public static void ForgetHistory(string? url = null)
    {
        if (url is null) _history.Clear(); else _history.Remove(url);
        HistoryFile.Queue();
    }

    // ---- bookmarks ----

    public static bool IsBookmarked(string url) => Bookmarks.Any(b => b.Url == url);

    public static void ToggleBookmark(string url, string title)
    {
        if (Bookmarks.RemoveAll(b => b.Url == url) == 0) Bookmarks.Add(new Link { Url = url, Title = title });
        SaveBookmarks();
    }

    public static void ReplaceBookmarks(List<Link> list) { Bookmarks = list; SaveBookmarks(); }

    static void SaveBookmarks() { BookmarkFile.Queue(); BookmarksChanged?.Invoke(); }

    // ---- session ----

    public static void SaveSession(Session s) { LastSession = s; SessionFile.Queue(); }

    // ---- site icons (kept locally, so tiles and suggestions never ask an outside service) ----

    static string IconPath(string host) =>
        Path.Combine(Store.Dir, "icons", string.Concat(host.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '_')) + ".png");

    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u.Host : "";

    public static void SaveIcon(string host, byte[] png)
    {
        if (host.Length is 0 or > 120) return;
        try
        {
            Directory.CreateDirectory(Path.Combine(Store.Dir, "icons"));
            File.WriteAllBytes(IconPath(host), png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* an icon isn't worth interrupting for */ }
    }

    public static byte[]? ReadIcon(string host)
    {
        var path = IconPath(host);
        try { return host.Length > 0 && File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (IOException) { return null; }
    }

    public static ImageSource? Icon(string url) => ReadIcon(HostOf(url)) is { } png ? Decode(png) : null;

    public static ImageSource? Decode(byte[] png)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = new MemoryStream(png);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException) { return null; }
    }
}
