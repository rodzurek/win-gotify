using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace GotifyWin;

/// <summary>Settings stored in %APPDATA%\GotifyWin\settings.json. The token is DPAPI-encrypted for the current user.</summary>
public sealed class AppSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "GotifyWin";
    private static readonly object FileLock = new();

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GotifyWin");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public string ServerUrl { get; set; } = "";
    public string? ProtectedToken { get; set; }
    public long LastMessageId { get; set; }
    public int MinPriority { get; set; }
    public bool Paused { get; set; }

    /// <summary>
    /// Gotify application ids whose messages are not notified. Stored as the muted set,
    /// so apps created later notify by default. Replaced as a whole, never mutated in place.
    /// </summary>
    public HashSet<long> MutedAppIds { get; set; } = [];

    [JsonIgnore]
    public string Token
    {
        get
        {
            if (string.IsNullOrEmpty(ProtectedToken)) return "";
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(ProtectedToken), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception)
            {
                return "";
            }
        }
        set => ProtectedToken = string.IsNullOrEmpty(value)
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }

    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServerUrl) && !string.IsNullOrEmpty(Token);

    public static AppSettings Load()
    {
        lock (FileLock)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch (Exception)
            {
                // Corrupt file: start over with defaults.
            }
            return new AppSettings();
        }
    }

    public void Save()
    {
        lock (FileLock)
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
    }

    public static bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
                key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }
}
