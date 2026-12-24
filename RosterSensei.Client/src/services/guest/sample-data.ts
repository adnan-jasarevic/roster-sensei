import { addDays, addMinutes, format, startOfDay, startOfWeek } from 'date-fns';
import { browserTimeZone, EMPTY_DAY, paintDay, SLOT_MINUTES } from '../../lib/availability';
import type {
    Account,
    AppNotification,
    LineupEntry,
    MapRating,
    MapSide,
    Match,
    MatchKindName,
    MatchMap,
    MyAvailability,
    NotificationSettings,
    Strat,
    StratNote,
    Team,
    TeamEvent,
    TeamEventType,
    TeamMember,
    TeamOffDay,
    TeamRole,
} from '../../types';

// The sample team a guest gets: players, matches with stats, a calendar, availability and map ratings, so
// every page has something to show. Dates are worked out from today, and the numbers come from a seeded
// random generator, so every guest sees the same team.

/** One round of a map whose demo was "imported", for the opening and round statistics. */
export interface SampleRound {
    ourWin: boolean;
    ourSideCt: boolean;
    /** True when our side got the first kill, false when it lost a player first, null when nobody died. */
    openingOurs: boolean | null;
    openingKillUserId?: string;
    firstDeathUserId?: string;
}

/** A match as the guest backend keeps it: what the API sends, plus the series score and round logs. */
export interface GuestMatch extends Match {
    ourScore: number;
    opponentScore: number;
    /** Round logs by map order (1, 2, ...), for maps whose demo counts as imported. */
    rounds: Record<number, SampleRound[]>;
}

/** An opponent as the guest backend keeps it. Its record is worked out from the matches. */
export interface GuestOpponent {
    id: number;
    name: string;
    otherNames: { id: number; name: string }[];
    notes: string | null;
    version: number;
}

/** The stratbook as the guest backend keeps it. Note counts are worked out from the notes. */
export interface GuestStratbook {
    /** Position names, and the user ID of who plays each one or null, by side. */
    sides: Record<MapSide, { names: string[]; playerIds: (string | null)[] }>;
    customRoundTypes: { id: number; name: string }[];
    strats: Omit<Strat, 'noteCount'>[];
    notes: (StratNote & { stratId: number })[];
}

export interface GuestTeam {
    team: Pick<Team, 'id' | 'name' | 'createdAt'>;
    members: TeamMember[];
    matches: GuestMatch[];
    opponents: GuestOpponent[];
    events: TeamEvent[];
    eventTypes: TeamEventType[];
    offDays: TeamOffDay[];
    ratings: MapRating[];
    stratbook: GuestStratbook;
    /** The last availability reminder, by the week's Monday ("yyyy-MM-dd"). */
    reminders: Record<string, { sentAt: string; sentBy: string }>;
}

export interface GuestData {
    userId: string;
    account: Account;
    teams: GuestTeam[];
    /** Everyone's availability, by user id. */
    availability: Record<string, MyAvailability>;
    notifications: AppNotification[];
    notificationSettings: NotificationSettings;
    /** The next id for anything new. */
    nextId: number;
}

export const GUEST_USER_ID = 'guest';
export const GUEST_NAME = 'Guest';

