using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Vel;

/// <summary>One tab and the web page inside it. The page is only created once the tab is first shown.</summary>
public sealed class BrowserTab : INotifyPropertyChanged
{
    readonly MainWindow _window;
    Task? _starting;
    string? _firstUrl;
    string? _cssScript;
    bool _closed;

    public BrowserTab(MainWindow window, string? url, bool isPrivate = false, string title = "")
    {
        _window = window;
        _firstUrl = url;
        IsPrivate = isPrivate;
        Url = url ?? "about:blank";
        Title = title.Length > 0 ? title : Pages.IsInternal(Url) ? "New tab" : Url;
        Icon = Library.Icon(Url);
    }

    public WebView2? View { get; private set; }
    public CoreWebView2? Core => _closed ? null : View?.CoreWebView2;
    public bool IsPrivate { get; }
    /// <summary>The tab whose link opened this one.</summary>
    public BrowserTab? Opener { get; init; }

    public string Url { get => _url; private set => Set(ref _url, value); }
    public string Title { get => _title; private set => Set(ref _title, value); }
    public ImageSource? Icon { get => _icon; private set => Set(ref _icon, value); }
    public bool IsActive { get => _active; set => Set(ref _active, value); }
    public bool IsLoading { get => _loading; private set => Set(ref _loading, value); }
    public bool IsAudible { get => _audible; private set => Set(ref _audible, value); }
    public bool IsMuted { get => _muted; private set => Set(ref _muted, value); }
    string _url = "", _title = "";
    ImageSource? _icon;
    bool _active, _loading, _audible, _muted;

