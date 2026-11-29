using System.Reflection;
using System.Runtime.Loader;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.ContinueReadingListening;

public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid ContinueReadingSectionId = Guid.Parse("efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1001");
    public static readonly Guid ContinueListeningSectionId = Guid.Parse("efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1002");

    public static Plugin? Instance { get; private set; }

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        _ = RegisterSectionsWhenReadyAsync();
    }

    private async Task RegisterSectionsWhenReadyAsync()
    {
        // The Home Screen Sections assembly can be loaded before its plugin has
        // finished constructing its ServiceProvider. Assembly presence alone
        // therefore does not mean RegisterSection can be called successfully.
        // Keep retrying until the actual registration call succeeds.
        for (var attempt = 1; attempt <= 40; attempt++)
        {
            try
            {
                if (RegisterSections())
                {
                    return;
                }
            }
            catch
            {
                // Home Screen Sections may still be initializing. Retry below.
            }

            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
    }

    public override string Name => "Continue Reading & Listening";
    public override Guid Id => Guid.Parse("ac10f5a2-47b1-4d5a-98a7-2f3a0b4b91e6");

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "continue-reading-listening",
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
        };
    }

    private bool RegisterSections()
    {
        Assembly? hssAssembly = AssemblyLoadContext.All
            .SelectMany(context => context.Assemblies)
            .FirstOrDefault(assembly => assembly.GetName().Name == "Jellyfin.Plugin.HomeScreenSections");

        if (hssAssembly is null)
        {
            return false;
        }

        Type? interfaceType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.PluginInterface");
        MethodInfo? registerMethod = interfaceType?.GetMethod("RegisterSection", BindingFlags.Public | BindingFlags.Static);
        if (registerMethod is null)
        {
            return false;
        }

        // If both sections are disabled, registration is not required.
        if (!Configuration.EnableContinueReading && !Configuration.EnableContinueListening)
        {
            return true;
        }

        if (Configuration.EnableContinueReading)
        {
            Register(registerMethod, ContinueReadingSectionId, "Continue Reading");
        }

        if (Configuration.EnableContinueListening)
        {
            Register(registerMethod, ContinueListeningSectionId, "Continue Listening");
        }

        // RegisterSection updates HomeScreenManager immediately, but Home Screen Sections
        // also keeps per-user snapshots of the ordered sections. If one of those snapshots
        // was created before this plugin registered, it will otherwise remain stale.
        // Expire those snapshots so the next home-screen request rebuilds them.
        return ExpireHomeScreenCache(hssAssembly);
    }

    private static bool ExpireHomeScreenCache(Assembly hssAssembly)
    {
        Type? pluginType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin");
        object? pluginInstance = pluginType?
            .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
            .GetValue(null);

        IServiceProvider? serviceProvider = pluginType?
            .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.NonPublic)?
            .GetValue(pluginInstance) as IServiceProvider;

        Type? cacheType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.Data.UserSectionsDataCache");
        object? cache = cacheType is null ? null : serviceProvider?.GetService(cacheType);
        MethodInfo? expireAllMethod = cacheType?.GetMethod("ExpireAll", BindingFlags.Public | BindingFlags.Instance);

        if (cache is null || expireAllMethod is null)
        {
            return false;
        }

        expireAllMethod.Invoke(cache, null);
        return true;
    }

    private static void Register(MethodInfo registerMethod, Guid id, string displayText)
    {
        JObject payload = new()
        {
            ["id"] = id.ToString(),
            ["displayText"] = displayText,
            ["limit"] = 1,
            ["route"] = "",
            ["additionalData"] = "",
            ["resultsAssembly"] = typeof(SectionResults).Assembly.FullName,
            ["resultsClass"] = typeof(SectionResults).FullName,
            ["resultsMethod"] = id == ContinueReadingSectionId
                ? nameof(SectionResults.GetContinueReading)
                : nameof(SectionResults.GetContinueListening)
        };

        registerMethod.Invoke(null, new object?[] { payload });
    }
}
