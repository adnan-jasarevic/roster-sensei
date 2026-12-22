import type {
    HalfSplit,
    HalfStats,
    MapStats,
    MatchOutcome,
    OpeningSides,
    OpeningSplit,
    OpeningStats,
    Opponent,
    PistolSplit,
    PistolStats,
    PlayerOpeningStats,
    RoundRate,
    RoundStats,
    TeamStats,
} from '../../types';
import type { GuestMatch, SampleRound } from './sample-data';

// The statistics page's numbers, worked out from the guest's matches the way the API does
// (MatchService.GetTeamStatsAsync and RoundStats on the server).

const percentage = (part: number, total: number) => (total === 0 ? 0 : Math.round((part / total) * 100));

/** Rounds of one map, with where they come from. */
interface MapRounds {
    match: GuestMatch;
    mapName: string;
    rounds: SampleRound[];
}

function openingSplit(rounds: SampleRound[]): OpeningSplit {
    const advantage = rounds.filter(r => r.openingOurs === true);
    const disadvantage = rounds.filter(r => r.openingOurs === false);
    const advantageWins = advantage.filter(r => r.ourWin).length;
    const disadvantageWins = disadvantage.filter(r => r.ourWin).length;
    return {
        advantageRounds: advantage.length,
        advantageWins,
        disadvantageRounds: disadvantage.length,
        disadvantageWins,
        advantageWinRatePercentage: advantage.length === 0 ? null : percentage(advantageWins, advantage.length),
        disadvantageWinRatePercentage: disadvantage.length === 0 ? null : percentage(disadvantageWins, disadvantage.length),
    };
}

const openingSides = (rounds: SampleRound[]): OpeningSides => ({
    overall: openingSplit(rounds),
    t: openingSplit(rounds.filter(r => !r.ourSideCt)),
    ct: openingSplit(rounds.filter(r => r.ourSideCt)),
});

function openingStats(maps: MapRounds[]): OpeningStats {
    const all = maps.flatMap(m => m.rounds);
    const byMap = new Map<string, SampleRound[]>();
    for (const m of maps) byMap.set(m.mapName, [...(byMap.get(m.mapName) ?? []), ...m.rounds]);

    const players = new Map<string, PlayerOpeningStats>();
    for (const { match, rounds } of maps) {
        for (const entry of match.lineup.filter(e => e.played)) {
            const player = players.get(entry.userId) ?? { userId: entry.userId, username: entry.username, rounds: 0, openingKills: 0, firstDeaths: 0, openingSuccessPercentage: null };
            player.rounds += rounds.length;
            player.openingKills += rounds.filter(r => r.openingKillUserId === entry.userId).length;
            player.firstDeaths += rounds.filter(r => r.firstDeathUserId === entry.userId).length;
            players.set(entry.userId, player);
        }
    }
    for (const player of players.values()) {
        const duels = player.openingKills + player.firstDeaths;
        player.openingSuccessPercentage = duels === 0 ? null : percentage(player.openingKills, duels);
    }

    return {
        mapsWithRounds: maps.length,
        mapsWithoutRounds: 0,
        ...openingSides(all),
        maps: [...byMap.entries()]
            .map(([mapName, rounds]) => ({ mapName, ...openingSides(rounds) }))
            .sort((a, b) => (b.overall.advantageRounds + b.overall.disadvantageRounds) - (a.overall.advantageRounds + a.overall.disadvantageRounds) || a.mapName.localeCompare(b.mapName)),
        players: [...players.values()],
    };
}

function rate(rounds: SampleRound[]): RoundRate {
    const wins = rounds.filter(r => r.ourWin).length;
    return { rounds: rounds.length, wins, winRatePercentage: rounds.length === 0 ? null : percentage(wins, rounds.length) };
}

/** Pistol rounds (the first of each half) that pass `include`, and the round right after each. */
function pistolSplit(maps: SampleRound[][], include: (index: number, round: SampleRound) => boolean): PistolSplit {
    const pistols: SampleRound[] = [];
    const afterWin: SampleRound[] = [];
    const afterLoss: SampleRound[] = [];
    for (const rounds of maps) {
        for (const index of [0, 12]) {
            const pistol = rounds[index];
            if (!pistol || !include(index, pistol)) continue;
            pistols.push(pistol);
            const next = rounds[index + 1];
            if (next) (pistol.ourWin ? afterWin : afterLoss).push(next);
        }
    }
    return { pistols: rate(pistols), afterWin: rate(afterWin), afterLoss: rate(afterLoss) };
}

const pistolStats = (maps: SampleRound[][]): PistolStats => ({
    all: pistolSplit(maps, () => true),
    firstHalf: pistolSplit(maps, index => index === 0),
    secondHalf: pistolSplit(maps, index => index === 12),
    t: pistolSplit(maps, (_, round) => !round.ourSideCt),
    ct: pistolSplit(maps, (_, round) => round.ourSideCt),
});

