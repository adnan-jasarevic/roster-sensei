import { AxiosError, AxiosHeaders, CanceledError, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';
import { addDays, format, parseISO } from 'date-fns';
import { EMPTY_DAY, SLOT_MINUTES, weekdayIndex } from '../../lib/availability';
import type {
    AvailabilityReminderStatus,
    CalendarImportResult,
    CreateMatchRequest,
    EventTypePreset,
    EventTypePresetOption,
    ImportedCalendarEvent,
    LineupEntry,
    LineupPlayer,
    Match,
    MatchMap,
    MyAvailability,
    NotificationSettings,
    SaveEventTypeRequest,
    SavePositionsRequest,
    SaveStratRequest,
    SaveTeamEventRequest,
    Stratbook,
    StratSide,
    Team,
    TeamAvailability,
    TeamDashboardData,
    TeamEvent,
    TeamEventTypes,
    TeamRole,
    Opponent,
    UpdateMatchRequest,
    UpdateOpponentRequest,
} from '../../types';
import { isPlaceholderOpponent, opponentKey } from '../../lib/opponents';
import { createSampleData, defaultSides, type GuestData, type GuestMatch, type GuestOpponent, type GuestStratbook, type GuestTeam } from './sample-data';
import { opponentRecord, teamStats } from './guest-stats';
import { isWebLink } from '../../lib/stratbook';

// The API, played in the browser for guest mode. api.ts hands every request here instead of sending it,
// so the pages work unchanged. Reads and changes use the in-memory sample team; features that only work
// with a real account (Steam, invites, demo imports, feedback, ...) answer with a "sign up" message that
// the pages show like any other error.

let data: GuestData | null = null;

/** A fresh sample team: what a guest starts with. */
export function resetGuestData() {
    data = createSampleData();
}

/** Forgets every change, when guest mode ends. */
export function clearGuestData() {
    data = null;
}

class HttpError extends Error {
    readonly status: number;
    constructor(status: number, message: string) {
        super(message);
        this.status = status;
    }
}

const fail = (status: number, message: string): never => {
    throw new HttpError(status, message);
};

/** For what only works with an account: the pages show the message where the request's error goes. */
const needsAccount = (what: string): never => fail(403, `${what} needs an account. Sign up to use it.`);

const MANAGE_FORBIDDEN = 'Only the team Owner, Captain, Officers or Coaches can do this.';

const MATCH_STATUS_NAMES = { 0: 'Scheduled', 2: 'Finished', 3: 'Cancelled' } as const;
const MATCH_KIND_NAMES = { 0: 'Official', 1: 'Scrim' } as const;

const PRESETS: (EventTypePresetOption & { addable: boolean })[] = [
    { preset: 'Pracc', name: 'Pracc', color: '#3B82F6', addable: true },
    { preset: 'OfficialMatch', name: 'Official Match', color: '#E0243F', addable: true },
    { preset: 'Scrim', name: 'Scrim', color: '#10B981', addable: true },
    { preset: 'VodReview', name: 'VOD Review', color: '#D9A441', addable: true },
    { preset: 'RecordedMatch', name: 'Recorded Match', color: '#06B6D4', addable: true },
    { preset: 'Theory', name: 'Theory', color: '#8B5CF6', addable: true },
    { preset: 'Break', name: 'Break', color: '#94A3B8', addable: true },
    { preset: 'Warmup', name: 'Warmup', color: '#F97316', addable: true },
    { preset: 'Meet', name: 'Meet', color: '#EC4899', addable: true },
    { preset: 'Other', name: 'Other', color: '#6E6468', addable: true },
    { preset: 'Imported', name: 'Imported', color: '#84CC16', addable: false },
];
const DEFAULT_PRESETS: EventTypePreset[] = ['Pracc', 'OfficialMatch', 'VodReview', 'Theory', 'Other'];

interface Request {
    method: string;
    path: string;
    params: Record<string, string | undefined>;
    body: unknown;
    args: string[];
    db: GuestData;
}

type Handler = (request: Request) => unknown;

const routes: [method: string, pattern: RegExp, handler: Handler][] = [];
const route = (method: string, path: string, handler: Handler) => {
    // "/teams/:id/events" -> ^/teams/([^/]+)/events$, matched without regard to case like ASP.NET routing.
    const pattern = new RegExp(`^${path.replace(/:[a-z]+/gi, '([^/]+)')}$`, 'i');
    routes.push([method, pattern, handler]);
};

const nextId = (db: GuestData) => db.nextId++;

function findTeam(db: GuestData, id: string): GuestTeam {
    const team = db.teams.find(t => t.team.id === Number(id));
    const me = team?.members.find(m => m.id === db.userId);
    if (!team || !me) return fail(404, 'Team was not found.');
    return team;
}

const me = (db: GuestData, team: GuestTeam) => team.members.find(m => m.id === db.userId)!;

function teamDto(db: GuestData, team: GuestTeam): Team {
    const member = me(db, team);
    return { ...team.team, currentUserRole: member.role, isOwner: member.isOwner };
}

function requireManager(db: GuestData, team: GuestTeam) {
    const member = me(db, team);
    if (!(member.isOwner || member.role !== 'Player')) fail(403, MANAGE_FORBIDDEN);
}

function requireOwner(db: GuestData, team: GuestTeam) {
    if (!me(db, team).isOwner) fail(403, 'Only the team Owner can do this.');
}

const text = (value: unknown) => (typeof value === 'string' ? value.trim() : '');

// ---- Teams -------------------------------------------------------------------------------------------

route('GET', '/teams/my-teams', ({ db }) =>
    db.teams.filter(t => t.members.some(m => m.id === db.userId)).map(t => teamDto(db, t)));

route('POST', '/teams', ({ db, body }) => {
    const name = text((body as { name?: string }).name);
    if (name.length < 3) fail(400, 'The team name needs at least 3 characters.');
    const id = nextId(db);
    const now = new Date().toISOString();
    const team: GuestTeam = {
        team: { id, name, createdAt: now },
        members: [{ id: db.userId, username: db.account.displayName, role: 'Captain', isOwner: true, joinedAt: now, steamId: null, steamProfileUrl: null, steamVerified: false }],
        matches: [],
        opponents: [],
        events: [],
        eventTypes: DEFAULT_PRESETS.map(preset => newEventType(db, preset)),
        offDays: [],
        ratings: [],
        stratbook: { sides: defaultSides(), customRoundTypes: [], strats: [], notes: [] },
        reminders: {},
    };
    db.teams.push(team);
    return teamDto(db, team);
});

route('GET', '/teams/:id/dashboard', ({ db, args }): TeamDashboardData => {
    const team = findTeam(db, args[0]);
    const now = Date.now();
    const finished = team.matches.filter(m => m.status === 'Finished');
    const upcoming = team.matches
        .filter(m => m.status === 'Scheduled' && new Date(m.scheduledDate).getTime() > now)
        .sort((a, b) => a.scheduledDate.localeCompare(b.scheduledDate));
    const recent = [...finished].sort((a, b) => (b.playedDate ?? b.scheduledDate).localeCompare(a.playedDate ?? a.scheduledDate)).slice(0, 5);
    const wins = finished.filter(m => m.matchOutcome === 'Win').length;
    return {
        totalMatches: finished.length,
        winRatePercentage: finished.length === 0 ? 0 : Math.round((wins / finished.length) * 100),
        totalMembers: team.members.length,
        upcomingMatchesCount: upcoming.length,
        hasMatchesOrEvents: team.matches.length > 0 || team.events.length > 0,
        upcomingMatches: upcoming.slice(0, 5).map(m => ({ id: m.id, opponentName: m.opponentName, scheduledDate: m.scheduledDate, status: m.status })),
        recentMatches: recent.map(m => ({
            id: m.id,
            opponentName: m.opponentName,
            scheduledDate: m.scheduledDate,
            playedDate: m.playedDate,
            status: m.status,
            finalScore: m.finalScore,
            matchOutcome: m.matchOutcome,
        })),
    };
});

route('GET', '/teams/:id/members', ({ db, args }) => findTeam(db, args[0]).members);

route('PUT', '/teams/:id/members/:member/role', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireOwner(db, team);
    const member = team.members.find(m => m.id === args[1]) ?? fail(404, 'That member is no longer on the team.');
    const newRole = (body as { newRole: TeamRole }).newRole;
    if (!['Captain', 'Officer', 'Player', 'Coach'].includes(newRole)) fail(400, 'Unknown role.');
    member.role = newRole;
    return { message: `${member.username} is now ${newRole}.` };
});

