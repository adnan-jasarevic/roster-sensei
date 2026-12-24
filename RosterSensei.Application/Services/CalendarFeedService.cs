using System.Text.RegularExpressions;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Application.Validators;
using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.Services;

// Linked calendars (a Pracc.com match calendar, a Google Calendar's secret address, any .ics link) and the
// one-time import from a link. There's no background job: the app asks for a sync when the calendar is
// opened, and a link is fetched again only when its last sync is older than SyncEvery. The free hosting
// sleeps when nobody uses it, so a timer wouldn't run anyway.
public partial class CalendarFeedService : ICalendarFeedService
{
    public static readonly TimeSpan SyncEvery = TimeSpan.FromMinutes(15);
    // "Sync now" can't be pressed faster than this per link.
    private static readonly TimeSpan ManualSyncGap = TimeSpan.FromMinutes(1);
    // One fetch and read, however slow the other side is.
    private static readonly TimeSpan SyncTimeout = TimeSpan.FromSeconds(20);
    // How long a read waits for its turn when other calendars are being read (see CalendarReadGate).
    private static readonly TimeSpan ReadQueueWait = TimeSpan.FromSeconds(20);

    private const string ForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can manage linked calendars.";
    private const string ImportForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can import a calendar.";
    private const string MissingTypeMessage = "That event type doesn't exist in this team. Pick another one.";
    private const string LostLinkMessage = "The saved link can't be read anymore. Paste the link again.";

    private readonly ICalendarFeedRepository _feeds;
    private readonly ITeamEventRepository _events;
    private readonly ITeamRepository _teams;
    private readonly ICalendarFetcher _fetcher;
    private readonly ICalendarReader _reader;
    private readonly ICalendarLinkProtector _protector;
    private readonly ICalendarImportService _importService;
    private readonly CalendarReadGate _readGate;
    private readonly TimeProvider _time;

    public CalendarFeedService(
        ICalendarFeedRepository feeds,
        ITeamEventRepository events,
        ITeamRepository teams,
        ICalendarFetcher fetcher,
        ICalendarReader reader,
        ICalendarLinkProtector protector,
        ICalendarImportService importService,
        CalendarReadGate readGate,
        TimeProvider time)
    {
        _feeds = feeds;
        _events = events;
        _teams = teams;
        _fetcher = fetcher;
        _reader = reader;
        _protector = protector;
        _importService = importService;
        _readGate = readGate;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<Result<List<CalendarFeedDto>>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default)
    {
        if (await _teams.GetTeamMemberAsync(teamId, userId, cancellationToken) == null)
            return Result<List<CalendarFeedDto>>.Forbidden("You don't have access to the calendar of this team.");

        var feeds = await _feeds.GetByTeamAsync(teamId, cancellationToken);
        var upcoming = await _feeds.GetWithUpcomingEventsAsync(teamId, Now, cancellationToken);
        return Result<List<CalendarFeedDto>>.SuccessResult(feeds.Select(f => ToDto(f, upcoming.Contains(f.Id))).ToList());
    }

