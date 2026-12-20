using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PerDevicePinLock.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Library item ids that require a PIN.</summary>
    public List<string> ProtectedLibraryIds { get; set; } = new();

    /// <summary>Case-insensitive substrings. A new library whose name matches is protected automatically.</summary>
    public List<string> LibraryNamePatterns { get; set; } = new() { "XXX", "18+", "Adult", "NSFW", "Adultos", "Hentai" };

    /// <summary>Case-insensitive substrings matched against Live TV channel name, tags, or group.</summary>
    public List<string> LiveTvPatterns { get; set; } = new() { "XXX", "18+", "Adult", "NSFW", "Adultos" };

    public List<UserPinEntry> Users { get; set; } = new();
}

public class UserPinEntry
{
    public string UserId { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public string PinSalt { get; set; } = string.Empty;

    public string PinHash { get; set; } = string.Empty;
}
