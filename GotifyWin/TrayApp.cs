using System.Diagnostics;
using CommunityToolkit.WinUI.Notifications;

namespace GotifyWin;

/// <summary>Owns the tray icon, the Gotify connection and the toasts. Runs on the UI thread.</summary>
internal sealed class TrayApp : ApplicationContext
{
    /// <summary>How many messages missed while offline are shown one by one; the rest get one summary toast.</summary>
    private const int MaxReplay = 5;

    /// <summary>
    /// How often Action Center is checked for this app's toasts. An unpackaged app gets no event
    /// when the user clears one, so the unread dot is kept current by polling.
    /// </summary>
    private const int UnreadPollMs = 2000;

    private readonly SynchronizationContext _ui;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _status;
    private readonly ToolStripMenuItem _pause;
    private readonly System.Windows.Forms.Timer _unreadTimer = new() { Interval = UnreadPollMs };
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly AppImageCache _images = new();
    private readonly object _lock = new();

    private Dictionary<long, GotifyApplication> _apps = new();
    private GotifyClient? _client;
    private ConnectionState _state = ConnectionState.Disconnected;
    private string? _stateDetail;
    private SettingsForm? _settingsForm;
    private int _unread;

    public TrayApp()
    {
        var menu = new ContextMenuStrip();
        // Creating the first control installs the WinForms sync context on this thread.
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        _status = new ToolStripMenuItem("Not connected") { Enabled = false };
        _pause = new ToolStripMenuItem("Pause notifications") { CheckOnClick = true, Checked = _settings.Paused };
        _pause.CheckedChanged += (_, _) =>
        {
            _settings.Paused = _pause.Checked;
            SaveSettings();
            UpdateTray();
        };

        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open Gotify", null, (_, _) => OpenServer());
        menu.Items.Add(_pause);
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add("Reconnect", null, (_, _) => StartClient());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Exit());

        _tray = new NotifyIcon
        {
            Icon = TrayIcons.Offline.Normal,
            Text = "Gotify",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenServer();
        };

        ToastNotificationManagerCompat.OnActivated += OnToastActivated;
        _unreadTimer.Tick += (_, _) => RefreshUnread();
        _unreadTimer.Start();

        if (_settings.IsConfigured)
            StartClient();
        else
            _ui.Post(_ => ShowSettings(), null);

