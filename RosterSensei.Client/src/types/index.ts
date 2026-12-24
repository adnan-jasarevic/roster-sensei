// types/index.ts

// Response of POST /Auth/steam/complete and /Auth/refresh: the access token and the display name.
export interface LoginResponse {
    username: string;
    token: string;
}

/**
 * A member's role in a team, as the API names it. Matches TeamRole in RosterSensei.Domain.
 * The Owner isn't a role: ownership is the separate `isOwner` flag, and the Owner has a role too.
 */
export type TeamRole = 'Captain' | 'Officer' | 'Player' | 'Coach';

/** Every role the Owner can give a member, in the order the role picker lists them. */
export const TEAM_ROLES: readonly TeamRole[] = ['Player', 'Officer', 'Captain', 'Coach'];

export interface Team {
    id: number;
    name: string;
    createdAt: string;
    currentUserRole: TeamRole;
    isOwner: boolean; // The Owner also has one of the roles above.
}

export interface MatchMap {
    mapName: string;
    ourScore?: number | null;
    opponentScore?: number | null;
    ourFirstHalf?: number | null;
    opponentFirstHalf?: number | null;
    ourSecondHalf?: number | null;
    opponentSecondHalf?: number | null;
}

/** Every endpoint sends match results in this exact form. */
export type MatchOutcome = 'Win' | 'Loss' | 'Draw';

/**
 * Where a match is in its life, as responses name it. Matches MatchStatus in RosterSensei.Domain.
 * Requests send the number instead: see the `MatchStatus` constant below.
 *
 * Editing a match (PUT /Matches/{teamId}/{matchId}) can move it to any other status.
 */
export type MatchStatusName = 'Scheduled' | 'Finished' | 'Cancelled';

/** Official or scrim, as responses name it. Requests send the number: see `MatchKind` below. */
export type MatchKindName = 'Official' | 'Scrim';

export interface Match {
    id: number;
    /** The opponent's record on the Opponents page. Null for a name like "TBD". */
    opponentId?: number | null;
    opponentName: string;
    tournament?: string;
    scheduledDate: string;
    playedDate?: string;
    status: MatchStatusName;
    type: MatchKindName;
    /** "13 - 9" once the match is finished (`hasResult`), null before that. */
    finalScore: string | null;
    bestOf?: number;
    maps: MatchMap[];
    /** The result once the match is finished (`hasResult`), null before that. */
    matchOutcome: MatchOutcome | null;
    notes?: string;
    /** Who was in the lineup, players who played first. Empty when it wasn't recorded. */
    lineup: LineupEntry[];
    /** Who coached. Empty when nobody did, or it wasn't recorded. */
    coaches?: MatchCoachEntry[];
    /** Orders (1, 2, ...) of the maps whose stats came from a demo. */
    importedMapOrders?: number[];
    /** Sent back with an edit, so a save over someone else's newer changes is refused (409). */
    version: number;
}

/** A coach of a match: a team member (userId) or someone from outside the team. */
export interface MatchCoachEntry {
    userId: string | null;
    /** The member's username, or the name entered for a coach from outside the team. */
    displayName: string;
    steamId: string | null;
}

/** A coach sent with a match or a demo import. */
export interface MatchCoachRequest {
    userId?: string;
    name?: string;
    steamId?: string;
}

/** What the browser read from one map's demo: the game's own end-of-match scoreboard. */
export interface DemoSummary {
    parserVersion: string;
    patchVersion: number | null;
    /** SHA-256 of the unpacked demo, lowercase hex. */
    fingerprint: string;
    /** As the demo names it, e.g. "de_mirage". */
    mapName: string;
    rounds: number;
    /** Always two, in no particular order. */
    sides: DemoSide[];
    /** Every round in order, sides as indexes into `sides`. Null when the rounds couldn't be read. */
    roundLog: DemoRound[] | null;
}

export interface DemoRound {
    number: number;
    winner: number;
    ctSide: number;
    /** The side that lost a player first. Null when nobody died. */
    firstDeathSide: number | null;
    firstDeathSteamId?: string;
    openingKillSteamId?: string;
}

