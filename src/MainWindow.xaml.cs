using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Vel;

public partial class MainWindow : Window
{
    readonly string[] _args;
    readonly bool _first;
    readonly CommandBar _bar;
    readonly Stack<Link> _closedTabs = new();
    bool _focusMode, _fullScreen;
    WindowState _stateBeforeFullScreen;
    Rect _boundsBeforeFullScreen;

    // Toolbar parts that change with the page; null when the user has hidden them.
    Button? _back, _forward, _reload, _star, _engine;
    TextBlock? _address, _lock;

    public MainWindow(string[] args, bool first = true)
    {
        _args = args;
        _first = first;
        InitializeComponent();
        TabItems.ItemsSource = Tabs;
        _bar = new CommandBar(this);

        Store.Changed += OnSettingsChanged;
        Library.BookmarksChanged += OnBookmarksChanged;
        StateChanged += (_, _) => FitToScreen();
        SourceInitialized += (_, _) => TintBorder();
        Loaded += (_, _) => { _bar.Owner = this; OpenFirstTabs(); };

        BuildToolbar();
        ApplyLayout();
        OnBookmarksChanged();
    }

    public ObservableCollection<BrowserTab> Tabs { get; } = [];
    public BrowserTab? Active { get; private set; }

    /// <summary>The settings page is waiting for the next key press, to use as a shortcut.</summary>
    public Action<string>? CaptureShortcut { get; set; }

    // ---------------------------------------------------------------- tabs

    void OpenFirstTabs()
    {
        var s = Store.Current;
        var last = Library.LastSession;
        if (_args.Length > 0) OpenFromOutside(_args);
        else if (_first && s.Startup == "restore" && last.Tabs.Count > 0)
        {
            // Only the tab you were on loads now; the others load when you click them.
            foreach (var t in last.Tabs) Insert(new BrowserTab(this, t.Url, title: t.Title), Tabs.Count);
            Activate(Tabs[Math.Clamp(last.Active, 0, Tabs.Count - 1)]);
        }
        else if (_first && s.Startup == "home") AddTab(HomeUrl);
        if (Tabs.Count == 0) AddTab(Pages.NewTab);
    }

    static string HomeUrl => Resolver.Resolve(Store.Current.Homepage, Store.Current)?.Url ?? Pages.NewTab;