route('DELETE', '/teams/:id/members/:member', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const member = team.members.find(m => m.id === args[1]) ?? fail(404, 'That member is no longer on the team.');
    if (member.isOwner) fail(400, "The Owner can't be removed from the team.");
    if (member.id === db.userId) fail(400, 'Use "Leave team" to leave it yourself.');
    team.members = team.members.filter(m => m.id !== member.id);
    team.ratings = team.ratings.filter(r => r.userId !== member.id);
    return { message: `${member.username} was removed from the team.` };
});

route('PUT', '/teams/:id/transfer-ownership', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireOwner(db, team);
    const target = team.members.find(m => m.id === (body as { newOwnerId: string }).newOwnerId) ?? fail(404, 'That member is no longer on the team.');
    if (target.role !== 'Officer' && target.role !== 'Coach') fail(400, 'Ownership can only go to an Officer or a Coach.');
    me(db, team).isOwner = false;
    target.isOwner = true;
    return { message: `Ownership transferred to ${target.username}.` };
});

route('POST', '/teams/:id/leave', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    if (me(db, team).isOwner) fail(400, "The Owner can't leave the team. Hand ownership to an Officer or a Coach first, or delete the team.");
    team.members = team.members.filter(m => m.id !== db.userId);
    return { message: `You left ${team.team.name}.` };
});

route('DELETE', '/teams/:id', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireOwner(db, team);
    db.teams = db.teams.filter(t => t !== team);
    return { message: `${team.team.name} was deleted.` };
});

route('GET', '/teams/:id/invites', ({ db, args }) => {
    findTeam(db, args[0]);
    return [];
});
route('POST', '/teams/:id/invites', () => needsAccount('Inviting players'));
route('DELETE', '/teams/:id/invites/:invite', () => fail(404, 'That invite link is already gone.'));
route('GET', '/teams/join/:token', () => needsAccount('Joining a team'));
route('POST', '/teams/join/:token', () => needsAccount('Joining a team'));

// ---- Matches -----------------------------------------------------------------------------------------

function matchDto(match: GuestMatch): Match {
    // The series score and round logs stay in here, like they stay in the database.
    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    const { ourScore, opponentScore, rounds, ...dto } = match;
    return dto;
}

function findMatch(team: GuestTeam, id: string) {
    return team.matches.find(m => m.id === Number(id)) ?? fail(404, 'Match was not found. It may have been removed.');
}

/** A lineup as the API returns it: names from the roster, or the saved name of someone who has left. */
function toLineup(team: GuestTeam, players: LineupPlayer[], previous: LineupEntry[], finished: boolean): LineupEntry[] {
    if (players.length > 10) fail(400, 'A lineup can have at most 10 players.');
    const entries = players.map((p): LineupEntry => {
        const username = team.members.find(m => m.id === p.userId)?.username
            ?? previous.find(e => e.userId === p.userId)?.username
            ?? fail(400, 'Someone in the lineup is no longer on the team.');
        const rated = finished && p.played;
        return {
            userId: p.userId,
            username,
            role: p.role?.trim() || null,
            played: p.played,
            rating: rated ? p.rating ?? null : null,
            kills: rated ? p.kills ?? null : null,
            deaths: rated ? p.deaths ?? null : null,
            assists: rated ? p.assists ?? null : null,
            adr: rated ? p.adr ?? null : null,
            headshotPercentage: rated ? p.headshotPercentage ?? null : null,
        };
    });
    return [...entries.filter(e => e.played), ...entries.filter(e => !e.played)];
}

