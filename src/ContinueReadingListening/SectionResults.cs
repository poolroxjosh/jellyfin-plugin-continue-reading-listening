using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;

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

    public SectionResults(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IUserDataManager userDataManager,
        IDtoService dtoService)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _userDataManager = userDataManager;
        _dtoService = dtoService;
    }

    public QueryResult<BaseItemDto> GetContinueReading(SectionRequest request)
        => GetResumableItems(request, BaseItemKind.Book);

    public QueryResult<BaseItemDto> GetContinueListening(SectionRequest request)
        => GetResumableItems(request, BaseItemKind.AudioBook);

    private QueryResult<BaseItemDto> GetResumableItems(SectionRequest request, BaseItemKind itemKind)
    {
        PluginConfiguration config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        if (request.UserId == Guid.Empty || config.MaximumItems < 1)
        {
            return new QueryResult<BaseItemDto> { Items = [], TotalRecordCount = 0 };
        }

        var user = _userManager.GetUserById(request.UserId);
        if (user is null)
        {
            return new QueryResult<BaseItemDto> { Items = [], TotalRecordCount = 0 };
        }

        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            IncludeItemTypes = [itemKind],
            IsResumable = true,
            Limit = 500
        };

        var items = _libraryManager.GetItemList(query)
            .Select(item => new
            {
                Item = item,
                UserData = _userDataManager.GetUserData(request.UserId, item)
            })
            .Where(entry => entry.UserData is not null
                && entry.UserData.PlaybackPositionTicks > 0
                && (!config.HideCompleted || !entry.UserData.Played))
            .OrderByDescending(entry => entry.UserData.LastPlayedDate)
            .Take(Math.Clamp(config.MaximumItems, 1, 50))
            .Select(entry => _dtoService.GetBaseItemDto(entry.Item, new DtoOptions(), user))
            .ToArray();

        return new QueryResult<BaseItemDto>
        {
            Items = items,
            TotalRecordCount = items.Length
        };
    }
}
