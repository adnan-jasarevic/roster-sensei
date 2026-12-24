import type { Page, Request, Route } from '@playwright/test';
import type { Account, AdminStats, CalendarFeed, AppNotification, CreatedInvite, InvitePreview, AvailabilityReminderStatus, LineupEntry, LineupPlayer, MapPool, MapRating, MapSide, Match, MyAvailability, Opponent, SteamAccount, Team, TeamAvailability, TeamDashboardData, TeamEvent, TeamEventType, TeamMember, TeamOffDay, TeamPendingInvite, TeamStats, OpeningStats, OpeningSplit, RoundStats, RoundRate, PistolSplit, HalfSplit, NotificationSettings, SaveStratRequest, Strat, StratNote, Stratbook } from '../../src/types';
import { APP_VERSION } from '../../src/lib/changelog';

type Role = 'Captain' | 'Officer' | 'Player' | 'Coach';

export interface MockStratbook {
    /** Position names, and who plays each one by member id, per side. No playerIds: nobody. */
    sides: Record<MapSide, { names: string[]; playerIds?: (string | null)[] }>;
    customRoundTypes: { id: number; name: string }[];
    strats: Strat[];
    /** Notes by strat id. */
    notes: Record<number, StratNote[]>;
}

export interface MockTeam {
    id: number;
    name: string;
    /** The signed-in user's role in this team. */
    role: Role;
    isOwner: boolean;
    members: TeamMember[];
    matches: Match[];
    opponents: Opponent[];
    events: TeamEvent[];
    eventTypes: TeamEventType[];
    offDays: TeamOffDay[];
    mapRatings: MapRating[];
    stratbook: MockStratbook;
    /** Who is free when (UTC half hours), as GET /teams/{id}/availability returns it. */
    availability: TeamAvailability['slots'];
}

/** A day of availability free from start to end ("HH:mm", local to whoever saved it). */
export function freeDay(start: string, end: string) {
    const slot = (time: string) => { const [h, m] = time.split(':').map(Number); return h * 2 + (m >= 30 ? 1 : 0); };
    return Array.from({ length: 48 }, (_, i) => (i >= slot(start) && i < slot(end) ? '1' : '0')).join('');
}

/** Every half hour from start (inclusive) to end (exclusive), with these people free. */
export function freeSlots(start: string, end: string, userIds: string[]): TeamAvailability['slots'] {
    const slots: TeamAvailability['slots'] = [];
    for (let t = new Date(start).getTime(); t < new Date(end).getTime(); t += 30 * 60 * 1000) {
        slots.push({ start: new Date(t).toISOString(), userIds });
    }
    return slots;
}

/** Rating and scoreboard stats as the API returns them: null when not sent. */
const savedStats = (p: Partial<Omit<LineupPlayer, 'role'>>) => ({
    rating: p.rating ?? null,
    kills: p.kills ?? null,
    deaths: p.deaths ?? null,
    assists: p.assists ?? null,
    adr: p.adr ?? null,
    headshotPercentage: p.headshotPercentage ?? null,
});

/** The maps the API's map pool lists, in its order. */
export const MAP_POOL_MAPS = ['Ancient', 'Anubis', 'Dust2', 'Inferno', 'Mirage', 'Nuke', 'Overpass', 'Train', 'Vertigo'];

/** The premade types a new team starts with, ids 1-5 (Other is 5). */
export function defaultEventTypes(): TeamEventType[] {
    return [
        { id: 1, name: 'Pracc', color: '#3b82f6', preset: 'Pracc', isLocked: false },
        { id: 2, name: 'Official Match', color: '#ef4444', preset: 'OfficialMatch', isLocked: false },
        { id: 3, name: 'VOD Review', color: '#a855f7', preset: 'VodReview', isLocked: false },
        { id: 4, name: 'Theory', color: '#22c55e', preset: 'Theory', isLocked: false },
        { id: 5, name: 'Other', color: '#6b7280', preset: 'Other', isLocked: true },
    ];
}

export function teamEvent(id: number, title: string, startTime: string, endTime: string, extra: Partial<TeamEvent> = {}): TeamEvent {
    return { id, teamId: 1, title, description: null, startTime, endTime, eventTypeId: 1, version: 1, ...extra };
}

export interface RecordedRequest {
    method: string;
    path: string;
    body: unknown;
}

type Handler = (request: Request, match: RegExpMatchArray) => Promise<MockResponse | undefined> | MockResponse | undefined;

export interface MockResponse {
    status?: number;
    json?: unknown;
}

/** A response the test releases when it's ready, to hold a request "in flight". */
export interface Deferred {
    release: (response?: MockResponse) => void;
    /** Resolves once the app has sent the request. */
    requested: Promise<void>;
}

export const ME = { id: 'me', username: 'sensei' };

export function member(id: string, role: Role, extra: Partial<TeamMember> = {}): TeamMember {
    return {
        id,
        username: id,
        role,
        isOwner: false,
        joinedAt: '2026-10-01T18:00:00Z',
        ...extra,
    };
}

export function team(id: number, name: string, role: Role = 'Captain', isOwner = true, extra: Partial<MockTeam> = {}): MockTeam {
    return {
        id,
        name,
        role,
        isOwner,
        members: [
            member(ME.id, role, { username: ME.username, isOwner }),
            ...(isOwner ? [] : [member('boss', 'Captain' === role ? 'Officer' : 'Captain', { isOwner: true })]),
            member('kenji', 'Player'),
            member('mika', 'Officer'),
        ],
        matches: [],
        opponents: [],
        events: [],
        eventTypes: defaultEventTypes(),
        offDays: [],
        mapRatings: [],
        stratbook: { sides: defaultSides(), customRoundTypes: [], strats: [], notes: {} },
        availability: [],
        ...extra,
    };
}

export const defaultSides = (): MockStratbook['sides'] => ({
    T: { names: ['Entry', 'Second', 'Support', 'Lurker', 'AWP'] },
    CT: { names: ['A anchor', 'B anchor', 'Rotator', 'Support', 'AWP'] },
});

export function strat(id: number, name: string, extra: Partial<Strat> = {}): Strat {
    return {
        id, name, mapName: 'Ancient', side: 'T', roundType: 'Setround', positions: [null, null, null, null, null],
        description: null, link: null, status: 'NotReady', noteCount: 0, updatedAt: '2026-12-01T18:00:00Z', version: 0, ...extra,
    };
}

