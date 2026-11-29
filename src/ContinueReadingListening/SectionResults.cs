using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ContinueReadingListening;

public sealed class SectionRequest
{
    public Guid UserId { get; set; }
    public string? AdditionalData { get; set; }
}

public sealed class SectionResults
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<SectionResults> _logger;

    public SectionResults(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        IDtoService dtoService,
        ILogger<SectionResults> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _dtoService = dtoService;
        _logger = logger;
    }

    public QueryResult<BaseItemDto> GetContinueReading(SectionRequest request)
    {
        _logger.LogInformation("[ContinueReadingListening][Results] GetContinueReading invoked. UserId={UserId}; AdditionalData={AdditionalData}.",
            request.UserId, request.AdditionalData);
        return GetResumableItems(request, BaseItemKind.Book, "Continue Reading");
    }

    public QueryResult<BaseItemDto> GetContinueListening(SectionRequest request)
    {
        _logger.LogInformation("[ContinueReadingListening][Results] GetContinueListening invoked. UserId={UserId}; AdditionalData={AdditionalData}.",
            request.UserId, request.AdditionalData);
        return GetResumableItems(request, BaseItemKind.AudioBook, "Continue Listening");
    }

    private QueryResult<BaseItemDto> GetResumableItems(SectionRequest request, BaseItemKind itemKind, string sectionName)
    {
        try
        {
            PluginConfiguration config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
            _logger.LogInformation(
                "[ContinueReadingListening][Results] Building {SectionName}. ItemKind={ItemKind}; UserId={UserId}; MaximumItems={MaximumItems}; HideCompleted={HideCompleted}.",
                sectionName, itemKind, request.UserId, config.MaximumItems, config.HideCompleted);

            if (request.UserId == Guid.Empty || config.MaximumItems < 1)
            {
                _logger.LogWarning("[ContinueReadingListening][Results] Returning no items for {SectionName}: empty user ID or MaximumItems below 1.", sectionName);
                return new QueryResult<BaseItemDto> { Items = [], TotalRecordCount = 0 };
            }

            var user = _userManager.GetUserById(request.UserId);
            if (user is null)
            {
                _logger.LogWarning("[ContinueReadingListening][Results] User {UserId} was not found.", request.UserId);
                return new QueryResult<BaseItemDto> { Items = [], TotalRecordCount = 0 };
            }

            var query = new InternalItemsQuery(user)
            {
                Recursive = true,
                IncludeItemTypes = [itemKind],
                IsResumable = true,
                Limit = 500
            };

            var candidates = _libraryManager.GetItemList(query);
            _logger.LogInformation("[ContinueReadingListening][Results] Library query for {SectionName} returned {CandidateCount} candidate items.", sectionName, candidates.Count);

            var items = candidates
                .Select(item => new
                {
                    Item = item,
                    UserData = _userDataManager.GetUserData(user, item)
                })
                .Where(entry => entry.UserData is not null
                    && entry.UserData.PlaybackPositionTicks > 0
                    && (!config.HideCompleted || !entry.UserData.Played))
                .OrderByDescending(entry => entry.UserData!.LastPlayedDate)
                .Take(Math.Clamp(config.MaximumItems, 1, 50))
                .Select(entry => _dtoService.GetBaseItemDto(entry.Item, new DtoOptions(), user))
                .ToArray();

            _logger.LogInformation("[ContinueReadingListening][Results] Returning {ResultCount} items for {SectionName}.", items.Length, sectionName);
            return new QueryResult<BaseItemDto>
            {
                Items = items,
                TotalRecordCount = items.Length
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ContinueReadingListening][Results] Failed to build {SectionName} for user {UserId}.", sectionName, request.UserId);
            throw;
        }
    }
}
