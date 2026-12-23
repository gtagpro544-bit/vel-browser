# VEL Browser

A Windows web browser you can make your own. It runs on Chromium through Microsoft WebView2, so websites work as they do in Edge or Chrome.

![New tab page](docs/new-tab.png)

## What it does

- **Ctrl+L** opens a search bar over the page. Type a search or an address and press Enter.
- **Switch search engines** with Tab in the bar, Ctrl+E, or the toolbar. Google, DuckDuckGo, Bing, Brave, Startpage, Ecosia, YouTube, Wikipedia and more are built in, and you can add your own.
- **Search a site once** with its keyword: `yt lofi` searches YouTube, `w otters` searches Wikipedia.
- **Customize it**: 12 themes, every color, fonts, tabs on any side, toolbar buttons and their order, the search bar, the new tab page, keyboard shortcuts, and your own CSS.
- Private tabs, bookmarks, history, session restore, tracker blocking, and dark mode for sites that lack it.

![Settings with tabs and toolbar at the bottom](docs/settings.png)

## Shortcuts

| Keys | Action |
| --- | --- |
| Ctrl+L | Search bar |
| Ctrl+E | Next search engine |
| Ctrl+T / Ctrl+W | New tab / close tab |
| Ctrl+Shift+T | Reopen closed tab |
| Ctrl+Shift+N | New private tab |
| Ctrl+Shift+S | Tabs on top or at the side |
| Ctrl+Shift+H | Focus mode: hide all bars |
| Ctrl+, | Settings |

All of these can be changed in settings.

## Build it

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). The WebView2 Runtime comes with Windows 11.

```powershell
dotnet publish src -c Release -o "VEL Browser"
```

Then open `VEL Browser\VEL.exe`.

Your settings, bookmarks, history and site data are stored in `.vel-browser` in your user folder.