const halfSplit = (rounds: SampleRound[]): HalfSplit => ({
    t: rate(rounds.filter(r => !r.ourSideCt)),
    ct: rate(rounds.filter(r => r.ourSideCt)),
    both: rate(rounds),
});

const halfStats = (maps: SampleRound[][]): HalfStats => ({
    firstHalf: halfSplit(maps.flatMap(rounds => rounds.slice(0, 12))),
    secondHalf: halfSplit(maps.flatMap(rounds => rounds.slice(12, 24))),
    overtime: halfSplit(maps.flatMap(rounds => rounds.slice(24))),
    all: halfSplit(maps.flat()),
});

function roundStats(maps: MapRounds[]): RoundStats {
    const byMap = new Map<string, SampleRound[][]>();
    for (const m of maps) byMap.set(m.mapName, [...(byMap.get(m.mapName) ?? []), m.rounds]);
    const logs = maps.map(m => m.rounds);
    return {
        mapsWithRounds: maps.length,
        mapsWithoutRounds: 0,
        pistols: pistolStats(logs),
        halves: halfStats(logs),
        maps: [...byMap.entries()]
            .sort(([a], [b]) => a.localeCompare(b))
            .map(([mapName, mapLogs]) => ({ mapName, pistols: pistolStats(mapLogs), halves: halfStats(mapLogs) })),
    };
}

/** GET /Matches/{teamId}/stats, optionally for one match type. */
function mapStats(matches: GuestMatch[]): MapStats[] {
    const maps = new Map<string, MapStats>();
    for (const map of matches.flatMap(m => m.maps)) {
        if (map.ourScore == null || map.opponentScore == null) continue;
        const stats = maps.get(map.mapName) ?? { mapName: map.mapName, played: 0, wins: 0, losses: 0, draws: 0, roundsWon: 0, roundsLost: 0, winRatePercentage: 0 };
        stats.played++;
        if (map.ourScore > map.opponentScore) stats.wins++;
        else if (map.ourScore < map.opponentScore) stats.losses++;
        else stats.draws++;
        stats.roundsWon += map.ourScore;
        stats.roundsLost += map.opponentScore;
        maps.set(map.mapName, stats);
    }
    for (const stats of maps.values()) stats.winRatePercentage = percentage(stats.wins, stats.played);
    return [...maps.values()];
}

export function teamStats(matches: GuestMatch[], type?: string): TeamStats {
    const finished = matches
        .filter(m => m.status === 'Finished' && (!type || m.type === type))
        .sort((a, b) => (a.playedDate ?? a.scheduledDate).localeCompare(b.playedDate ?? b.scheduledDate));

    let wins = 0;
    const form = finished.map((match, index) => {
        if (match.matchOutcome === 'Win') wins++;
        return {
            matchId: match.id,
            date: match.playedDate ?? match.scheduledDate,
            opponentName: match.opponentName,
            matchOutcome: match.matchOutcome ?? 'Draw',
            winRatePercentage: percentage(wins, index + 1),
        };
    });

    const withRounds: MapRounds[] = finished.flatMap(match =>
        Object.entries(match.rounds)
            .filter(([order]) => match.maps[Number(order) - 1])
            .map(([order, rounds]) => ({ match, mapName: match.maps[Number(order) - 1].mapName, rounds })),
    );

    const mapList = mapStats(finished);
    return {
        matchesPlayed: finished.length,
        mapsPlayed: mapList.reduce((sum, m) => sum + m.played, 0),
        maps: mapList.sort((a, b) => b.played - a.played || a.mapName.localeCompare(b.mapName)),
        form,
        openings: openingStats(withRounds),
        rounds: roundStats(withRounds),
    };
}

const RECENT_RESULTS = 5;

/** The team's record against one opponent, like OpponentService on the server. */
export function opponentRecord(matches: GuestMatch[], now: Date): Omit<Opponent, 'id' | 'name' | 'otherNames' | 'notes' | 'version'> {
    const dateOf = (m: GuestMatch) => m.playedDate ?? m.scheduledDate;
    const finished = matches.filter(m => m.status === 'Finished').sort((a, b) => dateOf(b).localeCompare(dateOf(a)));
    const count = (outcome: MatchOutcome) => finished.filter(m => m.matchOutcome === outcome).length;
    return {
        played: finished.length,
        wins: count('Win'),
        losses: count('Loss'),
        draws: count('Draw'),
        recentResults: finished.slice(0, RECENT_RESULTS).map(m => ({
            matchId: m.id, date: dateOf(m), type: m.type, tournament: m.tournament, finalScore: m.finalScore ?? '', matchOutcome: m.matchOutcome ?? 'Draw',
        })),
        upcoming: matches
            .filter(m => m.status === 'Scheduled' && new Date(m.scheduledDate) > now)
            .sort((a, b) => a.scheduledDate.localeCompare(b.scheduledDate))
            .map(m => ({ matchId: m.id, date: m.scheduledDate, type: m.type, tournament: m.tournament })),
        maps: mapStats(finished).sort((a, b) => b.played - a.played || a.mapName.localeCompare(b.mapName)),
    };
}
