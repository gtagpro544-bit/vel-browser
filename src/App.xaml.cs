using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Vel;

public partial class App : Application
{
    Mutex? _onlyOne;

    /// <summary>The shared Chromium engine every tab runs on.</summary>
    public static CoreWebView2Environment Engine { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One VEL per data folder: opening it again adds a tab to the one already running.
        var name = "vel-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Store.Dir.ToLowerInvariant())))[..16];
        _onlyOne = new Mutex(true, name, out var first);
        if (!first)
        {
            HandOver(name, e.Args);
            Shutdown();
            return;
        }

        Store.Load();
        Library.Load();
        Theme.Apply(Store.Current);

        try
        {
            var vel = new CoreWebView2CustomSchemeRegistration("vel") { HasAuthorityComponent = true };
            var options = new CoreWebView2EnvironmentOptions(customSchemeRegistrations: [vel]) { ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay };
            Engine = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Dir, "profile"), options);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("VEL needs the Microsoft Edge WebView2 Runtime, which isn't on this PC.\n\nInstall it from Microsoft's website, then open VEL again.", "VEL");
            Shutdown();
            return;
        }

        new MainWindow(e.Args).Show();
        Listen(name);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Store.Flush();
        Library.Flush();
        base.OnExit(e);
    }

    static void HandOver(string name, string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            pipe.Write(Encoding.UTF8.GetBytes(string.Join('\n', args)));
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            MessageBox.Show("VEL is already running but isn't answering. Close it and try again.", "VEL");
        }
    }

    async void Listen(string name)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe);
                var args = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                var window = Windows.OfType<MainWindow>().LastOrDefault();
                if (window is null) return;
                window.OpenFromOutside(args);
            }
            catch (IOException) { await Task.Delay(500); }
        }
    }
}