export interface DemoSide {
    score: number;
    firstHalf: number;
    secondHalf: number;
    players: DemoPlayer[];
    coaches: { steamId: string; name: string }[];
}

export interface DemoPlayer {
    steamId: string;
    name: string;
    kills: number;
    deaths: number;
    assists: number;
    damage: number;
    headshotKills: number;
}

export interface DemoImportStatus {
    paused: boolean;
    message: string | null;
}

/** The team member a demo player's Steam account belongs to. */
export interface DemoMemberMatch {
    userId: string | null;
    username: string | null;
    suggestedUserId?: string | null;
    suggestedUsername?: string | null;
}

/** What an import would do, from POST /DemoImport/{teamId}/{matchId}/preview. */
export interface DemoImportPreview {
    /** 0 or 1: the side with the most team members. Null when nobody from the team is in the demo. */
    ourSide: number | null;
    /** The map of the match this demo would fill; one past the last map adds a map. */
    mapOrder: number;
    replacesImport: boolean;
    sides: {
        score: number;
        firstHalf: number;
        secondHalf: number;
        /** userId only for verified Steam links; unverified ones come as suggestedUserId. */
        players: (Omit<DemoPlayer, 'damage' | 'headshotKills'> & DemoMemberMatch & { canPlay: boolean; adr: number; headshotPercentage: number })[];
        coaches: ({ steamId: string; name: string } & DemoMemberMatch)[];
    }[];
    /** The saved coaches plus the detected side's coaches. */
    coaches: MatchCoachEntry[];
}

export interface ApplyDemoImportRequest {
    demo: DemoSummary;
    ourSide: number;
    mapOrder: number;
    players: { steamId: string; userId: string | null }[];
    coaches: MatchCoachRequest[];
    version: number;
}

/**
 * Body of POST /DemoImport/{teamId}: a match and the demos of its maps, saved together. With `matchId` the
 * demos go to that scheduled match, which keeps its own opponent, date and type.
 */
export type AddMatchFromDemosRequest = {
    bestOf: number;
    /** One demo per map, in play order. */
    maps: Pick<ApplyDemoImportRequest, 'demo' | 'ourSide' | 'players'>[];
    coaches: MatchCoachRequest[];
} & (
    | { matchId: number; version: number }
    | { opponentName: string; tournament?: string; scheduledDate: string; type: MatchKindValue }
);

/** One player in a match lineup, as the API returns it. */
export interface LineupEntry {
    userId: string;
    username: string;
    /** Free text such as "AWP" or "IGL". Null when not recorded. */
    role: string | null;
    /** False for a substitute who was named but didn't play. */
    played: boolean;
    /** 0.01 to 99.99. Null when not rated; only players who played in a finished match can be. */
    rating: number | null;
    /** Totals for the whole match. Null (or missing) when not recorded. */
    kills?: number | null;
    deaths?: number | null;
    assists?: number | null;
    /** Average damage per round, one decimal. */
    adr?: number | null;
    /** 0 to 100, one decimal. */
    headshotPercentage?: number | null;
}

/** One player sent in a lineup: by the Lineup dialog, or with the result in Add Match. */
export interface LineupPlayer {
    userId: string;
    role?: string;
    played: boolean;
    rating?: number;
    kills?: number;
    deaths?: number;
    assists?: number;
    adr?: number;
    headshotPercentage?: number;
}

/** Body of PUT /Matches/{teamId}/{matchId}/lineup. Replaces the whole lineup; an empty list clears it. */
export interface SetLineupRequest {
    players: LineupPlayer[];
}

/** Limits enforced by SetMatchLineupDtoValidator. */
export const LINEUP_MAX_PLAYERS = 10;
export const LINEUP_MAX_ROLE_LENGTH = 30;

