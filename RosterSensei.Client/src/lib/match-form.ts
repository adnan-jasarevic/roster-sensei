import { format } from 'date-fns';
import { MatchKind } from '../types';

export const MATCH_TYPE_OPTIONS = [
    { value: MatchKind.Official, label: 'Official' },
    { value: MatchKind.Scrim, label: 'Scrim' },
];

export const BEST_OF_OPTIONS = [1, 2, 3, 5].map(value => ({ value, label: `Bo${value}` }));

/** "2026-11-20T19:00" in the user's time zone, the format a datetime-local input takes. */
export const toLocalInput = (iso: string) => format(new Date(iso), "yyyy-MM-dd'T'HH:mm");
