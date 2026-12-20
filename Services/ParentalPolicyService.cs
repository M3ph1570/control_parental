using Jellyfin.Plugin.PerDevicePinLock.Configuration;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;

namespace Jellyfin.Plugin.PerDevicePinLock.Services;

public sealed class ParentalPolicyService
{
    private readonly ILibraryManager _libraryManager;

    public ParentalPolicyService(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    public PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    public bool UserRequiresPin(Guid userId)
    {
        var entry = Config.Users.FirstOrDefault(u => Guid.TryParse(u.UserId, out var id) && id == userId);
        return entry is { Enabled: true } && !string.IsNullOrEmpty(entry.PinHash);
    }

    public UserPinEntry? FindUser(Guid userId)
        => Config.Users.FirstOrDefault(u => Guid.TryParse(u.UserId, out var id) && id == userId);

    public IReadOnlyList<(string Id, string Name, bool Protected)> ListLibraries()
    {
        var result = new List<(string, string, bool)>();
        foreach (var folder in _libraryManager.GetVirtualFolders())
        {
            var id = folder.ItemId ?? string.Empty;
            var name = folder.Name ?? string.Empty;
            result.Add((id, name, IsLibraryProtected(id, name)));
        }

        return result;
    }

    public bool IsLibraryProtected(string? libraryId, string? libraryName)
    {
        var config = Config;
        if (!string.IsNullOrWhiteSpace(libraryId)
            && config.ProtectedLibraryIds.Any(id => string.Equals(NormalizeId(id), NormalizeId(libraryId), StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return MatchesAny(libraryName, config.LibraryNamePatterns);
    }

    public bool IsItemProtected(Guid itemId)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return false;
        }

        if (item is LiveTvChannel channel)
        {
            return IsChannelProtected(channel.Name, channel.Tags, null);
        }

        // Walk parents until a library root is found.
        var current = item;
        for (var i = 0; i < 12 && current is not null; i++)
        {
            if (IsLibraryProtected(current.Id.ToString("N"), current.Name))
            {
                return true;
            }

            current = current.GetParent();
        }

        return MatchesAny(item.Name, Config.LibraryNamePatterns);
    }

    public bool IsChannelProtected(string? name, IEnumerable<string>? tags, string? group)
    {
        if (MatchesAny(name, Config.LiveTvPatterns) || MatchesAny(group, Config.LiveTvPatterns))
        {
            return true;
        }

        return tags is not null && tags.Any(tag => MatchesAny(tag, Config.LiveTvPatterns));
    }

    public static string NormalizeId(string id) => id.Replace("-", string.Empty, StringComparison.Ordinal);

    private static bool MatchesAny(string? value, IEnumerable<string> patterns)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        foreach (var pattern in patterns)
        {
            if (!string.IsNullOrWhiteSpace(pattern)
                && value.Contains(pattern.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
