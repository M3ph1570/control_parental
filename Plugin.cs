using System.Reflection;
using Jellyfin.Plugin.PerDevicePinLock.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.PerDevicePinLock;

/// <summary>
/// Per-device parental PIN lock. Unlock state is scoped to one user and one device.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid PluginId = Guid.Parse("8f3c1d2a-6b47-4e91-9c0a-2d7e5f18b4c3");

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Per-Device PIN Lock";

    public override string Description =>
        "Requires a PIN before a specific device can open protected libraries or Live TV channels.";

    public override Guid Id => PluginId;

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = Name,
            DisplayName = "Per-Device PIN Lock",
            EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html",
            EnableInMainMenu = false
        };
    }

    public static Stream? OpenResource(string relativeName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceStream($"{typeof(Plugin).Namespace}.{relativeName}");
    }
}