const sameMap = (a: MatchMap | undefined, b: MatchMap | undefined) =>
    !!a && !!b && a.mapName === b.mapName && a.ourScore === b.ourScore && a.opponentScore === b.opponentScore;

const namesOf = (opponent: GuestOpponent) => [opponent.name, ...opponent.otherNames.map(n => n.name)];

/** The opponent a name means, ignoring case and spaces. */
const opponentNamed = (team: GuestTeam, name: string) =>
    team.opponents.find(o => namesOf(o).some(n => opponentKey(n) === opponentKey(name)));

/** Links a match to the opponent its name means, added when it's new. "TBD" and the like mean nobody. */
function linkOpponent(db: GuestData, team: GuestTeam, match: GuestMatch) {
    if (isPlaceholderOpponent(match.opponentName)) {
        match.opponentId = null;
        return;
    }
    let opponent = opponentNamed(team, match.opponentName);
    if (!opponent) {
        opponent = { id: nextId(db), name: match.opponentName, otherNames: [], notes: null, version: 0 };
        team.opponents.push(opponent);
    }
    match.opponentId = opponent.id;
    match.opponentName = opponent.name;
}

function applyMatch(db: GuestData, team: GuestTeam, match: GuestMatch, request: CreateMatchRequest) {
    const opponentName = text(request.opponentName);
    if (!opponentName) fail(400, "Enter the opponent's name.");
    const status = MATCH_STATUS_NAMES[request.status] ?? fail(400, 'Unknown match status.');
    const finished = status === 'Finished';
    const maps = (request.maps ?? []).map(m => ({ ...m }));

    // Demo round data only stays with a map that kept its name and score.
    const keptOrders = Object.keys(match.rounds).map(Number).filter(order => sameMap(match.maps[order - 1], maps[order - 1]));
    match.rounds = Object.fromEntries(keptOrders.map(order => [order, match.rounds[order]]));
    match.importedMapOrders = (match.importedMapOrders ?? []).filter(order => keptOrders.includes(order));

    match.opponentName = opponentName;
    linkOpponent(db, team, match);
    match.tournament = text(request.tournament) || undefined;
    match.scheduledDate = request.scheduledDate;
    match.playedDate = finished ? request.playedDate ?? request.scheduledDate : undefined;
    match.status = status;
    match.type = MATCH_KIND_NAMES[request.type] ?? 'Scrim';
    match.bestOf = request.bestOf;
    match.maps = maps;
    match.notes = text(request.notes) || undefined;
    match.ourScore = finished ? request.ourScore : 0;
    match.opponentScore = finished ? request.opponentScore : 0;
    match.finalScore = finished ? `${match.ourScore} - ${match.opponentScore}` : null;
    match.matchOutcome = !finished ? null : match.ourScore > match.opponentScore ? 'Win' : match.ourScore < match.opponentScore ? 'Loss' : 'Draw';
    if (request.lineup) match.lineup = toLineup(team, request.lineup, match.lineup, finished);
    else if (!finished) match.lineup = match.lineup.map(entry => ({ ...entry, rating: null, kills: null, deaths: null, assists: null, adr: null, headshotPercentage: null }));
}

route('GET', '/matches/:team', ({ db, args }) =>
    [...findTeam(db, args[0]).matches].sort((a, b) => b.scheduledDate.localeCompare(a.scheduledDate)).map(matchDto));

route('GET', '/matches/:team/stats', ({ db, args, params }) => teamStats(findTeam(db, args[0]).matches, params.type));

route('POST', '/matches/:team', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const match: GuestMatch = {
        id: nextId(db), opponentName: '', scheduledDate: '', status: 'Scheduled', type: 'Scrim', finalScore: null, maps: [], matchOutcome: null,
        lineup: [], coaches: [], importedMapOrders: [], version: 1, ourScore: 0, opponentScore: 0, rounds: {},
    };
    applyMatch(db, team, match, body as CreateMatchRequest);
    team.matches.push(match);
    return matchDto(match);
});

route('PUT', '/matches/:team/:match', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const match = findMatch(team, args[1]);
    const request = body as UpdateMatchRequest;
    if (request.version !== match.version) fail(409, 'Someone else changed this match in the meantime. Open it again to see their changes.');
    applyMatch(db, team, match, request);
    match.version++;
    return matchDto(match);
});

route('PUT', '/matches/:team/:match/lineup', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const match = findMatch(team, args[1]);
    match.lineup = toLineup(team, (body as { players: LineupPlayer[] }).players ?? [], match.lineup, match.status === 'Finished');
    match.version++;
    return match.lineup;
});

// ---- Opponents ---------------------------------------------------------------------------------------

const matchesAgainst = (team: GuestTeam, opponent: GuestOpponent) => team.matches.filter(m => m.opponentId === opponent.id);

const findOpponent = (team: GuestTeam, id: string | number) =>
    team.opponents.find(o => o.id === Number(id)) ?? fail(404, 'Opponent was not found. It may have been merged with another one.');

route('GET', '/opponents/:team', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    const now = new Date();
    return team.opponents
        .filter(o => o.notes !== null || matchesAgainst(team, o).length > 0)
        .sort((a, b) => a.name.localeCompare(b.name))
        .map((o): Opponent => ({ ...o, ...opponentRecord(matchesAgainst(team, o), now) }));
});

