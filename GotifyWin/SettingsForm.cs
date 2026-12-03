namespace GotifyWin;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _url;
    private readonly TextBox _token;
    private readonly NumericUpDown _minPriority;
    private readonly CheckBox _startup;
    private readonly Label _result;
    private readonly Button _test;

    public SettingsForm(AppSettings settings)
    {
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
