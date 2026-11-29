using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ContinueReadingListening;

public sealed class PluginStartup : IServerEntryPoint
{
    private readonly ILogger<PluginStartup> _logger;

    public PluginStartup(ILogger<PluginStartup> logger)
    {
        _logger = logger;
    }

    public void Run()
    {
        try
        {
            Plugin.Instance?.RegisterSections();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to register Continue Reading & Listening sections.");
        }
    }

    public void Dispose()
    {
    }
}