route('PUT', '/opponents/:team/:opponent', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const opponent = findOpponent(team, args[1]);
    const request = body as UpdateOpponentRequest;
    if (request.version !== opponent.version) fail(409, 'Someone else changed this opponent while you were editing it. Cancel and edit again to see their changes.');
    const name = text(request.name);
    if (isPlaceholderOpponent(name)) fail(400, "Enter the opponent's name.");
    const taken = opponentNamed(team, name);
    if (taken && taken !== opponent) {
        if (taken.notes !== null || matchesAgainst(team, taken).length > 0) fail(400, 'Another opponent already has this name. Merge the two instead.');
        team.opponents = team.opponents.filter(o => o !== taken);
    }
    if (opponentKey(name) !== opponentKey(opponent.name)) {
        opponent.otherNames = [...opponent.otherNames.filter(n => opponentKey(n.name) !== opponentKey(name)), { id: nextId(db), name: opponent.name }];
    }
    if (name !== opponent.name) {
        for (const match of matchesAgainst(team, opponent)) {
            match.opponentName = name;
            match.version++;
        }
    }
    opponent.name = name;
    opponent.notes = text(request.notes) || null;
    opponent.version++;
    return { message: 'Opponent saved.' };
});

route('POST', '/opponents/:team/:opponent/merge', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const from = findOpponent(team, args[1]);
    const into = findOpponent(team, (body as { intoOpponentId: number }).intoOpponentId);
    if (from === into) fail(400, 'Pick another opponent to merge with.');
    for (const match of matchesAgainst(team, from)) {
        match.opponentId = into.id;
        match.opponentName = into.name;
        match.version++;
    }
    into.otherNames = [...into.otherNames, { id: nextId(db), name: from.name }, ...from.otherNames];
    into.notes = [into.notes, from.notes].filter(Boolean).join('\n\n') || null;
    into.version++;
    team.opponents = team.opponents.filter(o => o !== from);
    return { message: 'Opponents merged.' };
});

route('DELETE', '/opponents/:team/:opponent/names/:name', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const opponent = findOpponent(team, args[1]);
    opponent.otherNames = opponent.otherNames.filter(n => n.id !== Number(args[2]));
    return { message: 'Name removed.' };
});

// Demos are read in the browser, but matching players and saving them happens on the server.
route('GET', '/demoimport/status', () => ({ paused: true, message: 'Importing demos needs an account. Sign up to use it. You can still enter results by hand.' }));
route('POST', '/demoimport/.*', () => needsAccount('Importing demos'));

// ---- Calendar ----------------------------------------------------------------------------------------

const overlaps = (start: string, end: string, params: Request['params']) =>
    (!params.to || new Date(start) < new Date(params.to)) && (!params.from || new Date(end) > new Date(params.from));

function readEvent(team: GuestTeam, body: unknown) {
    const request = body as SaveTeamEventRequest;
    if (!(new Date(request.endTime) > new Date(request.startTime))) fail(400, 'An event has to end after it starts.');
    if (!team.eventTypes.some(t => t.id === request.eventTypeId)) fail(400, 'That event type was removed. Pick another one.');
    const offDay = team.offDays.find(d => new Date(d.startTime) < new Date(request.endTime) && new Date(d.endTime) > new Date(request.startTime));
    if (offDay) fail(400, `${format(parseISO(offDay.date), 'EEEE d MMMM')} is an off day, so no events can be planned on it.`);
    return request;
}

route('GET', '/teams/:id/events', ({ db, args, params }) =>
    findTeam(db, args[0]).events.filter(e => overlaps(e.startTime, e.endTime, params)).sort((a, b) => a.startTime.localeCompare(b.startTime)));

route('POST', '/teams/:id/events', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const request = readEvent(team, body);
    const event: TeamEvent = {
        id: nextId(db),
        teamId: team.team.id,
        title: text(request.title),
        description: text(request.description) || null,
        startTime: request.startTime,
        endTime: request.endTime,
        eventTypeId: request.eventTypeId,
        version: 1,
    };
    team.events.push(event);
    return event;
});

route('PUT', '/teams/:id/events/:event', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const event = team.events.find(e => e.id === Number(args[1])) ?? fail(404, 'Event was not found. It may have been deleted.');
    const request = readEvent(team, body);
    if (request.version !== undefined && request.version !== event.version) fail(409, 'Someone else changed this event in the meantime. Open it again to see their changes.');
    Object.assign(event, {
        title: text(request.title),
        description: text(request.description) || null,
        startTime: request.startTime,
        endTime: request.endTime,
        eventTypeId: request.eventTypeId,
        version: event.version + 1,
    });
    return event;
});

route('DELETE', '/teams/:id/events/:event', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    if (!team.events.some(e => e.id === Number(args[1]))) fail(404, 'Event was not found. It may have been deleted.');
    team.events = team.events.filter(e => e.id !== Number(args[1]));
    return { message: 'Event deleted.' };
});

route('POST', '/teams/:id/events/import', ({ db, args, body }): CalendarImportResult => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    let type = team.eventTypes.find(t => t.preset === 'Imported');
    if (!type) {
        type = newEventType(db, 'Imported');
        team.eventTypes.push(type);
    }
    const events = (body as { events: ImportedCalendarEvent[] }).events ?? [];
    let added = 0;
    let alreadyThere = 0;
    for (const imported of events) {
        const sourceId = `import:${imported.sourceId}`;
        if (team.events.some(e => e.description === sourceId || (e.title === imported.title && e.startTime === imported.startTime))) {
            alreadyThere++;
            continue;
        }
        team.events.push({
            id: nextId(db),
            teamId: team.team.id,
            title: imported.title,
            description: imported.description,
            startTime: imported.startTime,
            endTime: imported.endTime,
            eventTypeId: type.id,
            version: 1,
        });
        added++;
    }
    return { added, alreadyThere, eventTypeId: type.id, eventTypeName: type.name };
});
route('POST', '/teams/:id/events/import-link', () => needsAccount('Keeping a calendar in sync through its link'));

