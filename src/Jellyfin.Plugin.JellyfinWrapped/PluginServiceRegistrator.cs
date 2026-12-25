using Jellyfin.Plugin.JellyfinWrapped.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyfinWrapped;

public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<Store>();
        serviceCollection.AddSingleton<PlayStore>();
        serviceCollection.AddSingleton<UserDirectory>();
        serviceCollection.AddSingleton<ItemCatalog>();
        serviceCollection.AddSingleton<Importer>();
        serviceCollection.AddSingleton<WrappedService>();
        serviceCollection.AddSingleton<AiClient>();
        serviceCollection.AddSingleton<AiService>();
        serviceCollection.AddHostedService<Recorder>();
        serviceCollection.AddTransient<IStartupFilter, ScriptInjectionStartupFilter>();
    }
}
