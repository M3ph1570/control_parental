using System.Net;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.PerDevicePinLock.Middleware;

/// <summary>
/// Resolves the signed-in user and device for PIN checks.
/// Header values from Jellyfin Web are URL-encoded.
/// </summary>
public static class ParentalIdentity
{
    public const string ItemKey = "PerDevicePinLock.Identity";

    public static (Guid? UserId, string DeviceId, string DeviceName) ReadHeaderIdentity(HttpContext context)
    {
        var header = context.Request.Headers["X-Emby-Authorization"].FirstOrDefault()
            ?? context.Request.Headers.Authorization.FirstOrDefault()
            ?? string.Empty;
        var deviceId = Decode(ReadAuthValue(header, "DeviceId")
            ?? context.Request.Query["deviceId"].FirstOrDefault()
            ?? string.Empty);
        var deviceName = Decode(ReadAuthValue(header, "Device") ?? deviceId);
        Guid? userId = null;

        var userClaim = context.User?.FindFirst("Jellyfin-UserId")?.Value
            ?? context.Request.Query["userId"].FirstOrDefault();
        if (Guid.TryParse(userClaim, out var parsed))
        {
            userId = parsed;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        var userMatch = System.Text.RegularExpressions.Regex.Match(
            path,
            @"/Users/([0-9a-fA-F-]{32,36})",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (userId is null && userMatch.Success && Guid.TryParse(userMatch.Groups[1].Value, out var fromPath))
        {
            userId = fromPath;
        }

        return (userId, deviceId, deviceName);
    }

    public static async Task<(Guid? UserId, string DeviceId, string DeviceName)> ResolveAsync(
        HttpContext context,
        IAuthorizationContext authorization,
        ISessionManager sessions)
    {
        if (context.Items.TryGetValue(ItemKey, out var cached)
            && cached is ValueTuple<Guid?, string, string> stored)
        {
            return stored;
        }

        var identity = ReadHeaderIdentity(context);
        var userId = identity.UserId;
        var deviceId = identity.DeviceId;
        var deviceName = identity.DeviceName;

        if (userId is null || string.IsNullOrWhiteSpace(deviceId))
        {
            var info = await authorization.GetAuthorizationInfo(context).ConfigureAwait(false);
            if (userId is null && info.UserId != Guid.Empty)
            {
                userId = info.UserId;
            }

            if (string.IsNullOrWhiteSpace(deviceId) && !string.IsNullOrWhiteSpace(info.DeviceId))
            {
                deviceId = Decode(info.DeviceId);
            }

            if (string.IsNullOrWhiteSpace(deviceName) && !string.IsNullOrWhiteSpace(info.Device))
            {
                deviceName = Decode(info.Device);
            }

            if (string.IsNullOrWhiteSpace(deviceId) && !string.IsNullOrWhiteSpace(info.Token))
            {
                var session = await sessions.GetSessionByAuthenticationToken(
                    info.Token,
                    info.DeviceId,
                    context.Connection.RemoteIpAddress?.ToString()).ConfigureAwait(false);
                if (session is not null)
                {
                    deviceId = session.DeviceId ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(deviceName))
                    {
                        deviceName = session.DeviceName ?? deviceId;
                    }

                    if (userId is null && session.UserId != Guid.Empty)
                    {
                        userId = session.UserId;
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(deviceId) && userId is Guid uid)
        {
            var session = sessions.Sessions.FirstOrDefault(s => s.UserId == uid && !string.IsNullOrWhiteSpace(s.DeviceId));
            if (session is not null)
            {
                deviceId = session.DeviceId;
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    deviceName = session.DeviceName ?? deviceId;
                }
            }
        }

        var resolved = (userId, deviceId ?? string.Empty, deviceName ?? string.Empty);
        context.Items[ItemKey] = resolved;
        return resolved;
    }

    public static (Guid? UserId, string DeviceId, string DeviceName) Current(HttpContext context)
    {
        if (context.Items.TryGetValue(ItemKey, out var cached)
            && cached is ValueTuple<Guid?, string, string> stored)
        {
            return stored;
        }

        return ReadHeaderIdentity(context);
    }

    public static string Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        try
        {
            return WebUtility.UrlDecode(value.Trim()) ?? value.Trim();
        }
        catch (Exception)
        {
            return value.Trim();
        }
    }

    private static string? ReadAuthValue(string header, string key)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            header,
            key + "=\"([^\"]+)\"",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }
}