    public async Task<Result<CalendarFeedDto>> CreateAsync(string userId, int teamId, SaveCalendarFeedDto dto)
    {
        if (!await CanManageAsync(teamId, userId))
            return Result<CalendarFeedDto>.Forbidden(ForbiddenMessage);
        if (!CalendarLinks.TryNormalize(dto.Url, out var url))
            return Result<CalendarFeedDto>.Failure(CalendarLinks.InvalidMessage);
        if (await _feeds.CountAsync(teamId) >= TeamLimits.MaxCalendarFeeds)
            return Result<CalendarFeedDto>.Failure($"A team can link at most {TeamLimits.MaxCalendarFeeds} calendars.");
        if (!await _events.EventTypeExistsAsync(teamId, dto.EventTypeId))
            return Result<CalendarFeedDto>.Failure(MissingTypeMessage);

        // Read it once before saving, so a wrong link is caught right away instead of on the next visit.
        var read = await FetchAndReadAsync(url, dto.TimeZone);
        if (read.Error != null)
            return Result<CalendarFeedDto>.Failure(read.Error);

        var feed = new TeamCalendarFeed
        {
            TeamId = teamId,
            Name = dto.Name.Trim(),
            ProtectedUrl = _protector.Protect(url.AbsoluteUri),
            UrlHint = url.Host,
            EventTypeId = dto.EventTypeId,
            CreateMatches = dto.CreateMatches,
            TimeZone = dto.TimeZone,
            CreatedByUserId = userId,
            CreatedAt = Now,
            LastAttemptAt = Now
        };

        var write = await _teams.WriteAsManagerAsync(teamId, userId, async () =>
            await _feeds.CountAsync(teamId) < TeamLimits.MaxCalendarFeeds && await _feeds.AddAsync(feed));
        if (!write.Done)
            return ManagerWriteResults.Failure<CalendarFeedDto>(write.Outcome, ForbiddenMessage);
        if (!write.Value)
            return Result<CalendarFeedDto>.Conflict("The calendar couldn't be linked: the team just reached its limit or the event type was removed. Try again.");

        await ApplyAsync(feed, read.Events!);
        var saved = await _feeds.GetByIdAsync(teamId, feed.Id);
        return Result<CalendarFeedDto>.SuccessResult(await ToDtoAsync(saved ?? feed));
    }

    public async Task<Result<CalendarFeedDto>> UpdateAsync(string userId, int teamId, int feedId, SaveCalendarFeedDto dto)
    {
        if (!await CanManageAsync(teamId, userId))
            return Result<CalendarFeedDto>.Forbidden(ForbiddenMessage);

        var feed = await _feeds.GetByIdAsync(teamId, feedId);
        if (feed == null)
            return Result<CalendarFeedDto>.NotFound("That linked calendar was not found.");
        if (!await _events.EventTypeExistsAsync(teamId, dto.EventTypeId))
            return Result<CalendarFeedDto>.Failure(MissingTypeMessage);

        string? protectedUrl = null;
        string? hint = null;
        if (!string.IsNullOrWhiteSpace(dto.Url))
        {
            if (!CalendarLinks.TryNormalize(dto.Url, out var url))
                return Result<CalendarFeedDto>.Failure(CalendarLinks.InvalidMessage);
            var read = await FetchAndReadAsync(url, feed.TimeZone);
            if (read.Error != null)
                return Result<CalendarFeedDto>.Failure(read.Error);
            protectedUrl = _protector.Protect(url.AbsoluteUri);
            hint = url.Host;
        }

        var name = dto.Name.Trim();
        var write = await _teams.WriteAsManagerAsync(teamId, userId,
            () => _feeds.UpdateAsync(teamId, feedId, name, dto.EventTypeId, dto.CreateMatches, protectedUrl, hint));
        if (!write.Done)
            return ManagerWriteResults.Failure<CalendarFeedDto>(write.Outcome, ForbiddenMessage);
        if (!write.Value)
            return Result<CalendarFeedDto>.Conflict("The linked calendar or its event type was just removed. Open it again.");

        var saved = await _feeds.GetByIdAsync(teamId, feedId);
        return saved == null
            ? Result<CalendarFeedDto>.NotFound("That linked calendar was not found.")
            : Result<CalendarFeedDto>.SuccessResult(await ToDtoAsync(saved));
    }

    public async Task<Result<string>> DeleteAsync(string userId, int teamId, int feedId, bool keepEvents)
    {
        if (!await CanManageAsync(teamId, userId))
            return Result<string>.Forbidden(ForbiddenMessage);

        var write = await _teams.WriteAsManagerAsync(teamId, userId, () => _feeds.DeleteAsync(teamId, feedId, keepEvents));
        if (!write.Done)
            return ManagerWriteResults.Failure<string>(write.Outcome, ForbiddenMessage);
        if (!write.Value)
            return Result<string>.NotFound("That linked calendar was not found.");

        return Result<string>.SuccessResult(keepEvents
            ? "Calendar unlinked. Its events stay as normal events."
            : "Calendar unlinked and its events removed.");
    }