/** The signed-in user's own account, from GET /Account. */
export interface Account {
    /** The name teammates see. Starts as the Steam name, or the name picked at sign-up. */
    displayName: string;
    /** The email given at sign-up, or null. Only used to sign in. */
    email: string | null;
    /** True when the account can sign in with a password. */
    hasPassword: boolean;
    steam: SteamAccount;
}

/** Limits enforced by ChangeDisplayNameDtoValidator. */
export const DISPLAY_NAME_MIN_LENGTH = 3;
export const DISPLAY_NAME_MAX_LENGTH = 32;

/** Limits enforced by the password validators (PasswordRules on the server). */
export const PASSWORD_MIN_LENGTH = 10;
export const PASSWORD_MAX_LENGTH = 128;

/** The user's Steam account. steamId and profileUrl are null when no Steam account is linked. */
export interface SteamAccount {
    steamId: string | null;
    profileUrl: string | null;
    /** True when proven by signing in through Steam. */
    verified: boolean;
    /** Public Steam name and avatar, when Steam answered the server's lookup. */
    personaName?: string | null;
    avatarUrl?: string | null;
}

/** POST /Auth/steam: the Steam page to send the browser to. */
export interface SteamSignInStarted {
    redirectUrl: string;
}

export interface MatchResponse {
    id: number;
    opponentName: string;
    scheduledDate: string;
    playedDate?: string;
    status: MatchStatusName;
    /** Null until the match is finished. */
    finalScore?: string | null;
    matchOutcome?: MatchOutcome | null;
}

export interface TeamDashboardData {
    totalMatches: number;
    winRatePercentage: number;
    totalMembers: number;
    upcomingMatchesCount: number;
    /** True once the team has any match, in any status, or any calendar event. */
    hasMatchesOrEvents: boolean;
    recentMatches: MatchResponse[];
    upcomingMatches: MatchResponse[];
}

export interface TeamMember {
    id: string;
    username: string;
    role: TeamRole;
    isOwner: boolean;
    joinedAt: string;
    /** SteamID64 and profile link of the member's linked Steam account, or null. */
    steamId?: string | null;
    steamProfileUrl?: string | null;
    /** True when the member proved the Steam account is theirs by signing in through Steam. */
    steamVerified?: boolean;
    /** Public Steam name and avatar, when Steam answered the server's lookup. */
    steamPersonaName?: string | null;
    steamAvatarUrl?: string | null;
}

/** A new invite link, from POST /Teams/{teamId}/invites. The token is only ever sent this once. */
export interface CreatedInvite {
    inviteId: number;
    token: string;
    createdAt: string;
    expiresAt: string;
}

/** A team's unused invite link, from GET /Teams/{teamId}/invites (Owner, Captain, Officers and Coaches only). */
export interface TeamPendingInvite {
    inviteId: number;
    senderUsername: string;
    createdAt: string;
    expiresAt: string;
}

/** What an invite link is for, from GET /Teams/join/{token}. */
export interface InvitePreview {
    teamId: number;
    teamName: string;
    senderUsername: string;
    expiresAt: string;
    alreadyMember: boolean;
}

/** POST /Teams/join/{token}: the team just joined. */
export interface JoinedTeam {
    teamId: number;
    teamName: string;
}

/** The link to send a player: this site's join page for the token. */
export const inviteLink = (token: string) => `${window.location.origin}/join/${token}`;

/** Matches NotificationType in RosterSensei.Domain. */
export type NotificationType =
    | 'AvailabilityReminder'
    | 'AvailabilityNudge'
    | 'EventScheduled'
    | 'EventMoved'
    | 'EventCancelled'
    | 'MatchScheduled'
    | 'MatchMoved'
    | 'MatchCancelled'
    | 'MatchResult'
    | 'LineupAdded';

/** A notification in the bell, from GET /notifications. */
export interface AppNotification {
    id: number;
    /** A type this client doesn't know yet is left out of the bell. */
    type: NotificationType | (string & {});
    teamId: number | null;
    teamName: string | null;
    /**
     * Details for the wording. Reminders: `weekStart` ("2026-11-30") and, for a manager's, `sentBy`.
     * Events: `eventId`, `title`, `start`, `end`, `previousStart` when moved. Matches: `matchId`, `opponent`,
     * `matchType`, `date`, `previousDate` when moved, `score` and `outcome` for a result. Times are UTC.
     * `by` is whoever made the change.
     */
    data: Record<string, string>;
    createdAt: string;
    /** Null while unread. */
    readAt: string | null;
}

