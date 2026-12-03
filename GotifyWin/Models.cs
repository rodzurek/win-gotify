using System.Text.Json;
using System.Text.Json.Serialization;

namespace GotifyWin;

public sealed class GotifyMessage
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("appid")] public long AppId { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("priority")] public int Priority { get; set; }
    [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
    [JsonPropertyName("extras")] public JsonElement? Extras { get; set; }

    /// <summary>URL from extras client::notification.click.url, if the sender set one.</summary>
    public string? ClickUrl
    {
        get
        {
            if (Extras is not { ValueKind: JsonValueKind.Object } extras) return null;
            if (!extras.TryGetProperty("client::notification", out var n) || n.ValueKind != JsonValueKind.Object) return null;
            if (!n.TryGetProperty("click", out var c) || c.ValueKind != JsonValueKind.Object) return null;
            return c.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
        }
    }
}

public sealed class GotifyApplication
{
    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("image")] public string? Image { get; set; }
}

public sealed class PagedMessages
{
    [JsonPropertyName("messages")] public List<GotifyMessage> Messages { get; set; } = [];
}

public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    AuthFailed,
}
