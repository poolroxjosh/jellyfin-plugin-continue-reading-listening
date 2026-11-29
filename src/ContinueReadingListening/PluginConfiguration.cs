using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ContinueReadingListening;

public sealed class PluginConfiguration : BasePluginConfiguration
{
    public bool EnableContinueReading { get; set; } = true;
    public bool EnableContinueListening { get; set; } = true;
    public int MaximumItems { get; set; } = 12;
    public bool HideCompleted { get; set; } = true;
}
