using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.PerDevicePinLock.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.PerDevicePinLock.Middleware;

/// <summary>
/// Hides protected catalog entries and blocks playback until this device is unlocked.
/// Also injects the web client script into Jellyfin Web HTML responses.
/// </summary>
public sealed class ParentalFilterMiddleware
{
    private static readonly Regex ItemIdRegex = new(
        @"/(?:Items|Videos|Audio|LiveTv/Channels)/([0-9a-fA-F-]{32,36})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly RequestDelegate _next;
    private readonly ParentalStateService _state;
    private readonly ParentalPolicyService _policy;
    private readonly IUserManager _users;

    public ParentalFilterMiddleware(
        RequestDelegate next,
        ParentalStateService state,
        ParentalPolicyService policy,
        IUserManager users)
    {
        _next = next;
        _state = state;
        _policy = policy;
        _users = users;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (path.Equals("/Sessions/Logout", StringComparison.OrdinalIgnoreCase)
            && HttpMethods.IsPost(context.Request.Method))
        {
            var identity = ReadIdentity(context);
            if (identity.UserId is Guid uid && !string.IsNullOrEmpty(identity.DeviceId))
            {
                _state.Lock(uid, identity.DeviceId);
            }
        }

        if (ShouldBlockPlayback(context, path))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"error":"pin_required","message":"This device must enter the parental PIN before playback."}""");
            return;
        }

        var filterJson = ShouldFilterCatalog(path);
        var injectHtml = path.StartsWith("/web", StringComparison.OrdinalIgnoreCase)
            && !path.Contains("ConfigurationPage", StringComparison.OrdinalIgnoreCase)
            && HttpMethods.IsGet(context.Request.Method);

        if (!filterJson && !injectHtml)
        {
            await _next(context);
            return;
        }

        // Ask Jellyfin for an uncompressed body. Rewriting a gzip payload corrupts
        // Live TV item JSON and the web client then ignores channel clicks.
        context.Request.Headers.Remove("Accept-Encoding");

        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context);
            buffer.Position = 0;
            var contentType = context.Response.ContentType ?? string.Empty;

            if (injectHtml && contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase) && context.Response.StatusCode == 200)
            {
                var html = await new StreamReader(buffer, Encoding.UTF8).ReadToEndAsync();
                const string tag = "<script src=\"/PerDevicePinLock/client.js?v=1.0.4\" defer></script>";
                html = Regex.Replace(
                    html,
                    "<script src=\"/PerDevicePinLock/client\\.js[^\"]*\" defer></script>",
                    string.Empty,
                    RegexOptions.IgnoreCase);
                html = html.Contains("</body>", StringComparison.OrdinalIgnoreCase)
                    ? html.Replace("</body>", tag + "</body>", StringComparison.OrdinalIgnoreCase)
                    : html + tag;

                var bytes = Encoding.UTF8.GetBytes(html);
                await WriteUncompressedAsync(context, original, bytes);
                return;
            }

            if (filterJson && contentType.Contains("json", StringComparison.OrdinalIgnoreCase) && context.Response.StatusCode == 200)
            {
                var json = await new StreamReader(buffer, Encoding.UTF8).ReadToEndAsync();
                var filtered = FilterCatalog(context, json);
                var bytes = Encoding.UTF8.GetBytes(filtered);
                await WriteUncompressedAsync(context, original, bytes);
                return;
            }

            buffer.Position = 0;
            context.Response.Body = original;
            await buffer.CopyToAsync(original);
        }
        finally
        {
            context.Response.Body = original;
        }
    }

    private static async Task WriteUncompressedAsync(HttpContext context, Stream original, byte[] bytes)
    {
        context.Response.Headers.Remove("Content-Encoding");
        context.Response.ContentLength = bytes.Length;
        context.Response.Body = original;
        await original.WriteAsync(bytes);
    }

    private bool ShouldBlockPlayback(HttpContext context, string path)
    {
        if (!IsPlaybackPath(path))
        {
            return false;
        }

        var identity = ReadIdentity(context);
        if (identity.UserId is not Guid userId || !_policy.UserRequiresPin(userId))
        {
            return false;
        }

        if (_state.IsUnlocked(userId, identity.DeviceId))
        {
            return false;
        }

        var match = ItemIdRegex.Match(path);
        if (!match.Success || !Guid.TryParse(match.Groups[1].Value, out var itemId))
        {
            return false;
        }

        return _policy.IsItemProtected(itemId);
    }

    private static bool IsPlaybackPath(string path)
    {
        return path.Contains("/stream", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/PlaybackInfo", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/master.m3u8", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/live.m3u8", StringComparison.OrdinalIgnoreCase)
            || (path.StartsWith("/LiveTv/Channels/", StringComparison.OrdinalIgnoreCase)
                && !path.Contains("/Images", StringComparison.OrdinalIgnoreCase));
    }

    private static bool ShouldFilterCatalog(string path)
    {
        return path.Contains("/Items", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/LiveTv/Channels", StringComparison.OrdinalIgnoreCase);
    }

    private string FilterCatalog(HttpContext context, string json)
    {
        var identity = ReadIdentity(context);
        if (identity.UserId is not Guid userId || !_policy.UserRequiresPin(userId) || _state.IsUnlocked(userId, identity.DeviceId))
        {
            return json;
        }

        try
        {
            var node = JsonNode.Parse(json);
            if (node is JsonObject obj && obj["Items"] is JsonArray items)
            {
                var kept = new JsonArray();
                foreach (var item in items)
                {
                    if (item is JsonObject row && IsProtectedRow(row))
                    {
                        continue;
                    }

                    kept.Add(item?.DeepClone());
                }

                obj["Items"] = kept;
                obj["TotalRecordCount"] = kept.Count;
                return obj.ToJsonString();
            }

            if (node is JsonArray array)
            {
                var kept = new JsonArray();
                foreach (var item in array)
                {
                    if (item is JsonObject row && IsProtectedRow(row))
                    {
                        continue;
                    }

                    kept.Add(item?.DeepClone());
                }

                return kept.ToJsonString();
            }
        }
        catch (JsonException)
        {
            return json;
        }

        return json;
    }

    private bool IsProtectedRow(JsonObject row)
    {
        var id = row["Id"]?.GetValue<string>();
        var name = row["Name"]?.GetValue<string>();
        var type = row["Type"]?.GetValue<string>() ?? row["CollectionType"]?.GetValue<string>();
        if (string.Equals(type, "TvChannel", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "LiveTvChannel", StringComparison.OrdinalIgnoreCase))
        {
            var tags = row["Tags"] is JsonArray tagArray
                ? tagArray.Select(t => t?.GetValue<string>() ?? string.Empty)
                : Array.Empty<string>();
            return _policy.IsChannelProtected(name, tags, row["ChannelGroup"]?.ToString());
        }

        if (!string.IsNullOrEmpty(id) && Guid.TryParse(id, out var guid) && _policy.IsItemProtected(guid))
        {
            return true;
        }

        return _policy.IsLibraryProtected(id, name);
    }

    public static (Guid? UserId, string DeviceId, string DeviceName) ReadIdentity(HttpContext context)
    {
        var header = context.Request.Headers["X-Emby-Authorization"].FirstOrDefault()
            ?? context.Request.Headers.Authorization.FirstOrDefault()
            ?? string.Empty;
        var deviceId = ReadAuthValue(header, "DeviceId")
            ?? context.Request.Query["deviceId"].FirstOrDefault()
            ?? string.Empty;
        var deviceName = ReadAuthValue(header, "Device") ?? deviceId;
        Guid? userId = null;

        var userClaim = context.User?.FindFirst("Jellyfin-UserId")?.Value
            ?? context.Request.Query["userId"].FirstOrDefault();
        if (Guid.TryParse(userClaim, out var parsed))
        {
            userId = parsed;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        var userMatch = Regex.Match(path, @"/Users/([0-9a-fA-F-]{32,36})", RegexOptions.IgnoreCase);
        if (userId is null && userMatch.Success && Guid.TryParse(userMatch.Groups[1].Value, out var fromPath))
        {
            userId = fromPath;
        }

        return (userId, deviceId, deviceName);
    }

    private static string? ReadAuthValue(string header, string key)
    {
        var match = Regex.Match(header, key + "=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }
}