/** GET and POST /account/calendar-link: the user's private calendar link. Token is null when there is none. */
export interface CalendarSubscription {
    token: string | null;
    createdAt: string | null;
}

/** GET and PUT /notifications/settings: which kinds of notifications the user gets. All on by default. */
export interface NotificationSettings {
    availabilityReminders: boolean;
    newSchedule: boolean;
    scheduleChanges: boolean;
    results: boolean;
    lineups: boolean;
}

/** GET /teams/{id}/availability/reminders, for managers. */
export interface AvailabilityReminderStatus {
    weekStart: string;
    /** Players (not coaches) who haven't filled in the week. */
    missing: { userId: string; username: string }[];
    /** How many of them a reminder would go to: nobody reminds themselves. */
    othersMissing: number;
    lastSentAt: string | null;
    lastSentBy: string | null;
    /** Null when a reminder can be sent now. */
    nextAllowedAt: string | null;
}

export interface AvailabilityRemindersSent {
    reminded: number;
    status: AvailabilityReminderStatus;
}


// Numeric values match the MatchStatus enum in RosterSensei.Domain. 1 was "Live", which was removed.
export const MatchStatus = {
    Scheduled: 0,
    Finished: 2,
    Cancelled: 3,
} as const;

export type MatchStatusValue = typeof MatchStatus[keyof typeof MatchStatus];

// Numeric values match the MatchKind enum in RosterSensei.Domain.
export const MatchKind = {
    Official: 0,
    Scrim: 1,
} as const;

export type MatchKindValue = typeof MatchKind[keyof typeof MatchKind];

export interface CreateMatchRequest {
    opponentName: string;
    tournament?: string;
    scheduledDate: string;
    playedDate?: string;
    status: MatchStatusValue;
    type: MatchKindValue;
    ourScore: number;
    opponentScore: number;
    bestOf?: number;
    maps: MatchMap[];
    notes?: string;
    /** Who played, with optional ratings. Ratings only when the status is Finished. On an edit, leaving it out keeps the lineup. */
    lineup?: LineupPlayer[];
}

/** Body of PUT /Matches/{teamId}/{matchId}: the whole match, with the version the edit started from. */
export interface UpdateMatchRequest extends CreateMatchRequest {
    version: number;
}

/** The premade types, by the name the API uses. Matches EventTypePreset in RosterSensei.Domain. */
export type EventTypePreset =
    | 'Pracc' | 'OfficialMatch' | 'Scrim' | 'VodReview' | 'RecordedMatch'
    | 'Theory' | 'Break' | 'Warmup' | 'Meet' | 'Other' | 'Imported';

/** One of the team's own event types. */
export interface TeamEventType {
    id: number;
    name: string;
    /** "#RRGGBB" */
    color: string;
    /** The premade type it was made from (kept when renamed), or null for a custom type. */
    preset: EventTypePreset | null;
    /** True for "Other", which can't be changed or removed. */
    isLocked: boolean;
}

export interface EventTypePresetOption {
    preset: EventTypePreset;
    name: string;
    color: string;
}

export interface TeamEventTypes {
    types: TeamEventType[];
    /** Premade types the team doesn't have right now. */
    availablePresets: EventTypePresetOption[];
}

/** One event read from a calendar file, as POST /teams/{teamId}/events/import takes it. */
export interface ImportedCalendarEvent {
    sourceId: string;
    title: string;
    description: string | null;
    startTime: string;
    endTime: string;
}

/** What one batch of a calendar import saved. */
export interface CalendarImportResult {
    added: number;
    /** Already on the calendar from an earlier import of the same file. */
    alreadyThere: number;
    eventTypeId: number;
    eventTypeName: string;
}

