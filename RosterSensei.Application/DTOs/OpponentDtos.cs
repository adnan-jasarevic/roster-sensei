namespace RosterSensei.Application.DTOs;

// An opponent with the team's record against it, worked out from the finished matches.
public class OpponentDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    // Other names that count as this opponent, from a merge or an earlier name.
    public List<OpponentOtherNameDto> OtherNames { get; set; } = new();
    public string? Notes { get; set; }
    public int Played { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }
    public int Draws { get; set; }
    // The last few results, newest first.
    public List<OpponentResultDto> RecentResults { get; set; } = new();
    // Scheduled matches that haven't started yet, soonest first.
    public List<OpponentUpcomingMatchDto> Upcoming { get; set; } = new();
    // Most played first.
    public List<MapStatsDto> Maps { get; set; } = new();
    // Sent back with an edit, so a save over someone else's newer changes can be refused.
    public int Version { get; set; }
}

public class OpponentOtherNameDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class OpponentResultDto
{
    public int MatchId { get; set; }
    public DateTime Date { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Tournament { get; set; }
    public string FinalScore { get; set; } = string.Empty;
    public string MatchOutcome { get; set; } = string.Empty;
}

public class OpponentUpcomingMatchDto
{
    public int MatchId { get; set; }
    public DateTime Date { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? Tournament { get; set; }
}

public class UpdateOpponentDto
{
    public string Name { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public int Version { get; set; }
}

public class MergeOpponentDto
{
    // The opponent that stays.
    public int IntoOpponentId { get; set; }
}