    /// <summary>Addresses from the command line, or from a second copy of VEL being opened.</summary>
    public void OpenFromOutside(string[] args)
    {
        foreach (var a in args) if (Resolver.Resolve(a, Store.Current) is { } t) AddTab(t.Url);
        if (args.Length == 0) AddTab(Pages.NewTab);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public BrowserTab AddTab(string? url, bool isPrivate = false, BrowserTab? after = null, bool activate = true)
    {
        var tab = new BrowserTab(this, url, isPrivate) { Opener = after };
        var at = Tabs.Count;
        if (after is not null && Tabs.IndexOf(after) is >= 0 and var i)
        {
            at = i + 1;
            while (at < Tabs.Count && Tabs[at].Opener == after) at++; // keep several links in the order they were opened
        }
        Insert(tab, at);
        if (activate || Active is null) Activate(tab);
        return tab;
    }

    void Insert(BrowserTab tab, int at)
    {
        tab.PropertyChanged += Tab_PropertyChanged;
        Tabs.Insert(at, tab);
        SaveSession();
    }

    public async void Activate(BrowserTab tab)
    {
        if (!Tabs.Contains(tab)) return;
        if (Active is { } old && old != tab)
        {
            old.IsActive = false;
            if (old.View is { } v) v.Visibility = Visibility.Hidden;
        }
        Active = tab;
        tab.IsActive = true;
        if (tab.View is { } view) view.Visibility = Visibility.Visible;
        (TabItems.ItemContainerGenerator.ContainerFromItem(tab) as FrameworkElement)?.BringIntoView();
        RefreshToolbar();
        SaveSession();
        try { await tab.StartAsync(); }
        catch (Exception e) when (e is COMException or InvalidOperationException)
        {
            if (Tabs.Contains(tab)) MessageBox.Show(this, "This tab couldn't start.\n\n" + e.Message, "VEL");
            return;
        }
        if (Active == tab && !_bar.IsVisible) tab.Focus();
    }

    public void CloseTab(BrowserTab tab)
    {
        var at = Tabs.IndexOf(tab);
        if (at < 0) return;
        if (!tab.IsPrivate && !Pages.IsInternal(tab.Url)) _closedTabs.Push(new Link { Url = tab.Url, Title = tab.Title });
        tab.PropertyChanged -= Tab_PropertyChanged;
        if (Tabs.Count == 1) { Close(); return; }
        Tabs.RemoveAt(at);
        if (Active == tab)
        {
            Active = null;
            Activate(Tabs[Math.Min(at, Tabs.Count - 1)]);
        }
        tab.Close();
        SaveSession();
    }

    public void ReopenTab() { if (_closedTabs.TryPop(out var t)) AddTab(t.Url); }

    public void StepTab(int by)
    {
        if (Active is not null) Activate(Tabs[(Tabs.IndexOf(Active) + by + Tabs.Count) % Tabs.Count]);
    }

    /// <summary>Open an address in this tab, or in a new one.</summary>
    public void Go(string url, bool newTab)
    {
        if (newTab || Active is null) AddTab(url, Active?.IsPrivate == true, Active);
        else { Active.Navigate(url); Active.Focus(); }
    }

    /// <summary>Show one of VEL's own pages, reusing its tab if it is already open.</summary>
    public void OpenPage(string url)
    {
        var page = url.Split('#')[0];
        if (Tabs.FirstOrDefault(t => t.Url.StartsWith(page)) is { } open) { open.Navigate(url); Activate(open); }
        else if (Active is { IsPrivate: false } a && a.Url.StartsWith(Pages.NewTab)) a.Navigate(url);
        else AddTab(url);
    }

    void SaveSession()
    {
        var keep = Tabs.Where(t => !t.IsPrivate).ToList();
        Library.SaveSession(new Session
        {
            Tabs = keep.Select(t => new Link { Url = t.Url, Title = t.Title }).ToList(),
            Active = Active is null ? 0 : Math.Max(0, keep.IndexOf(Active)),
        });
    }

    void Tab_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BrowserTab.Url) or nameof(BrowserTab.Title)) SaveSession();
        if (sender == Active) RefreshToolbar();
    }

    // Mouse: click to switch, middle-click to close, drag to reorder.
    BrowserTab? _dragging;
    Point _dragFrom;

    void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var box = (Border)sender;
        var tab = (BrowserTab)box.DataContext;
        if (e.ChangedButton == MouseButton.Middle) { CloseTab(tab); e.Handled = true; }
        if (e.ChangedButton != MouseButton.Left) return;
        Activate(tab);
        _dragging = tab;
        _dragFrom = e.GetPosition(TabItems);
        box.CaptureMouse();
        e.Handled = true;
    }

    void Tab_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging is null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(TabItems);
        if ((p - _dragFrom).Length < 6) return;
        var from = Tabs.IndexOf(_dragging);
        var vertical = Strip.GetVertical(TabStrip);
        for (var i = 0; i < Tabs.Count; i++)
        {
            if (i == from || TabItems.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c) continue;
            var at = c.TranslatePoint(new Point(c.ActualWidth / 2, c.ActualHeight / 2), TabItems);
            var passed = vertical ? (i < from ? p.Y < at.Y : p.Y > at.Y) : (i < from ? p.X < at.X : p.X > at.X);
            if (!passed) continue;
            Tabs.Move(from, i);
            SaveSession();
            break;
        }
    }

    void Tab_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = null;
        ((Border)sender).ReleaseMouseCapture();
        Active?.Focus();
    }

    void Tab_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var box = (Border)sender;
        var tab = (BrowserTab)box.DataContext;
        Fill(box.ContextMenu,
            Item("New tab", () => Commands.Run("newTab", this), Commands.Gesture("newTab")),
            Item("Duplicate", () => AddTab(tab.Url, tab.IsPrivate, tab)),
            Item(tab.IsMuted ? "Unmute" : "Mute", tab.ToggleMute, enabled: tab.Core is not null),
            null,
            Item("Close", () => CloseTab(tab), Commands.Gesture("closeTab")),
            Item("Close other tabs", () => { foreach (var t in Tabs.Where(t => t != tab).ToList()) CloseTab(t); }, enabled: Tabs.Count > 1),
            Item("Reopen closed tab", ReopenTab, Commands.Gesture("reopenTab"), enabled: _closedTabs.Count > 0));
    }

    void TabClose_Click(object sender, RoutedEventArgs e) => CloseTab((BrowserTab)((Button)sender).DataContext);
    void TabSound_Click(object sender, RoutedEventArgs e) => ((BrowserTab)((Button)sender).DataContext).ToggleMute();
    void NewTab_Click(object sender, RoutedEventArgs e) => Commands.Run("newTab", this);

    // ---------------------------------------------------------------- toolbar

    void BuildToolbar()
    {
        _back = _forward = _reload = _star = _engine = null;
        _address = _lock = null;
        Toolbar.Children.Clear();
        Toolbar.ColumnDefinitions.Clear();
        foreach (var item in Store.Current.Toolbar)
        {
            var isAddress = item.Id == "address"; // even when hidden it keeps its place as the stretchy gap
            if (!item.On && !isAddress) continue;
            Toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = isAddress ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            if (!item.On) continue;
            FrameworkElement part = item.Id switch
            {
                "back" => _back = IconButton("\uE72B", "back"),
                "forward" => _forward = IconButton("\uE72A", "forward"),
                "reload" => _reload = IconButton("\uE72C", "reload"),
                "home" => IconButton("\uE80F", "home"),
                "address" => AddressButton(),
                "engine" => _engine = EngineButton(),
                "bookmark" => _star = IconButton("\uE734", "bookmark"),
                "history" => IconButton("\uE81C", "history"),
                "downloads" => IconButton("\uE896", "downloads"),
                "private" => IconButton("\uE727", "privateTab"),
                "settings" => IconButton("\uE713", "settings"),
                _ => MenuButton(),
            };
            Grid.SetColumn(part, Toolbar.ColumnDefinitions.Count - 1);
            Toolbar.Children.Add(part);
        }
        RefreshToolbar();
    }

    Button IconButton(string glyph, string command)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph };
        var gesture = Commands.Gesture(command);
        b.ToolTip = Commands.Name(command) + (gesture.Length > 0 ? $"  ({gesture})" : "");
        AutomationProperties.SetName(b, Commands.Name(command));
        b.Click += (_, _) => Commands.Run(command, this);
        return b;
    }

    /// <summary>Shows where you are. Clicking it opens the same bar as Ctrl+L.</summary>
    Button AddressButton()
    {
        _lock = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        _address = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel();
        row.Children.Add(_lock);
        row.Children.Add(_address);
        var b = new Button { Style = (Style)FindResource("PlainButton"), Content = row, Height = 34, Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(12, 0, 12, 0) };
        b.HorizontalContentAlignment = Store.Current.AddressAlign == "center" ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        b.SetResourceReference(BackgroundProperty, "FieldBrush");
        b.SetResourceReference(ForegroundProperty, "FieldTextBrush");
        AutomationProperties.SetName(b, "Address");
        b.Click += (_, _) => OpenBar();
        return b;
    }

    Button EngineButton()
    {
        var b = new Button { Style = (Style)FindResource("PlainButton"), Height = 34, ToolTip = $"Search engine  ({Commands.Gesture("nextEngine")} for the next one)" };
        AutomationProperties.SetName(b, "Search engine");
        b.Click += (_, _) =>
        {
            var s = Store.Current;
            var items = s.Engines.Select(e => Item(e.Name, () => Store.Set("engine", e.Id), e.Keyword, check: e.Id == s.Engine)).ToList<MenuItem?>();
            Popup(b, [.. items, null, Item("Edit search engines…", () => OpenPage(Pages.Settings + "#search"))]);
        };
        return b;
    }

    Button MenuButton()
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE712", ToolTip = "Menu" };
        AutomationProperties.SetName(b, "Menu");
        MenuItem Cmd(string id, bool enabled = true) => Item(Commands.Name(id), () => Commands.Run(id, this), Commands.Gesture(id), enabled);
        b.Click += (_, _) => Popup(b,
            Cmd("newTab"), Cmd("privateTab"), Cmd("newWindow"), Cmd("reopenTab", _closedTabs.Count > 0),
            null, Cmd("bookmarksBar"), Cmd("history"), Cmd("downloads"),
            null, Cmd("sideTabs"), Cmd("focusMode"), Cmd("fullScreen"), Item("Print…", () => Active?.Core?.ShowPrintUI(), "Ctrl+P"),
            null, Cmd("settings"), Item("Close VEL", Close));
        return b;
    }

    public void RefreshToolbar()
    {
        var tab = Active;
        Title = tab is null ? "VEL" : tab.Title + " - VEL";
        if (_back is not null) _back.IsEnabled = tab?.CanGoBack == true;
        if (_forward is not null) _forward.IsEnabled = tab?.CanGoForward == true;
        if (_reload is not null) _reload.Content = tab?.IsLoading == true ? "\uE711" : "\uE72C";
        if (_engine is not null) _engine.Content = Store.Current.CurrentEngine.Name;
        var url = tab?.Url ?? "";
        if (_star is not null)
        {
            var on = Library.IsBookmarked(url);
            _star.Content = on ? "\uE735" : "\uE734";
            _star.SetResourceReference(ForegroundProperty, on ? "AccentBrush" : "TextBrush");
        }
        if (_address is null || _lock is null) return;
        var (glyph, text) = Describe(url);
        _lock.Text = glyph;
        _address.Text = text;
        _address.Opacity = _lock.Opacity = Pages.IsInternal(url) ? .65 : 1;
    }

    static (string Glyph, string Text) Describe(string url)
    {
        if (url.StartsWith(Pages.Settings)) return ("\uE713", "VEL settings");
        if (Pages.IsInternal(url) || url == "about:blank") return ("\uE721", "Search or type an address");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return ("\uE774", url);
        if (u.Scheme == "https") return ("\uE72E", Uri.UnescapeDataString(url[8..]).TrimEnd('/'));
        if (u.Scheme == "http") return u.IsLoopback ? ("\uE774", url[7..].TrimEnd('/')) : ("\uE7BA", "Not secure  " + url[7..].TrimEnd('/'));
        return ("\uE774", url);
    }

    // ---------------------------------------------------------------- bookmarks bar

    void OnBookmarksChanged()
    {
        BookmarkItems.ItemsSource = Library.Bookmarks.ToList();
        var key = Commands.Gesture("bookmark");
        NoBookmarks.Text = "Your bookmarks go here. " + (key.Length > 0 ? $"Press {key} on a page to add it." : "Click the star on a page to add it.");
        NoBookmarks.Visibility = Library.Bookmarks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshToolbar();
    }

    static Link LinkOf(object sender) => (Link)((FrameworkElement)sender).DataContext;
    void Bookmark_Click(object sender, RoutedEventArgs e) => Go(LinkOf(sender).Url, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
    void Bookmark_MouseDown(object sender, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) Go(LinkOf(sender).Url, true); }
    void Bookmark_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var b = LinkOf(sender);
        Fill(((FrameworkElement)sender).ContextMenu,
            Item("Open in new tab", () => Go(b.Url, true)),
            Item("Remove bookmark", () => Library.ToggleBookmark(b.Url, b.Title)),
            null, Item("Edit bookmarks…", () => OpenPage(Pages.Settings + "#bookmarks")));
    }
    void Bookmarks_Wheel(object sender, MouseWheelEventArgs e)
    {
        var s = (ScrollViewer)sender;
        s.ScrollToHorizontalOffset(s.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    // ---------------------------------------------------------------- menus

    static MenuItem Item(string text, Action run, string gesture = "", bool enabled = true, bool check = false)
    {
        var m = new MenuItem { Header = text, InputGestureText = gesture, IsEnabled = enabled, IsChecked = check };
        m.Click += (_, _) => m.Dispatcher.BeginInvoke(run); // let the menu close first
        return m;
    }

    static void Fill(ContextMenu menu, params MenuItem?[] items)
    {
        menu.Items.Clear();
        foreach (var i in items) menu.Items.Add(i is null ? new Separator() : i);
    }

    static void Popup(Button from, params MenuItem?[] items)
    {
        var menu = new ContextMenu { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, VerticalOffset = 4 };
        Fill(menu, items);
        menu.IsOpen = true;
    }

    // ---------------------------------------------------------------- layout

    void OnSettingsChanged(object? sender)
    {
        Theme.Apply(Store.Current);
        TintBorder();
        BuildToolbar();
        ApplyLayout();
        OnBookmarksChanged();
        foreach (var t in Tabs)
        {
            _ = t.ApplySettingsAsync();
            if (t != sender) Pages.SendState(t);
        }
    }

    void ApplyLayout()
    {
        var s = Store.Current;
        var side = s.TabPosition is "left" or "right";
        var bars = !_fullScreen && !_focusMode;
        var g = _fullScreen ? 0 : s.Gap;

        foreach (var part in new FrameworkElement[] { TabStrip, ToolbarBox, BookmarksBox })
        {
            if (part.Parent is Panel p) p.Children.Remove(part);
            else if (part.Parent is Border b) b.Child = null;
        }
        Strip.SetVertical(TabStrip, side);
        Strip.SetTabWidth(TabStrip, s.TabWidth);
        TabStrip.Width = side ? s.SidebarWidth : double.NaN;

        void Stack(Panel stack, FrameworkElement part) { part.Margin = new Thickness(g, 0, g, g); stack.Children.Add(part); }

        TitleRow.Visibility = bars ? Visibility.Visible : Visibility.Collapsed;
        if (bars)
        {
            var toolbarTop = s.ToolbarPosition == "top";
            if (s.TabPosition == "top") { TabStrip.Margin = new Thickness(g, 6, 24, 6); TitleSlot.Child = TabStrip; }
            else if (toolbarTop) { ToolbarBox.Margin = new Thickness(g, g, 8, g); TitleSlot.Child = ToolbarBox; }

            if (toolbarTop && ToolbarBox.Parent is null) Stack(TopStack, ToolbarBox);
            if (s.ShowBookmarksBar) Stack(s.ToolbarPosition == "bottom" ? BottomStack : TopStack, BookmarksBox);
            if (s.ToolbarPosition == "bottom") Stack(BottomStack, ToolbarBox);
            if (s.TabPosition == "bottom") Stack(BottomStack, TabStrip);
            if (side)
            {
                TabStrip.Margin = new Thickness(g, 0, g, g);
                (s.TabPosition == "left" ? LeftSlot : RightSlot).Child = TabStrip;
            }
        }
        ContentHost.Margin = new Thickness(LeftSlot.Child is null ? g : 0, bars ? 0 : g, RightSlot.Child is null ? g : 0, g);

        var scale = new ScaleTransform(s.UiScale, s.UiScale);
        foreach (var part in new FrameworkElement[] { TitleRow, TopStack, BottomStack, LeftSlot, RightSlot }) part.LayoutTransform = scale;
        UpdateChrome();
    }

    void TitleRow_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateChrome();

    /// <summary>Tells Windows which strip at the top drags the window.</summary>
    void UpdateChrome()
    {
        var caption = TitleRow.IsVisible ? TitleRow.ActualHeight * Store.Current.UiScale : 0;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = Math.Max(0, caption - 6),
            ResizeBorderThickness = new Thickness(_fullScreen ? 0 : 6),
            GlassFrameThickness = new Thickness(0, 0, 0, _fullScreen ? 0 : 1),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
    }

    /// <summary>A maximized window sticks out past the screen by its resize border; pull the content back in.</summary>
    void FitToScreen()
    {
        var max = WindowState == WindowState.Maximized;
        MaxButton.Content = max ? "\uE923" : "\uE922";
        var dpi = VisualTreeHelper.GetDpi(this);
        var edge = max && !_fullScreen ? (GetSystemMetricsForDpi(32, (uint)dpi.PixelsPerInchX) + GetSystemMetricsForDpi(92, (uint)dpi.PixelsPerInchX)) / dpi.DpiScaleX : 0;
        Root.Margin = new Thickness(edge);
    }

    public void ToggleFocusMode() { _focusMode = !_focusMode; ApplyLayout(); }
    public void ToggleFullScreen() => SetFullScreen(!_fullScreen);

    public void SetFullScreen(bool on)
    {
        if (on == _fullScreen) return;
        _fullScreen = on;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (on)
        {
            _stateBeforeFullScreen = WindowState;
            WindowState = WindowState.Normal;
            _boundsBeforeFullScreen = new Rect(Left, Top, Width, Height);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ApplyLayout();
            // Sized to the whole monitor rather than maximized: a maximized window stays behind the taskbar.
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info))
                SetWindowPos(hwnd, 0, info.Left, info.Top, info.Right - info.Left, info.Bottom - info.Top, 0x0020 | 0x0004);
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            (Left, Top, Width, Height) = (_boundsBeforeFullScreen.Left, _boundsBeforeFullScreen.Top, _boundsBeforeFullScreen.Width, _boundsBeforeFullScreen.Height);
            WindowState = _stateBeforeFullScreen;
            ApplyLayout();
        }
        try { ((ITaskbarList2)new TaskbarList()).MarkFullscreenWindow(hwnd, on); }
        catch (COMException) { /* no taskbar to hide */ }
        FitToScreen();
        Active?.Focus();
    }

    void TintBorder()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        var c = Theme.Frame;
        var color = c.R | c.G << 8 | c.B << 16;
        DwmSetWindowAttribute(hwnd, 34 /* border color */, ref color, 4);
    }

    // ---------------------------------------------------------------- keyboard and window

    public void OpenBar() { if (_bar.IsVisible) _bar.Dismiss(); else _bar.Open(); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e); // the page also reports Ctrl/Alt/F-key presses here
        if (e.Handled) return;
        var gesture = Commands.GestureOf(e);

        if (CaptureShortcut is { } capture)
        {
            if (gesture is null && e.Key != Key.Escape) return;
            CaptureShortcut = null;
            capture(e.Key == Key.Escape ? "" : gesture!);
            e.Handled = true;
            return;
        }
        if (gesture is null) return;

        if (gesture.Length == 6 && gesture.StartsWith("Ctrl+") && gesture[5] is >= '1' and <= '9' && Commands.Find(gesture) is null)
        {
            var n = gesture[5] - '1';
            if (Tabs.Count > 0) Activate(n == 8 ? Tabs[^1] : Tabs[Math.Min(n, Tabs.Count - 1)]);
            e.Handled = true;
        }
        else if (Commands.Find(gesture) is { } command)
        {
            e.Handled = true;
            if (!e.IsRepeat || command.Repeats) Dispatcher.BeginInvoke(() => command.Run(this));
        }
    }

    void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) SaveSession();
    }

    protected override void OnClosed(EventArgs e)
    {
        Store.Changed -= OnSettingsChanged;
        Library.BookmarksChanged -= OnBookmarksChanged;
        foreach (var t in Tabs) { t.PropertyChanged -= Tab_PropertyChanged; t.Close(); }
        base.OnClosed(e);
    }

    [LibraryImport("user32.dll")] private static partial int GetSystemMetricsForDpi(int index, uint dpi);
    [LibraryImport("user32.dll")] private static partial nint MonitorFromWindow(nint hwnd, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [LibraryImport("user32.dll")] private static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("dwmapi.dll")] private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags; }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList;

    [ComImport, Guid("602D4995-B13A-429b-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList2
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
        void MarkFullscreenWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullScreen);
    }
}

public sealed class NotNull : IValueConverter
{
    public static readonly NotNull Instance = new();
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is not null;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
