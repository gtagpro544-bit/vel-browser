using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;

namespace Vel;

/// <summary>Everything the user can customize. Saved as settings.json.</summary>
public sealed class Settings
{
    // Look
    public ColorSet Colors { get; set; } = new();
    public string Font { get; set; } = "Segoe UI Variable Text";
    public double UiScale { get; set; } = 1;
    public double Radius { get; set; } = 9;
    public double Gap { get; set; } = 6;
    public bool Animations { get; set; } = true;

    // Layout
    public string TabPosition { get; set; } = "top";        // top | left | right | bottom
    public string ToolbarPosition { get; set; } = "top";    // top | bottom | hidden
    public double TabWidth { get; set; } = 220;
    public double SidebarWidth { get; set; } = 230;
    public string AddressAlign { get; set; } = "left";      // left | center
    public bool ShowBookmarksBar { get; set; }
    public List<ToolItem> Toolbar { get; set; } = ToolItem.Defaults();

    // Search
    public string Engine { get; set; } = "google";
    public List<Engine> Engines { get; set; } = Vel.Engine.Defaults();
    public bool OnlineSuggestions { get; set; }
    public BarSettings Bar { get; set; } = new();

    // Pages
    public NewTabSettings NewTab { get; set; } = new();
    public string Startup { get; set; } = "newtab";         // newtab | restore | home
    public string Homepage { get; set; } = "";
    public bool SwitchToNewTabs { get; set; } = true;
    public string PageTheme { get; set; } = "auto";         // auto | light | dark
    public bool ForceDark { get; set; }
    public double Zoom { get; set; } = 1;
    public string SiteCss { get; set; } = "";
    public string Tracking { get; set; } = "balanced";      // none | basic | balanced | strict
    public bool SavePasswords { get; set; }
    public bool Autofill { get; set; } = true;
    public bool KeepHistory { get; set; } = true;

    /// <summary>Only the shortcuts the user changed; "" means switched off.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new();

    public Engine CurrentEngine => Engines.FirstOrDefault(e => e.Id == Engine) ?? Engines[0];

    /// <summary>Settings can be hand-edited or imported, so nothing out of range gets past here.</summary>
    public void Sanitize()
    {
        Colors ??= new(); Bar ??= new(); NewTab ??= new(); Shortcuts ??= new(); Toolbar ??= []; Engines ??= [];
        Font = string.IsNullOrWhiteSpace(Font) ? "Segoe UI" : Font;
        UiScale = Clamp(UiScale, .8, 1.5, 1);
        Radius = Clamp(Radius, 0, 18, 9);
        Gap = Clamp(Gap, 2, 24, 6);
        TabWidth = Clamp(TabWidth, 90, 360, 220);
        SidebarWidth = Clamp(SidebarWidth, 60, 420, 230);
        Zoom = Clamp(Zoom, .5, 2.5, 1);
        TabPosition = OneOf(TabPosition, "top", "left", "right", "bottom");
        ToolbarPosition = OneOf(ToolbarPosition, "top", "bottom", "hidden");
        AddressAlign = OneOf(AddressAlign, "left", "center");
        Startup = OneOf(Startup, "newtab", "restore", "home");
        PageTheme = OneOf(PageTheme, "auto", "light", "dark");
        Tracking = OneOf(Tracking, "balanced", "none", "basic", "strict");
        Homepage ??= ""; SiteCss ??= "";

        Bar.Position = OneOf(Bar.Position, "center", "top");
        Bar.OpenIn = OneOf(Bar.OpenIn, "current", "new");
        Bar.Width = Clamp(Bar.Width, 420, 1100, 680);
        Bar.TextSize = Clamp(Bar.TextSize, 13, 30, 19);
        Bar.Radius = Clamp(Bar.Radius, 0, 28, 16);
        Bar.Dim = Clamp(Bar.Dim, 0, 85, 40);
        Bar.MaxResults = (int)Clamp(Bar.MaxResults, 1, 12, 7);

        Engines.RemoveAll(e => e is null || string.IsNullOrWhiteSpace(e.Id) || !e.IsValid);
        if (Engines.Count == 0) Engines = Vel.Engine.Defaults();
        if (Engines.All(e => e.Id != Engine)) Engine = Engines[0].Id;

        // Keep every known button in the list exactly once, so upgrades and bad imports can't lose one.
        var known = ToolItem.Defaults();
        Toolbar = Toolbar.Where(t => t is not null && known.Any(k => k.Id == t.Id)).DistinctBy(t => t.Id).ToList();
        Toolbar.AddRange(known.Where(k => Toolbar.All(t => t.Id != k.Id)));

        NewTab.Tiles = (NewTab.Tiles ?? []).Where(t => t is not null && !string.IsNullOrWhiteSpace(t.Url)).ToList();
    }

