using Jellyfin.Plugin.PerDevicePinLock.Middleware;
using Jellyfin.Plugin.PerDevicePinLock.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.PerDevicePinLock;

/// <summary>
/// Registers plugin services and inserts the request filter into the ASP.NET Core pipeline.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<ParentalStateService>();
        serviceCollection.AddSingleton<ParentalPolicyService>();
        serviceCollection.AddSingleton<IStartupFilter, ParentalStartupFilter>();
    }
}

/// <summary>
/// Adds <see cref="ParentalFilterMiddleware"/> without modifying Jellyfin files on disk.
/// </summary>
public class ParentalStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.UseMiddleware<ParentalFilterMiddleware>();
            next(app);
        };
    }
}