route('GET', '/teams/:id/calendar-feeds', ({ db, args }) => {
    findTeam(db, args[0]);
    return [];
});
route('POST', '/teams/:id/calendar-feeds/sync', () => ({ changed: false }));
route('POST', '/teams/:id/calendar-feeds', () => needsAccount('Linking a calendar'));
route('PUT', '/teams/:id/calendar-feeds/:feed', () => needsAccount('Linking a calendar'));
route('POST', '/teams/:id/calendar-feeds/:feed/sync', () => needsAccount('Linking a calendar'));
route('DELETE', '/teams/:id/calendar-feeds/:feed', () => fail(404, 'That linked calendar is already gone.'));

function newEventType(db: GuestData, preset: EventTypePreset) {
    const info = PRESETS.find(p => p.preset === preset)!;
    return { id: nextId(db), name: info.name, color: info.color, preset, isLocked: preset === 'Other' };
}

route('GET', '/teams/:id/event-types', ({ db, args }): TeamEventTypes => {
    const team = findTeam(db, args[0]);
    const have = new Set(team.eventTypes.map(t => t.preset));
    return {
        types: team.eventTypes,
        // eslint-disable-next-line @typescript-eslint/no-unused-vars
        availablePresets: PRESETS.filter(p => p.addable && !have.has(p.preset)).map(({ addable, ...option }) => option),
    };
});

function checkTypeName(team: GuestTeam, request: SaveEventTypeRequest, exceptId?: number) {
    const name = text(request.name);
    if (!name) fail(400, 'Give the event type a name.');
    if (team.eventTypes.some(t => t.id !== exceptId && t.name.toLowerCase() === name.toLowerCase())) fail(409, `There's already an event type called ${name}.`);
    return name;
}

route('POST', '/teams/:id/event-types/presets/:preset', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const preset = PRESETS.find(p => p.preset.toLowerCase() === args[1].toLowerCase() && p.addable) ?? fail(400, 'Unknown event type.');
    if (team.eventTypes.some(t => t.preset === preset.preset)) fail(409, `${preset.name} is already on the list.`);
    const type = newEventType(db, preset.preset);
    team.eventTypes.push(type);
    return type;
});

route('POST', '/teams/:id/event-types', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const request = body as SaveEventTypeRequest;
    const type = { id: nextId(db), name: checkTypeName(team, request), color: request.color, preset: null, isLocked: false };
    team.eventTypes.push(type);
    return type;
});

route('PUT', '/teams/:id/event-types/:type', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const type = team.eventTypes.find(t => t.id === Number(args[1])) ?? fail(404, 'Event type was not found. It may have just been removed.');
    if (type.isLocked) fail(400, '"Other" can\'t be changed or removed. It\'s where events go when their type is removed.');
    const request = body as SaveEventTypeRequest;
    type.name = checkTypeName(team, request, type.id);
    type.color = request.color;
    return type;
});

function removeTypes(team: GuestTeam, remove: (typeId: number) => boolean) {
    const other = team.eventTypes.find(t => t.isLocked)!;
    for (const event of team.events) if (remove(event.eventTypeId)) event.eventTypeId = other.id;
    team.eventTypes = team.eventTypes.filter(t => t.isLocked || !remove(t.id));
}

route('DELETE', '/teams/:id/event-types/:type', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const type = team.eventTypes.find(t => t.id === Number(args[1])) ?? fail(404, 'Event type was not found. It may have just been removed.');
    if (type.isLocked) fail(400, '"Other" can\'t be changed or removed. It\'s where events go when their type is removed.');
    removeTypes(team, id => id === type.id);
    return { message: `${type.name} removed. Its events are now under Other.` };
});

route('DELETE', '/teams/:id/event-types', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    removeTypes(team, () => true);
    return { message: 'Event types removed. Their events are now under Other.' };
});

route('GET', '/teams/:id/off-days', ({ db, args, params }) =>
    findTeam(db, args[0]).offDays.filter(d => overlaps(d.startTime, d.endTime, params)));

route('PUT', '/teams/:id/off-days/:date', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const { startTime, endTime } = body as { startTime: string; endTime: string };
    const offDay = { date: args[1], startTime, endTime };
    team.offDays = [...team.offDays.filter(d => d.date !== args[1]), offDay];
    return offDay;
});

route('DELETE', '/teams/:id/off-days/:date', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    team.offDays = team.offDays.filter(d => d.date !== args[1]);
    return { message: 'The off day was removed.' };
});

// ---- Availability ------------------------------------------------------------------------------------

const availabilityOf = (db: GuestData, userId: string): MyAvailability =>
    db.availability[userId] ??= { timeZone: null, weekly: Array<string>(7).fill(EMPTY_DAY), overrides: [] };

/** A date's slots for someone: their override for it, or that weekday of their usual week. */
function slotsOn(availability: MyAvailability, date: Date) {
    const key = format(date, 'yyyy-MM-dd');
    return availability.overrides.find(o => o.date === key)?.slots ?? availability.weekly[weekdayIndex(date)] ?? EMPTY_DAY;
}

const hasFilledIn = (availability: MyAvailability) =>
    availability.weekly.some(day => day.includes('1')) || availability.overrides.length > 0;

route('GET', '/availability', ({ db }) => {
    const mine = availabilityOf(db, db.userId);
    const weekAgo = format(addDays(new Date(), -7), 'yyyy-MM-dd');
    return { ...mine, overrides: mine.overrides.filter(o => o.date >= weekAgo) };
});

route('PUT', '/availability/weekly', ({ db, body }) => {
    const { timeZone, weekly } = body as { timeZone: string; weekly: string[] };
    if (weekly?.length !== 7) fail(400, 'Send seven days.');
    const mine = availabilityOf(db, db.userId);
    mine.timeZone = timeZone;
    mine.weekly = weekly;
    return mine;
});

route('PUT', '/availability/days/:date', ({ db, args, body }) => {
    const { timeZone, slots } = body as { timeZone: string; slots: string };
    const mine = availabilityOf(db, db.userId);
    mine.timeZone ??= timeZone;
    mine.overrides = [...mine.overrides.filter(o => o.date !== args[0]), { date: args[0], slots }].sort((a, b) => a.date.localeCompare(b.date));
    return { date: args[0], slots };
});

