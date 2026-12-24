using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;
using RosterSensei.Application.Interfaces;
using RosterSensei.Domain.Enums;
using RosterSensei.Infrastructure.Persistence;

namespace RosterSensei.Infrastructure.Services;

public class AccountDataService : IAccountDataService
{
    public const string DeletedUsername = DisplayName.Deleted;

    private readonly AppDbContext _db;
    private readonly IActiveUsers _activeUsers;
    private readonly TimeProvider _time;

    public AccountDataService(AppDbContext db, IActiveUsers activeUsers, TimeProvider time)
    {
        _db = db;
        _activeUsers = activeUsers;
        _time = time;
    }

    public async Task<Result<AccountDataExportDto>> ExportAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, cancellationToken);
        if (user == null)
            return Result<AccountDataExportDto>.NotFound("User not found.");

        var teams = await _db.TeamMembers.AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.JoinedAt)
            .Select(m => new AccountDataTeamDto
            {
                TeamId = m.TeamId,
                TeamName = m.Team.Name,
                Role = m.Role.ToString(),
                IsOwner = m.Team.OwnerId == userId,
                JoinedAt = m.JoinedAt
            })
            .ToListAsync(cancellationToken);

        var assignments = await _db.StratAssignments.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new
            {
                a.TeamId,
                a.Side,
                a.Slot,
                Name = _db.StratPositions.Where(p => p.TeamId == a.TeamId && p.Side == a.Side && p.Slot == a.Slot).Select(p => p.Name).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        foreach (var assignment in assignments)
        {
            // A position the team never renamed has no row, only its default name.
            if (teams.FirstOrDefault(t => t.TeamId == assignment.TeamId) is not { } team)
                continue;
            var name = assignment.Name ?? Domain.Entities.StratPositions.DefaultNames(assignment.Side)[assignment.Slot - 1];
            if (assignment.Side == Domain.Enums.MapSide.CT)
                team.StratbookPositionCT = name;
            else
                team.StratbookPositionT = name;
        }

        var availability = await _db.UserAvailabilities.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new AccountDataAvailabilityDto
            {
                TimeZone = a.TimeZone,
                WeeklySlots = a.WeeklySlots,
                UpdatedAt = a.UpdatedAt,
                ChangedDays = a.Overrides
                    .OrderBy(o => o.Date)
                    .Select(o => new AccountDataAvailabilityDayDto { Date = o.Date, Slots = o.Slots })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        var mapRatings = (await _db.MapRatings.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderBy(r => r.TeamId).ThenBy(r => r.MapName).ThenBy(r => r.Side)
            .ToListAsync(cancellationToken))
            .Select(r => new AccountDataMapRatingDto
            {
                TeamId = r.TeamId,
                MapName = r.MapName,
                Side = r.Side.ToString(),
                Rating = r.Rating,
                UpdatedAt = r.UpdatedAt
            })
            .ToList();

        var matches = await _db.Set<Domain.Entities.MatchParticipation>().AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.Match.ScheduledDate)
            .Select(p => new AccountDataMatchDto
            {
                MatchId = p.MatchId,
                TeamId = p.Match.TeamId,
                Opponent = p.Match.OpponentName,
                ScheduledDate = p.Match.ScheduledDate,
                Role = p.Role,
                Played = p.Played,
                Rating = p.Rating,
                Kills = p.Kills,
                Deaths = p.Deaths,
                Assists = p.Assists,
                Adr = p.Adr,
                HeadshotPercentage = p.HeadshotPercentage
            })
            .ToListAsync(cancellationToken);

        var demoStats = await _db.Set<Domain.Entities.DemoPlayerStats>().AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderBy(s => s.MatchDemoImport.MatchId).ThenBy(s => s.MatchDemoImport.MapOrder)
            .Select(s => new AccountDataDemoStatsDto
            {
                MatchId = s.MatchDemoImport.MatchId,
                MapName = s.MatchDemoImport.MapName,
                SteamId = s.SteamId,
                Kills = s.Kills,
                Deaths = s.Deaths,
                Assists = s.Assists,
                Damage = s.Damage,
                HeadshotKills = s.HeadshotKills,
                OpeningKills = s.OpeningKills,
                FirstDeaths = s.FirstDeaths
            })
            .ToListAsync(cancellationToken);

        var coached = await _db.MatchCoaches.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.MatchId)
            .Select(c => new AccountDataCoachedMatchDto { MatchId = c.MatchId, Name = c.Name, SteamId = c.SteamId })
            .ToListAsync(cancellationToken);

        var invites = (await _db.TeamInvites.AsNoTracking()
            .Where(i => i.AcceptedByUserId == userId)
            .OrderBy(i => i.CreatedAt)
            .ToListAsync(cancellationToken))
            .Select(i => new AccountDataInviteDto
            {
                TeamId = i.TeamId,
                Status = i.Status.ToString(),
                CreatedAt = i.CreatedAt,
                RespondedAt = i.RespondedAt
            })
            .ToList();

        var notifications = (await _db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderBy(n => n.CreatedAt)
            .ToListAsync(cancellationToken))
            .Select(n => new AccountDataNotificationDto
            {
                Type = n.Type.ToString(),
                TeamId = n.TeamId,
                Data = n.Data,
                CreatedAt = n.CreatedAt,
                ReadAt = n.ReadAt
            })
            .ToList();

        var stratNotes = await _db.StratNotes.AsNoTracking()
            .Where(n => n.AuthorId == userId)
            .OrderBy(n => n.CreatedAt)
            .Select(n => new AccountDataStratNoteDto
            {
                TeamId = n.Strat.TeamId,
                StratName = n.Strat.Name,
                Text = n.Text,
                CreatedAt = n.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var feedback = await _db.Feedback.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderBy(f => f.CreatedAt)
            .Select(f => new AccountDataFeedbackDto
            {
                Message = f.Message,
                Page = f.Page,
                CreatedAt = f.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var settings = await _db.NotificationSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken)
            ?? new Domain.Entities.NotificationSettings { UserId = userId };

        return Result<AccountDataExportDto>.SuccessResult(new AccountDataExportDto
        {
            ExportedAt = _time.GetUtcNow().UtcDateTime,
            Account = new AccountDataProfileDto
            {
                UserId = user.Id,
                Username = user.UserName,
                Email = user.Email,
                HasPassword = user.PasswordHash != null,
                SteamId = user.SteamId,
                SteamVerified = user.SteamVerified,
                SteamPersonaName = user.SteamPersonaName,
                SteamAvatarUrl = user.SteamAvatarUrl,
                CreatedAt = user.CreatedAt
            },
            Teams = teams,
            Availability = availability,
            MapRatings = mapRatings,
            Matches = matches,
            DemoStats = demoStats,
            CoachedMatches = coached,
            InviteLinksUsed = invites,
            Notifications = notifications,
            StratNotes = stratNotes,
            Feedback = feedback,
            NotificationSettings = new NotificationSettingsDto
            {
                AvailabilityReminders = settings.AvailabilityReminders,
                NewSchedule = settings.NewSchedule,
                ScheduleChanges = settings.ScheduleChanges,
                Results = settings.Results,
                Lineups = settings.Lineups
            }
        });
    }

    public async Task<Result<string>> DeleteAccountAsync(string userId)
    {
        var result = await _db.RunWithRetriesAsync(() => DeleteAccountOnceAsync(userId));
        if (result.Success)
            _activeUsers.Forget(userId);
        return result;
    }

    private async Task<Result<string>> DeleteAccountOnceAsync(string userId)
    {
        // Serializable: the owner check below and a transfer of ownership to this user (or a new team) at the
        // same moment can't both go through, so the account never ends up owning a team after it's deleted.
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (!await _db.Users.AnyAsync(u => u.Id == userId && u.DeletedAt == null))
                return Result<string>.NotFound("User not found.");

            var owned = await _db.Teams
                .Where(t => t.OwnerId == userId)
                .OrderBy(t => t.Name)
                .Select(t => t.Name)
                .ToListAsync();
            if (owned.Count > 0)
                return Result<string>.Failure(
                    $"You own {string.Join(", ", owned)}. Transfer ownership to an Officer or a Coach or delete the team first.");

            var now = _time.GetUtcNow();

            // Invite links first: a join running at the same time either finishes before this (and its new
            // membership is removed just below) or finds the link already used. Links this user made and
            // nobody used yet are canceled, since they'd otherwise show up as made by "Deleted player".
            await _db.TeamInvites.Where(i => i.AcceptedByUserId == userId).ExecuteDeleteAsync();
            await _db.TeamInvites
                .Where(i => i.SenderUserId == userId && i.Status == InviteStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.Status, InviteStatus.Canceled)
                    .SetProperty(i => i.RespondedAt, now.UtcDateTime));
            await _db.MapRatings.Where(r => r.UserId == userId).ExecuteDeleteAsync();
            await _db.StratNotes.Where(n => n.AuthorId == userId).ExecuteDeleteAsync();
            await _db.Feedback.Where(f => f.UserId == userId).ExecuteDeleteAsync();
            await _db.TeamMembers.Where(m => m.UserId == userId).ExecuteDeleteAsync();
            await _db.Notifications.Where(n => n.UserId == userId).ExecuteDeleteAsync();
            await _db.NotificationSettings.Where(n => n.UserId == userId).ExecuteDeleteAsync();
            await _db.CalendarSubscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync();
            await _db.AvailabilityOverrides.Where(o => o.UserId == userId).ExecuteDeleteAsync();
            await _db.UserAvailabilities.Where(a => a.UserId == userId).ExecuteDeleteAsync();
            await _db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync();
            await _db.UserClaims.Where(c => c.UserId == userId).ExecuteDeleteAsync();
            await _db.UserLogins.Where(l => l.UserId == userId).ExecuteDeleteAsync();
            await _db.UserTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync();
            await _db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync();

            // Match history stays with the teams, without the Steam account or the name from the demo.
            await _db.MatchCoaches
                .Where(c => c.UserId == userId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.Name, (string?)null)
                    .SetProperty(c => c.SteamId, (string?)null));
            await _db.Set<Domain.Entities.DemoPlayerStats>()
                .Where(p => p.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SteamId, string.Empty));

            var updated = await _db.Users
                .Where(u => u.Id == userId && u.DeletedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.UserName, DeletedUsername)
                    .SetProperty(u => u.NormalizedUserName, (string?)null)
                    .SetProperty(u => u.Email, (string?)null)
                    .SetProperty(u => u.NormalizedEmail, (string?)null)
                    .SetProperty(u => u.EmailConfirmed, false)
                    .SetProperty(u => u.PasswordHash, (string?)null)
                    .SetProperty(u => u.PhoneNumber, (string?)null)
                    .SetProperty(u => u.PhoneNumberConfirmed, false)
                    .SetProperty(u => u.TwoFactorEnabled, false)
                    .SetProperty(u => u.SecurityStamp, Guid.NewGuid().ToString())
                    .SetProperty(u => u.ConcurrencyStamp, Guid.NewGuid().ToString())
                    .SetProperty(u => u.LockoutEnabled, true)
                    .SetProperty(u => u.LockoutEnd, DateTimeOffset.MaxValue)
                    .SetProperty(u => u.AccessFailedCount, 0)
                    .SetProperty(u => u.SteamId, (string?)null)
                    .SetProperty(u => u.SteamVerified, false)
                    .SetProperty(u => u.SteamPersonaName, (string?)null)
                    .SetProperty(u => u.SteamAvatarUrl, (string?)null)
                    .SetProperty(u => u.SteamProfileRefreshDueAt, (DateTime?)null)
                    .SetProperty(u => u.DeletedAt, now.UtcDateTime));
            if (updated != 1)
                return Result<string>.NotFound("User not found.");

            await transaction.CommitAsync();
        }
        catch (Exception ex) when ((ex is DbException or DbUpdateException or InvalidOperationException) && !ex.IsConnectionFailure())
        {
            // Lost a race with another change to this account or its teams (serialization failure or deadlock).
            _db.ChangeTracker.Clear();
            return Result<string>.Conflict("Your account changed while it was being deleted. Please try again.");
        }

        return Result<string>.SuccessResult("Your account was deleted.");
    }
}
