using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ContinueReadingListening;

[ApiController]
[Route("ContinueReadingListening")]
[Authorize(Roles = "Administrator")]
public sealed class HomeSectionsController : ControllerBase
{
    private readonly ILogger<HomeSectionsController> _logger;

    public HomeSectionsController(ILogger<HomeSectionsController> logger) => _logger = logger;

    [HttpPost("EnableForEveryone/{section}")]
    public IActionResult EnableForEveryone(string section)
    {
        if (section != "reading" && section != "listening")
        {
            return BadRequest(new { Message = "Choose reading or listening." });
        }

        bool listening = section == "listening";
        Plugin? plugin = Plugin.Instance;
        PluginConfiguration? configuration = plugin?.Configuration;
        if (plugin is null || configuration is null || (listening ? !configuration.EnableContinueListening : !configuration.EnableContinueReading))
        {
            return BadRequest(new { Message = "Enable this section and save the plugin settings first." });
        }

        try
        {
            if (!plugin.TryRegisterSections())
            {
                return BadRequest(new { Message = "Home Screen Sections is not ready. Try again after server startup finishes." });
            }
            HomeScreenIntegration.EnableForEveryone(listening);
            return Ok(new { Message = "Section enabled for existing and future accounts. Reload Home to see the change." });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { Message = exception.Message });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "[ContinueReadingListening] Could not enable {Section} for all users.", section);
            return StatusCode(500, new { Message = "Could not finish updating Home Screen Sections. Check the server log before retrying." });
        }
    }
}
