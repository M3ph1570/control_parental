using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.PerDevicePinLock.Configuration;

namespace Jellyfin.Plugin.PerDevicePinLock.Services;

public sealed class UnlockedDevice
{
    public Guid UserId { get; init; }

    public string DeviceId { get; init; } = string.Empty;

    public string DeviceName { get; init; } = string.Empty;

    public DateTime UnlockedAtUtc { get; init; }
}

/// <summary>
/// In-memory unlock state keyed by UserId:DeviceId. Unlocking one device never unlocks another.
/// </summary>
public sealed class ParentalStateService
{
    private readonly ConcurrentDictionary<string, UnlockedDevice> _unlocked = new(StringComparer.OrdinalIgnoreCase);

    public static string Key(Guid userId, string deviceId) => $"{userId:N}:{deviceId}";

    public bool IsUnlocked(Guid userId, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        return _unlocked.ContainsKey(Key(userId, deviceId));
    }

    public void Unlock(Guid userId, string deviceId, string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        _unlocked[Key(userId, deviceId)] = new UnlockedDevice
        {
            UserId = userId,
            DeviceId = deviceId,
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? deviceId : deviceName,
            UnlockedAtUtc = DateTime.UtcNow
        };
    }

    public void Lock(Guid userId, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        _unlocked.TryRemove(Key(userId, deviceId), out _);
    }

    public void LockUser(Guid userId)
    {
        foreach (var key in _unlocked.Keys.Where(k => k.StartsWith(userId.ToString("N"), StringComparison.OrdinalIgnoreCase)))
        {
            _unlocked.TryRemove(key, out _);
        }
    }

    public IReadOnlyList<UnlockedDevice> ListUnlocked() => _unlocked.Values.OrderBy(v => v.DeviceName).ToList();

    public static string HashPin(string pin, string salt)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(salt + ":" + pin));
        return Convert.ToHexString(bytes);
    }

    public static string NewSalt() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static bool VerifyPin(UserPinEntry entry, string pin)
    {
        if (string.IsNullOrEmpty(entry.PinHash) || string.IsNullOrEmpty(entry.PinSalt) || string.IsNullOrEmpty(pin))
        {
            return false;
        }

        var actual = HashPin(pin, entry.PinSalt);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(actual),
            Encoding.UTF8.GetBytes(entry.PinHash));
    }
}
