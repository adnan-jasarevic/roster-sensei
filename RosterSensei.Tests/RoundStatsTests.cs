using RosterSensei.Application.Common;
using RosterSensei.Application.DTOs;

namespace RosterSensei.Tests;

public class RoundStatsTests
{
    // A map's rounds from our side, one letter per round: W won, L lost. We start on CT, switch after
    // `half` rounds, and in overtime switch every three rounds.
    private static List<LoggedRound> Log(string results, int half = 12, bool startCt = true)
    {
        var rounds = new List<LoggedRound>();
        for (var i = 0; i < results.Length; i++)
        {
            var ct = startCt;
            if (i >= half) ct = !ct;
            // Overtime starts on the side the second half was played on, and switches every three rounds.
            if (i >= half * 2 && (i - half * 2) / 3 % 2 == 1) ct = !ct;
            rounds.Add(new LoggedRound(i + 1, ct, results[i] == 'W'));
        }
        return rounds;
    }

    private static (int Rounds, int Wins, int? Rate) Of(RoundRateDto r) => (r.Rounds, r.Wins, r.WinRatePercentage);

    [Fact]
    public void A_full_mr12_map_has_its_pistols_at_rounds_1_and_13()
    {
        var pistols = RoundStats.PistolRounds(Log("WWLLLLLLLLLL" + "LWWWWWWWWWWW"));

        Assert.Equal(new[] { 1, 13 }, pistols.Select(p => p.Pistol.Number));
        Assert.Equal(new[] { 2, 14 }, pistols.Select(p => p.Next!.Number));
        Assert.Equal(new[] { RoundStats.Half.First, RoundStats.Half.Second }, pistols.Select(p => p.Half));
        Assert.True(pistols[0].Pistol.OurSideCt);
        Assert.False(pistols[1].Pistol.OurSideCt);
    }

    [Fact]
    public void Overtime_rounds_are_not_pistols_and_count_as_overtime()
    {
        // 12 - 12 after regulation, then 4 - 2 in overtime.
        var log = Log("WLWLWLWLWLWL" + "LWLWLWLWLWLW" + "WWLWLW");
        var pistols = RoundStats.PistolRounds(log);
        Assert.Equal(new[] { 1, 13 }, pistols.Select(p => p.Pistol.Number));

        var stats = RoundStats.From(new[] { new MapRoundLog("Ancient", log) }, 0);
        Assert.Equal((6, 4, 67), Of(stats.Halves.Overtime.Both));
        Assert.Equal((12, 6, 50), Of(stats.Halves.FirstHalf.Both));
        Assert.Equal((12, 6, 50), Of(stats.Halves.SecondHalf.Both));
        Assert.Equal((30, 16, 53), Of(stats.Halves.All.Both));
        Assert.Equal(2, stats.Pistols.All.Pistols.Rounds);
    }

    [Fact]
    public void A_map_that_ended_in_the_first_half_has_one_pistol()
    {
        // Surrendered after eight rounds.
        var log = Log("LWWLLLLL");
        var pistol = Assert.Single(RoundStats.PistolRounds(log));
        Assert.Equal((1, 2), (pistol.Pistol.Number, pistol.Next!.Number));

        var stats = RoundStats.From(new[] { new MapRoundLog("Nuke", log) }, 0);
        Assert.Equal((8, 2, 25), Of(stats.Halves.FirstHalf.Both));
        Assert.Equal((0, 0, null), Of(stats.Halves.SecondHalf.Both));
        Assert.Equal((0, 0, null), Of(stats.Pistols.SecondHalf.Pistols));
    }

    [Fact]
    public void A_pistol_that_was_the_last_round_has_no_round_after_it()
    {
        // Ended (surrendered) right after the second-half pistol.
        var pistols = RoundStats.PistolRounds(Log("WWWWWWWWWWWW" + "W"));
        Assert.Equal(2, pistols.Count);
        Assert.Null(pistols[1].Next);

        var stats = RoundStats.From(new[] { new MapRoundLog("Inferno", Log("WWWWWWWWWWWW" + "W")) }, 0);
        Assert.Equal((2, 2, 100), Of(stats.Pistols.All.Pistols));
        Assert.Equal((1, 1, 100), Of(stats.Pistols.All.AfterWin));
        Assert.Equal((0, 0, null), Of(stats.Pistols.SecondHalf.AfterWin));
    }

