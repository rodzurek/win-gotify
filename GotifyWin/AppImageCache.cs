namespace GotifyWin;

/// <summary>Downloads Gotify application images to a local folder so toasts can show them as the logo.</summary>
internal sealed class AppImageCache
{
    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GotifyWin", "app-images");

    private readonly Dictionary<long, string?> _paths = new();
    private readonly object _lock = new();

    public void Clear()
    {
        lock (_lock) _paths.Clear();
    }

    /// <summary>Returns a local file path for the app's image, or null if it has none or the download failed.</summary>
    public async Task<string?> GetAsync(GotifyClient client, GotifyApplication? app)
    {
        if (app is null || string.IsNullOrEmpty(app.Image)) return null;
        lock (_lock)
        {
            if (_paths.TryGetValue(app.Id, out var known)) return known;
        }

        string? path = null;
        try
        {
            var bytes = await client.DownloadAsync(app.Image);
            Directory.CreateDirectory(_folder);
            var ext = Path.GetExtension(app.Image);
            path = Path.Combine(_folder, $"{app.Id}{(string.IsNullOrEmpty(ext) ? ".png" : ext)}");
            await File.WriteAllBytesAsync(path, bytes);
        }
        catch (Exception)
        {
            path = null;
        }

        lock (_lock) _paths[app.Id] = path;
        return path;
    }
}