export function opponent(id: number, name: string, extra: Partial<Opponent> = {}): Opponent {
    return { id, name, otherNames: [], notes: null, played: 0, wins: 0, losses: 0, draws: 0, recentResults: [], upcoming: [], maps: [], version: 0, ...extra };
}

export function finishedMatch(id: number, opponentName: string, ourScore: number, opponentScore: number, date: string): Match {
    return {
        id,
        opponentName,
        scheduledDate: date,
        playedDate: date,
        status: 'Finished',
        type: 'Official',
        finalScore: `${ourScore} - ${opponentScore}`,
        bestOf: 1,
        maps: [{ mapName: 'Mirage', ourScore, opponentScore }],
        matchOutcome: ourScore > opponentScore ? 'Win' : ourScore < opponentScore ? 'Loss' : 'Draw',
        lineup: [],
        version: 1,
    };
}

/**
 * An in-memory stand-in for the Roster Sensei API. It answers every request to /api the way the
 * real controllers do for the data it holds, records what the app sent, and lets a test replace
 * any endpoint (to fail it, delay it, or hold it until the test says so).
 */
const emptySplit = (): OpeningSplit => ({
    advantageRounds: 0, advantageWins: 0, disadvantageRounds: 0, disadvantageWins: 0,
    advantageWinRatePercentage: null, disadvantageWinRatePercentage: null,
});

export const emptyOpenings = (): OpeningStats => ({
    mapsWithRounds: 0, mapsWithoutRounds: 0, overall: emptySplit(), t: emptySplit(), ct: emptySplit(), maps: [], players: [],
});

const emptyRate = (): RoundRate => ({ rounds: 0, wins: 0, winRatePercentage: null });
const emptyPistolSplit = (): PistolSplit => ({ pistols: emptyRate(), afterWin: emptyRate(), afterLoss: emptyRate() });
const emptyHalfSplit = (): HalfSplit => ({ t: emptyRate(), ct: emptyRate(), both: emptyRate() });

export const emptyRounds = (): RoundStats => ({
    mapsWithRounds: 0,
    mapsWithoutRounds: 0,
    pistols: { all: emptyPistolSplit(), firstHalf: emptyPistolSplit(), secondHalf: emptyPistolSplit(), t: emptyPistolSplit(), ct: emptyPistolSplit() },
    halves: { firstHalf: emptyHalfSplit(), secondHalf: emptyHalfSplit(), overtime: emptyHalfSplit(), all: emptyHalfSplit() },
    maps: [],
});

export class MockApi {
    teams: MockTeam[];
    /** Unused invite links each team has made, by team id, as its managers see them. */
    teamInvites: Record<number, TeamPendingInvite[]> = {};
    /** Invite links someone else made that the signed-in user can open, by token. */
    joinLinks: Record<string, InvitePreview & { team: MockTeam }> = {};
    /** The signed-in user's display name. */
    displayName = ME.username;
    /** The signed-in user's SteamID64. */
    steamId: string | null = '76561198012345678';
    /** Whether that link was made by signing in through Steam (false for old pasted IDs). */
    steamVerified = true;
    /** Public Steam name and avatar the server stored for the account. */
    steamProfile: { personaName: string; avatarUrl: string | null } | null = null;
    /** The email the signed-in user signed up with, if any. */
    email: string | null = null;
    /** Whether the signed-in user can sign in with a password (made with POST /Auth/register). */
    hasPassword = false;
    /** The password POST /Auth/login and POST /Auth/password accept. */
    password = 'correct horse battery';
    /** The SteamID64 the next Steam sign-in proves, as Steam's own check would. */
    steamSignInAs = '76561198012345678';
    /** The signed-in user's own availability. */
    myAvailability: MyAvailability = { timeZone: null, weekly: Array.from({ length: 7 }, () => '0'.repeat(48)), overrides: [] };
    /** The access token a refresh hands out, or null when the refresh cookie is no good (the default). */
    refreshedToken: string | null = null;
    /** What the statistics page shows for rounds after the first kill. */
    openings: OpeningStats = emptyOpenings();
    rounds: RoundStats = emptyRounds();
    /** The bell's notifications, as GET /notifications returns them. */
    notifications: AppNotification[] = [];
    /** GET and PUT /notifications/settings. */
    notificationSettings: NotificationSettings = { availabilityReminders: true, newSchedule: true, scheduleChanges: true, results: true, lineups: true };
    /** The token of the user's calendar link, or null when they have none. */
    calendarToken: string | null = null;
    /** The last manager reminder per team and week ("1:2026-11-09"). */
    availabilityNudges = new Map<string, { sentAt: string; sentBy: string }>();
    readonly requests: RecordedRequest[] = [];
    private readonly overrides: { method: string; pattern: RegExp; handler: Handler }[] = [];
    private nextId = 1000;
    // Calendar import ids each team already has, like the API's ImportKey index.
    private importedIds = new Map<number, Set<string>>();
    /** Linked calendars per team. */
    feeds = new Map<number, CalendarFeed[]>();
    /** What a linked calendar holds when it's linked, by link. A link not here fails like an unreachable one. */
    linkedCalendars = new Map<string, { title: string; startTime: string; endTime: string }[]>();

    constructor(teams: MockTeam[] = [team(1, 'Tokyo Ronin')]) {
        this.teams = teams;
    }

    steamAccount(): SteamAccount {
        return {
            steamId: this.steamId,
            profileUrl: this.steamId ? `https://steamcommunity.com/profiles/${this.steamId}` : null,
            verified: !!this.steamId && this.steamVerified,
            personaName: this.steamId ? this.steamProfile?.personaName ?? null : null,
            avatarUrl: this.steamId ? this.steamProfile?.avatarUrl ?? null : null,
        };
    }

    account(): Account {
        return { displayName: this.displayName, email: this.email, hasPassword: this.hasPassword, steam: this.steamAccount() };
    }

    /** Replaces an endpoint. The newest override wins; return undefined to fall through. */
    on(method: string, pattern: RegExp, handler: Handler) {
        this.overrides.unshift({ method, pattern, handler });
    }

