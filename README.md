# Gotify for Windows

Tray app that connects to a [Gotify](https://gotify.net) server and shows its messages as native Windows notifications.

## Features

- Live messages over the `/stream` WebSocket, reconnecting with backoff (1 s up to 60 s; 5 min after a rejected token).
- Messages that arrived while the PC was off or offline are shown on reconnect: the newest 5 one by one, then a summary toast for the rest. History is not replayed on first run.
- Toast shows title, message, the Gotify app's name and image.
- Priority like the Android client: 1–3 silent, 4–7 normal, 8+ stays on screen until dismissed. A minimum priority can be set.
- Per-app filter: Settings lists the server's apps; uncheck one to stop its notifications. New apps notify by default.
- Clicking a toast opens `extras.client::notification.click.url` when the sender sets one, otherwise the Gotify web UI. Only `http`/`https` links open.
- Tray menu: Open Gotify, Pause notifications, Settings, Reconnect, Exit. Left-click opens the web UI.
- Optional start with Windows (`HKCU\...\Run`).

Tray icon: the logo alone when connected, with an amber dot while connecting, a red dot when offline, greyed out when paused. A larger red dot at top-right means notifications are still waiting in Action Center; it clears once you dismiss them there.

The exe icon (`GotifyWin/app.ico`, also used for toasts) is built from `GotifyWin/favicon-196x196.png` in sizes 16–256.

## Setup

1. In the Gotify web UI, open **Clients** and create a client. Copy its token. App tokens can only send, not receive.
2. Run `GotifyWin.exe`. Settings opens on first run. Enter the server URL and the client token, click **Test connection**, then **Save**.

Settings live in `%APPDATA%\GotifyWin\settings.json`. The token is encrypted with DPAPI for the current Windows user. App images are cached in `%LOCALAPPDATA%\GotifyWin\app-images`.

## Build

Requires the .NET 10 SDK.

```powershell
dotnet build GotifyWin -c Release
```

Self-contained single exe (~58 MB, no .NET install needed on the target):

```powershell
dotnet publish GotifyWin -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

Smaller framework-dependent build (needs the .NET 10 Desktop Runtime installed):

```powershell
dotnet publish GotifyWin -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