        RefreshUnread();
        UpdateTray();
    }

    // ---- connection -------------------------------------------------------------

    private void StartClient()
    {
        StopClient();
        if (!_settings.IsConfigured) return;

        var client = new GotifyClient(_settings.ServerUrl, _settings.Token);
        client.StateChanged += (state, detail) => _ui.Post(_ =>
        {
            if (!ReferenceEquals(client, _client)) return;
            _state = state;
            _stateDetail = detail;
            UpdateTray();
        }, null);
        client.Connected += () => CatchUpAsync(client);
        client.MessageReceived += m => _ = HandleLiveAsync(client, m);
        _client = client;
        client.Start();
    }

    private void StopClient()
    {
        _client?.Dispose();
        _client = null;
        lock (_lock) _apps = new();
        _images.Clear();
        _state = ConnectionState.Disconnected;
        _stateDetail = null;
    }

    /// <summary>
    /// Runs after each connect, before the live stream is read: refreshes the app list and shows
    /// what arrived while offline. Live messages already buffered are dropped as duplicates by id.
    /// </summary>
    private async Task CatchUpAsync(GotifyClient client)
    {
        await RefreshAppsAsync(client);
        var recent = await client.GetRecentMessagesAsync(100);
        var maxId = recent.Count == 0 ? 0 : recent.Max(m => m.Id);

        List<GotifyMessage> missed;
        lock (_lock)
        {
            var last = _settings.LastMessageId;
            // First run, or the server's database was reset: start from now, don't replay history.
            if (last == 0 || maxId < last)
            {
                _settings.LastMessageId = maxId;
                SaveSettings();
                return;
            }
            missed = recent.Where(m => m.Id > last).OrderBy(m => m.Id).ToList();
            if (missed.Count == 0) return;
            _settings.LastMessageId = maxId;
            SaveSettings();
        }

        if (_settings.Paused) return;
        var shown = missed.Where(ShouldNotify).ToList();
        foreach (var m in shown.TakeLast(MaxReplay))
            await ShowAsync(client, m);
        if (shown.Count > MaxReplay)
            Notifier.ShowSummary("Gotify",
                $"{shown.Count - MaxReplay} more messages arrived while you were offline.",
                client.BaseUrl);
        _ui.Post(_ => RefreshUnread(), null);
    }

    private async Task HandleLiveAsync(GotifyClient client, GotifyMessage m)
    {
        lock (_lock)
        {
            if (m.Id <= _settings.LastMessageId) return;
            _settings.LastMessageId = m.Id;
            SaveSettings();
        }
        if (_settings.Paused || !ShouldNotify(m)) return;
        try
        {
            await ShowAsync(client, m);
        }
        catch (Exception)
        {
            // A toast that fails to show must not take the app down.
        }
    }

    private bool ShouldNotify(GotifyMessage m) =>
        m.Priority >= _settings.MinPriority && !_settings.MutedAppIds.Contains(m.AppId);

    private async Task ShowAsync(GotifyClient client, GotifyMessage m)
    {
        var app = await GetAppAsync(client, m.AppId);
        var logo = await _images.GetAsync(client, app);
        Notifier.Show(m, app?.Name, logo, SafeUrl(m.ClickUrl) ?? client.BaseUrl);
        _ui.Post(_ => RefreshUnread(), null);
    }

    private async Task<GotifyApplication?> GetAppAsync(GotifyClient client, long appId)
    {
        lock (_lock)
        {
            if (_apps.TryGetValue(appId, out var app)) return app;
        }
        // An app created after we connected: reload the list once.
        try { await RefreshAppsAsync(client); }
        catch (Exception) { return null; }
        lock (_lock) return _apps.GetValueOrDefault(appId);
    }

    private async Task RefreshAppsAsync(GotifyClient client)
    {
        var apps = await client.GetApplicationsAsync();
        lock (_lock) _apps = apps.ToDictionary(a => a.Id);
    }

    // ---- UI ---------------------------------------------------------------------

    /// <summary>Counts this app's toasts still in Action Center and updates the tray if it changed.</summary>
    private void RefreshUnread()
    {
        int count;
        try
        {
            count = ToastNotificationManagerCompat.History.GetHistory().Count;
        }
        catch (Exception)
        {
            return; // Notification platform unavailable: leave the dot as it is.
        }
        if (count == _unread) return;
        _unread = count;
        UpdateTray();
    }

    private void UpdateTray()
    {
        var (icon, text) = _settings.Paused
            ? (TrayIcons.Paused, "Paused")
            : _state switch
            {
                ConnectionState.Connected => (TrayIcons.Connected, "Connected"),
                ConnectionState.Connecting => (TrayIcons.Connecting, "Connecting…"),
                ConnectionState.AuthFailed => (TrayIcons.Offline, "Token rejected – check Settings"),
                _ when !_settings.IsConfigured => (TrayIcons.Offline, "Not configured"),
                _ => (TrayIcons.Offline, "Disconnected"),
            };

        _tray.Icon = _unread > 0 ? icon.Unread : icon.Normal;
        _status.Text = _stateDetail is null || _state == ConnectionState.Connected ? text : $"{text}: {_stateDetail}";
        if (_status.Text.Length > 80) _status.Text = _status.Text[..80] + "…";

        var tip = _unread > 0 ? $"Gotify – {text} – {_unread} unread" : $"Gotify – {text}";
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;
    }

    private void ShowSettings()
    {
        if (_settingsForm is not null)
        {
            _settingsForm.Activate();
            return;
        }

        using var form = _settingsForm = new SettingsForm(_settings);
        var result = form.ShowDialog();
        _settingsForm = null;
        if (result != DialogResult.OK) return;

        var serverChanged = form.ServerUrl != _settings.ServerUrl || form.Token != _settings.Token;
        if (form.ServerUrl != _settings.ServerUrl)
            _settings.LastMessageId = 0; // different server: ids are unrelated
        _settings.ServerUrl = form.ServerUrl;
        _settings.Token = form.Token;
        _settings.MinPriority = form.MinPriority;
        _settings.MutedAppIds = form.MutedAppIds;
        SaveSettings();

        try
        {
            AppSettings.StartWithWindows = form.StartWithWindows;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not change the startup setting: {ex.Message}", "Gotify", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        if (serverChanged || _client is null)
            StartClient();
        UpdateTray();
    }

    private void OpenServer()
    {
        if (string.IsNullOrWhiteSpace(_settings.ServerUrl))
        {
            ShowSettings();
            return;
        }
        OpenUrl(_settings.ServerUrl);
    }

    private static void OnToastActivated(ToastNotificationActivatedEventArgsCompat e)
    {
        var args = ToastArguments.Parse(e.Argument);
        if (args.TryGetValue("url", out var url) && SafeUrl(url) is { } safe)
            OpenUrl(safe);
    }

    /// <summary>Only http(s) links are opened, so a message can't launch local programs.</summary>
    private static string? SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri
            : null;

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // No browser registered; nothing useful to do.
        }
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception)
        {
            // Disk full or locked: keep running with the in-memory settings.
        }
    }

    private void Exit()
    {
        StopClient();
        _unreadTimer.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        ExitThread();
    }
}
