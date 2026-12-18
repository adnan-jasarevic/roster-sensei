namespace RosterSensei.Application.DTOs;

// How the app is being used, in totals only: nothing here points at a person or a team.
public class AdminStatsDto
{
    // Deleted accounts aren't counted.
    public int Accounts { get; set; }

    // Accounts from before the sign-up date was stored that had nothing to work it out from.
    public int AccountsWithoutDate { get; set; }

    // One entry per UTC day, oldest first and today last, days without sign-ups included. Counts accounts
    // that were deleted later too, so the past doesn't change.
    public List<DailyCountDto> SignUps { get; set; } = new();

    public int Teams { get; set; }
    public int ActiveTeams7Days { get; set; }
    public int ActiveTeams30Days { get; set; }

    public int Demos { get; set; }
    public int Demos30Days { get; set; }
}

public class DailyCountDto
{
    public DateOnly Date { get; set; }
    public int Count { get; set; }
}
