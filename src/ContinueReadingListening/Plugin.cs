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
        // Retry while Jellyfin finishes loading other plugins.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                RegisterSections();
                if (AssemblyLoadContext.All.SelectMany(context => context.Assemblies)
                    .Any(assembly => assembly.FullName?.Contains(".HomeScreenSections", StringComparison.OrdinalIgnoreCase) == true))
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                Logger.LogWarning(exception, "Attempt {Attempt} to register Home Screen Sections failed.", attempt + 1);
            }

            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }

        Logger.LogWarning("Home Screen Sections was not detected after startup; restart Jellyfin after installing it and this plugin.");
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

    public void RegisterSections()
    {
        Assembly? hssAssembly = AssemblyLoadContext.All
            .SelectMany(context => context.Assemblies)
            .FirstOrDefault(assembly => assembly.FullName?.Contains(".HomeScreenSections", StringComparison.OrdinalIgnoreCase) == true);

        if (hssAssembly is null)
        {
            Logger.LogInformation("Home Screen Sections is not loaded; custom reading/listening sections were not registered.");
            return;
        }

        Type? interfaceType = hssAssembly.GetType("Jellyfin.Plugin.HomeScreenSections.PluginInterface");
        MethodInfo? registerMethod = interfaceType?.GetMethod("RegisterSection", BindingFlags.Public | BindingFlags.Static);
        if (registerMethod is null)
        {
            Logger.LogWarning("Home Screen Sections was found, but its RegisterSection interface was not found.");
            return;
        }

        if (Configuration.EnableContinueReading)
        {
            Register(registerMethod, ContinueReadingSectionId, "Continue Reading");
        }

        if (Configuration.EnableContinueListening)
        {
            Register(registerMethod, ContinueListeningSectionId, "Continue Listening");
        }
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