route('DELETE', '/availability/days/:date', ({ db, args }) => {
    const mine = availabilityOf(db, db.userId);
    mine.overrides = mine.overrides.filter(o => o.date !== args[0]);
    return { message: 'The day is back to your usual week.' };
});

const SLOT_MS = SLOT_MINUTES * 60 * 1000;

route('GET', '/teams/:id/availability', ({ db, args, params }): TeamAvailability => {
    const team = findTeam(db, args[0]);
    // Everyone in the sample team lives in this browser's time zone, so local dates and times line up.
    const from = Math.ceil(new Date(params.from ?? Date.now()).getTime() / SLOT_MS) * SLOT_MS;
    const to = Math.min(new Date(params.to ?? from + 7 * 24 * 3600 * 1000).getTime(), from + 62 * 24 * 3600 * 1000);
    const slots: TeamAvailability['slots'] = [];
    for (let time = from; time < to; time += SLOT_MS) {
        const start = new Date(time);
        const slot = start.getHours() * 2 + Math.floor(start.getMinutes() / SLOT_MINUTES);
        const userIds = team.members.filter(m => slotsOn(availabilityOf(db, m.id), start)[slot] === '1').map(m => m.id);
        if (userIds.length > 0) slots.push({ start: start.toISOString(), userIds });
    }
    return {
        slotMinutes: SLOT_MINUTES,
        playersNeeded: 5,
        members: team.members.map(m => ({
            userId: m.id,
            username: m.username,
            role: m.role,
            countsTowardsLineup: m.role !== 'Coach',
            hasFilledIn: hasFilledIn(availabilityOf(db, m.id)),
        })),
        slots,
    };
});

function reminderStatus(db: GuestData, team: GuestTeam, weekStart: string): AvailabilityReminderStatus {
    const monday = parseISO(weekStart);
    const days = Array.from({ length: 7 }, (_, i) => addDays(monday, i));
    const missing = team.members
        .filter(m => m.role !== 'Coach' && !days.some(day => slotsOn(availabilityOf(db, m.id), day).includes('1')))
        .map(m => ({ userId: m.id, username: m.username }));
    const sent = team.reminders[weekStart];
    const nextAllowed = sent ? new Date(new Date(sent.sentAt).getTime() + 12 * 3600 * 1000) : null;
    return {
        weekStart,
        missing,
        othersMissing: missing.filter(m => m.userId !== db.userId).length,
        lastSentAt: sent?.sentAt ?? null,
        lastSentBy: sent?.sentBy ?? null,
        nextAllowedAt: nextAllowed && nextAllowed.getTime() > Date.now() ? nextAllowed.toISOString() : null,
    };
}

route('GET', '/teams/:id/availability/reminders', ({ db, args, params }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    return reminderStatus(db, team, params.weekStart ?? '');
});

route('POST', '/teams/:id/availability/reminders', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const weekStart = (body as { weekStart: string }).weekStart;
    const before = reminderStatus(db, team, weekStart);
    if (before.othersMissing === 0) fail(400, 'Every other player has filled in this week.');
    if (before.nextAllowedAt) fail(429, 'The team was reminded a moment ago. Try again later.');
    // In guest mode the reminder goes nowhere: the sample players aren't real people.
    team.reminders[weekStart] = { sentAt: new Date().toISOString(), sentBy: db.account.displayName };
    return { reminded: before.othersMissing, status: reminderStatus(db, team, weekStart) };
});

// ---- Map pool ----------------------------------------------------------------------------------------

const MAP_POOL = ['Ancient', 'Anubis', 'Dust2', 'Inferno', 'Mirage', 'Nuke', 'Overpass', 'Train', 'Vertigo'];

route('GET', '/teams/:id/map-pool', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    return {
        maps: MAP_POOL,
        players: team.members.map(m => ({ userId: m.id, username: m.username })),
        currentUserId: db.userId,
        ratings: team.ratings.filter(r => team.members.some(m => m.id === r.userId)),
    };
});

function mapRatingTarget(args: string[]) {
    const side = args[1].toUpperCase() === 'CT' ? 'CT' : args[1].toUpperCase() === 'T' ? 'T' : fail(400, 'Pick T or CT.');
    const mapName = MAP_POOL.find(m => m.toLowerCase() === decodeURIComponent(args[2]).toLowerCase()) ?? fail(400, "That map isn't in the pool.");
    return { side, mapName } as const;
}

route('PUT', '/teams/:id/map-pool/:side/:map', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    const { side, mapName } = mapRatingTarget(args);
    const rating = Number((body as { rating: number }).rating);
    if (!(rating >= 1 && rating <= 10) || Math.round(rating * 10) !== rating * 10) fail(400, 'A rating goes from 1 to 10, with at most one decimal.');
    team.ratings = team.ratings.filter(r => !(r.userId === db.userId && r.mapName === mapName && r.side === side));
    const saved = { userId: db.userId, mapName, side, rating };
    team.ratings.push(saved);
    return saved;
});

route('DELETE', '/teams/:id/map-pool/:side/:map', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    const { side, mapName } = mapRatingTarget(args);
    team.ratings = team.ratings.filter(r => !(r.userId === db.userId && r.mapName === mapName && r.side === side));
    return { message: 'Rating cleared.' };
});

// ---- Stratbook ---------------------------------------------------------------------------------------

const ROUND_TYPE_PRESETS = ['Setround', 'Forcebuy', 'Pistol', 'Antieco', 'Setup'];

const sameName = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();

/** The round type as the team spells it. */
const roundTypeNamed = (team: GuestTeam, name: string) =>
    [...ROUND_TYPE_PRESETS, ...team.stratbook.customRoundTypes.map(t => t.name)].find(t => sameName(t, name));

const findStrat = (team: GuestTeam, id: string) =>
    team.stratbook.strats.find(s => s.id === Number(id)) ?? fail(404, 'Strat was not found. Someone may have deleted it.');

