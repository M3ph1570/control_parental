using Jellyfin.Plugin.PerDevicePinLock.Configuration;
using Jellyfin.Plugin.PerDevicePinLock.Middleware;
using Jellyfin.Plugin.PerDevicePinLock.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.PerDevicePinLock.Api;

[ApiController]
[Route("PerDevicePinLock")]
public class ParentalController : ControllerBase
{
    private readonly ParentalStateService _state;
    private readonly ParentalPolicyService _policy;
    private readonly IUserManager _users;
    private readonly ISessionManager _sessions;
    private readonly IAuthorizationContext _authorization;

    public ParentalController(
        ParentalStateService state,
        ParentalPolicyService policy,
        IUserManager users,
        ISessionManager sessions,
        IAuthorizationContext authorization)
    {
        _state = state;
        _policy = policy;
        _users = users;
        _sessions = sessions;
        _authorization = authorization;
    }

    [HttpGet("client.js")]
    [AllowAnonymous]
    public IActionResult ClientScript()
    {
        var stream = Plugin.OpenResource("Resources.client.js");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.Pragma = "no-cache";
        return File(stream, "application/javascript");
    }

    [HttpGet("unlock-page")]
    [AllowAnonymous]
    public IActionResult UnlockPage()
    {
        var stream = Plugin.OpenResource("Resources.unlockPage.html");
        return stream is null ? NotFound() : File(stream, "text/html; charset=utf-8");
    }

    [HttpGet("Status")]
    [Authorize]
    public async Task<ActionResult<object>> Status()
    {
        var identity = await ParentalIdentity.ResolveAsync(HttpContext, _authorization, _sessions).ConfigureAwait(false);
        var userId = CurrentUserId() ?? identity.UserId;
        var unlocked = userId is Guid uid && _state.IsUnlocked(uid, identity.DeviceId);
        var libraries = _policy.ListLibraries().Where(l => l.Protected).Select(l => new { l.Id, l.Name });
        return Ok(new
        {
            deviceId = identity.DeviceId,
            unlocked,
            requiresPin = userId is Guid id && _policy.UserRequiresPin(id),
            protectedLibraries = libraries,
            libraryNamePatterns = _policy.Config.LibraryNamePatterns,
            liveTvPatterns = _policy.Config.LiveTvPatterns
        });
    }

    [HttpGet("Devices")]
    [Authorize]
    public ActionResult<object> Devices()
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var devices = _sessions.Sessions
            .Where(s => s.UserId == userId.Value)
            .Select(s => new
            {
                deviceId = s.DeviceId,
                deviceName = s.DeviceName,
                client = s.Client,
                unlocked = _state.IsUnlocked(userId.Value, s.DeviceId)
            });
        return Ok(devices);
    }

    public sealed class PinRequest
    {
        public string Pin { get; set; } = string.Empty;

        public string? DeviceId { get; set; }
    }

    [HttpPost("Unlock")]
    [Authorize]
    public async Task<ActionResult> Unlock([FromBody] PinRequest request)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var entry = _policy.FindUser(userId.Value);
        if (entry is null || !entry.Enabled || !ParentalStateService.VerifyPin(entry, request.Pin ?? string.Empty))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "invalid_pin", message = "PIN incorrect." });
        }

        var identity = await ParentalIdentity.ResolveAsync(HttpContext, _authorization, _sessions).ConfigureAwait(false);
        var requested = ParentalIdentity.Decode(request.DeviceId);
        var deviceId = string.IsNullOrWhiteSpace(requested) ? identity.DeviceId : requested;
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return BadRequest(new { error = "device_required", message = "DeviceId is required." });
        }

        var session = _sessions.Sessions.FirstOrDefault(s => s.UserId == userId.Value && string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
        _state.Unlock(userId.Value, deviceId, session?.DeviceName ?? identity.DeviceName);
        return Ok(new { unlocked = true, deviceId });
    }

    [HttpPost("Lock")]
    [Authorize]
    public async Task<ActionResult> Lock([FromBody] PinRequest? request)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var identity = await ParentalIdentity.ResolveAsync(HttpContext, _authorization, _sessions).ConfigureAwait(false);
        var requested = ParentalIdentity.Decode(request?.DeviceId);
        var deviceId = string.IsNullOrWhiteSpace(requested) ? identity.DeviceId : requested;
        _state.Lock(userId.Value, deviceId ?? string.Empty);
        return Ok(new { unlocked = false, deviceId });
    }

    [HttpGet("Admin/Overview")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult<object> Overview()
    {
        var users = _users.GetUsers().Select(user =>
        {
            var entry = _policy.FindUser(user.Id);
            return new
            {
                userId = user.Id,
                name = user.Username,
                enabled = entry?.Enabled ?? false,
                hasPin = !string.IsNullOrEmpty(entry?.PinHash)
            };
        });

        return Ok(new
        {
            libraries = _policy.ListLibraries().Select(l => new { id = l.Id, name = l.Name, isProtected = l.Protected }),
            libraryNamePatterns = _policy.Config.LibraryNamePatterns,
            liveTvPatterns = _policy.Config.LiveTvPatterns,
            users,
            unlocked = _state.ListUnlocked()
        });
    }

    public sealed class AdminSaveRequest
    {
        public List<string> ProtectedLibraryIds { get; set; } = new();

        public List<string> LibraryNamePatterns { get; set; } = new();

        public List<string> LiveTvPatterns { get; set; } = new();

        public List<AdminUserPin> Users { get; set; } = new();
    }

    public sealed class AdminUserPin
    {
        public string UserId { get; set; } = string.Empty;

        public bool Enabled { get; set; }

        public string? Pin { get; set; }
    }

    [HttpPost("Admin/Save")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult Save([FromBody] AdminSaveRequest request)
    {
        var plugin = Plugin.Instance;
        if (plugin is null)
        {
            return StatusCode(500);
        }

        var config = plugin.Configuration;
        config.ProtectedLibraryIds = request.ProtectedLibraryIds ?? new List<string>();
        config.LibraryNamePatterns = request.LibraryNamePatterns ?? new List<string>();
        config.LiveTvPatterns = request.LiveTvPatterns ?? new List<string>();

        foreach (var incoming in request.Users ?? new List<AdminUserPin>())
        {
            var existing = config.Users.FirstOrDefault(u => string.Equals(u.UserId, incoming.UserId, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new UserPinEntry { UserId = incoming.UserId };
                config.Users.Add(existing);
            }

            existing.Enabled = incoming.Enabled;
            if (!string.IsNullOrWhiteSpace(incoming.Pin))
            {
                existing.PinSalt = ParentalStateService.NewSalt();
                existing.PinHash = ParentalStateService.HashPin(incoming.Pin.Trim(), existing.PinSalt);
            }
        }

        plugin.UpdateConfiguration(config);
        return Ok(new { saved = true });
    }

    public sealed class AdminLockRequest
    {
        public string UserId { get; set; } = string.Empty;

        public string DeviceId { get; set; } = string.Empty;
    }

    [HttpPost("Admin/Lock")]
    [Authorize(Policy = "RequiresElevation")]
    public ActionResult AdminLock([FromBody] AdminLockRequest request)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            return BadRequest();
        }

        _state.Lock(userId, request.DeviceId);
        return Ok(new { locked = true });
    }

    private Guid? CurrentUserId()
    {
        var claim = User.FindFirst("Jellyfin-UserId")?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }
}