/** A calendar kept in sync through its link. The link itself never comes back from the API. */
export interface CalendarFeed {
    id: number;
    name: string;
    /** The link's host, such as pracc.com. */
    urlHint: string;
    eventTypeId: number;
    createMatches: boolean;
    lastSyncedAt: string | null;
    lastError: string | null;
    /** False when the link works but holds nothing that's still to come. */
    hasUpcomingEvents: boolean;
}

export interface SaveCalendarFeedRequest {
    name: string;
    /** Required when linking; left out when editing keeps the current link. */
    url?: string;
    eventTypeId: number;
    createMatches: boolean;
    timeZone: string;
}

export interface SaveEventTypeRequest {
    name: string;
    color: string;
}

/** A day with no play. Events on it show as cancelled; no new ones can be added. */
export interface TeamOffDay {
    /** "yyyy-MM-dd" */
    date: string;
    startTime: string;
    endTime: string;
}

/**
 * One day of availability: 48 characters, one per half hour from local midnight, '1' free and '0' not.
 */
export type DaySlots = string;

/** The signed-in user's own availability, in their saved time zone. */
export interface MyAvailability {
    /** IANA time zone, or null until anything has been saved. */
    timeZone: string | null;
    /** Seven days, Monday first. */
    weekly: DaySlots[];
    /** Dates that differ from the usual week, from a week ago onwards. */
    overrides: { date: string; slots: DaySlots }[];
}

export interface TeamAvailabilityMember {
    userId: string;
    username: string;
    role: TeamRole;
    /** False for Coaches: they don't play, so they never count towards the five. */
    countsTowardsLineup: boolean;
    hasFilledIn: boolean;
}

export interface TeamAvailability {
    slotMinutes: number;
    /** How many players must be free for a time to count as a lineup. */
    playersNeeded: number;
    members: TeamAvailabilityMember[];
    /** Half hours with at least one person free, in time order. `start` is UTC. */
    slots: { start: string; userIds: string[] }[];
}

export interface TeamEvent {
    id: number;
    teamId: number;
    title: string;
    description?: string | null;
    startTime: string;
    endTime: string;
    eventTypeId: number;
    /** Goes up on every edit; sent back when saving so a newer edit isn't overwritten. */
    version: number;
    /** Set while the event is kept in sync with a linked calendar; it can only be changed there. */
    feedId?: number | null;
}

export interface SaveTeamEventRequest {
    title: string;
    description?: string;
    startTime: string;
    endTime: string;
    eventTypeId: number;
    /** Required when editing: the version of the event the edit started from. */
    version?: number;
}

export interface MapStats {
    mapName: string;
    played: number;
    wins: number;
    losses: number;
    draws: number;
    roundsWon: number;
    roundsLost: number;
    winRatePercentage: number;
}

/** A team we play against, with our record against them. */
export interface Opponent {
    id: number;
    name: string;
    /** Other names that mean this opponent, e.g. "NAVI" for "Natus Vincere". */
    otherNames: { id: number; name: string }[];
    notes: string | null;
    /** Finished matches against them. */
    played: number;
    wins: number;
    losses: number;
    draws: number;
    /** The last few results, newest first. */
    recentResults: OpponentResult[];
    /** Scheduled matches still ahead, soonest first. */
    upcoming: OpponentUpcomingMatch[];
    maps: MapStats[];
    /** Sent back with an edit, so a save over someone else's newer changes is refused (409). */
    version: number;
}

export interface OpponentUpcomingMatch {
    matchId: number;
    date: string;
    type: MatchKindName;
    tournament?: string | null;
}

export interface OpponentResult extends OpponentUpcomingMatch {
    finalScore: string;
    matchOutcome: MatchOutcome;
}

export interface UpdateOpponentRequest {
    name: string;
    notes: string | null;
    version: number;
}

export interface FormPoint {
    matchId: number;
    date: string;
    opponentName: string;
    matchOutcome: MatchOutcome;
    winRatePercentage: number;
}

