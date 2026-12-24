using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Entities;
using RosterSensei.Domain.Enums;

namespace RosterSensei.Application.Services;

public class StratbookService : IStratbookService
{
    private const string NotMemberMessage = "You don't have access to the stratbook of this team.";
    private const string ForbiddenMessage = "Only the team Owner, Captain, Officers or Coaches can change the stratbook.";
    private const string StratNotFoundMessage = "Strat was not found. Someone may have deleted it.";

    private readonly IStratRepository _strats;
    private readonly ITeamRepository _teams;

    public StratbookService(IStratRepository strats, ITeamRepository teams)
    {
        _strats = strats;
        _teams = teams;
    }

    public async Task<Result<StratbookDto>> GetAsync(string userId, int teamId, CancellationToken cancellationToken = default)
    {
        if (!await _teams.IsUserInTeamAsync(teamId, userId, cancellationToken))
            return Result<StratbookDto>.Forbidden(NotMemberMessage);

        var data = await _strats.GetAsync(teamId, cancellationToken);
        var usage = data.Strats
            .GroupBy(s => s.Strat.RoundType, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return Result<StratbookDto>.SuccessResult(new StratbookDto
        {
            Maps = MapPool.Maps.ToList(),
            Sides = new[] { MapSide.T, MapSide.CT }.ToDictionary(side => side.ToString(), side => ToSideDto(data, side)),
            RoundTypes = StratRoundTypes.Presets
                .Select(p => new StratRoundTypeDto { Name = p, StratCount = usage.GetValueOrDefault(p) })
                .Concat(data.CustomRoundTypes
                    .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(t => new StratRoundTypeDto { Id = t.Id, Name = t.Name, Custom = true, StratCount = usage.GetValueOrDefault(t.Name) }))
                .ToList(),
            Strats = data.Strats
                .OrderBy(s => s.Strat.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Strat.Id)
                .Select(s => ToDto(s.Strat, s.NoteCount))
                .ToList(),
            CurrentUserId = userId
        });
    }

    public async Task<Result<int>> AddStratAsync(string userId, int teamId, SaveStratDto dto)
    {
        var write = await _teams.WriteAsManagerAsync(teamId, userId, () => _strats.AddAsync(teamId, FromDto(dto)));
        if (!write.Done)
            return ManagerWriteResults.Failure<int>(write.Outcome, ForbiddenMessage);
        return write.Value.Outcome == StratWriteOutcome.Done
            ? Result<int>.SuccessResult(write.Value.Id)
            : Failure<int>(write.Value.Outcome);
    }

    public Task<Result<string>> UpdateStratAsync(string userId, int teamId, int stratId, SaveStratDto dto) =>
        WriteAsync(userId, teamId, "Strat saved.", () => _strats.UpdateAsync(teamId, stratId, FromDto(dto), dto.Version));

    public Task<Result<string>> DeleteStratAsync(string userId, int teamId, int stratId) =>
        WriteAsync(userId, teamId, "Strat deleted.", () => _strats.DeleteAsync(teamId, stratId));

    public async Task<Result<List<StratNoteDto>>> GetNotesAsync(string userId, int teamId, int stratId, CancellationToken cancellationToken = default)
    {
        if (!await _teams.IsUserInTeamAsync(teamId, userId, cancellationToken))
            return Result<List<StratNoteDto>>.Forbidden(NotMemberMessage);

        var notes = await _strats.GetNotesAsync(teamId, stratId, cancellationToken);
        return notes == null
            ? Result<List<StratNoteDto>>.NotFound(StratNotFoundMessage)
            : Result<List<StratNoteDto>>.SuccessResult(notes.Select(ToDto).ToList());
    }

    public async Task<Result<StratNoteDto>> AddNoteAsync(string userId, int teamId, int stratId, AddStratNoteDto dto)
    {
        var (outcome, note) = await _strats.AddNoteAsync(teamId, stratId, userId, dto.Text.Trim());
        return outcome switch
        {
            StratWriteOutcome.Done => Result<StratNoteDto>.SuccessResult(ToDto(note!)),
            StratWriteOutcome.Conflict => Result<StratNoteDto>.Conflict(ManagerWriteResults.ConflictMessage),
            StratWriteOutcome.Full => Result<StratNoteDto>.Failure($"This strat already has {StratLimits.MaxNotesPerStrat} notes. Delete old ones to add more."),
            _ => Failure<StratNoteDto>(outcome)
        };
    }

    public async Task<Result<string>> DeleteNoteAsync(string userId, int teamId, int stratId, int noteId)
    {
        var member = await _teams.GetTeamMemberAsync(teamId, userId);
        if (member == null)
            return Result<string>.Forbidden(NotMemberMessage);

        // Managers can tidy up anyone's notes. Everyone else only their own.
        if (member.CanManageTeam)
            return await WriteAsync(userId, teamId, "Note deleted.", () => _strats.DeleteNoteAsync(teamId, stratId, noteId), "Note was not found. It may already be deleted.");

        var outcome = await _strats.DeleteOwnNoteAsync(teamId, stratId, noteId, userId);
        return outcome == StratWriteOutcome.Done
            ? Result<string>.SuccessResult("Note deleted.")
            : Result<string>.NotFound("Note was not found. You can only delete your own notes.");
    }

    public Task<Result<string>> SavePositionsAsync(string userId, int teamId, SaveStratPositionsDto dto) =>
        WriteAsync(userId, teamId, "Positions saved.",
            () => _strats.SavePositionsAsync(teamId, dto.Sides.Select(s => new StratSidePositions(
                ParseSide(s.Key),
                s.Value.Names.Select(n => n.Trim()).ToList(),
                s.Value.PlayerIds?.Select(id => string.IsNullOrWhiteSpace(id) ? null : id.Trim()).ToList())).ToList()));

    public Task<Result<string>> AddRoundTypeAsync(string userId, int teamId, AddStratRoundTypeDto dto) =>
        WriteAsync(userId, teamId, "Round type added.", () => _strats.AddRoundTypeAsync(teamId, dto.Name.Trim()));

    public Task<Result<string>> DeleteRoundTypeAsync(string userId, int teamId, int roundTypeId) =>
        WriteAsync(userId, teamId, "Round type removed.", () => _strats.DeleteRoundTypeAsync(teamId, roundTypeId), "Round type was not found. It may already be removed.");

    private async Task<Result<string>> WriteAsync(string userId, int teamId, string done, Func<Task<StratWriteOutcome>> action, string notFound = StratNotFoundMessage)
    {
        var write = await _teams.WriteAsManagerAsync(teamId, userId, action);
        if (!write.Done)
            return ManagerWriteResults.Failure<string>(write.Outcome, ForbiddenMessage);
        return write.Value == StratWriteOutcome.Done
            ? Result<string>.SuccessResult(done)
            : Failure<string>(write.Value, notFound);
    }

    private static Result<T> Failure<T>(StratWriteOutcome outcome, string notFound = StratNotFoundMessage) => outcome switch
    {
        StratWriteOutcome.Conflict => Result<T>.Conflict("Someone else changed this strat while you were editing it. Close it and open it again to see their changes."),
        StratWriteOutcome.Full => Result<T>.Failure("This team has reached the stratbook's limit. Delete something old to add more."),
        StratWriteOutcome.UnknownRoundType => Result<T>.Failure("That round type doesn't exist any more. Pick another one."),
        StratWriteOutcome.NameTaken => Result<T>.Failure("There's already a round type with this name."),
        StratWriteOutcome.InUse => Result<T>.Failure("Some strats still use this round type. Give them another type first."),
        StratWriteOutcome.UnknownPlayer => Result<T>.Failure("One of the players isn't on the team any more. Pick someone else."),
        StratWriteOutcome.NotMember => Result<T>.Forbidden(NotMemberMessage),
        _ => Result<T>.NotFound(notFound)
    };

    private static StratSideDto ToSideDto(StratbookData data, MapSide side)
    {
        var slots = Enumerable.Range(1, StratLimits.Positions).ToList();
        return new StratSideDto
        {
            Positions = slots
                .Select(slot => data.Positions.FirstOrDefault(p => p.Side == side && p.Slot == slot)?.Name ?? StratPositions.DefaultNames(side)[slot - 1])
                .ToList(),
            Players = slots
                .Select(slot => data.Players.FirstOrDefault(p => p.Side == side && p.Slot == slot))
                .Select(p => p == null ? null : new StratPlayerDto { UserId = p.UserId, Username = p.Username })
                .ToList()
        };
    }

    // The validators only let "T" and "CT" through.
    private static MapSide ParseSide(string side) => side == "CT" ? MapSide.CT : MapSide.T;

    private static Strat FromDto(SaveStratDto dto)
    {
        string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        string? Position(int index) => index < dto.Positions.Count ? Clean(dto.Positions[index]) : null;
        return new Strat
        {
            MapName = MapPool.Find(dto.MapName)!,
            Side = ParseSide(dto.Side),
            RoundType = dto.RoundType.Trim(),
            Name = dto.Name.Trim(),
            Position1 = Position(0),
            Position2 = Position(1),
            Position3 = Position(2),
            Position4 = Position(3),
            Position5 = Position(4),
            Description = Clean(dto.Description),
            Link = Clean(dto.Link),
            Status = dto.Status == "Ready" ? StratStatus.Ready : StratStatus.NotReady
        };
    }

    private static StratDto ToDto(Strat strat, int noteCount) => new()
    {
        Id = strat.Id,
        MapName = strat.MapName,
        Side = strat.Side.ToString(),
        RoundType = strat.RoundType,
        Name = strat.Name,
        Positions = [strat.Position1, strat.Position2, strat.Position3, strat.Position4, strat.Position5],
        Description = strat.Description,
        Link = strat.Link,
        Status = strat.Status.ToString(),
        NoteCount = noteCount,
        UpdatedAt = strat.UpdatedAt,
        Version = strat.Version
    };

    private static StratNoteDto ToDto(StratNoteWithAuthor note) => new()
    {
        Id = note.Note.Id,
        AuthorId = note.Note.AuthorId,
        AuthorName = note.AuthorName,
        Text = note.Note.Text,
        CreatedAt = note.Note.CreatedAt
    };
}
