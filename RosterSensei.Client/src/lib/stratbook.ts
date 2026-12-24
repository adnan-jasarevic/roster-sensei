import type { MapSide, SaveStratRequest, Strat, StratRoundType, Stratbook, StratStatus } from '../types';

export const STRAT_LIMITS = {
    name: 100,
    roundType: 30,
    positionName: 30,
    positionText: 500,
    description: 4000,
    link: 500,
    note: 1000,
};

export const STATUS_LABELS: Record<StratStatus, string> = { NotReady: 'Not ready', Ready: 'Ready' };

export const SIDE_LABELS: Record<MapSide, string> = { T: 'T side', CT: 'CT side' };

/** Strats of one map and side, grouped by round type in the stratbook's order, then by name. */
export function stratsFor(book: Stratbook, map: string, side: MapSide, roundType: string | null) {
    const order = new Map(book.roundTypes.map((t, i) => [t.name.toLowerCase(), i]));
    const rank = (s: Strat) => order.get(s.roundType.toLowerCase()) ?? book.roundTypes.length;
    return book.strats
        .filter(s => s.mapName === map && s.side === side && (roundType === null || s.roundType.toLowerCase() === roundType.toLowerCase()))
        .sort((a, b) => rank(a) - rank(b) || a.name.localeCompare(b.name));
}

/** How many strats each map has on the given side, for the map picker. */
export function countByMap(book: Stratbook, side: MapSide) {
    const counts = new Map<string, number>();
    for (const strat of book.strats) {
        if (strat.side === side) counts.set(strat.mapName, (counts.get(strat.mapName) ?? 0) + 1);
    }
    return counts;
}

/** Only http and https links are shown as links, like the server only accepts. */
export function isWebLink(value: string) {
    try {
        const url = new URL(value.trim());
        return (url.protocol === 'https:' || url.protocol === 'http:') && url.hostname !== '';
    } catch {
        return false;
    }
}

/** "youtube.com" for a link, to show next to the icon. */
export function linkHost(value: string) {
    try {
        return new URL(value).hostname.replace(/^www\./, '');
    } catch {
        return value;
    }
}

export function emptyStrat(map: string, side: MapSide, roundTypes: StratRoundType[]): SaveStratRequest {
    return {
        mapName: map,
        side,
        roundType: roundTypes[0]?.name ?? 'Setround',
        name: '',
        positions: ['', '', '', '', ''],
        description: '',
        link: '',
        status: 'NotReady',
        version: 0,
    };
}

export function toRequest(strat: Strat): SaveStratRequest {
    return {
        mapName: strat.mapName,
        side: strat.side,
        roundType: strat.roundType,
        name: strat.name,
        positions: Array.from({ length: 5 }, (_, i) => strat.positions[i] ?? ''),
        description: strat.description ?? '',
        link: strat.link ?? '',
        status: strat.status,
        version: strat.version,
    };
}

/** Empty texts go to the server as null. */
export function cleanRequest(request: SaveStratRequest): SaveStratRequest {
    const clean = (value: string | null) => (value?.trim() ? value.trim() : null);
    return {
        ...request,
        name: request.name.trim(),
        positions: request.positions.map(clean),
        description: clean(request.description),
        link: clean(request.link),
    };
}

export interface StratPlace {
    map: string;
    side: MapSide;
}

/** The map and side picked last, so coming back to the tab opens where the user left off. */
const PLACE_KEY = 'rs-stratbook-place';

export function loadPlace(maps: string[]): StratPlace {
    try {
        const stored = JSON.parse(localStorage.getItem(PLACE_KEY) ?? 'null') as { map?: unknown; side?: unknown } | null;
        const map = typeof stored?.map === 'string' && maps.includes(stored.map) ? stored.map : maps[0];
        const side: MapSide = stored?.side === 'CT' ? 'CT' : 'T';
        return { map, side };
    } catch {
        return { map: maps[0], side: 'T' };
    }
}

export function savePlace(place: StratPlace) {
    try {
        localStorage.setItem(PLACE_KEY, JSON.stringify(place));
    } catch {
        // Private mode or full storage: the tab just opens on the first map next time.
    }
}

/** The slot the signed-in user is assigned to, or null. */
export function assignedSlot(book: Stratbook): number | null {
    const slot = book.players.findIndex(p => p?.userId === book.currentUserId);
    return slot === -1 ? null : slot;
}

/** The position someone without an assignment picked for the cheat sheet, per team. */
const positionKey = (teamId: number) => `rs-cheat-sheet-position-${teamId}`;

/** The slot of the picked position, or null when none was picked on this device yet. */
export function loadPosition(teamId: number): number | null {
    try {
        const stored = localStorage.getItem(positionKey(teamId));
        return stored !== null && /^[0-4]$/.test(stored) ? Number(stored) : null;
    } catch {
        return null;
    }
}

export function savePosition(teamId: number, slot: number) {
    try {
        localStorage.setItem(positionKey(teamId), String(slot));
    } catch {
        // Private mode or full storage: the cheat sheet just asks again next time.
    }
}