export interface TeamStats {
    matchesPlayed: number;
    mapsPlayed: number;
    maps: MapStats[];
    form: FormPoint[];
    openings: OpeningStats;
    rounds: RoundStats;
}

/** Rounds after the first kill: 5v4 when we got it, 4v5 when we lost a player first. */
export interface OpeningSplit {
    advantageRounds: number;
    advantageWins: number;
    disadvantageRounds: number;
    disadvantageWins: number;
    advantageWinRatePercentage: number | null;
    disadvantageWinRatePercentage: number | null;
}

export interface OpeningSides {
    overall: OpeningSplit;
    t: OpeningSplit;
    ct: OpeningSplit;
}

export interface OpeningStats extends OpeningSides {
    /** Imported maps with round data, and ones read before round data existed. */
    mapsWithRounds: number;
    mapsWithoutRounds: number;
    maps: (OpeningSides & { mapName: string })[];
    players: PlayerOpeningStats[];
}

/** Rounds won out of rounds played. The rate is null when there are none. */
export interface RoundRate {
    rounds: number;
    wins: number;
    winRatePercentage: number | null;
}

/** Pistol rounds, and the round right after a won and a lost pistol. */
export interface PistolSplit {
    pistols: RoundRate;
    afterWin: RoundRate;
    afterLoss: RoundRate;
}

export interface PistolStats {
    all: PistolSplit;
    firstHalf: PistolSplit;
    secondHalf: PistolSplit;
    t: PistolSplit;
    ct: PistolSplit;
}

export interface HalfSplit {
    t: RoundRate;
    ct: RoundRate;
    both: RoundRate;
}

export interface HalfStats {
    firstHalf: HalfSplit;
    secondHalf: HalfSplit;
    overtime: HalfSplit;
    all: HalfSplit;
}

export interface RoundStats {
    /** Imported maps with round data, and ones read before round data existed. */
    mapsWithRounds: number;
    mapsWithoutRounds: number;
    pistols: PistolStats;
    halves: HalfStats;
    maps: { mapName: string; pistols: PistolStats; halves: HalfStats }[];
}

export interface PlayerOpeningStats {
    userId: string;
    username: string;
    rounds: number;
    openingKills: number;
    firstDeaths: number;
    openingSuccessPercentage: number | null;
}

// Everyone but Players (and the Owner, whatever their role) can invite and manage matches and the calendar.
export const canManageTeam = (team?: Team) =>
    !!team && (team.isOwner || team.currentUserRole === 'Captain' || team.currentUserRole === 'Officer' || team.currentUserRole === 'Coach');

// How the user's place in a team is shown, for example "Owner, Captain".
export const roleLabel = (team: Team) => team.isOwner ? `Owner, ${team.currentUserRole}` : team.currentUserRole;

// Ownership goes only to an Officer or a Coach, as in the API.
export const canReceiveOwnership = (member: TeamMember) =>
    !member.isOwner && (member.role === 'Officer' || member.role === 'Coach');

export interface LineupCandidate {
    id: string;
    username: string;
    /** Played in this match, but isn't on the team anymore. */
    hasLeft: boolean;
}

// Who can be picked for a lineup: every member but Coaches, plus anyone already in it, also after leaving the team.
export const lineupCandidates = (members: TeamMember[], saved: readonly LineupEntry[]): LineupCandidate[] => {
    const inLineup = new Set(saved.map(entry => entry.userId));
    const memberIds = new Set(members.map(member => member.id));
    return [
        ...members
            .filter(member => member.role !== 'Coach' || inLineup.has(member.id))
            .map(member => ({ id: member.id, username: member.username, hasLeft: false })),
        ...saved
            .filter(entry => !memberIds.has(entry.userId))
            .map(entry => ({ id: entry.userId, username: entry.username, hasLeft: true })),
    ];
};

// The match was played, so its score and outcome mean something.
export const hasResult = (match: Pick<Match, 'status'>) => match.status === 'Finished';