    /** Answers the next matching request only when release() is called. */
    hold(method: string, pattern: RegExp): Deferred {
        let release!: (response?: MockResponse) => void;
        let markRequested!: () => void;
        const requested = new Promise<void>(resolve => { markRequested = resolve; });
        const released = new Promise<MockResponse | undefined>(resolve => { release = resolve; });
        let used = false;
        this.on(method, pattern, async request => {
            if (used) return undefined;
            used = true;
            markRequested();
            return (await released) ?? this.handleDefault(request);
        });
        return { release, requested };
    }

    /** Makes the endpoint fail with the given status until the returned function is called. */
    fail(method: string, pattern: RegExp, status = 500, message?: string) {
        let active = true;
        this.on(method, pattern, () => active ? { status, json: message ? { message } : undefined } : undefined);
        return () => { active = false; };
    }

    /**
     * Plays Steam's sign-in page: sends the browser straight back to the app's return URL with an
     * OpenID reply, or a cancel when `cancel` is set. Returns the URLs Steam was opened with.
     */
    async fakeSteam(page: Page, { cancel = false } = {}) {
        const opened: string[] = [];
        await page.route('https://steamcommunity.com/openid/**', async route => {
            const url = new URL(route.request().url());
            opened.push(url.toString());
            const back = new URL(url.searchParams.get('openid.return_to')!);
            back.searchParams.set('openid.ns', 'http://specs.openid.net/auth/2.0');
            back.searchParams.set('openid.mode', cancel ? 'cancel' : 'id_res');
            if (!cancel) {
                back.searchParams.set('openid.return_to', url.searchParams.get('openid.return_to')!);
                back.searchParams.set('openid.claimed_id', `https://steamcommunity.com/openid/id/${this.steamSignInAs}`);
                back.searchParams.set('openid.sig', 'c2ln');
            }
            await route.fulfill({ status: 302, headers: { location: back.toString() } });
        });
        return opened;
    }

    requestsTo(method: string, pattern: RegExp) {
        return this.requests.filter(r => r.method === method && pattern.test(r.path));
    }