    [Fact]
    public void The_halves_follow_the_side_switch()
    {
        // A shorter format where the sides switch after eight rounds: the second pistol is round 9.
        var pistols = RoundStats.PistolRounds(Log("WLLLLLLL" + "LLWWWWWW", half: 8));
        Assert.Equal(new[] { 1, 9 }, pistols.Select(p => p.Pistol.Number));

        // Thirteen rounds without a switch: round 13 isn't a pistol.
        var noSwitch = Log("WLLLLLLLLLLLL", half: 99);
        Assert.Single(RoundStats.PistolRounds(noSwitch));
    }

    [Fact]
    public void A_log_with_missing_rounds_has_no_pistols()
    {
        var log = Log("WWLLLLLLLLLL" + "LWWWWWWWWWWW");
        Assert.Empty(RoundStats.PistolRounds(log.Skip(1).ToList()));
        log.RemoveAt(5);
        Assert.Empty(RoundStats.PistolRounds(log));
        Assert.Empty(RoundStats.PistolRounds(new List<LoggedRound>()));
    }

    [Fact]
    public void Conversion_is_the_round_after_a_won_or_lost_pistol_per_half_and_side()
    {
        var stats = RoundStats.From(new[]
        {
            // CT first: won the pistol and the next round; lost the T pistol and won the next.
            new MapRoundLog("Mirage", Log("WWLLLLLLLLLL" + "LWLLLLLLLLLL")),
            // T first: won the pistol, lost the next; won the CT pistol and the next.
            new MapRoundLog("Mirage", Log("WLLLLLLLLLLL" + "WWLLLLLLLLLL", startCt: false)),
            // Imported before round logs: left out.
            new MapRoundLog("Dust2", new List<LoggedRound>())
        }, mapsWithoutRounds: 1);

        Assert.Equal((2, 1), (stats.MapsWithRounds, stats.MapsWithoutRounds));
        var all = stats.Pistols.All;
        Assert.Equal((4, 3, 75), Of(all.Pistols));
        Assert.Equal((3, 2, 67), Of(all.AfterWin));
        Assert.Equal((1, 1, 100), Of(all.AfterLoss));

        Assert.Equal((2, 2, 100), Of(stats.Pistols.FirstHalf.Pistols));
        Assert.Equal((2, 1, 50), Of(stats.Pistols.FirstHalf.AfterWin));
        Assert.Equal((2, 1, 50), Of(stats.Pistols.SecondHalf.Pistols));
        Assert.Equal((1, 1, 100), Of(stats.Pistols.SecondHalf.AfterLoss));

        Assert.Equal((2, 2, 100), Of(stats.Pistols.Ct.Pistols));
        Assert.Equal((2, 2, 100), Of(stats.Pistols.Ct.AfterWin));
        Assert.Equal((2, 1, 50), Of(stats.Pistols.T.Pistols));
        Assert.Equal((1, 0, 0), Of(stats.Pistols.T.AfterWin));
        Assert.Equal((1, 1, 100), Of(stats.Pistols.T.AfterLoss));

        // Each half: one map on CT, the other on T.
        Assert.Equal((12, 2, 17), Of(stats.Halves.FirstHalf.Ct));
        Assert.Equal((12, 1, 8), Of(stats.Halves.FirstHalf.T));
        Assert.Equal((12, 1, 8), Of(stats.Halves.SecondHalf.T));
        Assert.Equal((12, 2, 17), Of(stats.Halves.SecondHalf.Ct));
        Assert.Equal((24, 4, 17), Of(stats.Halves.All.Ct));

        var mirage = Assert.Single(stats.Maps);
        Assert.Equal("Mirage", mirage.MapName);
        Assert.Equal(Of(all.Pistols), Of(mirage.Pistols.All.Pistols));
    }

    [Fact]
    public void No_round_logs_give_empty_rates()
    {
        var stats = RoundStats.From(Array.Empty<MapRoundLog>(), 0);
        Assert.Equal(0, stats.MapsWithRounds);
        Assert.Empty(stats.Maps);
        Assert.Equal((0, 0, null), Of(stats.Pistols.All.Pistols));
        Assert.Equal((0, 0, null), Of(stats.Halves.All.Both));
    }
}