// Scheduled for a time that hasn't come yet. The dashboard's "Upcoming" uses the same rule on the
// server (TeamService.GetTeamDashboardAsync).
export const isUpcoming = (match: Pick<Match, 'status' | 'scheduledDate'>, now: Date) =>
    match.status === 'Scheduled' && new Date(match.scheduledDate) > now;

// Still Scheduled although its time has passed: nobody has recorded what happened yet.
export const needsResult = (match: Pick<Match, 'status' | 'scheduledDate'>, now: Date) =>
    match.status === 'Scheduled' && new Date(match.scheduledDate) <= now;

/** A side of a map. Matches MapSide in RosterSensei.Domain. */
export type MapSide = 'T' | 'CT';

/** Response of GET /teams/{teamId}/map-pool. */
export interface MapPool {
    /** The maps that can be rated, in the pool's order. */
    maps: string[];
    /** One column per team member. */
    players: { userId: string; username: string }[];
    /** The signed-in user: the only column they can edit. */
    currentUserId: string;
    /** A missing (player, map, side) means not rated yet. */
    ratings: MapRating[];
}

export interface MapRating {
    userId: string;
    mapName: string;
    side: MapSide;
    /** 1 to 10, at most one decimal. */
    rating: number;
}

/** Body of PUT /teams/{teamId}/map-pool/{side}/{mapName}. DELETE on the same path clears the rating. */
export interface SaveMapRatingRequest {
    rating: number;
}

/** A message from the feedback form, as the admin's inbox lists it (GET /feedback/inbox). */
export interface FeedbackItem {
    id: number;
    message: string;
    /** The page the form was sent from, e.g. "/calendar". */
    page: string | null;
    createdAt: string;
    username: string;
    steamName: string | null;
    steamId: string | null;
}

export interface DailyCount {
    /** yyyy-MM-dd, a UTC day. */
    date: string;
    count: number;
}

/** Usage totals for the admin (GET /admin/stats). */
export interface AdminStats {
    accounts: number;
    /** Accounts from before the sign-up date was stored. */
    accountsWithoutDate: number;
    /** The last 84 days, oldest first. */
    signUps: DailyCount[];
    teams: number;
    activeTeams7Days: number;
    activeTeams30Days: number;
    demos: number;
    demos30Days: number;
}

export type StratStatus = 'NotReady' | 'Ready';

export interface StratRoundType {
    /** Null for a premade type. */
    id: number | null;
    name: string;
    custom: boolean;
    /** How many strats use it. */
    stratCount: number;
}

export interface Strat {
    id: number;
    mapName: string;
    side: MapSide;
    roundType: string;
    name: string;
    /** Always five, one per position. */
    positions: (string | null)[];
    description: string | null;
    link: string | null;
    status: StratStatus;
    noteCount: number;
    updatedAt: string;
    version: number;
}

/** Someone assigned to a position. */
export interface StratPlayer {
    userId: string;
    username: string;
}

/** The positions of one side and who plays them. */
export interface StratSide {
    /** The five positions' names, in order. */
    positions: string[];
    /** Who plays each position, in the same order. Null where nobody is assigned. */
    players: (StratPlayer | null)[];
}

/** Body of PUT /teams/{teamId}/stratbook/positions. */
export interface SavePositionsRequest {
    sides: Partial<Record<MapSide, { names: string[]; playerIds: (string | null)[] }>>;
}

/** Response of GET /teams/{teamId}/stratbook. */
export interface Stratbook {
    maps: string[];
    sides: Record<MapSide, StratSide>;
    /** Premade types first, then the team's own. */
    roundTypes: StratRoundType[];
    strats: Strat[];
    currentUserId: string;
}

/** Body of POST /teams/{teamId}/stratbook/strats and PUT .../strats/{id}. */
export interface SaveStratRequest {
    mapName: string;
    side: MapSide;
    roundType: string;
    name: string;
    positions: (string | null)[];
    description: string | null;
    link: string | null;
    status: StratStatus;
    version: number;
}

export interface StratNote {
    id: number;
    authorId: string;
    authorName: string;
    text: string;
    createdAt: string;
}