    public async Task<Result<CalendarSyncResultDto>> SyncDueAsync(string userId, int teamId)
    {
        if (await _teams.GetTeamMemberAsync(teamId, userId) == null)
            return Result<CalendarSyncResultDto>.Forbidden("You don't have access to the calendar of this team.");

        var now = Now;
        var changed = false;
        foreach (var feedId in await _feeds.GetDueAsync(teamId, now - SyncEvery))
        {
            // Another request may have started the same sync a moment ago; then this one skips it.
            if (!await _feeds.TryClaimAsync(feedId, now - SyncEvery, now))
                continue;
            var feed = await _feeds.GetByIdAsync(teamId, feedId);
            if (feed != null)
                changed |= await SyncAsync(feed);
        }
        return Result<CalendarSyncResultDto>.SuccessResult(new CalendarSyncResultDto { Changed = changed });
    }

    public async Task<Result<CalendarFeedDto>> SyncNowAsync(string userId, int teamId, int feedId)
    {
        if (!await CanManageAsync(teamId, userId))
            return Result<CalendarFeedDto>.Forbidden(ForbiddenMessage);

        var feed = await _feeds.GetByIdAsync(teamId, feedId);
        if (feed == null)
            return Result<CalendarFeedDto>.NotFound("That linked calendar was not found.");

        var now = Now;
        if (!await _feeds.TryClaimAsync(feedId, now - ManualSyncGap, now))
            return Result<CalendarFeedDto>.Failure("This calendar was synced less than a minute ago. Try again in a moment.");

        await SyncAsync(feed);
        var saved = await _feeds.GetByIdAsync(teamId, feedId);
        return saved == null
            ? Result<CalendarFeedDto>.NotFound("That linked calendar was not found.")
            : Result<CalendarFeedDto>.SuccessResult(await ToDtoAsync(saved));
    }

    public async Task<Result<CalendarImportResultDto>> ImportLinkAsync(string userId, int teamId, ImportCalendarLinkDto dto)
    {
        if (!await CanManageAsync(teamId, userId))
            return Result<CalendarImportResultDto>.Forbidden(ImportForbiddenMessage);
        if (!CalendarLinks.TryNormalize(dto.Url, out var url))
            return Result<CalendarImportResultDto>.Failure(CalendarLinks.InvalidMessage);

        var read = await FetchAndReadAsync(url, dto.TimeZone);
        if (read.Error != null)
            return Result<CalendarImportResultDto>.Failure(read.Error);
        if (read.Events!.Count == 0)
            return Result<CalendarImportResultDto>.Failure("There are no events in that calendar.");

        // Same path and the same keys as a file read in the browser, in the same batches.
        var total = new CalendarImportResultDto();
        foreach (var batch in read.Events.Chunk(ImportCalendarEventsDtoValidator.MaxEventsPerBatch))
        {
            var result = await _importService.ImportAsync(userId, teamId, new ImportCalendarEventsDto
            {
                Events = batch.Select(e => new ImportedCalendarEventDto
                {
                    SourceId = e.SourceId, Title = e.Title, Description = e.Description, StartTime = e.StartTime, EndTime = e.EndTime
                }).ToList()
            });
            if (!result.Success)
            {
                // Part of it may already be saved; importing again only adds the rest.
                return total.Added + total.AlreadyThere == 0
                    ? result
                    : Result<CalendarImportResultDto>.Failure($"Added {total.Added:N0} events, then stopped: {result.ErrorMessage}");
            }
            total.Added += result.Data!.Added;
            total.AlreadyThere += result.Data.AlreadyThere;
            total.EventTypeId = result.Data.EventTypeId;
            total.EventTypeName = result.Data.EventTypeName;
        }
        return Result<CalendarImportResultDto>.SuccessResult(total);
    }