    async install(page: Page, { signedIn = true, showWhatsNew = false } = {}) {
        await page.route(/\/api\//, route => this.route(route));
        if (signedIn) {
            // Only on the first page load, so a test can still see the app remove the token.
            await page.addInitScript(() => {
                if (sessionStorage.getItem('e2e-signed-in')) return;
                sessionStorage.setItem('e2e-signed-in', '1');
                localStorage.setItem('jwt_token', 'test-token');
            });
        }
        if (!showWhatsNew) {
            // Most tests aren't about the "What's new" popup, so it starts as already seen.
            await page.addInitScript(version => {
                if (!localStorage.getItem('rs-seen-version')) localStorage.setItem('rs-seen-version', version);
            }, APP_VERSION);
        }
    }

    private async route(route: Route) {
        const request = route.request();
        const url = new URL(request.url());
        const path = url.pathname.replace(/^\/api/, '') + url.search;
        const method = request.method();
        let body: unknown;
        try {
            body = request.postDataJSON();
        } catch {
            body = request.postData();
        }
        this.requests.push({ method, path, body });

        let response: MockResponse | undefined;
        for (const override of this.overrides) {
            const match = path.match(override.pattern);
            if (override.method === method && match) {
                response = await override.handler(request, match);
                if (response) break;
            }
        }
        response ??= this.handleDefault(request);

        // The page may have moved on (aborted request, closed page); that's fine.
        await route.fulfill({
            status: response.status ?? 200,
            contentType: 'application/json',
            body: response.json === undefined ? '' : JSON.stringify(response.json),
        }).catch(() => undefined);
    }

    /** Players who haven't filled in, worked out like the team availability's hasFilledIn, and the last reminder. */
    private reminderStatus(t: MockTeam, weekStart: string): AvailabilityReminderStatus {
        const meFilledIn = this.myAvailability.weekly.some(d => d.includes('1')) || this.myAvailability.overrides.length > 0;
        const nudge = this.availabilityNudges.get(`${t.id}:${weekStart}`);
        const nextAllowed = nudge ? new Date(new Date(nudge.sentAt).getTime() + 12 * 60 * 60 * 1000) : null;
        const missing = t.members
            .filter(mb => mb.role !== 'Coach' && !(mb.id === ME.id ? meFilledIn : t.availability.some(s => s.userIds.includes(mb.id))))
            .map(mb => ({ userId: mb.id, username: mb.username }));
        return {
            weekStart,
            missing,
            othersMissing: missing.filter(p => p.userId !== ME.id).length,
            lastSentAt: nudge?.sentAt ?? null,
            lastSentBy: nudge?.sentBy ?? null,
            nextAllowedAt: nextAllowed && nextAllowed.getTime() > Date.now() ? nextAllowed.toISOString() : null,
        };
    }

    private teamDto(t: MockTeam): Team {
        return { id: t.id, name: t.name, createdAt: '2026-09-01T12:00:00Z', currentUserRole: t.role, isOwner: t.isOwner };
    }

    private stratbook(t: MockTeam, method: string, rest: string, body: Record<string, unknown> | undefined): MockResponse {
        const book = t.stratbook;
        const presets = ['Setround', 'Forcebuy', 'Pistol', 'Antieco', 'Setup'];
        const stratCount = (name: string) => book.strats.filter(s => s.roundType === name).length;
        const canManage = t.isOwner || t.role !== 'Player';
        let m: RegExpMatchArray | null;

        if (method === 'GET' && rest === '') {
            const side = ({ names, playerIds }: MockStratbook['sides']['T']) => ({
                positions: names,
                players: names.map((_, i) => {
                    const player = t.members.find(x => x.id === playerIds?.[i]);
                    return player ? { userId: player.id, username: player.username } : null;
                }),
            });
            const response: Stratbook = {
                maps: MAP_POOL_MAPS,
                sides: { T: side(book.sides.T), CT: side(book.sides.CT) },
                roundTypes: [
                    ...presets.map(name => ({ id: null, name, custom: false, stratCount: stratCount(name) })),
                    ...book.customRoundTypes.map(type => ({ ...type, custom: true, stratCount: stratCount(type.name) })),
                ],
                strats: book.strats.map(s => ({ ...s, noteCount: book.notes[s.id]?.length ?? 0 })),
                currentUserId: ME.id,
            };
            return { json: response };
        }

        if ((m = rest.match(/^\/strats\/(\d+)\/notes(?:\/(\d+))?$/))) {
            const notes = (book.notes[Number(m[1])] ??= []);
            if (method === 'GET') return { json: notes };
            if (method === 'POST') {
                const note: StratNote = { id: this.nextId++, authorId: ME.id, authorName: ME.username, text: String(body?.text), createdAt: '2026-12-24T12:00:00Z' };
                notes.push(note);
                return { json: note };
            }
            book.notes[Number(m[1])] = notes.filter(n => n.id !== Number(m![2]));
            return { json: { message: 'Note deleted.' } };
        }

        if (!canManage) return { status: 403, json: { message: 'Only the team Owner, Captain, Officers or Coaches can change the stratbook.' } };

        if (method === 'POST' && rest === '/strats') {
            const added = { ...strat(this.nextId++, ''), ...(body as unknown as SaveStratRequest), version: 0 };
            book.strats.push(added);
            return { json: { id: added.id, message: 'Strat added.' } };
        }
        if ((m = rest.match(/^\/strats\/(\d+)$/))) {
            const target = book.strats.find(s => s.id === Number(m![1]));
            if (!target) return { status: 404, json: { message: 'Strat was not found. Someone may have deleted it.' } };
            if (method === 'DELETE') {
                book.strats = book.strats.filter(s => s !== target);
                return { json: { message: 'Strat deleted.' } };
            }
            if (body?.version !== target.version) return { status: 409, json: { message: 'Someone else changed this strat while you were editing it. Close it and open it again to see their changes.' } };
            Object.assign(target, body, { version: target.version + 1 });
            return { json: { message: 'Strat saved.' } };
        }
        if (method === 'PUT' && rest === '/positions') {
            Object.assign(book.sides, body?.sides);
            return { json: { message: 'Positions saved.' } };
        }
        if (method === 'POST' && rest === '/round-types') {
            const name = String(body?.name);
            if ([...presets, ...book.customRoundTypes.map(x => x.name)].some(x => x.toLowerCase() === name.toLowerCase())) {
                return { status: 400, json: { message: "There's already a round type with this name." } };
            }
            book.customRoundTypes.push({ id: this.nextId++, name });
            return { json: { message: 'Round type added.' } };
        }
        if ((m = rest.match(/^\/round-types\/(\d+)$/))) {
            book.customRoundTypes = book.customRoundTypes.filter(x => x.id !== Number(m![1]));
            return { json: { message: 'Round type removed.' } };
        }
        return { status: 404, json: { message: 'Not found.' } };
    }

    private findTeam(id: string | number) {
        return this.teams.find(t => t.id === Number(id));
    }

    private handleDefault(request: Request): MockResponse {
        const url = new URL(request.url());
        const path = url.pathname.replace(/^\/api/, '');
        const method = request.method();
        const body = (() => { try { return request.postDataJSON(); } catch { return undefined; } })();
        let m: RegExpMatchArray | null;

        if (method === 'GET' && path === '/health') {
            return { json: { status: 'Healthy', checks: {} } };
        }

        if (method === 'POST' && path === '/Auth/steam') {
            // The real API checks the return URL's origin and adds a one-time state to it.
            const returnTo = `${String(body?.returnUrl)}?rs_state=STATE`;
            return { json: { redirectUrl: `https://steamcommunity.com/openid/login?openid.mode=checkid_setup&openid.return_to=${encodeURIComponent(returnTo)}` } };
        }

        if (method === 'POST' && path === '/Auth/steam/complete') {
            const parameters = (body?.parameters ?? {}) as Record<string, string>;
            if (parameters['openid.mode'] === 'cancel') return { status: 400, json: { message: 'Steam sign-in was cancelled.' } };
            if (!String(parameters['openid.return_to'] ?? '').includes('rs_state=STATE')) {
                return { status: 400, json: { message: 'This Steam sign-in expired or was already used. Please sign in through Steam again.' } };
            }
            this.steamId = this.steamSignInAs;
            this.steamVerified = true;
            return { json: { username: this.displayName, token: 'test-token' } };
        }

        if (method === 'POST' && path === '/Auth/register') {
            const username = String(body?.username ?? '').trim();
            if (username.toLowerCase() === 'taken') return { status: 409, json: { message: 'Someone else already uses this name. Try another one.' } };
            this.displayName = username;
            this.email = body?.email ?? null;
            this.hasPassword = true;
            this.password = String(body?.password ?? '');
            this.steamId = null;
            return { json: { username, token: 'test-token' } };
        }

        if (method === 'POST' && path === '/Auth/login') {
            const login = String(body?.login ?? '').trim().toLowerCase();
            const known = login === this.displayName.toLowerCase() || (!!this.email && login === this.email.toLowerCase());
            if (!this.hasPassword || !known || body?.password !== this.password) {
                return { status: 401, json: { message: 'Wrong name, email or password.' } };
            }
            return { json: { username: this.displayName, token: 'test-token' } };
        }

        if (method === 'POST' && path === '/Auth/password') {
            if (body?.currentPassword !== this.password) return { status: 400, json: { message: 'Your current password is wrong.' } };
            this.password = String(body?.newPassword ?? '');
            return { json: { username: this.displayName, token: 'new-password-token' } };
        }

        if (method === 'POST' && path === '/Auth/steam/link') {
            const returnTo = `${String(body?.returnUrl)}?rs_state=LINK`;
            return { json: { redirectUrl: `https://steamcommunity.com/openid/login?openid.mode=checkid_setup&openid.return_to=${encodeURIComponent(returnTo)}` } };
        }

        if (method === 'POST' && path === '/Auth/steam/link/complete') {
            const parameters = (body?.parameters ?? {}) as Record<string, string>;
            if (parameters['openid.mode'] === 'cancel') return { status: 400, json: { message: 'Steam sign-in was cancelled.' } };
            if (!String(parameters['openid.return_to'] ?? '').includes('rs_state=LINK')) {
                return { status: 400, json: { message: 'This Steam sign-in expired or was already used. Please sign in through Steam again.' } };
            }
            this.steamId = this.steamSignInAs;
            this.steamVerified = true;
            return { json: this.account() };
        }

        if (method === 'POST' && path === '/Auth/refresh') {
            return this.refreshedToken
                ? { json: { username: ME.username, token: this.refreshedToken } }
                : { status: 401, json: { message: 'Your session has ended. Please log in again.' } };
        }

        if (method === 'POST' && path === '/Auth/logout') return { json: { message: 'Logged out.' } };
        if (method === 'POST' && path === '/Auth/logout-everywhere') return { json: { message: 'Signed out on every device.' } };

        if (method === 'GET' && path === '/Teams/my-teams') return { json: this.teams.map(t => this.teamDto(t)) };

        if (method === 'POST' && path === '/Teams') {
            // Like the API, a new team starts with only the person who made it.
            const created = team(this.nextId++, String(body?.name ?? ''), 'Captain', true, {
                members: [member(ME.id, 'Captain', { username: ME.username, isOwner: true })],
            });
            this.teams.push(created);
            return { json: this.teamDto(created) };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/dashboard$/)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            const finished = t.matches.filter(x => x.status === 'Finished');
            const upcoming = t.matches.filter(x => x.status === 'Scheduled');
            const wins = finished.filter(x => x.matchOutcome === 'Win').length;
            const data: TeamDashboardData = {
                totalMatches: finished.length,
                winRatePercentage: finished.length ? Math.round((wins / finished.length) * 100) : 0,
                totalMembers: t.members.length,
                upcomingMatchesCount: upcoming.length,
                hasMatchesOrEvents: t.matches.length > 0 || t.events.length > 0,
                recentMatches: finished,
                upcomingMatches: upcoming,
            };
            return { json: data };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/members$/))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            if (method === 'GET') return { json: t.members };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/invites$/))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            const manager = t.isOwner || t.role !== 'Player';
            if (!manager) return { status: 403, json: { message: 'Only the team Owner, Captain, Officers or Coaches can manage invites.' } };
            if (method === 'GET') return { json: this.teamInvites[t.id] ?? [] };
            if (method === 'POST') {
                const now = Date.now();
                const created: CreatedInvite = {
                    inviteId: this.nextId++,
                    token: `link-${this.nextId}`.padEnd(43, 'x'),
                    createdAt: new Date(now).toISOString(),
                    expiresAt: new Date(now + 72 * 3_600_000).toISOString(),
                };
                (this.teamInvites[t.id] ??= []).unshift({
                    inviteId: created.inviteId,
                    senderUsername: this.displayName,
                    createdAt: created.createdAt,
                    expiresAt: created.expiresAt,
                });
                return { json: created };
            }
        }

        if ((m = path.match(/^\/Teams\/join\/([^/]+)$/))) {
            const link = this.joinLinks[decodeURIComponent(m[1])];
            if (!link) return { status: 404, json: { message: "This invite link doesn't work anymore." } };
            const alreadyMember = this.teams.some(t => t.id === link.teamId);
            if (method === 'GET') {
                const preview: InvitePreview = { teamId: link.teamId, teamName: link.teamName, senderUsername: link.senderUsername, expiresAt: link.expiresAt, alreadyMember };
                return { json: preview };
            }
            if (method === 'POST') {
                if (alreadyMember) return { status: 409, json: { message: "You're already in this team." } };
                delete this.joinLinks[decodeURIComponent(m[1])];
                this.teams.push(link.team);
                return { json: { teamId: link.teamId, teamName: link.teamName } };
            }
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/invites\/(\d+)$/)) && method === 'DELETE') {
            const list = this.teamInvites[Number(m[1])] ?? [];
            const index = list.findIndex(x => x.inviteId === Number(m![2]));
            if (index < 0) return { status: 404, json: { message: 'This invite link was already used or canceled.' } };
            list.splice(index, 1);
            return { json: { message: 'Invite link canceled.' } };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/members\/([^/]+)$/)) && method === 'DELETE') {
            const t = this.findTeam(m[1]);
            if (t) t.members = t.members.filter(x => x.id !== m![2]);
            return { json: { message: 'Member removed.' } };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/members\/([^/]+)\/role$/)) && method === 'PUT') {
            const t = this.findTeam(m[1]);
            const target = t?.members.find(x => x.id === m![2]);
            if (target) target.role = body?.newRole;
            return { json: { message: 'Role updated.' } };
        }

        if ((m = path.match(/^\/Teams\/(\d+)\/leave$/)) && method === 'POST') {
            this.teams = this.teams.filter(t => t.id !== Number(m![1]));
            return { json: { message: 'You left the team.' } };
        }

        if ((m = path.match(/^\/Teams\/(\d+)$/)) && method === 'DELETE') {
            this.teams = this.teams.filter(t => t.id !== Number(m![1]));
            return { json: { message: 'Team deleted.' } };
        }

        if ((m = path.match(/^\/Opponents\/(\d+)$/)) && method === 'GET') return { json: this.findTeam(m[1])?.opponents ?? [] };

        if ((m = path.match(/^\/Opponents\/(\d+)\/(\d+)(\/merge|\/names\/(\d+))?$/))) {
            const t = this.findTeam(m[1]);
            const target = t?.opponents.find(o => o.id === Number(m![2]));
            if (!t || !target) return { status: 404, json: { message: 'Opponent was not found. It may have been merged with another one.' } };
            if (method === 'PUT') {
                if (body?.version !== target.version) {
                    return { status: 409, json: { message: 'Someone else changed this opponent while you were editing it. Cancel and edit again to see their changes.' } };
                }
                if (body.name !== target.name) target.otherNames.push({ id: this.nextId++, name: target.name });
                Object.assign(target, { name: body.name, notes: body.notes, version: target.version + 1 });
                return { json: { message: 'Opponent saved.' } };
            }
            if (method === 'POST') {
                const into = t.opponents.find(o => o.id === body?.intoOpponentId)!;
                into.otherNames.push({ id: this.nextId++, name: target.name }, ...target.otherNames);
                into.played += target.played;
                into.wins += target.wins;
                into.losses += target.losses;
                t.opponents = t.opponents.filter(o => o !== target);
                return { json: { message: 'Opponents merged.' } };
            }
            if (method === 'DELETE') {
                target.otherNames = target.otherNames.filter(n => n.id !== Number(m![4]));
                return { json: { message: 'Name removed.' } };
            }
        }

        if ((m = path.match(/^\/Matches\/(\d+)\/stats$/)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            const finished = t?.matches.filter(x => x.status === 'Finished') ?? [];
            const stats: TeamStats = { matchesPlayed: finished.length, mapsPlayed: finished.length, maps: [], form: [], openings: this.openings, rounds: this.rounds };
            return { json: stats };
        }

        if ((m = path.match(/^\/Matches\/(\d+)$/))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            if (method === 'GET') return { json: t.matches };
            if (method === 'POST') return { json: { id: this.nextId++ } };
        }

        if ((m = path.match(/^\/Matches\/(\d+)\/(\d+)$/)) && method === 'PUT') {
            const t = this.findTeam(m[1]);
            const target = t?.matches.find(x => x.id === Number(m![2]));
            if (!t || !target) return { status: 404, json: { message: 'Match was not found.' } };
            if (body?.version !== target.version) {
                return { status: 409, json: { message: 'Someone else changed this match while you were editing it. Open it again to see their changes.' } };
            }
            const status = (['Scheduled', undefined, 'Finished', 'Cancelled'] as const)[body.status as number]!;
            const maps = (body.maps ?? []) as Match['maps'];
            const played = maps.filter(x => x.ourScore != null && x.opponentScore != null);
            const [ours, theirs] = played.length === 0
                ? [body.ourScore ?? 0, body.opponentScore ?? 0]
                : played.length === 1 && (body.bestOf ?? 1) === 1
                    ? [played[0].ourScore!, played[0].opponentScore!]
                    : [played.filter(x => x.ourScore! > x.opponentScore!).length, played.filter(x => x.opponentScore! > x.ourScore!).length];
            const lineup: LineupEntry[] = body.lineup
                ? (body.lineup as LineupPlayer[]).map(p => ({
                    userId: p.userId,
                    username: t.members.find(x => x.id === p.userId)?.username ?? target.lineup.find(x => x.userId === p.userId)?.username ?? p.userId,
                    role: p.role ?? null,
                    played: p.played,
                    ...savedStats(p),
                }))
                : target.lineup.map(p => (status === 'Finished' ? p : { ...p, ...savedStats({}) }));
            Object.assign(target, {
                opponentName: body.opponentName,
                tournament: body.tournament,
                scheduledDate: body.scheduledDate,
                playedDate: status === 'Finished' ? body.playedDate : undefined,
                status,
                type: body.type === 1 ? 'Scrim' : 'Official',
                bestOf: body.bestOf,
                maps,
                notes: body.notes,
                // Like the API: no score or outcome until the match is finished.
                finalScore: status === 'Finished' ? `${ours} - ${theirs}` : null,
                matchOutcome: status !== 'Finished' ? null : ours > theirs ? 'Win' : ours < theirs ? 'Loss' : 'Draw',
                lineup,
                version: target.version + 1,
            } satisfies Partial<Match>);
            return { json: target };
        }

        if ((m = path.match(/^\/Matches\/(\d+)\/(\d+)\/lineup$/)) && method === 'PUT') {
            const t = this.findTeam(m[1]);
            const target = t?.matches.find(x => x.id === Number(m![2]));
            if (!t || !target) return { status: 404, json: { message: 'Match was not found.' } };
            const players = (body?.players ?? []) as (Omit<LineupPlayer, 'role'> & { role?: string | null })[];
            const nameOf = (id: string) => t.members.find(x => x.id === id)?.username ?? target.lineup.find(x => x.userId === id)?.username;
            if (players.some(p => !nameOf(p.userId))) {
                return { status: 400, json: { message: 'Every player in the lineup must be a member of the team.' } };
            }
            const lineup: LineupEntry[] = players
                .map(p => ({
                    userId: p.userId,
                    username: nameOf(p.userId)!,
                    role: p.role?.trim() || null,
                    played: p.played,
                    ...savedStats(p),
                }))
                .sort((a, b) => Number(b.played) - Number(a.played));
            target.lineup = lineup;
            target.version++;
            return { json: lineup };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/map-pool$/i)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 403, json: { message: "You don't have access to the map pool of this team." } };
            const pool: MapPool = {
                maps: MAP_POOL_MAPS,
                players: t.members.map(x => ({ userId: x.id, username: x.username })),
                currentUserId: ME.id,
                ratings: t.mapRatings,
            };
            return { json: pool };
        }

        // Like the API, the rating written is always the signed-in user's own.
        if ((m = path.match(/^\/teams\/(\d+)\/map-pool\/([^/]+)\/([^/]+)$/i)) && (method === 'PUT' || method === 'DELETE')) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 403, json: { message: "You don't have access to the map pool of this team." } };
            const side = m[2].toUpperCase() as MapSide;
            const mapName = MAP_POOL_MAPS.find(x => x.toLowerCase() === decodeURIComponent(m![3]).toLowerCase());
            if ((side !== 'T' && side !== 'CT') || !mapName) return { status: 404, json: { message: "That map isn't in the map pool." } };
            const rating = Number(body?.rating);
            if (method === 'PUT' && (!(rating >= 1 && rating <= 10) || Math.round(rating * 10) !== rating * 10)) {
                return { status: 400, json: { errors: { Rating: ['A rating must be from 1 to 10.'] } } };
            }
            const isCell = (r: MapRating) => r.userId === ME.id && r.side === side && r.mapName === mapName;
            t.mapRatings = t.mapRatings.filter(r => !isCell(r));
            if (method === 'DELETE') return { json: { message: 'Rating cleared.' } };
            const saved: MapRating = { userId: ME.id, mapName, side, rating };
            t.mapRatings.push(saved);
            return { json: saved };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/stratbook(\/.*)?$/i))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 403, json: { message: "You don't have access to the stratbook of this team." } };
            return this.stratbook(t, method, m[2] ?? '', body);
        }

        if (path === '/account/data' && method === 'GET') {
            return { json: { exportedAt: '2026-12-10T12:00:00Z', account: { userId: ME.id, username: ME.username, steamId: this.steamId }, teams: [] } };
        }

        if (path === '/account' && method === 'DELETE') {
            return { json: { message: 'Your account was deleted.' } };
        }

        if (path === '/Account' && method === 'GET') {
            return { json: this.account() };
        }

        if (path === '/Account/display-name' && method === 'PUT') {
            const name = String(body?.displayName ?? '').trim();
            if (name.length < 3 || name.length > 32) return { status: 400, json: { errors: { DisplayName: ['A display name must be 3 to 32 characters.'] } } };
            if (name.toLowerCase() === 'taken') return { status: 409, json: { message: 'Someone else already uses this name. Try another one.' } };
            this.displayName = name;
            const me = this.teams.flatMap(t => t.members).filter(x => x.id === ME.id);
            for (const x of me) x.username = name;
            return { json: this.account() };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/events$/i))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            if (method === 'GET') {
                const from = new Date(url.searchParams.get('from') ?? 0);
                const to = new Date(url.searchParams.get('to') ?? 0);
                return { json: t.events.filter(e => new Date(e.startTime) < to && new Date(e.endTime) > from) };
            }
            if (method === 'POST') {
                const created: TeamEvent = { id: this.nextId++, teamId: t.id, title: String(body?.title ?? ''), description: body?.description ?? null, startTime: body?.startTime, endTime: body?.endTime, eventTypeId: body?.eventTypeId, version: 1 };
                t.events.push(created);
                return { json: created };
            }
        }

        if ((m = path.match(/^\/teams\/(\d+)\/calendar-feeds(?:\/(\d+))?(\/sync)?(?:\?(.*))?$/i))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            const feeds = this.feeds.get(t.id) ?? [];
            this.feeds.set(t.id, feeds);
            const feedId = m[2] ? Number(m[2]) : undefined;
            const feed = feeds.find(f => f.id === feedId);
            if (!feedId && m[3] && method === 'POST') return { json: { changed: false } };
            if (!feedId && method === 'GET') return { json: feeds };
            if (!feedId && method === 'POST') {
                const events = this.linkedCalendars.get(String(body?.url ?? ''));
                if (!events) return { status: 400, json: { message: "The calendar wasn't found. The link may have been changed or turned off." } };
                const created: CalendarFeed = { id: this.nextId++, name: body.name, urlHint: new URL(body.url.replace(/^webcal:/, 'https:')).host, eventTypeId: body.eventTypeId, createMatches: body.createMatches, lastSyncedAt: new Date().toISOString(), lastError: null, hasUpcomingEvents: events.length > 0 };
                feeds.push(created);
                for (const e of events) t.events.push({ id: this.nextId++, teamId: t.id, title: e.title, description: null, startTime: e.startTime, endTime: e.endTime, eventTypeId: created.eventTypeId, version: 1, feedId: created.id });
                return { json: created };
            }
            if (!feed) return { status: 404, json: { message: 'That linked calendar was not found.' } };
            if (m[3] && method === 'POST') return { json: feed };
            if (method === 'PUT') {
                Object.assign(feed, { name: body.name, eventTypeId: body.eventTypeId, createMatches: body.createMatches });
                for (const e of t.events) if (e.feedId === feed.id) e.eventTypeId = feed.eventTypeId;
                return { json: feed };
            }
            if (method === 'DELETE') {
                const keep = new URLSearchParams(m[4] ?? '').get('keepEvents') === 'true';
                feeds.splice(feeds.indexOf(feed), 1);
                t.events = keep ? t.events.map(e => (e.feedId === feed.id ? { ...e, feedId: null } : e)) : t.events.filter(e => e.feedId !== feed.id);
                return { json: { message: 'Calendar unlinked.' } };
            }
        }

        if ((m = path.match(/^\/teams\/(\d+)\/events\/import$/i)) && method === 'POST') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            let type = t.eventTypes.find(x => x.preset === 'Imported');
            if (!type) {
                type = { id: this.nextId++, name: 'Imported', color: '#84cc16', preset: 'Imported', isLocked: false };
                t.eventTypes.splice(t.eventTypes.length - 1, 0, type);
            }
            const known = this.importedIds.get(t.id) ?? new Set<string>();
            this.importedIds.set(t.id, known);
            let added = 0;
            let alreadyThere = 0;
            for (const e of (body?.events ?? []) as { sourceId: string; title: string; description: string | null; startTime: string; endTime: string }[]) {
                if (known.has(e.sourceId)) {
                    alreadyThere++;
                    continue;
                }
                known.add(e.sourceId);
                t.events.push({ id: this.nextId++, teamId: t.id, title: e.title, description: e.description, startTime: e.startTime, endTime: e.endTime, eventTypeId: type.id, version: 1 });
                added++;
            }
            return { json: { added, alreadyThere, eventTypeId: type.id, eventTypeName: type.name } };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/events\/(\d+)$/i))) {
            const t = this.findTeam(m[1]);
            const index = t?.events.findIndex(e => e.id === Number(m![2])) ?? -1;
            if (!t || index < 0) return { status: 404, json: { message: 'Event was not found.' } };
            if (method === 'PUT') {
                const current = t.events[index];
                if (body?.version !== current.version) return { status: 409, json: { message: 'Someone else changed this event while you were editing it. Open it again to see their changes.' } };
                const updated: TeamEvent = { ...current, title: String(body?.title ?? ''), description: body?.description ?? null, startTime: body?.startTime, endTime: body?.endTime, eventTypeId: body?.eventTypeId, version: current.version + 1 };
                t.events[index] = updated;
                return { json: updated };
            }
            if (method === 'DELETE') {
                t.events.splice(index, 1);
                return { json: { message: 'Event deleted.' } };
            }
        }

        if ((m = path.match(/^\/teams\/(\d+)\/event-types$/i)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            return { json: { types: t.eventTypes, availablePresets: [] } };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/off-days$/i)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            return { json: t.offDays };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/off-days\/(\d{4}-\d{2}-\d{2})$/i))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            const date = m[2];
            if (method === 'PUT') {
                // Marking a day that is already off is not an error, as in the API.
                const offDay: TeamOffDay = { date, startTime: body?.startTime, endTime: body?.endTime };
                t.offDays = [...t.offDays.filter(d => d.date !== date), offDay];
                return { json: offDay };
            }
            if (method === 'DELETE') {
                if (!t.offDays.some(d => d.date === date)) return { status: 404, json: { message: "That day isn't an off day." } };
                t.offDays = t.offDays.filter(d => d.date !== date);
                return { json: { message: 'The day is no longer an off day.' } };
            }
        }

        if (path === '/availability' && method === 'GET') return { json: this.myAvailability };

        if (path === '/availability/weekly' && method === 'PUT') {
            this.myAvailability = { ...this.myAvailability, timeZone: body?.timeZone, weekly: body?.weekly };
            return { json: this.myAvailability };
        }

        if ((m = path.match(/^\/availability\/days\/(\d{4}-\d{2}-\d{2})$/i))) {
            const date = m[1];
            const others = this.myAvailability.overrides.filter(o => o.date !== date);
            if (method === 'PUT') {
                this.myAvailability = { ...this.myAvailability, timeZone: this.myAvailability.timeZone ?? body?.timeZone, overrides: [...others, { date, slots: body?.slots }] };
                return { json: { date, slots: body?.slots } };
            }
            if (method === 'DELETE') {
                if (others.length === this.myAvailability.overrides.length) return { status: 404, json: { message: 'That day already follows your usual week.' } };
                this.myAvailability = { ...this.myAvailability, overrides: others };
                return { json: { message: 'The day follows your usual week again.' } };
            }
        }

        if ((m = path.match(/^\/teams\/(\d+)\/availability$/i)) && method === 'GET') {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            const from = new Date(url.searchParams.get('from') ?? 0).getTime();
            const to = new Date(url.searchParams.get('to') ?? 0).getTime();
            const slots = t.availability.filter(s => new Date(s.start).getTime() >= from && new Date(s.start).getTime() < to);
            const meFilledIn = this.myAvailability.weekly.some(d => d.includes('1')) || this.myAvailability.overrides.some(o => o.slots.includes('1'));
            const result: TeamAvailability = {
                slotMinutes: 30,
                playersNeeded: 5,
                members: t.members.map(mb => ({
                    userId: mb.id,
                    username: mb.username,
                    role: mb.role,
                    countsTowardsLineup: mb.role !== 'Coach',
                    hasFilledIn: mb.id === ME.id ? meFilledIn : t.availability.some(s => s.userIds.includes(mb.id)),
                })),
                slots,
            };
            return { json: result };
        }

        if ((m = path.match(/^\/teams\/(\d+)\/availability\/reminders$/i))) {
            const t = this.findTeam(m[1]);
            if (!t) return { status: 404, json: { message: 'Team not found.' } };
            if (!t.isOwner && t.role === 'Player') return { status: 403, json: { message: 'Only the Owner, Captain, Officers and Coaches can remind players.' } };
            const weekStart = method === 'GET' ? url.searchParams.get('weekStart') ?? '' : String(body?.weekStart ?? '');
            const status = this.reminderStatus(t, weekStart);
            if (method === 'GET') return { json: status };
            if (method === 'POST') {
                const targets = status.missing.filter(p => p.userId !== ME.id);
                if (targets.length === 0) return { status: 400, json: { message: status.missing.length === 0 ? 'Every player has filled in this week.' : "You're the only player who hasn't filled in this week." } };
                if (status.nextAllowedAt) return { status: 400, json: { message: 'Players were already reminded about this week in the last 12 hours.' } };
                this.availabilityNudges.set(`${t.id}:${weekStart}`, { sentAt: new Date().toISOString(), sentBy: ME.username });
                return { json: { reminded: targets.length, status: this.reminderStatus(t, weekStart) } };
            }
        }

        if (path === '/notifications' && method === 'GET') return { json: this.notifications };
        if (path === '/account/calendar-link' && method === 'GET') {
            return { json: { token: this.calendarToken, createdAt: this.calendarToken ? new Date().toISOString() : null } };
        }
        if (path === '/account/calendar-link' && method === 'POST') {
            this.calendarToken = `calendar-token-${this.nextId++}`;
            return { json: { token: this.calendarToken, createdAt: new Date().toISOString() } };
        }
        if (path === '/account/calendar-link' && method === 'DELETE') {
            this.calendarToken = null;
            return { json: { message: 'Your calendar link is turned off.' } };
        }
        if (path === '/notifications/settings' && method === 'GET') return { json: this.notificationSettings };
        if (path === '/notifications/settings' && method === 'PUT') {
            this.notificationSettings = { ...(body as NotificationSettings) };
            return { json: this.notificationSettings };
        }
        if (path === '/notifications/unread-count' && method === 'GET') return { json: { count: this.notifications.filter(n => !n.readAt).length } };
        if (path === '/notifications/read-all' && method === 'POST') {
            this.notifications = this.notifications.map(n => ({ ...n, readAt: n.readAt ?? new Date().toISOString() }));
            return { json: { message: 'All notifications marked as read.' } };
        }
        if ((m = path.match(/^\/notifications\/(\d+)(\/read)?$/))) {
            const id = Number(m[1]);
            const found = this.notifications.find(n => n.id === id);
            if (!found) return { status: 404, json: { message: 'Notification not found.' } };
            if (method === 'POST' && m[2]) {
                this.notifications = this.notifications.map(n => (n.id === id ? { ...n, readAt: n.readAt ?? new Date().toISOString() } : n));
                return { json: { message: 'Marked as read.' } };
            }
            if (method === 'DELETE' && !m[2]) {
                this.notifications = this.notifications.filter(n => n.id !== id);
                return { json: { message: 'Notification dismissed.' } };
            }
        }

        return { status: 404, json: { message: `No mock for ${method} ${path}` } };
    }
}

/** What GET /admin/stats answers to the admin: 84 days of sign-ups ending 18 December 2026. */
export function adminStats(overrides: Partial<AdminStats> = {}): AdminStats {
    const last = Date.UTC(2026, 11, 18);
    return {
        accounts: 128,
        accountsWithoutDate: 2,
        signUps: Array.from({ length: 84 }, (_, i) => ({
            date: new Date(last - (83 - i) * 86_400_000).toISOString().slice(0, 10),
            count: i < 74 ? 0 : [1, 0, 3, 2, 5, 0, 4, 9, 6, 1][i - 74],
        })),
        teams: 34,
        activeTeams7Days: 9,
        activeTeams30Days: 17,
        demos: 212,
        demos30Days: 48,
        ...overrides,
    };
}