    public event PropertyChangedEventHandler? PropertyChanged;

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(name));
    }

    // ---- lifetime ----

    public Task StartAsync() => _starting ??= CreateAsync();

    async Task CreateAsync()
    {
        View = new WebView2 { Visibility = IsActive ? Visibility.Visible : Visibility.Hidden };
        PaintBackground(Url);
        _window.ContentHost.Children.Add(View);

        var options = App.Engine.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = IsPrivate;
        await View.EnsureCoreWebView2Async(App.Engine, options);
        if (_closed) { View.Dispose(); return; }

        var core = View.CoreWebView2;
        core.AddWebResourceRequestedFilter("vel://*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) => e.Response = Pages.Serve(e.Request.Uri);
        core.WebMessageReceived += (_, e) => PageBridge.Receive(this, _window, e);

        core.SourceChanged += (_, _) => { Url = core.Source; };
        core.HistoryChanged += (_, _) => _window.RefreshToolbar();
        core.DocumentTitleChanged += (_, _) =>
        {
            Title = core.DocumentTitle;
            if (!IsPrivate) Library.Retitle(core.Source, core.DocumentTitle);
        };
        core.NavigationStarting += (_, e) => { IsLoading = true; PaintBackground(e.Uri); };
        core.NavigationCompleted += (_, e) =>
        {
            IsLoading = false;
            if (e.IsSuccess && !IsPrivate && Library.HostOf(core.Source).Length > 0) Library.Visit(core.Source, core.DocumentTitle);
        };
        core.FaviconChanged += async (_, _) => await LoadIconAsync(core);
        core.IsDocumentPlayingAudioChanged += (_, _) => IsAudible = core.IsDocumentPlayingAudio;
        core.IsMutedChanged += (_, _) => IsMuted = core.IsMuted;
        core.NewWindowRequested += OnNewWindow;
        core.WindowCloseRequested += (_, _) => _window.CloseTab(this);
        core.ContainsFullScreenElementChanged += (_, _) => _window.SetFullScreen(core.ContainsFullScreenElement);
        core.ProcessFailed += (_, e) =>
        {
            // The whole engine went down, not just this page: rebuild the tab where it was.
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) _window.Dispatcher.BeginInvoke(Restart);
        };

        core.Settings.IsPinchZoomEnabled = true;
        core.Settings.IsSwipeNavigationEnabled = true;
        await ApplySettingsAsync();
        if (_firstUrl is { } url && Core is not null) Navigate(url);
        _firstUrl = null;
    }

    void Restart()
    {
        if (_closed || View is null) return;
        _window.ContentHost.Children.Remove(View);
        View.Dispose();
        View = null;
        _starting = null;
        _firstUrl = Url;
        IsLoading = false;
        if (IsActive) _window.Activate(this);
    }

    public void Close()
    {
        _closed = true;
        if (View is null) return;
        _window.ContentHost.Children.Remove(View);
        if (View.CoreWebView2 is not null) View.Dispose(); // still starting? CreateAsync disposes it
    }

    async void OnNewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Hand the page a real tab of ours, so sign-in popups can still talk to the page that opened them.
        using var hold = e.GetDeferral();
        e.Handled = true;
        var tab = _window.AddTab(null, IsPrivate, after: this, activate: Store.Current.SwitchToNewTabs);
        await tab.StartAsync();
        if (tab.Core is { } core) e.NewWindow = core;
    }

    // ---- navigation ----

    public void Navigate(string url)
    {
        if (Core is not { } core)
        {
            _firstUrl = url;
            Url = url;
            return;
        }
        try { core.Navigate(url); }
        catch (ArgumentException) { core.Navigate(Store.Current.CurrentEngine.For(url)); } // not an address after all
    }

    public bool CanGoBack => Core?.CanGoBack == true;
    public bool CanGoForward => Core?.CanGoForward == true;
    public void Back() { if (CanGoBack) Core!.GoBack(); }
    public void Forward() { if (CanGoForward) Core!.GoForward(); }
    public void ReloadOrStop() { if (IsLoading) Core?.Stop(); else Core?.Reload(); }
    public void ToggleMute() { if (Core is { } c) c.IsMuted = !c.IsMuted; }
    public void Focus() { if (IsActive) View?.Focus(); }

    async Task LoadIconAsync(CoreWebView2 core)
    {
        if (string.IsNullOrEmpty(core.FaviconUri)) { Icon = null; return; }
        try
        {
            var host = Library.HostOf(core.Source);
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            if (copy.Length == 0) return;
            Icon = Library.Decode(copy.ToArray());
            if (!IsPrivate) Library.SaveIcon(host, copy.ToArray());
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ObjectDisposedException or InvalidOperationException) { /* tab closed meanwhile */ }
    }

    // ---- settings that act on pages ----

    void PaintBackground(string url)
    {
        // Our own pages start in the theme color. Websites expect white behind them when they set no color.
        if (View is null) return;
        var c = Pages.IsInternal(url) ? Theme.Frame : Colors.White;
        View.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, c.R, c.G, c.B);
    }

    public async Task ApplySettingsAsync()
    {
        if (Core is not { } core || View is null) return;
        var s = Store.Current;
        try
        {
            core.Settings.IsPasswordAutosaveEnabled = s.SavePasswords && !IsPrivate;
            core.Settings.IsGeneralAutofillEnabled = s.Autofill;
            core.Profile.PreferredColorScheme = s.PageTheme switch
            {
                "light" => CoreWebView2PreferredColorScheme.Light,
                "dark" => CoreWebView2PreferredColorScheme.Dark,
                _ => CoreWebView2PreferredColorScheme.Auto,
            };
            core.Profile.PreferredTrackingPreventionLevel = s.Tracking switch
            {
                "none" => CoreWebView2TrackingPreventionLevel.None,
                "basic" => CoreWebView2TrackingPreventionLevel.Basic,
                "strict" => CoreWebView2TrackingPreventionLevel.Strict,
                _ => CoreWebView2TrackingPreventionLevel.Balanced,
            };
            if (_zoom != s.Zoom) View.ZoomFactor = _zoom = s.Zoom;
            if (_dark != s.ForceDark)
            {
                _dark = s.ForceDark;
                await core.CallDevToolsProtocolMethodAsync("Emulation.setAutoDarkModeOverride", _dark ? "{\"enabled\":true}" : "{}");
            }
            if (_css != s.SiteCss)
            {
                _css = s.SiteCss;
                if (_cssScript is not null) core.RemoveScriptToExecuteOnDocumentCreated(_cssScript);
                var script = CssScript(_css);
                _cssScript = _css.Length > 0 ? await core.AddScriptToExecuteOnDocumentCreatedAsync(script) : null;
                await core.ExecuteScriptAsync(script);
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ObjectDisposedException or InvalidOperationException) { /* tab closed meanwhile */ }
    }
    double _zoom = 1;
    bool _dark;
    string _css = "";

    static string CssScript(string css) => $$"""
        (() => {
          if (location.protocol === 'vel:') return;
          const css = {{JsonSerializer.Serialize(css)}};
          const put = () => {
            let el = document.getElementById('vel-user-css');
            if (!el) { el = document.createElement('style'); el.id = 'vel-user-css'; (document.head || document.documentElement).append(el); }
            el.textContent = css;
          };
          if (document.documentElement) put();
          document.addEventListener('DOMContentLoaded', put, { once: true });
        })();
        """;
}
