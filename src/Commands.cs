using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Vel;

public sealed record Command(string Id, string Name, string Default, Action<MainWindow> Run, bool Repeats = false);

/// <summary>Everything a keyboard shortcut can do. Each one can be changed in settings.</summary>
public static partial class Commands
{
    public static readonly Command[] All =
    [
        new("openBar", "Open the search bar", "Ctrl+L", w => w.OpenBar()),
        new("nextEngine", "Next search engine", "Ctrl+E", _ => NextEngine(1)),
        new("newTab", "New tab", "Ctrl+T", w => w.AddTab(Pages.NewTab)),
        new("closeTab", "Close tab", "Ctrl+W", w => { if (w.Active is { } t) w.CloseTab(t); }),
        new("reopenTab", "Reopen closed tab", "Ctrl+Shift+T", w => w.ReopenTab()),
        new("nextTab", "Next tab", "Ctrl+Tab", w => w.StepTab(1), true),
        new("previousTab", "Previous tab", "Ctrl+Shift+Tab", w => w.StepTab(-1), true),
        new("privateTab", "New private tab", "Ctrl+Shift+N", w => w.AddTab(Pages.NewTab, true)),
        new("newWindow", "New window", "Ctrl+N", _ => new MainWindow([], first: false).Show()),
        new("back", "Back", "Alt+Left", w => w.Active?.Back()),
        new("forward", "Forward", "Alt+Right", w => w.Active?.Forward()),
        new("reload", "Reload or stop", "Ctrl+R", w => w.Active?.ReloadOrStop()),
        new("home", "Home page", "Alt+Home", w => w.Go(Resolver.Resolve(Store.Current.Homepage, Store.Current)?.Url ?? Pages.NewTab, false)),
        new("bookmark", "Bookmark this page", "Ctrl+D", w => { if (w.Active is { } t && !Pages.IsInternal(t.Url)) Library.ToggleBookmark(t.Url, t.Title); }),
        new("bookmarksBar", "Show or hide bookmarks bar", "Ctrl+Shift+B", _ => Store.Set("showBookmarksBar", !Store.Current.ShowBookmarksBar)),
        new("history", "History", "Ctrl+H", w => w.OpenPage(Pages.Settings + "#history")),
        new("downloads", "Downloads", "Ctrl+J", w => w.Active?.Core?.OpenDefaultDownloadDialog()),
        new("sideTabs", "Switch top or side tabs", "Ctrl+Shift+S", _ => Store.Set("tabPosition", Store.Current.TabPosition is "left" or "right" ? "top" : "left")),
        new("focusMode", "Focus mode (hide all bars)", "Ctrl+Shift+H", w => w.ToggleFocusMode()),
        new("fullScreen", "Full screen", "F11", w => w.ToggleFullScreen()),
        new("settings", "Settings", "Ctrl+,", w => w.OpenPage(Pages.Settings)),
    ];

    public static string Gesture(string id) => Store.Current.Shortcuts.TryGetValue(id, out var g) ? g : All.First(c => c.Id == id).Default;
    public static string Name(string id) => All.First(c => c.Id == id).Name;
    public static void Run(string id, MainWindow w) => All.First(c => c.Id == id).Run(w);
    public static Command? Find(string gesture) => All.FirstOrDefault(c => Gesture(c.Id) == gesture);

    /// <summary>Moves to the next engine shown in the bar.</summary>
    public static void NextEngine(int by)
    {
        var s = Store.Current;
        var list = s.Engines.Where(e => e.InBar || e.Id == s.Engine).ToList();
        var at = list.FindIndex(e => e.Id == s.Engine);
        Store.Set("engine", list[(at + by + list.Count) % list.Count].Id);
    }

    /// <summary>"Ctrl+Shift+T" for a key press, or null for plain typing.</summary>
    public static string? GestureOf(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return null;

        // GetKeyState answers for the moment of this key press. GetAsyncKeyState answers for right now, which
        // is too late when someone taps Ctrl+Shift+T and has already let go of Shift.
        bool ctrl = Held(0x11), alt = Held(0x12), shift = Held(0x10);
        var function = key is >= Key.F1 and <= Key.F24;
        if (!ctrl && !alt && !function) return null;
        if (ctrl && Held(0xA5)) return null; // AltGr, which types characters like @ and € on many keyboards

        return (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + NameOf(key);
    }

    static string NameOf(Key k) => k switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (k - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num" + (k - Key.NumPad0),
        Key.OemComma => ",", Key.OemPeriod => ".", Key.OemPlus => "=", Key.OemMinus => "-",
        Key.Oem1 => ";", Key.Oem2 => "/", Key.Oem3 => "`", Key.Oem4 => "[", Key.Oem5 => "\\", Key.Oem6 => "]", Key.Oem7 => "'",
        Key.PageUp => "PageUp", Key.PageDown => "PageDown", Key.Return => "Enter", Key.Back => "Backspace",
        _ => k.ToString(),
    };

    static bool Held(int vk) => (GetKeyState(vk) & 0x8000) != 0;
    [LibraryImport("user32.dll")] private static partial short GetKeyState(int vk);
}
