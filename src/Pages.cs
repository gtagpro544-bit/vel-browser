using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Vel;

/// <summary>VEL's own pages: vel://newtab and vel://settings.</summary>
public static class Pages
{
    public const string NewTab = "vel://newtab/", Settings = "vel://settings/";

    // The default encoder escapes < and >, so nothing in a title or setting can break out of the page's data block.
    static readonly JsonSerializerOptions Safe = new(JsonSerializerDefaults.Web);
    static readonly string[] Fonts = [.. System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Order()];

    public static bool IsInternal(string? url) => url?.StartsWith("vel://", StringComparison.OrdinalIgnoreCase) == true;
    public static string BackgroundFile => Path.Combine(Store.Dir, "background");

    static string State(bool full)
    {
        var state = new JsonObject
        {
            ["settings"] = Store.Raw.DeepClone(),
            ["bookmarks"] = JsonSerializer.SerializeToNode(Library.Bookmarks, Safe),
            ["hasImage"] = File.Exists(BackgroundFile),
        };
        if (full)
        {
            state["commands"] = new JsonArray([.. Commands.All.Select(c => new JsonObject { ["id"] = c.Id, ["name"] = c.Name, ["key"] = c.Default })]);
            state["fonts"] = JsonSerializer.SerializeToNode(Fonts);
            state["folder"] = Store.Dir;
            state["defaults"] = JsonSerializer.SerializeToNode(new Settings(), Safe);
        }
        return state.ToJsonString(Safe);
    }

    public static void SendState(BrowserTab tab)
    {
        if (tab.Core is { } core && IsInternal(core.Source))
            core.PostWebMessageAsJson($"{{\"type\":\"state\",\"state\":{State(core.Source.StartsWith(Settings))}}}");
    }

    public static CoreWebView2WebResourceResponse Serve(string address)
    {
        var uri = new Uri(address);
        var path = uri.AbsolutePath.Trim('/');
        if (path.Length == 0)
        {
            var name = uri.Host is "settings" or "newtab" ? uri.Host : "newtab";
            var html = Encoding.UTF8.GetString(Embedded(name + ".html")!).Replace("__STATE__", State(name == "settings"));
            return Reply(Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
        }
        if (path == "background" && File.Exists(BackgroundFile)) return Reply(File.ReadAllBytes(BackgroundFile), "image/*");
        if (path.StartsWith("icon/")) return Library.ReadIcon(path[5..]) is { } png ? Reply(png, "image/png") : Missing();
        return Embedded(path) is { } file ? Reply(file, Path.GetExtension(path) switch { ".css" => "text/css", ".js" => "text/javascript", ".png" => "image/png", _ => "application/octet-stream" }) : Missing();
    }

    static byte[]? Embedded(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pages/" + name);
        if (s is null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    static CoreWebView2WebResourceResponse Reply(byte[] body, string type) => App.Engine.CreateWebResourceResponse(new MemoryStream(body), 200, "OK",
        $"Content-Type: {type}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n" +
        "Content-Security-Policy: default-src 'none'; script-src vel:; style-src vel: 'unsafe-inline'; img-src vel: https: data:; font-src vel: https: data:; frame-ancestors 'none'");

    static CoreWebView2WebResourceResponse Missing() => App.Engine.CreateWebResourceResponse(null, 404, "Not Found", "");
}

/// <summary>What VEL's own pages may ask the browser to do. Websites are never listened to.</summary>
public static class PageBridge
{
    public static async void Receive(BrowserTab tab, MainWindow window, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!Pages.IsInternal(e.Source)) return;
        try
        {
            if (JsonNode.Parse(e.WebMessageAsJson) is not JsonObject m) return;
            string Text(string key) => (string?)m[key] ?? "";
            switch (Text("type"))
            {
                case "set": Store.Set(Text("path"), m["value"], tab); break;
                case "go": if (Resolver.Resolve(Text("text"), Store.Current) is { } t) window.Go(t.Url, (bool?)m["newTab"] == true); break;
                case "open": window.OpenPage(Text("url")); break;
                case "openBar": window.OpenBar(); break;
                case "nextEngine": Commands.NextEngine(1); break;
                case "record": window.CaptureShortcut = g => Send(tab, new JsonObject { ["type"] = "recorded", ["key"] = g }); break;
                case "stopRecord": window.CaptureShortcut = null; break;
                case "pickImage": PickImage(window); break;
                case "bookmarks": Library.ReplaceBookmarks(m["items"].Deserialize<List<Link>>(Store.Json) ?? []); break;
                case "history": SendHistory(tab, Text("words")); break;
                case "forget": Library.ForgetHistory(Text("url")); break;
                case "clear": await ClearAsync(tab, m); break;
                case "export": Export(window); break;
                case "import": Import(window); break;
                case "reset": Store.Reset(); break;
            }
        }
        catch (Exception x) when (x is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            MessageBox.Show(window, x.Message, "VEL");
        }
    }

    static void Send(BrowserTab tab, JsonObject message) => tab.Core?.PostWebMessageAsJson(message.ToJsonString());

    static void SendHistory(BrowserTab tab, string words)
    {
        var items = Library.SearchHistory(words).OrderByDescending(h => h.Last).Take(300)
            .Select(h => new JsonObject { ["url"] = h.Url, ["title"] = h.Title, ["last"] = h.Last.ToString("s") });
        Send(tab, new JsonObject { ["type"] = "history", ["items"] = new JsonArray([.. items]) });
    }

    static async Task ClearAsync(BrowserTab tab, JsonObject m)
    {
        bool Picked(string key) => (bool?)m[key] == true;
        if (Picked("visited")) Library.ForgetHistory();
        CoreWebView2BrowsingDataKinds kinds = 0;
        if (Picked("visited")) kinds |= CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DownloadHistory;
        if (Picked("cookies")) kinds |= CoreWebView2BrowsingDataKinds.AllSite;
        if (Picked("cache")) kinds |= CoreWebView2BrowsingDataKinds.DiskCache;
        if (kinds != 0 && tab.Core is { } core) await core.Profile.ClearBrowsingDataAsync(kinds);
        Send(tab, new JsonObject { ["type"] = "cleared" });
    }

    static void PickImage(MainWindow window)
    {
        var d = new OpenFileDialog { Title = "Choose a background picture", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.webp;*.gif;*.avif;*.bmp" };
        if (d.ShowDialog(window) != true) return;
        Directory.CreateDirectory(Store.Dir);
        File.Copy(d.FileName, Pages.BackgroundFile, true);
        File.SetAttributes(Pages.BackgroundFile, FileAttributes.Normal);
        Store.Set("newTab.imageVersion", DateTime.Now.Ticks / 10_000);
        Store.Set("newTab.background", "image");
    }

    static void Export(MainWindow window)
    {
        var d = new SaveFileDialog { Title = "Save your VEL settings", FileName = "vel-settings.json", Filter = "VEL settings|*.json" };
        if (d.ShowDialog(window) == true) File.WriteAllText(d.FileName, Store.Raw.ToJsonString(Store.Json));
    }

    static void Import(MainWindow window)
    {
        var d = new OpenFileDialog { Title = "Load VEL settings", Filter = "VEL settings|*.json" };
        if (d.ShowDialog(window) != true) return;
        if (JsonNode.Parse(File.ReadAllText(d.FileName)) is not JsonObject json || json["colors"] is null || !Store.Replace(json))
            MessageBox.Show(window, "That file isn't a VEL settings file, so nothing was changed.", "VEL");
    }
}