    static double Clamp(double v, double lo, double hi, double fallback) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;
    static string OneOf(string? v, params string[] allowed) => allowed.Contains(v) ? v! : allowed[0];
}

public sealed class ColorSet
{
    public string Theme { get; set; } = "Harbor";
    public string Frame { get; set; } = "#161D2B";
    public string Frame2 { get; set; } = "#25304A";
    public bool Gradient { get; set; }
    public string Toolbar { get; set; } = "#222C3F";
    public string Field { get; set; } = "#2E3A52";
    public string Text { get; set; } = "#E8ECF4";
    public string Accent { get; set; } = "#FF9466";
}

public sealed class ToolItem
{
    public string Id { get; set; } = "";
    public bool On { get; set; } = true;

    public static List<ToolItem> Defaults() =>
    [
        new() { Id = "back" }, new() { Id = "forward" }, new() { Id = "reload" }, new() { Id = "home", On = false },
        new() { Id = "address" }, new() { Id = "engine" }, new() { Id = "bookmark" },
        new() { Id = "history", On = false }, new() { Id = "downloads", On = false },
        new() { Id = "private", On = false }, new() { Id = "settings" }, new() { Id = "menu" },
    ];
}

public sealed class BarSettings
{
    public string Position { get; set; } = "center";
    public string OpenIn { get; set; } = "current";
    public double Width { get; set; } = 680;
    public double TextSize { get; set; } = 19;
    public double Radius { get; set; } = 16;
    public double Dim { get; set; } = 40;
    public int MaxResults { get; set; } = 7;
    public bool ShowEngines { get; set; } = true;
    public bool PrefillAddress { get; set; } = true;
}

public sealed class NewTabSettings
{
    public string Background { get; set; } = "theme";       // theme | color | gradient | image
    public string Color1 { get; set; } = "#161D2B";
    public string Color2 { get; set; } = "#7A3E4E";
    public double Angle { get; set; } = 160;
    public double Blur { get; set; }
    public double Shade { get; set; } = 25;
    public long ImageVersion { get; set; }
    public string Align { get; set; } = "left";             // left | center
    public bool Clock { get; set; } = true;
    public bool Clock24 { get; set; }
    public bool Seconds { get; set; }
    public double ClockSize { get; set; } = 112;
    public bool Greeting { get; set; } = true;
    public string Name { get; set; } = "";
    public bool Search { get; set; } = true;
    public bool ShowTiles { get; set; } = true;
    public string Css { get; set; } = "";
    public List<Link> Tiles { get; set; } =
    [
        new() { Title = "YouTube", Url = "https://www.youtube.com/" },
        new() { Title = "Wikipedia", Url = "https://www.wikipedia.org/" },
        new() { Title = "Reddit", Url = "https://www.reddit.com/" },
        new() { Title = "GitHub", Url = "https://github.com/" },
    ];
}

public sealed class Link
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
}

