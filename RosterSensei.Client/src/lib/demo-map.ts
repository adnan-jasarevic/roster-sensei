import type { DemoImportPreview, DemoSummary, Match, MatchCoachRequest } from '../types';

/** A demo that was read on this device, with what the server knows about the people in it. */
export interface DemoFile {
    fileName: string;
    /** When the file was last saved: about when the match ended, or when the demo was downloaded. */
    savedAt: Date;
    demo: DemoSummary;
    preview: DemoImportPreview;
}

/** One map about to be imported: its demo, which side is our team, and who each player is. */
export interface DemoMap extends DemoFile {
    ourSide: number;
    /** Team member by Steam ID. LEAVE_OUT for a player whose stats aren't saved. */
    links: Record<string, string>;
}

export const LEAVE_OUT = '';

function linksFor(preview: DemoImportPreview, side: number, known: Record<string, string> = {}) {
    const links: Record<string, string> = {};
    for (const player of preview.sides[side].players) {
        const userId = player.userId && player.canPlay ? player.userId : known[player.steamId] ?? LEAVE_OUT;
        links[player.steamId] = Object.values(links).includes(userId) ? LEAVE_OUT : userId;
    }
    return links;
}

/** Starts from the server's guess. Picks made by hand on earlier maps of the series carry over. */
export function startDemoMap(file: DemoFile, earlier: DemoMap[] = []): DemoMap {
    const known: Record<string, string> = Object.assign({}, ...earlier.map(map => map.links));
    const overlap = (side: number) => file.preview.sides[side].players.filter(p => known[p.steamId]).length;
    const ourSide = file.preview.ourSide ?? (overlap(1) > overlap(0) ? 1 : 0);
    return { ...file, ourSide, links: linksFor(file.preview, ourSide, known) };
}

export const withSide = (map: DemoMap, ourSide: number): DemoMap => ({ ...map, ourSide, links: linksFor(map.preview, ourSide) });

export const ourPlayers = (map: DemoMap) => map.preview.sides[map.ourSide].players;

export const linkedCount = (map: DemoMap) => ourPlayers(map).filter(p => map.links[p.steamId]).length;

export const mapScore = (map: DemoMap) => ({ ours: map.preview.sides[map.ourSide].score, theirs: map.preview.sides[1 - map.ourSide].score });

/** The score the API will save: rounds for a Bo1, maps won otherwise. */
export function demoSeriesScore(maps: DemoMap[], bestOf: number) {
    const scores = maps.map(mapScore);
    if (bestOf === 1 && scores.length === 1) return scores[0];
    return { ours: scores.filter(s => s.ours > s.theirs).length, theirs: scores.filter(s => s.theirs > s.ours).length };
}

export const playersRequest = (map: DemoMap) => ourPlayers(map).map(p => ({ steamId: p.steamId, userId: map.links[p.steamId] || null }));

/** A coach who will be saved with the match. */
export interface CoachPick {
    userId?: string;
    name?: string;
    steamId?: string;
    label: string;
    /** A team member with an unverified link to this Steam account, offered until confirmed. */
    suggestion?: { userId: string; username: string };
}

const sameCoach = (a: CoachPick, b: CoachPick) =>
    (!!a.steamId && a.steamId === b.steamId) || (!!a.userId && a.userId === b.userId) || (!a.userId && !b.userId && !a.steamId && !b.steamId && a.label === b.label);

export const addCoaches = (coaches: CoachPick[], more: CoachPick[]) =>
    more.reduce((all, coach) => (all.some(c => sameCoach(c, coach)) ? all : [...all, coach]), coaches);

/** Takes out the coaches a demo or match brought along, except those something else still brings. */
export const removeCoaches = (coaches: CoachPick[], gone: CoachPick[], keep: CoachPick[]) =>
    coaches.filter(c => !gone.some(g => sameCoach(c, g)) || keep.some(k => sameCoach(c, k)));

export const savedCoaches = (match: Match | undefined): CoachPick[] =>
    (match?.coaches ?? []).map(c => ({ userId: c.userId ?? undefined, name: c.userId ? undefined : c.displayName, steamId: c.steamId ?? undefined, label: c.displayName }));

export const demoCoaches = (map: DemoMap, side = map.ourSide): CoachPick[] =>
    map.preview.sides[side].coaches.map(c => ({
        userId: c.userId ?? undefined,
        name: c.userId ? undefined : c.name,
        steamId: c.steamId,
        label: c.username ?? c.name,
        suggestion: !c.userId && c.suggestedUserId ? { userId: c.suggestedUserId, username: c.suggestedUsername ?? c.name } : undefined,
    }));

export const coachesRequest = (coaches: CoachPick[]) =>
    coaches.map((c): MatchCoachRequest => ({ userId: c.userId, name: c.userId ? undefined : c.name, steamId: c.steamId }));