    // Fetches and reads the link and saves the outcome on it. True when the calendar changed.
    private async Task<bool> SyncAsync(TeamCalendarFeed feed)
    {
        var url = _protector.Unprotect(feed.ProtectedUrl);
        if (url == null || !CalendarLinks.TryNormalize(url, out var uri))
        {
            await _feeds.RecordResultAsync(feed.Id, null, LostLinkMessage);
            return false;
        }

        var read = await FetchAndReadAsync(uri, feed.TimeZone);
        if (read.Error != null)
        {
            await _feeds.RecordResultAsync(feed.Id, null, read.Error);
            return false;
        }
        return await ApplyAsync(feed, read.Events!);
    }

    private async Task<bool> ApplyAsync(TeamCalendarFeed feed, IReadOnlyList<CalendarFileEvent> events)
    {
        var items = events
            .Select(e => new FeedEvent(CalendarImportKeys.ForFeed(feed.Id, e.SourceId), e.Title, e.Description, e.StartTime, e.EndTime, OpponentFrom(e.Title)))
            .ToList();
        var outcome = await _feeds.ApplySyncAsync(feed.Id, items, Now, TeamLimits.MaxEvents, TeamLimits.MaxMatches);
        if (outcome == null)
        {
            // Lost a race with a change to the team's calendar; the next visit tries again.
            await _feeds.RecordResultAsync(feed.Id, null, "The last sync ran into another change at the same moment. It will try again.");
            return false;
        }

        var warning = outcome.HitEventLimit
            ? $"Some events weren't added: the team has reached its limit of {TeamLimits.MaxEvents:N0} calendar events."
            : outcome.HitMatchLimit
                ? $"Some matches weren't added: the team has reached its limit of {TeamLimits.MaxMatches:N0} matches."
                : null;
        await _feeds.RecordResultAsync(feed.Id, Now, warning);
        return outcome.Changed;
    }

    private async Task<(IReadOnlyList<CalendarFileEvent>? Events, string? Error)> FetchAndReadAsync(Uri url, string timeZone)
    {
        if (!await _readGate.EnterAsync(ReadQueueWait))
            return (null, "The server is busy reading other calendars. Try again in a minute.");
        try
        {
            using var timeout = new CancellationTokenSource(SyncTimeout);
            var text = await _fetcher.FetchAsync(url, timeout.Token);
            return (_reader.Read(text, timeZone, Now, timeout.Token), null);
        }
        catch (CalendarReadException ex)
        {
            return (null, ex.Message);
        }
        catch (OperationCanceledException)
        {
            return (null, "The calendar took too long to answer. Try again later.");
        }
        finally
        {
            _readGate.Leave();
        }
    }

    // "Scrim vs Tokyo Ronin" -> "Tokyo Ronin". Titles without a "vs" are used whole; the match can be edited later.
    public static string OpponentFrom(string title)
    {
        var match = VersusPattern().Match(title);
        var name = (match.Success ? match.Groups[1].Value : title).Trim(' ', '-', ':', '|');
        if (name.Length == 0)
            name = "Unknown opponent";
        return name.Length <= 100 ? name : name[..100].TrimEnd();
    }

    [GeneratedRegex(@"\bvs\.?\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex VersusPattern();

    private async Task<bool> CanManageAsync(int teamId, string userId)
    {
        var member = await _teams.GetTeamMemberAsync(teamId, userId);
        return member != null && member.CanManageTeam;
    }

    private async Task<CalendarFeedDto> ToDtoAsync(TeamCalendarFeed feed) =>
        ToDto(feed, (await _feeds.GetWithUpcomingEventsAsync(feed.TeamId, Now)).Contains(feed.Id));

    private static CalendarFeedDto ToDto(TeamCalendarFeed f, bool hasUpcomingEvents) => new()
    {
        Id = f.Id,
        Name = f.Name,
        UrlHint = f.UrlHint,
        EventTypeId = f.EventTypeId,
        CreateMatches = f.CreateMatches,
        LastSyncedAt = f.LastSyncedAt,
        LastError = f.LastError,
        HasUpcomingEvents = hasUpcomingEvents
    };
}