function readStrat(team: GuestTeam, body: unknown) {
    const request = body as SaveStratRequest;
    const name = text(request.name);
    if (!name) fail(400, 'The strat needs a name.');
    const link = text(request.link) || null;
    if (link && !isWebLink(link)) fail(400, 'The link must be a web address starting with http:// or https://.');
    return {
        mapName: MAP_POOL.find(m => m === request.mapName) ?? fail(400, 'Pick a map from the map pool.'),
        side: request.side,
        roundType: roundTypeNamed(team, text(request.roundType)) ?? fail(400, "That round type doesn't exist any more. Pick another one."),
        name,
        positions: Array.from({ length: 5 }, (_, i) => text(request.positions[i]) || null),
        description: text(request.description) || null,
        link,
        status: request.status,
        updatedAt: new Date().toISOString(),
    };
}

route('GET', '/teams/:id/stratbook', ({ db, args }): Stratbook => {
    const { stratbook, members } = findTeam(db, args[0]);
    const stratCount = (name: string) => stratbook.strats.filter(s => sameName(s.roundType, name)).length;
    const side = ({ names, playerIds }: GuestStratbook['sides']['T']): StratSide => ({
        positions: names,
        // Someone who left the team has no position any more.
        players: playerIds.map(id => {
            const member = members.find(m => m.id === id);
            return member ? { userId: member.id, username: member.username } : null;
        }),
    });
    return {
        maps: MAP_POOL,
        sides: { T: side(stratbook.sides.T), CT: side(stratbook.sides.CT) },
        roundTypes: [
            ...ROUND_TYPE_PRESETS.map(name => ({ id: null, name, custom: false, stratCount: stratCount(name) })),
            ...stratbook.customRoundTypes.map(t => ({ ...t, custom: true, stratCount: stratCount(t.name) })),
        ],
        strats: stratbook.strats.map(s => ({ ...s, noteCount: stratbook.notes.filter(n => n.stratId === s.id).length })),
        currentUserId: db.userId,
    };
});

route('POST', '/teams/:id/stratbook/strats', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const strat = { id: nextId(db), ...readStrat(team, body), version: 0 };
    team.stratbook.strats.push(strat);
    return { id: strat.id, message: 'Strat added.' };
});

route('PUT', '/teams/:id/stratbook/strats/:strat', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const strat = findStrat(team, args[1]);
    if ((body as SaveStratRequest).version !== strat.version) fail(409, 'Someone else changed this strat while you were editing it. Close it and open it again to see their changes.');
    Object.assign(strat, readStrat(team, body), { version: strat.version + 1 });
    return { message: 'Strat saved.' };
});

route('DELETE', '/teams/:id/stratbook/strats/:strat', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const strat = findStrat(team, args[1]);
    team.stratbook.strats = team.stratbook.strats.filter(s => s !== strat);
    team.stratbook.notes = team.stratbook.notes.filter(n => n.stratId !== strat.id);
    return { message: 'Strat deleted.' };
});

route('GET', '/teams/:id/stratbook/strats/:strat/notes', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    const strat = findStrat(team, args[1]);
    return team.stratbook.notes
        .filter(n => n.stratId === strat.id)
        // The name comes from the roster, so a guest who changes theirs sees it on their notes too.
        .map(n => ({ ...n, authorName: team.members.find(m => m.id === n.authorId)?.username ?? n.authorName }));
});

route('POST', '/teams/:id/stratbook/strats/:strat/notes', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    const strat = findStrat(team, args[1]);
    const noteText = text((body as { text: string }).text);
    if (!noteText) fail(400, 'Write something first.');
    const note = { id: nextId(db), stratId: strat.id, authorId: db.userId, authorName: me(db, team).username, text: noteText, createdAt: new Date().toISOString() };
    team.stratbook.notes.push(note);
    return note;
});

route('DELETE', '/teams/:id/stratbook/strats/:strat/notes/:note', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    const note = team.stratbook.notes.find(n => n.id === Number(args[2])) ?? fail(404, 'Note was not found. You can only delete your own notes.');
    if (note.authorId !== db.userId) requireManager(db, team);
    team.stratbook.notes = team.stratbook.notes.filter(n => n !== note);
    return { message: 'Note deleted.' };
});

route('PUT', '/teams/:id/stratbook/positions', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const sides = { ...team.stratbook.sides };
    for (const side of ['T', 'CT'] as const) {
        const request = (body as SavePositionsRequest).sides[side];
        if (!request) continue;
        const names = request.names.map(text);
        if (names.length !== 5 || names.some(n => !n)) fail(400, 'Every position needs a name.');
        if (request.playerIds.some(id => id && !team.members.some(m => m.id === id))) fail(400, "One of the players isn't on the team any more. Pick someone else.");
        sides[side] = { names, playerIds: request.playerIds };
    }
    team.stratbook.sides = sides;
    return { message: 'Positions saved.' };
});

route('POST', '/teams/:id/stratbook/round-types', ({ db, args, body }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const name = text((body as { name: string }).name);
    if (!name) fail(400, 'The round type needs a name.');
    if (roundTypeNamed(team, name)) fail(400, "There's already a round type with this name.");
    team.stratbook.customRoundTypes.push({ id: nextId(db), name });
    return { message: 'Round type added.' };
});

route('DELETE', '/teams/:id/stratbook/round-types/:type', ({ db, args }) => {
    const team = findTeam(db, args[0]);
    requireManager(db, team);
    const type = team.stratbook.customRoundTypes.find(t => t.id === Number(args[1])) ?? fail(404, 'That round type is already gone.');
    if (team.stratbook.strats.some(s => sameName(s.roundType, type.name))) fail(400, 'Some strats still use this round type. Give them another type first.');
    team.stratbook.customRoundTypes = team.stratbook.customRoundTypes.filter(t => t !== type);
    return { message: 'Round type removed.' };
});

// ---- Account and notifications -----------------------------------------------------------------------

route('GET', '/account', ({ db }) => db.account);

