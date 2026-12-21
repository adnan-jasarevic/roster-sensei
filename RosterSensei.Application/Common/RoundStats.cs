using RosterSensei.Application.DTOs;
using RosterSensei.Application.Validators;

namespace RosterSensei.Application.Common;

// Pistol rounds, the rounds right after them, and win rates per half and side, worked out from the round
// logs of imported demos.
public static class RoundStats
{
    public enum Half { First, Second, Overtime }

    public record PistolRound(LoggedRound Pistol, LoggedRound? Next, Half Half);

    // Where the halves of one map's log end: the last round of the first half, and of regulation.
    public record Halves(int FirstHalfEnd, int RegulationEnd)
    {
        public Half Of(int number) =>
            number <= FirstHalfEnd ? Half.First : number <= RegulationEnd ? Half.Second : Half.Overtime;
    }

    // The first half ends where the sides first switch: after round 12 in MR12. A log that never switches
    // (a map that ended in the first half) is all first half.
    public static Halves HalvesOf(IReadOnlyList<LoggedRound> log)
    {
        var start = log.FirstOrDefault();
        var firstSwitch = start == null ? null : log.FirstOrDefault(r => r.OurSideCt != start.OurSideCt);
        var half = firstSwitch == null ? MatchMapDtoValidator.RoundsPerHalf : firstSwitch.Number - 1;
        return new Halves(half, half * 2);
    }

    // The pistol round of each regulation half that was played, with the round after it when that round
    // was played in the same half. Overtime has no pistol rounds. A log that doesn't start at round 1 or
    // skips a round has none, since its round numbers can't be trusted.
    public static List<PistolRound> PistolRounds(IReadOnlyList<LoggedRound> log)
    {
        var pistols = new List<PistolRound>();
        if (log.Count == 0 || log.Where((r, i) => r.Number != i + 1).Any())
            return pistols;

        var halves = HalvesOf(log);
        LoggedRound? At(int number) => number <= log.Count ? log[number - 1] : null;

        PistolRound Pistol(int number, Half half)
        {
            var next = At(number + 1);
            return new PistolRound(log[number - 1], next != null && halves.Of(next.Number) == half ? next : null, half);
        }

        pistols.Add(Pistol(1, Half.First));
        var second = At(halves.FirstHalfEnd + 1);
        // Only once the sides have switched: otherwise this round isn't the start of a half.
        if (second != null && second.OurSideCt != log[0].OurSideCt)
            pistols.Add(Pistol(second.Number, Half.Second));
        return pistols;
    }

    // Logs without any rounds are left out: those maps were imported before round logs existed.
    public static RoundStatsDto From(IEnumerable<MapRoundLog> logs, int mapsWithoutRounds)
    {
        var maps = logs
            .Select(l => l with { Rounds = l.Rounds.OrderBy(r => r.Number).ToList() })
            .Where(l => l.Rounds.Count > 0)
            .ToList();

        return new RoundStatsDto
        {
            MapsWithRounds = maps.Count,
            MapsWithoutRounds = mapsWithoutRounds,
            Pistols = PistolsOf(maps),
            Halves = HalvesStatsOf(maps),
            Maps = maps
                .GroupBy(m => m.MapName)
                .Select(g => new MapRoundStatsDto { MapName = g.Key, Pistols = PistolsOf(g), Halves = HalvesStatsOf(g) })
                .OrderByDescending(m => m.Pistols.All.Pistols.Rounds)
                .ThenBy(m => m.MapName)
                .ToList()
        };
    }

    private static PistolStatsDto PistolsOf(IEnumerable<MapRoundLog> maps)
    {
        var pistols = maps.SelectMany(m => PistolRounds(m.Rounds)).ToList();
        return new PistolStatsDto
        {
            All = Split(pistols),
            FirstHalf = Split(pistols.Where(p => p.Half == Half.First)),
            SecondHalf = Split(pistols.Where(p => p.Half == Half.Second)),
            T = Split(pistols.Where(p => !p.Pistol.OurSideCt)),
            Ct = Split(pistols.Where(p => p.Pistol.OurSideCt))
        };

        static PistolSplitDto Split(IEnumerable<PistolRound> rows)
        {
            var list = rows.ToList();
            return new PistolSplitDto
            {
                Pistols = Rate(list.Select(p => p.Pistol)),
                AfterWin = Rate(list.Where(p => p.Pistol.Won && p.Next != null).Select(p => p.Next!)),
                AfterLoss = Rate(list.Where(p => !p.Pistol.Won && p.Next != null).Select(p => p.Next!))
            };
        }
    }

    private static HalfStatsDto HalvesStatsOf(IEnumerable<MapRoundLog> maps)
    {
        var rounds = maps
            .SelectMany(m =>
            {
                var halves = HalvesOf(m.Rounds);
                return m.Rounds.Select(r => (Round: r, Half: halves.Of(r.Number)));
            })
            .ToList();
        return new HalfStatsDto
        {
            FirstHalf = Split(rounds.Where(r => r.Half == Half.First).Select(r => r.Round)),
            SecondHalf = Split(rounds.Where(r => r.Half == Half.Second).Select(r => r.Round)),
            Overtime = Split(rounds.Where(r => r.Half == Half.Overtime).Select(r => r.Round)),
            All = Split(rounds.Select(r => r.Round))
        };

        static HalfSplitDto Split(IEnumerable<LoggedRound> rows)
        {
            var list = rows.ToList();
            return new HalfSplitDto
            {
                T = Rate(list.Where(r => !r.OurSideCt)),
                Ct = Rate(list.Where(r => r.OurSideCt)),
                Both = Rate(list)
            };
        }
    }

    private static RoundRateDto Rate(IEnumerable<LoggedRound> rounds)
    {
        var list = rounds.ToList();
        var wins = list.Count(r => r.Won);
        return new RoundRateDto
        {
            Rounds = list.Count,
            Wins = wins,
            WinRatePercentage = list.Count == 0 ? null : (int)Math.Round((double)wins / list.Count * 100)
        };
    }
}
