using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace GotifyWin;

/// <summary>
/// Talks to a Gotify server with a client token: REST calls plus a WebSocket on /stream
/// that reconnects with exponential backoff until stopped.
/// </summary>
public sealed class GotifyClient : IDisposable
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan AuthFailedRetry = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _token;
    private CancellationTokenSource? _cts;

    /// <summary>Raised on a background thread for every message received on the stream.</summary>
    public event Action<GotifyMessage>? MessageReceived;

    /// <summary>Raised on a background thread after each successful (re)connect, before live messages.</summary>
    public event Func<Task>? Connected;

    public event Action<ConnectionState, string?>? StateChanged;

    public GotifyClient(string serverUrl, string token)
    {
        _baseUrl = NormalizeBaseUrl(serverUrl);
        _token = token;
        _http = new HttpClient { BaseAddress = new Uri(_baseUrl + "/"), Timeout = TimeSpan.FromSeconds(20) };
        _http.DefaultRequestHeaders.Add("X-Gotify-Key", token);
    }

    public string BaseUrl => _baseUrl;

    public static string NormalizeBaseUrl(string url)
    {
        url = url.Trim().TrimEnd('/');
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            url = "https://" + url;
        return url;
    }

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => RunAsync(ct), ct);
    }

    public void Stop()
    {
        if (_cts is null) return;
        _cts.Cancel();
        _cts.Dispose();
        _cts = null;
    }

    /// <summary>Checks that the server answers and accepts the token. Returns null on success, else an error text.</summary>
    public async Task<string?> TestAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("current/user", ct);
            return resp.StatusCode switch
            {
                HttpStatusCode.OK => null,
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The server rejected the token. Use a client token (Clients tab), not an app token.",
                _ => $"Server answered {(int)resp.StatusCode} {resp.ReasonPhrase}.",
            };
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public async Task<List<GotifyApplication>> GetApplicationsAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<GotifyApplication>>("application", ct) ?? [];

    /// <summary>Most recent messages, newest first.</summary>
    public async Task<List<GotifyMessage>> GetRecentMessagesAsync(int limit, CancellationToken ct = default) =>
        (await _http.GetFromJsonAsync<PagedMessages>($"message?limit={limit}", ct))?.Messages ?? [];

    public async Task<byte[]> DownloadAsync(string relativePath, CancellationToken ct = default) =>
        await _http.GetByteArrayAsync(relativePath.TrimStart('/'), ct);

    private Uri StreamUri
    {
        get
        {
            var b = new UriBuilder(_baseUrl + "/stream");
            b.Scheme = b.Scheme == "https" ? "wss" : "ws";
            return b.Uri;
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!ct.IsCancellationRequested)
        {
            var wait = backoff;
            try
            {
                StateChanged?.Invoke(ConnectionState.Connecting, null);
                using var ws = new ClientWebSocket();
                ws.Options.SetRequestHeader("X-Gotify-Key", _token);
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                await ws.ConnectAsync(StreamUri, ct);

                StateChanged?.Invoke(ConnectionState.Connected, null);
                backoff = TimeSpan.FromSeconds(1);

                if (Connected is { } onConnected)
                {
                    try { await onConnected(); }
                    catch (Exception) { /* catch-up failure must not kill the stream */ }
                }

                await ReceiveLoopAsync(ws, ct);
                StateChanged?.Invoke(ConnectionState.Disconnected, "Server closed the connection.");
                wait = backoff;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (WebSocketException ex) when (ex.Message.Contains("401") || ex.Message.Contains("403"))
            {
                StateChanged?.Invoke(ConnectionState.AuthFailed, "Token rejected by server.");
                wait = AuthFailedRetry;
            }
            catch (Exception ex)
            {
                StateChanged?.Invoke(ConnectionState.Disconnected, ex.Message);
                backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
            }

            try { await Task.Delay(wait, ct); }
            catch (OperationCanceledException) { break; }
        }
        StateChanged?.Invoke(ConnectionState.Disconnected, null);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var ms = new MemoryStream();
        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    return;
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text) continue;

            GotifyMessage? msg;
            try
            {
                msg = JsonSerializer.Deserialize<GotifyMessage>(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
            }
            catch (JsonException)
            {
                continue;
            }
            if (msg is not null)
                MessageReceived?.Invoke(msg);
        }
    }

    public void Dispose()
    {
        Stop();
        _http.Dispose();
    }
}
