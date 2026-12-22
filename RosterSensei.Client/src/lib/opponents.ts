import type { Match, Opponent } from '../types';

/** What tells two opponent names apart: case and spaces don't, like OpponentName.KeyOf on the server. */
export const opponentKey = (name: string) => name.replace(/\s+/g, '').toLowerCase();

const PLACEHOLDERS = ['', 'tbd', 'tba', 'unknown', 'unknownopponent'];

/** A name that means nobody in particular yet. */
export const isPlaceholderOpponent = (name: string) => PLACEHOLDERS.includes(opponentKey(name));

export const OPPONENTS_PATH = '/matches/opponents';
export const opponentLink = (id: number) => `${OPPONENTS_PATH}/${id}`;

/** Names of the opponents these matches are against, for suggestions while typing one. */
export const knownOpponents = (matches: Match[]) =>
    [...new Set(matches.filter(m => m.opponentId != null).map(m => m.opponentName))].sort((a, b) => a.localeCompare(b));

/** "3 wins, 1 loss" style record. Draws are only mentioned when there are any. */
export function recordText({ played, wins, losses, draws }: Pick<Opponent, 'played' | 'wins' | 'losses' | 'draws'>) {
    if (played === 0) return 'Not played yet';
    const count = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;
    return [
        count(wins, 'win', 'wins'),
        count(losses, 'loss', 'losses'),
        draws > 0 && count(draws, 'draw', 'draws'),
    ].filter(Boolean).join(', ');
}

/** Opponents with the text in their name, or in another name they go by. */
export function searchOpponents(opponents: Opponent[], search: string) {
    const key = opponentKey(search);
    return opponents.filter(o => [o.name, ...o.otherNames.map(n => n.name)].some(name => opponentKey(name).includes(key)));
}
