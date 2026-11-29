using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.ContinueReadingListening;

public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid ContinueReadingSectionId = Guid.Parse("efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1001");
    public static readonly Guid ContinueListeningSectionId = Guid.Parse("efc8b2c0-21bb-4f72-a6f2-2e0b9a0f1002");

    private readonly ILogger<Plugin> _logger;

    public static Plugin? Instance { get; private set; }

    public Plugin(
        IApplicationPaths applicationPaths,
        IXmlSerializer xmlSerializer,
        ILogger<Plugin> logger)
        : base(applicationPaths, xmlSerializer)
    {
        _logger = logger;
        Instance = this;

        _logger.LogInformation(
            "[ContinueReadingListening][Startup] Plugin constructed. PluginId={PluginId}; Version={Version}; EnableContinueReading={EnableReading}; EnableContinueListening={EnableListening}; MaximumItems={MaximumItems}; HideCompleted={HideCompleted}",
            Id, GetType().Assembly.GetName().Version, Configuration.EnableContinueReading,
            Configuration.EnableContinueListening, Configuration.MaximumItems, Configuration.HideCompleted);

        _ = RegisterSectionsWhenReadyAsync();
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

    private async Task RegisterSectionsWhenReadyAsync()
    {
        _logger.LogInformation("[ContinueReadingListening][Registration] Starting Home Screen Sections discovery; maximum attempts=40; retry delay=3 seconds.");

        for (var attempt = 1; attempt <= 40; attempt++)
        {
            try
            {
                _logger.LogInformation("[ContinueReadingListening][Registration] Attempt {Attempt}/40.", attempt);
                if (TryRegisterSections())
                {
                    _logger.LogInformation("[ContinueReadingListening][Registration] Registration completed successfully on attempt {Attempt}.", attempt);
                    return;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[ContinueReadingListening][Registration] Attempt {Attempt}/40 failed with an exception.", attempt);
            }

            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }

        _logger.LogError("[ContinueReadingListening][Registration] Gave up after 40 attempts. Home Screen Sections was not successfully registered.");
    }

    private bool TryRegisterSections()
    {
        var assemblies = AssemblyLoadContext.All.SelectMany(context => context.Assemblies).ToArray();
        _logger.LogInformation("[ContinueReadingListening][Discovery] Loaded assembly count={AssemblyCount}. Looking for Jellyfin.Plugin.HomeScreenSections.", assemblies.Length);

        Assembly? hssAssembly = assemblies.FirstOrDefault(assembly =>
            assembly.GetName().Name == "Jellyfin.Plugin.HomeScreenSections");

        if (hssAssembly is null)
        {
            _logger.LogWarning("[ContinueReadingListening][Discovery] Home Screen Sections assembly is not loaded yet.");
            return false;
        }

        _logger.LogInformation("[ContinueReadingListening][Discovery] Found Home Screen Sections assembly: {AssemblyFullName}.", hssAssembly.FullName);

        Type? interfaceType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.PluginInterface");
        _logger.LogInformation("[ContinueReadingListening][Discovery] PluginInterface type found={Found}.", interfaceType is not null);

        MethodInfo? registerMethod = interfaceType?.GetMethod(
            "RegisterSection", BindingFlags.Public | BindingFlags.Static);
        _logger.LogInformation("[ContinueReadingListening][Discovery] RegisterSection method found={Found}; signature={Signature}.",
            registerMethod is not null, registerMethod?.ToString() ?? "(missing)");

        if (registerMethod is null)
        {
            _logger.LogWarning("[ContinueReadingListening][Discovery] Cannot register because PluginInterface.RegisterSection was not found.");
            return false;
        }

        if (!Configuration.EnableContinueReading && !Configuration.EnableContinueListening)
        {
            _logger.LogWarning("[ContinueReadingListening][Registration] Both custom sections are disabled in this plugin's configuration; skipping registration.");
            return true;
        }

        if (Configuration.EnableContinueReading)
        {
            RegisterAndVerify(registerMethod, hssAssembly, ContinueReadingSectionId, "Continue Reading", nameof(SectionResults.GetContinueReading));
        }
        else
        {
            _logger.LogInformation("[ContinueReadingListening][Registration] Continue Reading is disabled in plugin configuration; not registering it.");
        }

        if (Configuration.EnableContinueListening)
        {
            RegisterAndVerify(registerMethod, hssAssembly, ContinueListeningSectionId, "Continue Listening", nameof(SectionResults.GetContinueListening));
        }
        else
        {
            _logger.LogInformation("[ContinueReadingListening][Registration] Continue Listening is disabled in plugin configuration; not registering it.");
        }

        LogHomeScreenState(hssAssembly);
        ExpireHomeScreenCache(hssAssembly);
        LogHomeScreenState(hssAssembly);

        return true;
    }

    private void RegisterAndVerify(
        MethodInfo registerMethod,
        Assembly hssAssembly,
        Guid id,
        string displayText,
        string resultsMethod)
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
            ["resultsMethod"] = resultsMethod
        };

        _logger.LogInformation(
            "[ContinueReadingListening][Registration] Calling RegisterSection. Id={SectionId}; DisplayText={DisplayText}; ResultsAssembly={ResultsAssembly}; ResultsClass={ResultsClass}; ResultsMethod={ResultsMethod}; Payload={Payload}",
            id, displayText, typeof(SectionResults).Assembly.FullName, typeof(SectionResults).FullName, resultsMethod, payload.ToString(Newtonsoft.Json.Formatting.None));

        registerMethod.Invoke(null, new object?[] { payload });
        _logger.LogInformation("[ContinueReadingListening][Registration] RegisterSection returned without throwing for {SectionId}.", id);

        Type? managerInterface = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.Library.IHomeScreenManager");
        object? manager = GetHomeScreenService(hssAssembly, managerInterface);
        if (manager is null)
        {
            _logger.LogError("[ContinueReadingListening][Verification] Could not resolve IHomeScreenManager after registering {SectionId}.", id);
            return;
        }

        MethodInfo? getSectionTypes = managerInterface?.GetMethod("GetSectionTypes");
        if (getSectionTypes?.Invoke(manager, null) is IEnumerable sections)
        {
            var registeredIds = new List<string>();
            foreach (object? section in sections)
            {
                string? sectionId = section?.GetType().GetProperty("Section")?.GetValue(section)?.ToString();
                if (sectionId is not null) registeredIds.Add(sectionId);
            }

            bool found = registeredIds.Contains(id.ToString(), StringComparer.OrdinalIgnoreCase);
            _logger.LogInformation(
                "[ContinueReadingListening][Verification] Section {SectionId} present in HomeScreenManager.GetSectionTypes={Found}. RegisteredSectionIds=[{RegisteredSectionIds}]",
                id, found, string.Join(", ", registeredIds));
        }
        else
        {
            _logger.LogError("[ContinueReadingListening][Verification] GetSectionTypes was unavailable or returned an unexpected value.");
        }
    }

    private object? GetHomeScreenService(Assembly hssAssembly, Type? serviceType)
    {
        if (serviceType is null)
        {
            _logger.LogError("[ContinueReadingListening][Diagnostics] IHomeScreenManager interface type could not be found.");
            return null;
        }

        Type? pluginType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin");
        object? pluginInstance = pluginType?
            .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
            .GetValue(null);
        IServiceProvider? serviceProvider = pluginType?
            .GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.NonPublic)?
            .GetValue(pluginInstance) as IServiceProvider;

        if (pluginInstance is null || serviceProvider is null)
        {
            _logger.LogWarning("[ContinueReadingListening][Diagnostics] Home Screen Sections plugin instance or ServiceProvider is not available. PluginInstanceFound={InstanceFound}; ServiceProviderFound={ProviderFound}.",
                pluginInstance is not null, serviceProvider is not null);
            return null;
        }

        object? service = serviceProvider.GetService(serviceType);
        _logger.LogInformation("[ContinueReadingListening][Diagnostics] Resolved {ServiceType}={Resolved}.",
            serviceType.FullName, service is not null);
        return service;
    }

    private void LogHomeScreenState(Assembly hssAssembly)
    {
        try
        {
            Type? pluginType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin");
            object? hssPlugin = pluginType?
                .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?
                .GetValue(null);
            object? hssConfiguration = pluginType?
                .GetProperty("Configuration", BindingFlags.Public | BindingFlags.Instance)?
                .GetValue(hssPlugin);

            PropertyInfo? sectionSettingsProperty = hssConfiguration?.GetType().GetProperty("SectionSettings");
            if (sectionSettingsProperty?.GetValue(hssConfiguration) is IEnumerable configuredSections)
            {
                var entries = new List<string>();
                foreach (object? entry in configuredSections)
                {
                    if (entry is null) continue;
                    Type type = entry.GetType();
                    string sectionId = type.GetProperty("SectionId")?.GetValue(entry)?.ToString() ?? "(no SectionId)";
                    string enabled = type.GetProperty("Enabled")?.GetValue(entry)?.ToString() ?? "(unknown)";
                    string overrideAllowed = type.GetProperty("AllowUserOverride")?.GetValue(entry)?.ToString() ?? "(unknown)";
                    string order = type.GetProperty("OrderIndex")?.GetValue(entry)?.ToString() ?? "(unknown)";
                    if (sectionId.Equals(ContinueReadingSectionId.ToString(), StringComparison.OrdinalIgnoreCase)
                        || sectionId.Equals(ContinueListeningSectionId.ToString(), StringComparison.OrdinalIgnoreCase)
                        || sectionId.Contains("efc8b2c0", StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogInformation("[ContinueReadingListening][AdminConfiguration] SectionId={SectionId}; Enabled={Enabled}; AllowUserOverride={AllowUserOverride}; OrderIndex={OrderIndex}.",
                            sectionId, enabled, overrideAllowed, order);
                    }

                    entries.Add($"{sectionId}(enabled={enabled},override={overrideAllowed},order={order})");
                }

                _logger.LogInformation("[ContinueReadingListening][AdminConfiguration] Total configured section entries={Count}; Entries=[{Entries}]",
                    entries.Count, string.Join("; ", entries));
            }
            else
            {
                _logger.LogWarning("[ContinueReadingListening][AdminConfiguration] Could not read Home Screen Sections Configuration.SectionSettings.");
            }

            LogUserSectionSettings(hssAssembly);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ContinueReadingListening][Diagnostics] Failed while inspecting Home Screen Sections configuration/user settings.");
        }
    }

    private void LogUserSectionSettings(Assembly hssAssembly)
    {
        Type? managerInterface = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.Library.IHomeScreenManager");
        object? manager = GetHomeScreenService(hssAssembly, managerInterface);
        MethodInfo? getUserSettings = managerInterface?.GetMethod("GetUserSettings");
        if (manager is null || getUserSettings is null)
        {
            _logger.LogWarning("[ContinueReadingListening][UserSettings] Could not resolve IHomeScreenManager.GetUserSettings.");
            return;
        }

        Type? userManagerType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("MediaBrowser.Controller.Library.IUserManager"))
            .FirstOrDefault(type => type is not null);
        if (userManagerType is null)
        {
            _logger.LogWarning("[ContinueReadingListening][UserSettings] IUserManager type was not found.");
            return;
        }

        Type? pluginType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin");
        object? hssPlugin = pluginType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        IServiceProvider? serviceProvider = pluginType?.GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(hssPlugin) as IServiceProvider;
        object? userManager = serviceProvider?.GetService(userManagerType);
        MethodInfo? getUsers = userManagerType.GetMethod("GetUsers", Type.EmptyTypes);

        if (userManager is null || getUsers?.Invoke(userManager, null) is not IEnumerable users)
        {
            _logger.LogWarning("[ContinueReadingListening][UserSettings] Could not resolve IUserManager or invoke GetUsers().");
            return;
        }

        foreach (object? user in users)
        {
            if (user is null) continue;
            object? rawId = user.GetType().GetProperty("Id")?.GetValue(user);
            object? userName = user.GetType().GetProperty("Username")?.GetValue(user)
                ?? user.GetType().GetProperty("Name")?.GetValue(user);
            if (rawId is not Guid userId) continue;

            object? settings = getUserSettings.Invoke(manager, new object?[] { userId });
            object? enabledSections = settings?.GetType().GetProperty("EnabledSections")?.GetValue(settings);
            object? lockedSections = settings?.GetType().GetProperty("LockedSections")?.GetValue(settings);
            _logger.LogInformation(
                "[ContinueReadingListening][UserSettings] User={UserName}; UserId={UserId}; EnabledSections=[{EnabledSections}]; LockedSections=[{LockedSections}]; ReadingEnabled={ReadingEnabled}; ListeningEnabled={ListeningEnabled}.",
                userName, userId, FormatEnumerable(enabledSections), FormatEnumerable(lockedSections),
                ContainsId(enabledSections, ContinueReadingSectionId), ContainsId(enabledSections, ContinueListeningSectionId));
        }
    }

    private static bool ContainsId(object? values, Guid id) =>
        values is IEnumerable enumerable && enumerable.Cast<object?>().Any(value =>
            string.Equals(value?.ToString(), id.ToString(), StringComparison.OrdinalIgnoreCase));

    private static string FormatEnumerable(object? values) =>
        values is IEnumerable enumerable
            ? string.Join(", ", enumerable.Cast<object?>().Select(value => value?.ToString() ?? "(null)"))
            : "(unavailable)";

    private void ExpireHomeScreenCache(Assembly hssAssembly)
    {
        try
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
            PropertyInfo? pageCacheProperty = cacheType?.GetProperty("Cache", BindingFlags.Public | BindingFlags.Instance);
            object? pageCache = pageCacheProperty?.GetValue(cache);
            MethodInfo? clearMethod = pageCache?.GetType().GetMethod("Clear", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes);
            PropertyInfo? countProperty = pageCache?.GetType().GetProperty("Count");
            int? entriesBefore = countProperty?.GetValue(pageCache) as int?;

            _logger.LogInformation(
                "[ContinueReadingListening][Cache] Cache type found={TypeFound}; cache service resolved={CacheFound}; page cache found={PageCacheFound}; Clear method found={ClearFound}; cached page count={CachedPageCount}.",
                cacheType is not null, cache is not null, pageCache is not null, clearMethod is not null, entriesBefore);

            if (pageCache is null || clearMethod is null)
            {
                _logger.LogWarning("[ContinueReadingListening][Cache] Unable to clear Home Screen Sections page cache; required Cache dictionary or Clear() method was not found.");
                return;
            }

            // HSS 3.0.4.0 stores per-user/per-page snapshots in UserSectionsDataCache.Cache.
            // UserSectionsDataCache does not expose an ExpireAll() method in this version.
            // Clear only the page snapshots: keep page-hash ownership/expiry metadata so existing
            // client page hashes remain valid and HSS can rebuild their snapshots on the next request.
            clearMethod.Invoke(pageCache, null);

            int? entriesAfter = countProperty?.GetValue(pageCache) as int?;
            _logger.LogInformation(
                "[ContinueReadingListening][Cache] Cleared Home Screen Sections page snapshots. Cached page count before={Before}; after={After}.",
                entriesBefore, entriesAfter);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ContinueReadingListening][Cache] Cache invalidation failed.");
        }
    }
}