route('PUT', '/account/display-name', ({ db, body }) => {
    const name = text((body as { displayName: string }).displayName);
    if (name.length < 3 || name.length > 32) fail(400, 'A display name has 3 to 32 characters.');
    db.account.displayName = name;
    // Teammates see the new name everywhere, as with a real account.
    for (const team of db.teams) {
        for (const member of team.members) if (member.id === db.userId) member.username = name;
        for (const match of team.matches) for (const entry of match.lineup) if (entry.userId === db.userId) entry.username = name;
    }
    return db.account;
});

route('GET', '/account/data', () => needsAccount('Downloading your data'));
route('GET', '/account/calendar-link', () => ({ token: null, createdAt: null }));
route('POST', '/account/calendar-link', () => needsAccount('A calendar link for your phone'));
route('DELETE', '/account/calendar-link', () => ({ message: 'Your calendar link is turned off.' }));
route('DELETE', '/account', () => fail(400, "A guest has no account to delete. Use Exit in the guest banner to leave, and everything you changed is forgotten."));

route('GET', '/notifications', ({ db }) => [...db.notifications].sort((a, b) => b.createdAt.localeCompare(a.createdAt)));
route('POST', '/notifications/read-all', ({ db }) => {
    const now = new Date().toISOString();
    for (const n of db.notifications) n.readAt ??= now;
    return { message: 'All read.' };
});
route('POST', '/notifications/:id/read', ({ db, args }) => {
    const notification = db.notifications.find(n => n.id === Number(args[0])) ?? fail(404, 'Notification was not found.');
    notification.readAt ??= new Date().toISOString();
    return { message: 'Read.' };
});
route('DELETE', '/notifications/:id', ({ db, args }) => {
    if (!db.notifications.some(n => n.id === Number(args[0]))) fail(404, 'Notification was not found.');
    db.notifications = db.notifications.filter(n => n.id !== Number(args[0]));
    return { message: 'Dismissed.' };
});
route('GET', '/notifications/settings', ({ db }) => db.notificationSettings);
route('PUT', '/notifications/settings', ({ db, body }) => {
    db.notificationSettings = { ...db.notificationSettings, ...(body as NotificationSettings) };
    return db.notificationSettings;
});

// ---- Only with an account ----------------------------------------------------------------------------

route('POST', '/auth/steam/link', () => needsAccount('Linking Steam'));
route('POST', '/auth/steam/link/complete', () => needsAccount('Linking Steam'));
route('POST', '/auth/password', () => needsAccount('A password'));
route('POST', '/auth/logout-everywhere', () => needsAccount('Signing out on other devices'));
route('POST', '/auth/logout', () => ({ message: 'Signed out.' }));
route('POST', '/auth/.*', () => needsAccount('Signing in'));
route('POST', '/feedback', () => needsAccount('Sending feedback'));
// Admin-only pages and the tester panel: a guest is never an admin, so they stay hidden.
route('GET', '/feedback/admin', () => fail(404, 'Not found.'));
route('GET', '/feedback/inbox', () => fail(403, 'Only the admin can read feedback.'));
route('DELETE', '/feedback/:id', () => fail(403, 'Only the admin can delete feedback.'));
route('GET', '/admin/stats', () => fail(403, 'Only the admin can see these numbers.'));
route('GET', '/master-tester', () => fail(404, 'Not found.'));

// ---- The adapter -------------------------------------------------------------------------------------

/** Long enough to be asynchronous like a real request, too short to notice. */
const LATENCY_MS = 40;

function pathOf(config: InternalAxiosRequestConfig) {
    const url = new URL(config.url ?? '', 'http://guest.invalid/');
    const base = config.baseURL ? new URL(config.baseURL, 'http://guest.invalid/').pathname.replace(/\/$/, '') : '';
    const path = config.url && /^https?:/.test(config.url) && base && url.pathname.startsWith(base) ? url.pathname.slice(base.length) : url.pathname;
    return { path: path.replace(/\/$/, '') || '/', query: url.searchParams };
}

function readBody(raw: unknown): unknown {
    if (typeof raw !== 'string') return raw ?? {};
    try {
        return JSON.parse(raw);
    } catch {
        return {};
    }
}

/** Answers one request from the in-memory data, as an axios adapter. */
export async function handleGuestRequest(config: InternalAxiosRequestConfig): Promise<AxiosResponse> {
    await new Promise(resolve => setTimeout(resolve, LATENCY_MS));
    if (config.signal?.aborted) throw new CanceledError(undefined, undefined, config);

    const method = (config.method ?? 'get').toUpperCase();
    const { path, query } = pathOf(config);
    const params: Record<string, string | undefined> = Object.fromEntries(query.entries());
    for (const [key, value] of Object.entries((config.params ?? {}) as Record<string, unknown>)) {
        if (value !== undefined && value !== null) params[key] = String(value);
    }

    let status = 200;
    let body: unknown;
    try {
        const db = data ?? fail(410, 'Guest mode has ended.');
        const found = routes.find(([m, pattern]) => m === method && pattern.test(path));
        if (!found) fail(404, "This isn't available in guest mode.");
        const [, pattern, handler] = found!;
        const args = (path.match(pattern) ?? []).slice(1).map(decodeURIComponent);
        // Handlers get their own copy of the body, and the pages get their own copy of the data, so a page
        // changing what it got can't change the "server" behind its back.
        body = structuredClone(handler({ method, path, params, body: readBody(config.data), args, db }) ?? null);
    } catch (error) {
        if (!(error instanceof HttpError)) throw error;
        status = error.status;
        body = { message: error.message };
    }

    const response: AxiosResponse = { data: body, status, statusText: String(status), headers: new AxiosHeaders(), config, request: {} };
    if (status >= 400) {
        throw new AxiosError(`Request failed with status code ${status}`, status >= 500 ? AxiosError.ERR_BAD_RESPONSE : AxiosError.ERR_BAD_REQUEST, config, {}, response);
    }
    return response;
}
