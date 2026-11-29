using System.Reflection;
using System.Runtime.Loader;
using MediaBrowser.Model.Plugins;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.ContinueReadingListening;

internal static class HomeScreenIntegration
{
    private static readonly object ConfigurationLock = new();

    internal static Assembly GetAssembly() =>
        AssemblyLoadContext.All.SelectMany(context => context.Assemblies)
            .FirstOrDefault(assembly => assembly.GetName().Name == "Jellyfin.Plugin.HomeScreenSections")
        ?? throw new InvalidOperationException("Home Screen Sections is not loaded.");

    private static object GetPlugin(Assembly assembly) =>
        assembly.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")?
            .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
        ?? throw new InvalidOperationException("Home Screen Sections is not ready.");

    private static Action GetCacheInvalidator(Assembly assembly)
    {
        object plugin = GetPlugin(assembly);
        var provider = plugin.GetType()
            .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?
            .GetValue(plugin) as IServiceProvider;
        Type? cacheType = assembly.GetType("Jellyfin.Plugin.HomeScreenSections.Data.UserSectionsDataCache");
        object? cache = cacheType is null ? null : provider?.GetService(cacheType);
        object? pages = cacheType?.GetProperty("Cache")?.GetValue(cache);
        MethodInfo? clear = pages?.GetType().GetMethod("Clear", Type.EmptyTypes);
        if (pages is null || clear is null)
        {
            throw new InvalidOperationException("This Home Screen Sections version does not expose its page cache.");
        }

        // Keep page-hash ownership metadata so existing browser pages can rebuild their snapshots.
        return () => clear.Invoke(pages, null);
    }

    internal static void ClearCache(Assembly assembly) => GetCacheInvalidator(assembly)();

    internal static void EnableForEveryone(bool listening)
    {
        lock (ConfigurationLock)
        {
            Assembly assembly = GetAssembly();
            object plugin = GetPlugin(assembly);
            Action invalidate = GetCacheInvalidator(assembly);
            object configuration = plugin.GetType().GetProperty("Configuration")?.GetValue(plugin)
                ?? throw new InvalidOperationException("Home Screen Sections configuration is unavailable.");
            // Copy before editing so validation failures do not mutate the live configuration.
            JObject updated = JObject.FromObject(configuration);
            if (updated.Value<bool?>("Enabled") != true)
            {
                throw new InvalidOperationException("Enable Home Screen Sections in its Global Settings first.");
            }

            string id = (listening ? Plugin.ContinueListeningSectionId : Plugin.ContinueReadingSectionId).ToString();
            var sections = updated["SectionSettings"] as JArray ?? new JArray();
            updated["SectionSettings"] = sections;
            JObject? section = sections.OfType<JObject>()
                .FirstOrDefault(entry => entry.Value<string>("SectionId") == id);
            if (section is null)
            {
                int lastOrder = sections.OfType<JObject>()
                    .Select(entry => entry.Value<int?>("OrderIndex") ?? 0)
                    .Where(order => order > 0 && order < 999)
                    .DefaultIfEmpty(0).Max();
                section = new JObject
                {
                    ["SectionId"] = id,
                    ["LowerLimit"] = 1,
                    ["UpperLimit"] = 1,
                    ["OrderIndex"] = lastOrder + 1,
                    ["ViewMode"] = listening ? "Landscape" : "Portrait",
                    ["HideWatchedItems"] = false,
                    ["PluginConfigurations"] = new JArray()
                };
                sections.Add(section);
            }

            section["Enabled"] = true;
            section["AllowUserOverride"] = false;
            object replacement = updated.ToObject(configuration.GetType())
                ?? throw new InvalidOperationException("Could not prepare the Home Screen Sections configuration.");
            MethodInfo save = plugin.GetType().GetMethod("UpdateConfiguration", [typeof(BasePluginConfiguration)])
                ?? throw new InvalidOperationException("Cannot save this Home Screen Sections configuration.");
            save.Invoke(plugin, [replacement]);
            invalidate();
        }
    }
}
