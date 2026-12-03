using CommunityToolkit.WinUI.Notifications;

namespace GotifyWin;

/// <summary>Shows Gotify messages as Windows toast notifications.</summary>
internal static class Notifier
{
    private const int MaxBodyLength = 1000;

    /// <summary>
    /// Priority follows the Gotify Android client: 1-3 silent, 4-7 normal,
    /// 8+ stays on screen until dismissed.
    /// </summary>
    public static void Show(GotifyMessage m, string? appName, string? logoPath, string clickUrl)
    {
        var title = string.IsNullOrWhiteSpace(m.Title) ? appName ?? "Gotify" : m.Title;
        var body = m.Message.Length > MaxBodyLength ? m.Message[..MaxBodyLength] + "…" : m.Message;

        var b = new ToastContentBuilder()
            .AddArgument("url", clickUrl)
            .AddText(title, hintMaxLines: 1)
            .AddText(body)
            .AddCustomTimeStamp(m.Date.LocalDateTime);

        if (!string.IsNullOrEmpty(appName))
            b.AddAttributionText(appName);

        if (logoPath is not null)
            b.AddAppLogoOverride(new Uri(logoPath), ToastGenericAppLogoCrop.Circle);

        if (m.Priority <= 3)
        {
            b.AddAudio(new ToastAudio { Silent = true });
        }
        else if (m.Priority >= 8)
        {
            b.SetToastScenario(ToastScenario.Reminder);
            b.AddButton(new ToastButtonDismiss());
        }

        b.Show(t =>
        {
            t.Tag = m.Id.ToString();
            t.Group = "gotify";
        });
    }

    public static void ShowSummary(string title, string text, string clickUrl)
    {
        new ToastContentBuilder()
            .AddArgument("url", clickUrl)
            .AddText(title)
            .AddText(text)
            .AddAudio(new ToastAudio { Silent = true })
            .Show();
    }
}