public sealed class Engine
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Address with %s where the search words go.</summary>
    public string Url { get; set; } = "";
    /// <summary>Typing "keyword words" in the bar searches here just this once.</summary>
    public string Keyword { get; set; } = "";
    public string Suggest { get; set; } = "";
    /// <summary>Shown as a button in the Ctrl+L bar.</summary>
    public bool InBar { get; set; } = true;

    public bool IsValid => !string.IsNullOrWhiteSpace(Name) && Url?.Contains("%s") == true
        && Uri.TryCreate(Url.Replace("%s", "x"), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    public string For(string query) => Url.Replace("%s", Uri.EscapeDataString(query));

    public static List<Engine> Defaults() =>
    [
        new() { Id = "google", Name = "Google", Keyword = "g", Url = "https://www.google.com/search?q=%s", Suggest = "https://suggestqueries.google.com/complete/search?client=firefox&q=%s" },
        new() { Id = "duckduckgo", Name = "DuckDuckGo", Keyword = "d", Url = "https://duckduckgo.com/?q=%s", Suggest = "https://duckduckgo.com/ac/?type=list&q=%s" },
        new() { Id = "bing", Name = "Bing", Keyword = "b", Url = "https://www.bing.com/search?q=%s", Suggest = "https://api.bing.com/qsonhs.aspx?q=%s" },
        new() { Id = "brave", Name = "Brave", Keyword = "br", Url = "https://search.brave.com/search?q=%s" },
        new() { Id = "startpage", Name = "Startpage", Keyword = "sp", Url = "https://www.startpage.com/do/search?q=%s" },
        new() { Id = "ecosia", Name = "Ecosia", Keyword = "ec", Url = "https://www.ecosia.org/search?q=%s", InBar = false },
        new() { Id = "yahoo", Name = "Yahoo", Keyword = "y", Url = "https://search.yahoo.com/search?p=%s", InBar = false },
        new() { Id = "youtube", Name = "YouTube", Keyword = "yt", Url = "https://www.youtube.com/results?search_query=%s", Suggest = "https://suggestqueries.google.com/complete/search?client=firefox&ds=yt&q=%s" },
        new() { Id = "wikipedia", Name = "Wikipedia", Keyword = "w", Url = "https://en.wikipedia.org/w/index.php?search=%s", Suggest = "https://en.wikipedia.org/w/api.php?action=opensearch&search=%s" },
        new() { Id = "reddit", Name = "Reddit", Keyword = "r", Url = "https://www.reddit.com/search/?q=%s" },
        new() { Id = "github", Name = "GitHub", Keyword = "gh", Url = "https://github.com/search?q=%s", InBar = false },
    ];
}

/// <summary>Loads, changes and saves the settings, and tells the rest of the app when they change.</summary>
public static class Store
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // Not %LOCALAPPDATA%: a packaged app that starts VEL would get a private copy of that folder, so your
    // settings would depend on how VEL was opened. VEL_DATA overrides the location (used for testing).
    public static readonly string Dir = Environment.GetEnvironmentVariable("VEL_DATA") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vel-browser");

    static readonly SavedFile File = new("settings.json", () => Raw!.ToJsonString(Json));

    public static JsonNode Raw { get; private set; } = new JsonObject();
    public static Settings Current { get; private set; } = new();

    /// <summary>The argument is whoever made the change, so a page can ignore its own edits.</summary>
    public static event Action<object?>? Changed;

    public static void Load()
    {
        Settings? s = null;
        try { if (File.Read() is { } text) s = JsonSerializer.Deserialize<Settings>(text, Json); }
        catch (JsonException) { File.KeepBroken(); }
        Adopt(s ?? new Settings());
    }

    /// <summary>Change one setting by its path, e.g. "bar.width". Returns false if the value doesn't fit.</summary>
    public static bool Set(string path, JsonNode? value, object? sender = null)
    {
        var copy = Raw.DeepClone();
        var parts = path.Split('.');
        JsonNode? node = copy;
        foreach (var p in parts[..^1]) node = (node as JsonObject)?[p];
        if (node is not JsonObject target) return false;
        target[parts[^1]] = value?.DeepClone();
        return Replace(copy, sender);
    }

    public static bool Replace(JsonNode json, object? sender = null)
    {
        try
        {
            if (json.Deserialize<Settings>(Json) is not Settings s) return false;
            Adopt(s);
        }
        catch (JsonException) { return false; }
        File.Queue();
        Changed?.Invoke(sender);
        return true;
    }

    public static void Reset() => Replace(JsonSerializer.SerializeToNode(new Settings(), Json)!);

    public static void Flush() => File.Flush();

    static void Adopt(Settings s)
    {
        s.Sanitize();
        Current = s;
        Raw = JsonSerializer.SerializeToNode(s, Json)!;
    }
}

/// <summary>A text file in the data folder, written shortly after the last change and never half-written.</summary>
public sealed class SavedFile
{
    readonly string _path;
    readonly Func<string> _content;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public SavedFile(string name, Func<string> content)
    {
        _path = Path.Combine(Store.Dir, name);
        _content = content;
        _timer.Tick += (_, _) => Flush();
    }

    public string? Read() => File.Exists(_path) ? File.ReadAllText(_path) : null;

    public void KeepBroken() => File.Copy(_path, _path + ".broken", true);

    public void Queue() { _timer.Stop(); _timer.Start(); }

    public void Flush()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        try
        {
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(_path + ".tmp", _content());
            File.Move(_path + ".tmp", _path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _timer.Start(); /* file busy: try again */ }
    }
}
