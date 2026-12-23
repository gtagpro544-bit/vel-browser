using System.Collections.ObjectModel;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Vel;

/// <summary>The bar that Ctrl+L brings up: type a search or an address, press Enter, go there.</summary>
public partial class CommandBar : Window
{
    public sealed record Row(string Glyph, ImageSource? Icon, string Text, string Detail, string Url, BrowserTab? Tab = null);
    public sealed record ChipModel(Engine Engine, bool On, string Hint);

    static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(3),
        MaxResponseContentBufferSize = 200_000,
        DefaultRequestHeaders = { { "User-Agent", "DesktopBrowser/1.0" } }, // Wikipedia refuses requests without one
    };

    readonly MainWindow _main;
    readonly ObservableCollection<Row> _rows = [];
    readonly DispatcherTimer _askOnline = new() { Interval = TimeSpan.FromMilliseconds(140) };
    bool _typed, _closing;

    public CommandBar(MainWindow main)
    {
        _main = main;
        InitializeComponent();
        Results.ItemsSource = _rows;
        _askOnline.Tick += async (_, _) => { _askOnline.Stop(); await AddOnlineSuggestionsAsync(Input.Text); };
    }

    public void Open()
    {
        var s = Store.Current;
        var b = s.Bar;
        _closing = false;

        Card.Width = b.Width;
        Input.FontSize = Placeholder.FontSize = b.TextSize;
        Shadow.CornerRadius = Face.CornerRadius = new CornerRadius(b.Radius);
        Dim.Background = new SolidColorBrush(Color.FromArgb((byte)(b.Dim * 2.55), 0, 0, 0));
        Dim.CornerRadius = new CornerRadius(_main.WindowState == WindowState.Maximized ? 0 : 8);
        Chips.Visibility = b.ShowEngines ? Visibility.Visible : Visibility.Collapsed;
        Hints.Text = "Tab  next engine      Alt+Enter  " + (b.OpenIn == "new" ? "open in this tab" : "open in new tab") + "      Esc  close";

        var height = Cover();
        Card.Margin = new Thickness(16, b.Position == "top" ? 14 : Math.Max(20, height * .17), 16, 16);

        var url = _main.Active?.Url ?? "";
        Input.Text = b.PrefillAddress && !Pages.IsInternal(url) && url != "about:blank" ? url : "";
        _typed = false;
        Refresh();

        Show();
        Cover(); // again now that it is on the right monitor
        Activate();
        Input.Focus();
        Input.SelectAll();
        if (s.Animations) Animate();
    }

    /// <summary>Lay this window exactly over the browser window. Returns the height in layout units.</summary>
    double Cover()
    {
        var root = _main.Root;
        Point a = root.PointToScreen(new Point()), z = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        SetWindowPos(hwnd, 0, (int)a.X, (int)a.Y, (int)(z.X - a.X), (int)(z.Y - a.Y), 0x0010 | 0x0004 /* no activate, keep order */);
        return root.ActualHeight;
    }

    void Animate()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(130);
        var slide = new TranslateTransform();
        Card.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-10, 0, time) { EasingFunction = ease });
        Whole.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
    }

    /// <summary>Close the bar and put the keyboard back in the page.</summary>
    public void Dismiss()
    {
        if (_closing || !IsVisible) return;
        _closing = true;
        _askOnline.Stop();
        Hide();
        _main.Activate();
        _main.Active?.Focus();
    }

    void OnDeactivated(object? sender, EventArgs e)
    {
        if (_closing || !IsVisible) return;
        _closing = true;
        _askOnline.Stop();
        Hide();
    }

    void Dim_MouseDown(object sender, MouseButtonEventArgs e) => Dismiss();

    // ---------------------------------------------------------------- what to show

    void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        _typed = true;
        if (IsVisible) Refresh();
    }

    void Refresh()
    {
        var s = Store.Current;
        var text = Input.Text;
        var (engine, _) = Resolver.PickEngine(text, s);

        Placeholder.Text = $"Search with {engine.Name} or type an address";
        Placeholder.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Chips.ItemsSource = s.Engines.Where(e => e.InBar || e.Id == engine.Id)
            .Select(e => new ChipModel(e, e.Id == engine.Id, e.Keyword.Length > 0 ? $"Or type \"{e.Keyword}\" and a space first" : $"Search with {e.Name}")).ToList();

        _rows.Clear();
        _askOnline.Stop();
        var words = _typed ? text.Trim() : "";
        if (words.Length > 0 && Resolver.Resolve(words, s) is { } target)
        {
            if (target.IsSearch) _rows.Add(SearchRow(target.Engine!, target.Query));
            else
            {
                _rows.Add(new Row("\uE774", Library.Icon(target.Url), target.Query, "Go to address", target.Url));
                _rows.Add(SearchRow(s.CurrentEngine, words));
            }
            if (s.OnlineSuggestions && target.IsSearch && _main.Active?.IsPrivate != true) _askOnline.Start();
        }
        AddLocalMatches(words, s.Bar.MaxResults);
        Results.SelectedIndex = words.Length > 0 ? 0 : -1;
        Results.Visibility = Line.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static Row SearchRow(Engine e, string query) => new("\uE721", null, query, "Search " + e.Name, e.For(query));

    void AddLocalMatches(string text, int max)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var seen = _rows.Select(r => r.Url).ToHashSet();
        var room = max - _rows.Count;

        void Add(Row r) { if (room > 0 && seen.Add(r.Url)) { _rows.Add(r); room--; } }

        foreach (var t in _main.Tabs.Where(t => t != _main.Active && !Pages.IsInternal(t.Url) && Library.Matches(words, t.Title, t.Url)).Take(3))
            Add(new Row("\uE737", t.Icon, t.Title, "Switch to tab", t.Url, t));
        foreach (var b in Library.Bookmarks.Where(b => Library.Matches(words, b.Title, b.Url)).Take(3))
            Add(new Row("\uE735", Library.Icon(b.Url), b.Title, "Bookmark", b.Url));
        foreach (var h in Library.SearchHistory(text).OrderByDescending(h => Score(h, text)).Take(max))
            Add(new Row("\uE81C", Library.Icon(h.Url), h.Title.Length > 0 ? h.Title : h.Url, Library.HostOf(h.Url), h.Url));
    }

    /// <summary>Pages you visit often and recently come first, and so do sites whose name starts with what you typed.</summary>
    static double Score(HistoryItem h, string text)
    {
        var host = Library.HostOf(h.Url);
        if (host.StartsWith("www.")) host = host[4..];
        return Math.Log(1 + h.Visits) - (DateTime.Now - h.Last).TotalDays * .08 + (text.Length > 0 && host.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 3 : 0);
    }

    /// <summary>Optional: the search engine's own suggestions. Off unless switched on, as it sends what you type.</summary>
    async Task AddOnlineSuggestionsAsync(string text)
    {
        var (engine, query) = Resolver.PickEngine(text, Store.Current);
        if (query.Length == 0 || !engine.Suggest.StartsWith("https://") || !engine.Suggest.Contains("%s")) return;
        try
        {
            using var json = JsonDocument.Parse(await Http.GetStringAsync(engine.Suggest.Replace("%s", Uri.EscapeDataString(query))));
            if (Input.Text != text || !IsVisible) return; // typed on meanwhile
            var limit = Store.Current.Bar.MaxResults + 4;
            var keep = Results.SelectedIndex;
            foreach (var q in ReadSuggestions(json.RootElement))
            {
                if (_rows.Count >= limit) break;
                if (_rows.All(r => !r.Text.Equals(q, StringComparison.OrdinalIgnoreCase))) _rows.Add(SearchRow(engine, q));
            }
            Results.SelectedIndex = keep;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or IndexOutOfRangeException or KeyNotFoundException) { /* suggestions are a bonus */ }
    }

    /// <summary>Most engines answer ["words", ["suggestion", …]]. Bing has its own shape.</summary>
    static List<string> ReadSuggestions(JsonElement root) => root.ValueKind == JsonValueKind.Array
        ? [.. root[1].EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0)]
        : [.. root.GetProperty("AS").GetProperty("Results").EnumerateArray().SelectMany(r => r.GetProperty("Suggests").EnumerateArray()).Select(x => x.GetProperty("Txt").GetString()!)];

    // ---------------------------------------------------------------- keys and clicks

    void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;
        if (Commands.GestureOf(e) is { } g && g == Commands.Gesture("openBar")) Dismiss();
        else if (key == Key.Escape) Dismiss();
        else if (key == Key.Down) Select(1);
        else if (key == Key.Up) Select(-1);
        else if (key == Key.Tab) { Commands.NextEngine(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1); Refresh(); }
        else if (key == Key.Return) Accept(Results.SelectedItem as Row, flip: Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        else e.Handled = false;
    }

    void Select(int by)
    {
        if (_rows.Count == 0) return;
        var i = Results.SelectedIndex + by;
        Results.SelectedIndex = i < 0 ? _rows.Count - 1 : i >= _rows.Count ? 0 : i;
        Results.ScrollIntoView(Results.SelectedItem);
    }

    void Accept(Row? row, bool flip)
    {
        var url = row?.Url ?? Resolver.Resolve(Input.Text, Store.Current)?.Url;
        if (url is null) return;
        Dismiss();
        if (row?.Tab is { } tab) { _main.Activate(tab); return; }
        var onNewTabPage = _main.Active?.Url.StartsWith(Pages.NewTab) == true;
        _main.Go(url, !onNewTabPage && (Store.Current.Bar.OpenIn == "new") != flip);
    }

    void Row_Click(object sender, MouseButtonEventArgs e) => Accept((Row)((ListBoxItem)sender).DataContext, Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
    void Row_MouseMove(object sender, MouseEventArgs e) => ((ListBoxItem)sender).IsSelected = true;

    void Chip_Click(object sender, RoutedEventArgs e)
    {
        var s = Store.Current;
        var picked = ((ChipModel)((Button)sender).DataContext).Engine;
        // Leaving a keyword like "yt" in front would override the engine that was just clicked.
        var (byKeyword, query) = Resolver.PickEngine(Input.Text, s);
        if (byKeyword.Id != s.Engine) { Input.Text = query; Input.CaretIndex = query.Length; }
        Store.Set("engine", picked.Id);
        Refresh();
        Input.Focus();
    }

    [LibraryImport("user32.dll")] private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
