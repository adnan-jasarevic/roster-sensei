import { useCallback, useEffect, useState } from 'react';
import api from '../services/api';
import { loadPlace, savePlace, type StratPlace } from '../lib/stratbook';
import type { Stratbook } from '../types';
import { useStratSheets } from './strat-sheets-context';
import { useResource, type ResourceLoader } from './use-resource';

/** A team's stratbook and the map and side being looked at, which the stratbook's pages share. */
export function useStratbook(teamId: number) {
    const sheets = useStratSheets();
    const load = useCallback<ResourceLoader<Stratbook>>(
        async signal => {
            // Coming straight from the table, its last cell may still be saving. Loading now would show the old text.
            await sheets.get(teamId)?.settled();
            const response = await api.get<Stratbook>(`/teams/${teamId}/stratbook`, { signal });
            return response.data;
        },
        [teamId, sheets],
    );
    const { data: book, ...resource } = useResource(load, 'Failed to load the stratbook.', { keepPrevious: true });

    const [place, setPlace] = useState<StratPlace | null>(null);
    useEffect(() => {
        if (place) savePlace(place);
    }, [place]);

    // Where to start is only known once the stratbook has loaded. Kept from then on, so a strat someone adds
    // on another map doesn't change what's on screen.
    const [start, setStart] = useState<StratPlace | null>(null);
    if (book && !start) setStart(loadPlace(book));
    const current = place ?? start;

    return { ...resource, book, current, setPlace };
}
