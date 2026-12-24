import { useEffect, useLayoutEffect, useState, useSyncExternalStore } from 'react';
import { useToast } from '../components/ui';
import { StratSheet } from '../lib/strat-sheet';
import api from '../services/api';
import type { Stratbook } from '../types';
import { useStratSheets } from './strat-sheets-context';

function createSheet(teamId: number) {
    const url = `/teams/${teamId}/stratbook`;
    return new StratSheet({
        load: () => api.get<Stratbook>(url).then(response => response.data),
        add: request => api.post<{ id: number }>(`${url}/strats`, request).then(response => response.data.id),
        update: (id, request) => api.put(`${url}/strats/${id}`, request),
    });
}

/** The team's strats as a table that saves itself. `reload` fetches the stratbook again after a save. */
export function useStratSheet(teamId: number, book: Stratbook | undefined, reload: () => void) {
    const sheets = useStratSheets();
    const toast = useToast();
    const [sheet] = useState(() => sheets.get(teamId) ?? createSheet(teamId));
    const { rows, nextKey } = useSyncExternalStore(sheet.subscribe, sheet.getSnapshot);

    // Before the browser paints, so the table never shows up empty first.
    useLayoutEffect(() => {
        if (book) sheet.sync(book);
    }, [sheet, book]);

    useEffect(() => {
        sheets.set(teamId, sheet);
        sheet.attach(reload);
        return () => sheet.detach(() => toast.error("Something in the stratbook isn't saved yet. Open the stratbook to finish it."));
    }, [sheets, teamId, sheet, reload, toast]);

    return { sheet, rows, nextKey };
}
