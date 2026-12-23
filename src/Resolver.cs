using System.Text.RegularExpressions;

namespace Vel;

/// <summary>Where some typed text leads: straight to an address, or to a search.</summary>
public sealed record Target(string Url, Engine? Engine, string Query)
{
    public bool IsSearch => Engine is not null;
}

public static partial class Resolver
{
    // Endings that look like a web address but nearly always mean a file name, so they should be searched.
    static readonly HashSet<string> FileEndings = new(StringComparer.OrdinalIgnoreCase)
    {
        "js", "ts", "jsx", "tsx", "json", "txt", "exe", "dll", "css", "html", "htm", "xml", "cpp", "cs", "java", "jar",
        "png", "jpg", "jpeg", "gif", "webp", "svg", "mp3", "mp4", "wav", "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx",
        "csv", "ini", "cfg", "bat", "cmd", "ps1", "log", "iso", "rar", "lua", "yml", "yaml", "toml",
    };

    public static Target? Resolve(string? input, Settings s)
    {
        var text = input?.Trim() ?? "";
        if (text.Length == 0) return null;

        if (AsAddress(text) is { } url) return new Target(url, null, text);

        var (engine, query) = PickEngine(text, s);
        return query.Length == 0 ? null : new Target(engine.For(query), engine, query);
    }

    /// <summary>"yt cats" searches YouTube for "cats"; anything else uses the chosen engine.</summary>
    public static (Engine Engine, string Query) PickEngine(string text, Settings s)
    {
        text = text.TrimStart();
        var space = text.IndexOf(' ');
        if (space > 0)
        {
            var word = text[..space];
            var hit = s.Engines.FirstOrDefault(e => !string.IsNullOrEmpty(e.Keyword) && e.Keyword.Equals(word, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) return (hit, text[(space + 1)..].Trim());
        }
        return (s.CurrentEngine, text.Trim());
    }

    static string? AsAddress(string text)
    {
        if (KnownScheme().IsMatch(text)) return text;
        if (WindowsPath().IsMatch(text) && Uri.TryCreate(text, UriKind.Absolute, out var file)) return file.AbsoluteUri;
        if (text.Any(char.IsWhiteSpace)) return null;
        if (LocalHost().IsMatch(text)) return "http://" + text;

        var m = Domain().Match(text);
        if (!m.Success) return null;
        var ending = m.Groups["tld"].Value;
        var bare = m.Length == m.Groups["host"].Length;
        if (bare && FileEndings.Contains(ending)) return null;
        return Uri.TryCreate("https://" + text, UriKind.Absolute, out _) ? "https://" + text : null;
    }

    [GeneratedRegex(@"^(https?://|file:///|vel://|view-source:|edge://|about:blank|data:[a-z]+/)\S", RegexOptions.IgnoreCase)]
    private static partial Regex KnownScheme();

    [GeneratedRegex(@"^([a-z]:[\\/]|\\\\\w)", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsPath();

    [GeneratedRegex(@"^(localhost|\d{1,3}(\.\d{1,3}){3}|\[[0-9a-f:]+\])(:\d{1,5})?([/?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LocalHost();

    [GeneratedRegex(@"^(?<host>([\p{L}\p{N}_]([\p{L}\p{N}_-]*[\p{L}\p{N}_])?\.)+(?<tld>\p{L}{2,}|xn--[a-z0-9-]+))\.?(:\d{1,5})?([/?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Domain();
}
