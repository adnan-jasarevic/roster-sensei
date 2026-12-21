using RosterSensei.Domain.Entities;

namespace RosterSensei.Application.DTOs;

public class TeamStatsDto
{
    public int MatchesPlayed { get; set; }
    public int MapsPlayed { get; set; }
    public List<MapStatsDto> Maps { get; set; } = new();
    // One point per finished match, oldest first.
    public List<FormPointDto> Form { get; set; } = new();
    public OpeningStatsDto Openings { get; set; } = new();
    public RoundStatsDto Rounds { get; set; } = new();
}

// How rounds go after the first kill, from imported demos.
public class OpeningStatsDto
{
    // Imported maps with a round log, and imported maps without one (read before round logs existed).
    public int MapsWithRounds { get; set; }
    public int MapsWithoutRounds { get; set; }
    public OpeningSplitDto Overall { get; set; } = new();
    public OpeningSplitDto T { get; set; } = new();
    public OpeningSplitDto Ct { get; set; } = new();
    public List<MapOpeningStatsDto> Maps { get; set; } = new();
    public List<PlayerOpeningStatsDto> Players { get; set; } = new();
}

public class OpeningSplitDto
{
    // Rounds where we got the first kill (5v4), and how many of them we won.
    public int AdvantageRounds { get; set; }
    public int AdvantageWins { get; set; }
    // Rounds where we lost a player first (4v5), and how many of them we won.
    public int DisadvantageRounds { get; set; }
    public int DisadvantageWins { get; set; }
    // Null when there are no such rounds.
    public int? AdvantageWinRatePercentage { get; set; }
    public int? DisadvantageWinRatePercentage { get; set; }
}

public class MapOpeningStatsDto
{
    public string MapName { get; set; } = string.Empty;
    public OpeningSplitDto Overall { get; set; } = new();
    public OpeningSplitDto T { get; set; } = new();
    public OpeningSplitDto Ct { get; set; } = new();
}

public class PlayerOpeningStatsDto
{
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    // Rounds played on maps with a round log.
    public int Rounds { get; set; }
    public int OpeningKills { get; set; }
    public int FirstDeaths { get; set; }
    // Opening kills out of opening kills plus first deaths. Null when neither happened.
    public int? OpeningSuccessPercentage { get; set; }
}

// Round counts for one map, side and opening, as the database groups them.
public record OpeningRoundCount(string MapName, bool OurSideCt, OpeningDuel Opening, int Rounds, int Wins);

public record PlayerOpeningCount(string UserId, int Rounds, int OpeningKills, int FirstDeaths);

public record OpeningCounts(int MapsWithRounds, int MapsWithoutRounds, List<OpeningRoundCount> Rounds, List<PlayerOpeningCount> Players);

// Pistol rounds, the rounds right after them, and rounds won per half and side, from imported demos.
public class RoundStatsDto
{
    // Imported maps with a round log, and imported maps without one (read before round logs existed).
    public int MapsWithRounds { get; set; }
    public int MapsWithoutRounds { get; set; }
    public PistolStatsDto Pistols { get; set; } = new();
    public HalfStatsDto Halves { get; set; } = new();
    public List<MapRoundStatsDto> Maps { get; set; } = new();
}

public class MapRoundStatsDto
{
    public string MapName { get; set; } = string.Empty;
    public PistolStatsDto Pistols { get; set; } = new();
    public HalfStatsDto Halves { get; set; } = new();
}

// Pistol rounds: both, each half's, and the ones played on each side.
public class PistolStatsDto
{
    public PistolSplitDto All { get; set; } = new();
    public PistolSplitDto FirstHalf { get; set; } = new();
    public PistolSplitDto SecondHalf { get; set; } = new();
    public PistolSplitDto T { get; set; } = new();
    public PistolSplitDto Ct { get; set; } = new();
}

public class PistolSplitDto
{
    public RoundRateDto Pistols { get; set; } = new();
    // The round right after a won pistol (against the other team's eco), and after a lost one (our eco or force).
    public RoundRateDto AfterWin { get; set; } = new();
    public RoundRateDto AfterLoss { get; set; } = new();
}

// Rounds won in each regulation half and in overtime, per side.
public class HalfStatsDto
{
    public HalfSplitDto FirstHalf { get; set; } = new();
    public HalfSplitDto SecondHalf { get; set; } = new();
    public HalfSplitDto Overtime { get; set; } = new();
    public HalfSplitDto All { get; set; } = new();
}

public class HalfSplitDto
{
    public RoundRateDto T { get; set; } = new();
    public RoundRateDto Ct { get; set; } = new();
    public RoundRateDto Both { get; set; } = new();
}

public class RoundRateDto
{
    public int Rounds { get; set; }
    public int Wins { get; set; }
    // Null when there are no such rounds.
    public int? WinRatePercentage { get; set; }
}

// One round of an imported map, from our side, and the map's whole round log.
public record LoggedRound(int Number, bool OurSideCt, bool Won);

public record MapRoundLog(string MapName, List<LoggedRound> Rounds);

public class MapStatsDto
{
    public string MapName { get; set; } = string.Empty;
    public int Played { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }
    public int Draws { get; set; }
    public int RoundsWon { get; set; }
    public int RoundsLost { get; set; }
    public int WinRatePercentage { get; set; }
}

public class FormPointDto
{
    public int MatchId { get; set; }
    public DateTime Date { get; set; }
    public string OpponentName { get; set; } = string.Empty;
    public string MatchOutcome { get; set; } = string.Empty; // "Win", "Loss" or "Draw"
    // Win rate over every match up to and including this one.
    public int WinRatePercentage { get; set; }
}
