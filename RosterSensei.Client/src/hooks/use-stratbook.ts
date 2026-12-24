import { useCallback, useEffect, useState } from 'react';
import api from '../services/api';
import { loadPlace, savePlace, type StratPlace } from '../lib/stratbook';
import type { Stratbook } from '../types';
import { useResource, type ResourceLoader } from './use-resource';

/** A team's stratbook and the map and side being looked at, which the stratbook's pages share. */
export function useStratbook(teamId: number) {
    const load = useCallback<ResourceLoader<Stratbook>>(
        signal => api.get<Stratbook>(`/teams/${teamId}/stratbook`, { signal }).then(response => response.data),
        [teamId],
    );
    const { data: book, ...resource } = useResource(load, 'Failed to load the stratbook.', { keepPrevious: true });

    const [place, setPlace] = useState<StratPlace | null>(null);
    useEffect(() => {
        if (place) savePlace(place);
    }, [place]);

    // The last map and side are only known once the map list has loaded.
    const current = place ?? (book ? loadPlace(book.maps) : null);

    return { ...resource, book, current, setPlace };
}
