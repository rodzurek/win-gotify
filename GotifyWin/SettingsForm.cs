namespace GotifyWin;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _url;
    private readonly TextBox _token;
    private readonly NumericUpDown _minPriority;
    private readonly CheckBox _startup;
    private readonly Label _result;
    private readonly Button _test;
    private readonly CheckedListBox _apps;
    private readonly Label _appsStatus;
    private readonly Button _reloadApps;

    private readonly string _originalUrl;
    private readonly HashSet<long> _originalMuted;
    private HashSet<long> _muted;
    /// <summary>Server URL the app list was loaded from; null until a load succeeds.</summary>
    private string? _appsLoadedFor;

    private sealed record AppItem(long Id, string Name)
    {
        public override string ToString() => Name;
    }

    public SettingsForm(AppSettings settings)
    {
        _originalUrl = settings.ServerUrl;
        _originalMuted = [.. settings.MutedAppIds];
        _muted = [.. settings.MutedAppIds];

        Text = "Gotify for Windows – Settings";
        Icon = TrayIcons.App;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        Font = new Font("Segoe UI", 9F);
        ShowInTaskbar = true;

        var grid = new TableLayoutPanel
        {
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));

        _url = new TextBox { Text = settings.ServerUrl, Dock = DockStyle.Fill, PlaceholderText = "https://gotify.example.com" };
        _token = new TextBox { Text = settings.Token, Dock = DockStyle.Fill, UseSystemPasswordChar = true, PlaceholderText = "Client token" };
        _minPriority = new NumericUpDown { Minimum = 0, Maximum = 10, Value = Math.Clamp(settings.MinPriority, 0, 10), Width = 60 };
        _startup = new CheckBox { Text = "Start with Windows", Checked = AppSettings.StartWithWindows, AutoSize = true };
        _result = new Label { AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = SystemColors.GrayText };

        AddRow(grid, "Server URL", _url);
        AddRow(grid, "Client token", _token);
        AddRow(grid, "", new Label
        {
            Text = "Create one in the Gotify web UI under Clients. App tokens can only send, not receive.",
            AutoSize = true,
            MaximumSize = new Size(340, 0),
            ForeColor = SystemColors.GrayText,
        });
        AddRow(grid, "Minimum priority", _minPriority);
        AddRow(grid, "", _startup);

        _apps = new CheckedListBox
        {
            CheckOnClick = true,
            IntegralHeight = false,
            Height = 150,
            Dock = DockStyle.Fill,
            Sorted = true,
        };
        _appsStatus = new Label { AutoSize = true, MaximumSize = new Size(260, 0), ForeColor = SystemColors.GrayText };
        _reloadApps = new Button { Text = "Reload", AutoSize = true };
        _reloadApps.Click += async (_, _) => await LoadAppsAsync();
        var appsFooter = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        appsFooter.Controls.AddRange([_reloadApps, _appsStatus]);
        _appsStatus.Margin = new Padding(6, 7, 0, 0);

        AddRow(grid, "Notify from apps", _apps);
        AddRow(grid, "", appsFooter);
        AddRow(grid, "", _result);

        _test = new Button { Text = "Test connection", AutoSize = true };
        _test.Click += async (_, _) => await TestAsync();
        var save = new Button { Text = "Save", AutoSize = true };
        save.Click += (_, _) => OnSave();
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 8, 0, 0),
        };
        buttons.Controls.AddRange([cancel, save, _test]);
        grid.Controls.Add(buttons, 0, grid.RowCount);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);
        AcceptButton = save;
        CancelButton = cancel;

        Shown += async (_, _) => await LoadAppsAsync();
    }

    /// <summary>
    /// Ids of apps left unchecked. Apps no longer on the server are dropped. When the list
    /// could not be loaded for the URL being saved, the old set is kept for the same server
    /// and cleared for a different one, since ids from another server mean nothing.
    /// </summary>
    public HashSet<long> MutedAppIds
    {
        get
        {
            if (_appsLoadedFor == ServerUrl)
            {
                RememberChecks();
                var listed = _apps.Items.Cast<AppItem>().Select(a => a.Id).ToHashSet();
                return _muted.Where(listed.Contains).ToHashSet();
            }
            return ServerUrl == _originalUrl ? [.. _originalMuted] : [];
        }
    }

    private void RememberChecks()
    {
        for (var i = 0; i < _apps.Items.Count; i++)
        {
            var app = (AppItem)_apps.Items[i];
            if (_apps.GetItemChecked(i)) _muted.Remove(app.Id);
            else _muted.Add(app.Id);
        }
    }

    private async Task LoadAppsAsync()
    {
        if (!TryValidateInput(out _))
        {
            _appsStatus.Text = "Enter the server URL and token, then click Reload.";
            return;
        }

        RememberChecks();
        var url = ServerUrl;
        _reloadApps.Enabled = false;
        _appsStatus.ForeColor = SystemColors.GrayText;
        _appsStatus.Text = "Loading…";
        try
        {
            using var client = new GotifyClient(url, Token);
            var apps = await client.GetApplicationsAsync();

            _apps.BeginUpdate();
            _apps.Items.Clear();
            foreach (var app in apps)
            {
                var name = string.IsNullOrWhiteSpace(app.Name) ? $"App {app.Id}" : app.Name;
                _apps.Items.Add(new AppItem(app.Id, name), !_muted.Contains(app.Id));
            }
            _apps.EndUpdate();

            _appsLoadedFor = url;
            _appsStatus.Text = apps.Count == 0 ? "No apps on this server yet." : "Uncheck an app to stop its notifications.";
        }
        catch (Exception ex)
        {
            _appsStatus.ForeColor = Color.Firebrick;
            _appsStatus.Text = $"Could not load apps: {ex.Message}";
        }
        finally
        {
            _reloadApps.Enabled = true;
        }
    }

    public string ServerUrl => GotifyClient.NormalizeBaseUrl(_url.Text);
    public string Token => _token.Text.Trim();
    public int MinPriority => (int)_minPriority.Value;
    public bool StartWithWindows => _startup.Checked;

    private static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 12, 0) }, 0, row);
        control.Margin = new Padding(0, 3, 0, 3);
        grid.Controls.Add(control, 1, row);
    }

    private bool TryValidateInput(out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(_url.Text) ||
            !Uri.TryCreate(ServerUrl, UriKind.Absolute, out _))
            error = "Enter the server URL.";
        else if (Token.Length == 0)
            error = "Enter a client token.";
        return error.Length == 0;
    }

    private async Task TestAsync()
    {
        if (!TryValidateInput(out var error))
        {
            ShowResult(error, ok: false);
            return;
        }
        _test.Enabled = false;
        ShowResult("Testing…", ok: null);
        using var client = new GotifyClient(ServerUrl, Token);
        var err = await client.TestAsync();
        ShowResult(err ?? "Connected. Token accepted.", ok: err is null);
        _test.Enabled = true;
        if (err is null && _appsLoadedFor != ServerUrl)
            await LoadAppsAsync();
    }

    private void OnSave()
    {
        if (!TryValidateInput(out var error))
        {
            ShowResult(error, ok: false);
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ShowResult(string text, bool? ok)
    {
        _result.Text = text;
        _result.ForeColor = ok switch
        {
            true => Color.ForestGreen,
            false => Color.Firebrick,
            null => SystemColors.GrayText,
        };
    }
}
