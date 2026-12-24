namespace RosterSensei.Application.DTOs;

// Everything Roster Sensei stores about one user, for "Download my data".
public class AccountDataExportDto
{
    public DateTime ExportedAt { get; set; }
    public AccountDataProfileDto Account { get; set; } = new();
    public List<AccountDataTeamDto> Teams { get; set; } = new();
    public AccountDataAvailabilityDto? Availability { get; set; }
    public List<AccountDataMapRatingDto> MapRatings { get; set; } = new();
    public List<AccountDataMatchDto> Matches { get; set; } = new();
    public List<AccountDataDemoStatsDto> DemoStats { get; set; } = new();
    public List<AccountDataCoachedMatchDto> CoachedMatches { get; set; } = new();
    // Invite links this user joined a team with.
    public List<AccountDataInviteDto> InviteLinksUsed { get; set; } = new();
    public List<AccountDataNotificationDto> Notifications { get; set; } = new();
    // Notes this user wrote on their teams' strats.
    public List<AccountDataStratNoteDto> StratNotes { get; set; } = new();
    // Messages this user sent from the feedback form.
    public List<AccountDataFeedbackDto> Feedback { get; set; } = new();
    // Which notifications the user gets. All on when they never changed them.
    public NotificationSettingsDto NotificationSettings { get; set; } = new();
}

public class AccountDataProfileDto
{
    public string UserId { get; set; } = string.Empty;
    public string? Username { get; set; }
    // Given at sign-up by accounts that sign in with a password, or null.
    public string? Email { get; set; }
    // Whether the account has a password. The password itself is only stored as a one-way hash and never exported.
    public bool HasPassword { get; set; }
    public string? SteamId { get; set; }
    public bool SteamVerified { get; set; }
    public string? SteamPersonaName { get; set; }
    public string? SteamAvatarUrl { get; set; }
    public DateTime? CreatedAt { get; set; }
}

public class AccountDataTeamDto
{
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsOwner { get; set; }
    // The positions this user is assigned in the team's stratbook, one for each side, or null.
    public string? StratbookPositionT { get; set; }
    public string? StratbookPositionCT { get; set; }
    public DateTime JoinedAt { get; set; }
}

public class AccountDataAvailabilityDto
{
    public string TimeZone { get; set; } = string.Empty;
    // One character per half hour from Monday 00:00, "1" free and "0" busy.
    public string WeeklySlots { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public List<AccountDataAvailabilityDayDto> ChangedDays { get; set; } = new();
}

public class AccountDataAvailabilityDayDto
{
    public DateOnly Date { get; set; }
    public string Slots { get; set; } = string.Empty;
}

public class AccountDataMapRatingDto
{
    public int TeamId { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string Side { get; set; } = string.Empty;
    public decimal Rating { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class AccountDataMatchDto
{
    public int MatchId { get; set; }
    public int? TeamId { get; set; }
    public string Opponent { get; set; } = string.Empty;
    public DateTime ScheduledDate { get; set; }
    public string? Role { get; set; }
    public bool Played { get; set; }
    public decimal? Rating { get; set; }
    public int? Kills { get; set; }
    public int? Deaths { get; set; }
    public int? Assists { get; set; }
    public decimal? Adr { get; set; }
    public decimal? HeadshotPercentage { get; set; }
}

public class AccountDataDemoStatsDto
{
    public int MatchId { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string SteamId { get; set; } = string.Empty;
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }
    public int Damage { get; set; }
    public int HeadshotKills { get; set; }
    public int? OpeningKills { get; set; }
    public int? FirstDeaths { get; set; }
}

public class AccountDataCoachedMatchDto
{
    public int MatchId { get; set; }
    public string? Name { get; set; }
    public string? SteamId { get; set; }
}

public class AccountDataInviteDto
{
    public int TeamId { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}

public class AccountDataNotificationDto
{
    public string Type { get; set; } = string.Empty;
    public int? TeamId { get; set; }
    public string Data { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}

public class AccountDataFeedbackDto
{
    public string Message { get; set; } = string.Empty;
    // The page the form was opened on, e.g. "/calendar".
    public string? Page { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AccountDataStratNoteDto
{
    public int TeamId { get; set; }
    public string StratName { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