/** Mulberry32: a small seeded generator, so the sample team is the same every time. */
function seededRandom(seed: number) {
    let state = seed >>> 0;
    return () => {
        state = (state + 0x6d2b79f5) >>> 0;
        let t = state;
        t = Math.imul(t ^ (t >>> 15), t | 1);
        t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
        return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
}

type Random = () => number;

const between = (random: Random, min: number, max: number) => min + random() * (max - min);
const round1 = (value: number) => Math.round(value * 10) / 10;
const round2 = (value: number) => Math.round(value * 100) / 100;

function shuffle<T>(random: Random, items: T[]): T[] {
    const copy = [...items];
    for (let i = copy.length - 1; i > 0; i--) {
        const j = Math.floor(random() * (i + 1));
        [copy[i], copy[j]] = [copy[j], copy[i]];
    }
    return copy;
}

interface SamplePlayer {
    id: string;
    username: string;
    role: TeamRole;
    /** Free text shown in lineups. */
    position: string;
    /** Kills per round, roughly. */
    kpr: number;
    /** How often this player takes the first duel. */
    entry: number;
}

const PLAYERS: SamplePlayer[] = [
    { id: GUEST_USER_ID, username: GUEST_NAME, role: 'Captain', position: 'IGL', kpr: 0.62, entry: 0.8 },
    { id: 'mika', username: 'mika', role: 'Officer', position: 'AWP', kpr: 0.8, entry: 1.2 },
    { id: 'kenji', username: 'kenji', role: 'Player', position: 'Entry', kpr: 0.74, entry: 2.2 },
    { id: 'yuki', username: 'yuki', role: 'Player', position: 'Support', kpr: 0.6, entry: 0.6 },
    { id: 'ren', username: 'ren', role: 'Player', position: 'Lurker', kpr: 0.7, entry: 0.7 },
    { id: 'sora', username: 'sora', role: 'Player', position: 'Rifler', kpr: 0.66, entry: 1 },
];
const COACH = { id: 'haru', username: 'haru' };

/** Who sat out each finished match, in order; everyone else played. */
const BENCHED = ['sora', 'ren', 'sora', 'yuki', 'sora', 'sora', 'ren', 'sora', 'yuki', 'sora', 'sora', 'ren'];

interface MatchPlan {
    daysAgo: number;
    opponent: string;
    type: MatchKindName;
    tournament?: string;
    maps: [string, number, number][];
    imported?: boolean;
    notes?: string;
}

const FINISHED: MatchPlan[] = [
    { daysAgo: 52, opponent: 'Northwind', type: 'Scrim', maps: [['Mirage', 13, 9]] },
    { daysAgo: 47, opponent: 'Blue Lantern', type: 'Official', tournament: 'Kanto League', maps: [['Inferno', 13, 11], ['Ancient', 8, 13], ['Mirage', 13, 7]], notes: 'Lost the Ancient pistols, won the decider on our pick.' },
    { daysAgo: 43, opponent: 'Iron Owls', type: 'Scrim', maps: [['Nuke', 10, 13]] },
    { daysAgo: 38, opponent: 'Paper Tigers', type: 'Scrim', maps: [['Anubis', 13, 5]] },
    { daysAgo: 33, opponent: 'Red Comet', type: 'Official', tournament: 'Kanto League', maps: [['Ancient', 13, 10], ['Inferno', 13, 8]] },
    { daysAgo: 28, opponent: 'Night Shift', type: 'Scrim', maps: [['Dust2', 11, 13]], notes: 'Try the new B execute again next time.' },
    { daysAgo: 24, opponent: 'Hollow Point', type: 'Scrim', maps: [['Mirage', 13, 6]], imported: true },
    { daysAgo: 19, opponent: 'Glacier', type: 'Official', tournament: 'Kanto League', maps: [['Nuke', 9, 13], ['Mirage', 13, 11], ['Inferno', 10, 13]], imported: true },
    { daysAgo: 14, opponent: 'Northwind', type: 'Scrim', maps: [['Inferno', 13, 4]], imported: true },
    { daysAgo: 10, opponent: 'Static Five', type: 'Scrim', maps: [['Ancient', 13, 11]], imported: true },
    { daysAgo: 6, opponent: 'Blue Lantern', type: 'Official', tournament: 'Kanto League', maps: [['Mirage', 13, 8]], imported: true },
    { daysAgo: 3, opponent: 'Iron Owls', type: 'Scrim', maps: [['Nuke', 13, 10]], imported: true },
];

/** The round-by-round story of one map, consistent with its score: 12 rounds a half, the winner takes the last. */
function playMap(random: Random, mapName: string, our: number, opponent: number, players: SamplePlayer[]): { map: MatchMap; rounds: SampleRound[] } {
    const lowest = Math.max(0, 12 - opponent);
    const highest = Math.min(12, our);
    const ourFirstHalf = Math.min(highest, Math.max(lowest, Math.round((12 * our) / (our + opponent) + between(random, -1.5, 1.5))));
    const opponentFirstHalf = 12 - ourFirstHalf;
    const ourSecondHalf = our - ourFirstHalf;
    const opponentSecondHalf = opponent - opponentFirstHalf;
    const startCt = random() < 0.5;

    const firstHalf = shuffle(random, [...Array<boolean>(ourFirstHalf).fill(true), ...Array<boolean>(opponentFirstHalf).fill(false)]);
    const weWon = our > opponent;
    const restOfSecond = shuffle(random, [
        ...Array<boolean>(ourSecondHalf - (weWon ? 1 : 0)).fill(true),
        ...Array<boolean>(opponentSecondHalf - (weWon ? 0 : 1)).fill(false),
    ]);
    const results = [...firstHalf, ...restOfSecond, weWon];

    const totalEntry = players.reduce((sum, p) => sum + p.entry, 0);
    const pickDuelist = () => {
        let roll = random() * totalEntry;
        for (const player of players) {
            roll -= player.entry;
            if (roll <= 0) return player.id;
        }
        return players[players.length - 1].id;
    };

    const rounds = results.map((ourWin, index): SampleRound => {
        const openingOurs = random() < (ourWin ? 0.7 : 0.32);
        return {
            ourWin,
            ourSideCt: index < 12 ? startCt : !startCt,
            openingOurs,
            ...(openingOurs ? { openingKillUserId: pickDuelist() } : { firstDeathUserId: pickDuelist() }),
        };
    });

    return {
        map: { mapName, ourScore: our, opponentScore: opponent, ourFirstHalf, opponentFirstHalf, ourSecondHalf, opponentSecondHalf },
        rounds,
    };
}

function lineupFor(random: Random, benched: string, rounds: number, roundsWon: number): LineupEntry[] {
    const winShare = rounds === 0 ? 0.5 : roundsWon / rounds;
    const entries = PLAYERS.map((player): LineupEntry => {
        if (player.id === benched) {
            return { userId: player.id, username: player.username, role: player.position, played: false, rating: null };
        }
        const kills = Math.max(1, Math.round(rounds * player.kpr * between(random, 0.75, 1.3)));
        const deaths = Math.max(1, Math.round(rounds * (0.72 - winShare * 0.22) * between(random, 0.85, 1.2)));
        const assists = Math.round(rounds * between(random, 0.1, 0.28));
        const kpr = kills / rounds;
        const dpr = deaths / rounds;
        return {
            userId: player.id,
            username: player.username,
            role: player.position,
            played: true,
            rating: round2(Math.min(1.9, Math.max(0.45, 0.35 + kpr * 1.05 + (0.68 - dpr) * 0.9 + assists / rounds * 0.3))),
            kills,
            deaths,
            assists,
            adr: round1(kpr * 102 + between(random, -8, 10)),
            headshotPercentage: round1(between(random, 34, 61)),
        };
    });
    // Players who played first, as the API sends them.
    return [...entries.filter(e => e.played), ...entries.filter(e => !e.played)];
}

const at = (day: Date, hours: number, minutes = 0) => addMinutes(startOfDay(day), hours * 60 + minutes);

function sampleMatches(random: Random, today: Date): { matches: GuestMatch[]; nextId: number } {
    const matches: GuestMatch[] = [];
    let id = 101;

    FINISHED.forEach((plan, index) => {
        const date = at(addDays(today, -plan.daysAgo), 19, plan.type === 'Official' ? 30 : 0).toISOString();
        const benched = BENCHED[index % BENCHED.length];
        const players = PLAYERS.filter(p => p.id !== benched);
        const played = plan.maps.map(([mapName, our, opponent]) => playMap(random, mapName, our, opponent, players));
        const ourScore = plan.maps.length === 1 ? plan.maps[0][1] > plan.maps[0][2] ? 1 : 0 : plan.maps.filter(([, our, opponent]) => our > opponent).length;
        const opponentScore = plan.maps.length === 1 ? 1 - ourScore : plan.maps.filter(([, our, opponent]) => our < opponent).length;
        const rounds = plan.maps.reduce((sum, [, our, opponent]) => sum + our + opponent, 0);
        const roundsWon = plan.maps.reduce((sum, [, our]) => sum + our, 0);
        const bestOf = plan.maps.length === 1 ? 1 : 3;

        matches.push({
            id: id++,
            opponentName: plan.opponent,
            tournament: plan.tournament,
            scheduledDate: date,
            playedDate: date,
            status: 'Finished',
            type: plan.type,
            finalScore: `${ourScore} - ${opponentScore}`,
            bestOf,
            maps: played.map(p => p.map),
            matchOutcome: ourScore > opponentScore ? 'Win' : ourScore < opponentScore ? 'Loss' : 'Draw',
            notes: plan.notes,
            lineup: lineupFor(random, benched, rounds, roundsWon),
            coaches: plan.type === 'Official' ? [{ userId: COACH.id, displayName: COACH.username, steamId: null }] : [],
            importedMapOrders: plan.imported ? played.map((_, i) => i + 1) : [],
            version: 1,
            ourScore,
            opponentScore,
            rounds: plan.imported ? Object.fromEntries(played.map((p, i) => [i + 1, p.rounds])) : {},
        });
    });

    const upcoming = (daysAhead: number, hours: number, opponent: string, type: MatchKindName, bestOf: number, extra: Partial<GuestMatch> = {}): GuestMatch => ({
        id: id++,
        opponentName: opponent,
        scheduledDate: at(addDays(today, daysAhead), hours).toISOString(),
        status: 'Scheduled',
        type,
        finalScore: null,
        bestOf,
        maps: [],
        matchOutcome: null,
        lineup: [],
        coaches: [],
        importedMapOrders: [],
        version: 1,
        ourScore: 0,
        opponentScore: 0,
        rounds: {},
        ...extra,
    });

    matches.push(
        // Played yesterday, but nobody has entered the result yet.
        upcoming(-1, 20, 'Glacier', 'Scrim', 1),
        upcoming(-8, 20, 'Paper Tigers', 'Scrim', 1, { status: 'Cancelled', notes: 'They could not field five.' }),
        upcoming(2, 19.5, 'Red Comet', 'Official', 3, { tournament: 'Kanto League' }),
        upcoming(5, 20, 'Hollow Point', 'Scrim', 1),
        upcoming(9, 18, 'Kumo Gaming', 'Official', 3, { tournament: 'Spring Cup' }),
    );

    // Newest first, like the API.
    matches.sort((a, b) => b.scheduledDate.localeCompare(a.scheduledDate));
    return { matches, nextId: id };
}

/** The premade types the sample team uses, ids 1 to 7. */
function sampleEventTypes(): TeamEventType[] {
    return [
        { id: 1, name: 'Pracc', color: '#3B82F6', preset: 'Pracc', isLocked: false },
        { id: 2, name: 'Official Match', color: '#E0243F', preset: 'OfficialMatch', isLocked: false },
        { id: 3, name: 'VOD Review', color: '#D9A441', preset: 'VodReview', isLocked: false },
        { id: 4, name: 'Theory', color: '#8B5CF6', preset: 'Theory', isLocked: false },
        { id: 5, name: 'Other', color: '#6E6468', preset: 'Other', isLocked: true },
        { id: 6, name: 'Recorded Match', color: '#06B6D4', preset: 'RecordedMatch', isLocked: false },
        { id: 7, name: 'Scrim', color: '#10B981', preset: 'Scrim', isLocked: false },
    ];
}

function sampleEvents(teamId: number, today: Date, offDay: Date, firstId: number): TeamEvent[] {
    const events: TeamEvent[] = [];
    let id = firstId;
    const thisMonday = startOfWeek(today, { weekStartsOn: 1 });
    const add = (day: Date, title: string, typeId: number, start: [number, number], end: [number, number], description?: string) => {
        if (format(day, 'yyyy-MM-dd') === format(offDay, 'yyyy-MM-dd') && typeId !== 1) return;
        events.push({
            id: id++,
            teamId,
            title,
            description: description ?? null,
            startTime: at(day, start[0], start[1]).toISOString(),
            endTime: at(day, end[0], end[1]).toISOString(),
            eventTypeId: typeId,
            version: 1,
        });
    };
    const reviews = ['Glacier', 'Northwind', 'Blue Lantern', 'Iron Owls', 'Static Five', 'Red Comet', 'Hollow Point'];
    const theory = ['Anti-eco setups', 'Mirage A executes', 'Nuke retakes', 'Inferno banana control', 'Ancient mid', 'Utility for the CT side', 'Late-round calls'];

    for (let week = -3; week <= 3; week++) {
        const monday = addDays(thisMonday, week * 7);
        add(monday, '', 1, [19, 0], [22, 0], 'Two maps against a team from the pracc finder.');
        add(addDays(monday, 1), reviews[(week + 3) % reviews.length], 3, [20, 0], [21, 0], 'Bring notes on your own rounds.');
        add(addDays(monday, 2), '', 1, [19, 0], [22, 0]);
        add(addDays(monday, 3), theory[(week + 3) % theory.length], 4, [20, 0], [21, 30]);
        add(addDays(monday, 4), '', 1, [19, 30], [22, 30]);
    }
    return events;
}

/** Slots from one time to another ("19:30" style hours as numbers, e.g. 19.5), painted on an empty day. */
const free = (from: number, to: number, day: string = EMPTY_DAY) =>
    paintDay(day, Math.round((from * 60) / SLOT_MINUTES), Math.round((to * 60) / SLOT_MINUTES) - 1, true);

/** A usual week, Monday first: each day is a list of [from, to] hours. */
const week = (days: [number, number][][]) => days.map(ranges => ranges.reduce((day, [from, to]) => free(from, to, day), EMPTY_DAY));

function sampleAvailability(today: Date): Record<string, MyAvailability> {
    const timeZone = browserTimeZone();
    const evening: [number, number][] = [[18, 23]];
    const nextThursday = format(addDays(startOfWeek(today, { weekStartsOn: 1 }), 10), 'yyyy-MM-dd');
    return {
        [GUEST_USER_ID]: { timeZone, weekly: week([evening, evening, evening, evening, evening, [[14, 22]], []]), overrides: [] },
        mika: {
            timeZone,
            weekly: week([[[19, 23.5]], [[19, 23.5]], [[19, 23.5]], [[19, 23.5]], [], [[15, 21]], [[15, 21]]]),
            overrides: [{ date: nextThursday, slots: EMPTY_DAY }],
        },
        kenji: { timeZone, weekly: week([[[18.5, 22.5]], [[18.5, 22.5]], [[18.5, 22.5]], [[18.5, 22.5]], [[18.5, 22.5]], [], [[16, 22]]]), overrides: [] },
        yuki: { timeZone, weekly: week([[[19, 23]], [], [[19, 23]], [[19, 23]], [[19, 23]], [[13, 18]], []]), overrides: [] },
        ren: { timeZone, weekly: week([[], [[20, 24]], [[20, 24]], [[20, 24]], [[20, 24]], [[18, 24]], []]), overrides: [] },
        // sora hasn't filled anything in, so the reminder has someone to remind.
        sora: { timeZone: null, weekly: Array<string>(7).fill(EMPTY_DAY), overrides: [] },
        [COACH.id]: { timeZone, weekly: week([[[19, 22]], [[19, 22]], [[19, 22]], [[19, 22]], [[19, 22]], [], []]), overrides: [] },
    };
}

const MAPS = ['Ancient', 'Anubis', 'Dust2', 'Inferno', 'Mirage', 'Nuke', 'Overpass', 'Train', 'Vertigo'];
/** How strong the team is on each map, roughly, for the ratings to scatter around. */
const MAP_STRENGTH: Record<string, number> = { Ancient: 7, Anubis: 6.5, Dust2: 5, Inferno: 7.5, Mirage: 8, Nuke: 6, Overpass: 4, Train: 3.5, Vertigo: 3 };

function sampleRatings(random: Random): MapRating[] {
    const ratings: MapRating[] = [];
    for (const player of [...PLAYERS, { id: COACH.id }]) {
        for (const mapName of MAPS) {
            // The guest has only rated some maps, so there's something left to fill in.
            if (player.id === GUEST_USER_ID && !['Mirage', 'Inferno', 'Ancient'].includes(mapName)) continue;
            for (const side of ['T', 'CT'] as const) {
                const value = MAP_STRENGTH[mapName] + (side === 'CT' ? 0.4 : -0.2) + between(random, -1.5, 1.5);
                ratings.push({ userId: player.id, mapName, side, rating: Math.min(10, Math.max(1, round1(Math.round(value * 2) / 2))) });
            }
        }
    }
    return ratings;
}

function sampleNotifications(teamId: number, teamName: string, today: Date, matches: GuestMatch[]): AppNotification[] {
    const lastResult = matches.find(m => m.status === 'Finished')!;
    const nextOfficial = [...matches].reverse().find(m => m.status === 'Scheduled' && m.type === 'Official' && new Date(m.scheduledDate) > today)!;
    const thisMonday = format(startOfWeek(today, { weekStartsOn: 1 }), 'yyyy-MM-dd');
    return [
        {
            id: 1,
            type: 'LineupAdded',
            teamId,
            teamName,
            data: { matchId: String(nextOfficial.id), opponent: nextOfficial.opponentName, matchType: nextOfficial.type, date: nextOfficial.scheduledDate, by: 'mika' },
            createdAt: addMinutes(today, -95).toISOString(),
            readAt: null,
        },
        {
            id: 2,
            type: 'MatchResult',
            teamId,
            teamName,
            data: { matchId: String(lastResult.id), opponent: lastResult.opponentName, matchType: lastResult.type, date: lastResult.scheduledDate, score: lastResult.finalScore ?? '', outcome: lastResult.matchOutcome ?? '', by: 'mika' },
            createdAt: addMinutes(new Date(lastResult.scheduledDate), 150).toISOString(),
            readAt: null,
        },
        {
            id: 3,
            type: 'AvailabilityReminder',
            teamId,
            teamName,
            data: { weekStart: thisMonday },
            createdAt: addDays(startOfWeek(today, { weekStartsOn: 1 }), -1).toISOString(),
            readAt: addDays(startOfWeek(today, { weekStartsOn: 1 }), -1).toISOString(),
        },
    ];
}

/** A fresh sample team, as of `now`. */
const SCOUTING_NOTES: Record<string, string> = {
    'Blue Lantern': 'They ban Nuke first and always pick Ancient.\nT side on Mirage: slow default, then a late split to A.\nTheir AWP holds connector on CT. Smoke it early.',
    'Iron Owls': 'Strong on Nuke, weak on anti-ecos. Expect an outside rush after a lost pistol.',
};

/** One opponent per name on the matches, which get linked to it. */
function sampleOpponents(matches: GuestMatch[], firstId: number): GuestOpponent[] {
    const names = [...new Set(matches.map(m => m.opponentName))];
    const opponents = names.map((name, index) => ({ id: firstId + index, name, otherNames: [], notes: SCOUTING_NOTES[name] ?? null, version: 0 }));
    for (const match of matches) match.opponentId = opponents.find(o => o.name === match.opponentName)!.id;
    return opponents;
}

/** A side's positions before anyone names or assigns them. */
const DEFAULT_POSITIONS: Record<MapSide, string[]> = {
    T: ['Entry', 'Second', 'Support', 'Lurker', 'AWP'],
    CT: ['A anchor', 'B anchor', 'Rotator', 'Support', 'AWP'],
};

export const defaultSides = (): GuestStratbook['sides'] => ({
    T: { names: [...DEFAULT_POSITIONS.T], playerIds: [null, null, null, null, null] },
    CT: { names: [...DEFAULT_POSITIONS.CT], playerIds: [null, null, null, null, null] },
});

type SampleStrat = [map: string, side: Strat['side'], roundType: string, name: string, positions: (string | null)[], description: string | null, ready: boolean];

const SAMPLE_STRATS: SampleStrat[] = [
    ['Mirage', 'T', 'Pistol', 'Fast B apps', ['First through apps, flash for second', 'Molly bench, follow entry', 'Smoke market window', 'Lurk A ramp for the rotate', 'Mid, watch short'], 'All five buy armour. Hit B at 1:35 with the market smoke landed.', true],
    ['Mirage', 'T', 'Setround', 'Late A split', ['Palace, wait for the smokes', 'Ramp, flash over for palace', 'Jungle smoke from T spawn', 'CT smoke, then connector', 'AWP from mid, cover connector'], 'Default for 50 seconds, take mid control, then split A from palace, ramp and connector.', false],
    ['Mirage', 'T', 'Forcebuy', 'Mid to B short', ['Short, entry with deagle', 'Flash short from window', 'Smoke short from top mid', 'Watch apps alone', 'Follow up short'], null, true],
    ['Mirage', 'CT', 'Setup', 'Standard 2-1-2', ['A site, ticket booth', 'B site anchor', 'Connector, help both sides', 'B short and van', 'AWP window then jungle'], 'Rotate early on a mid smoke, never leave A with one.', true],
    ['Mirage', 'CT', 'Antieco', 'Push apps', ['A site', 'Hold B site', 'Push apps with the shotgun', 'A site, ramp', 'Mid with the AWP'], 'Only when they lost the pistol round. Take apps control in the first 15 seconds.', false],
    ['Inferno', 'T', 'Setround', 'Banana take into B', ['First into car', 'Second, molly dark', 'Smoke CT and coffins', 'Flash over the wall', 'Lurk apartments'], 'Win banana early, then execute B at 1:00 with the full utility.', true],
    ['Inferno', 'CT', 'Setup', 'Stack banana', ['A site pit', 'Banana with the incendiary', 'Banana second', 'Construction', 'AWP arch'], null, false],
];

const SAMPLE_STRAT_NOTES: [strat: number, author: string, text: string][] = [
    [1, 'kenji', 'Can I keep the deagle for this one? Feels faster.'],
    [1, 'mika', 'Fine by me, I will drop you if you lose it.'],
    [2, 'yuki', 'Jungle smoke needs the new lineup since the update.'],
    [4, 'ren', 'Who rotates first when they smoke mid?'],
];

function sampleStratbook(firstId: number, today: Date): GuestStratbook {
    const updatedAt = addDays(today, -3).toISOString();
    const strats = SAMPLE_STRATS.map(([mapName, side, roundType, name, positions, description, ready], index) => ({
        id: firstId + index,
        mapName,
        side,
        roundType,
        name,
        positions,
        description,
        link: index === 0 ? 'https://www.youtube.com/results?search_query=cs2+mirage+b+apps+pistol' : null,
        status: ready ? 'Ready' as const : 'NotReady' as const,
        updatedAt,
        version: 0,
    }));
    const notes = SAMPLE_STRAT_NOTES.map(([strat, author, text], index) => ({
        id: firstId + strats.length + index,
        stratId: firstId + strat - 1,
        authorId: author,
        authorName: author,
        text,
        createdAt: addMinutes(addDays(today, -2), 60 + index * 25).toISOString(),
    }));
    const sides = defaultSides();
    sides.T.playerIds = ['kenji', GUEST_USER_ID, 'yuki', 'ren', 'mika'];
    sides.CT.playerIds = ['yuki', GUEST_USER_ID, 'kenji', 'ren', 'mika'];
    return { sides, customRoundTypes: [], strats, notes };
}

export function createSampleData(now = new Date()): GuestData {
    const random = seededRandom(2026);
    const today = startOfDay(now);
    const teamId = 1;
    const teamName = 'Kitsune Five';
    const createdAt = addDays(today, -70).toISOString();

    const members: TeamMember[] = [
        ...PLAYERS.map((player, index) => ({
            id: player.id,
            username: player.username,
            role: player.role,
            isOwner: player.id === GUEST_USER_ID,
            joinedAt: addDays(today, -70 + index * 2).toISOString(),
            steamId: null,
            steamProfileUrl: null,
            steamVerified: false,
        })),
        { id: COACH.id, username: COACH.username, role: 'Coach', isOwner: false, joinedAt: addDays(today, -60).toISOString(), steamId: null, steamProfileUrl: null, steamVerified: false },
    ];

    const { matches, nextId } = sampleMatches(random, today);
    // An off day next Wednesday: its pracc shows as cancelled on the calendar.
    const offDay = addDays(startOfWeek(today, { weekStartsOn: 1 }), 9);
    const events = sampleEvents(teamId, today, offDay, nextId);
    const opponents = sampleOpponents(matches, nextId + events.length + 1);
    const stratbook = sampleStratbook(nextId + events.length + opponents.length + 1, today);

    return {
        userId: GUEST_USER_ID,
        account: {
            displayName: GUEST_NAME,
            email: null,
            hasPassword: false,
            steam: { steamId: null, profileUrl: null, verified: false },
        },
        teams: [{
            team: { id: teamId, name: teamName, createdAt },
            members,
            matches,
            opponents,
            events,
            eventTypes: sampleEventTypes(),
            offDays: [{ date: format(offDay, 'yyyy-MM-dd'), startTime: offDay.toISOString(), endTime: addDays(offDay, 1).toISOString() }],
            ratings: sampleRatings(random),
            stratbook,
            reminders: {},
        }],
        availability: sampleAvailability(today),
        notifications: sampleNotifications(teamId, teamName, now, matches),
        notificationSettings: { availabilityReminders: true, newSchedule: true, scheduleChanges: true, results: true, lineups: true },
        nextId: nextId + events.length + opponents.length + stratbook.strats.length + stratbook.notes.length + 1,
    };
}
