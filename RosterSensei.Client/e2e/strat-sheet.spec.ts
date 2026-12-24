import { AxiosError, type AxiosResponse } from 'axios';
import { test, expect } from './support/fixtures';
import { defaultSides, strat } from './support/mock-api';
import { StratSheet, cellValue, newRow } from '../src/lib/strat-sheet';
import type { Strat, Stratbook } from '../src/types';

// The parts of the self-saving table that depend on the order answers arrive in, without a browser.

const book = (strats: Strat[]): Stratbook => {
    const side = { positions: defaultSides().T.names, players: [null, null, null, null, null] };
    return { maps: ['Mirage'], sides: { T: side, CT: side }, roundTypes: [], strats, currentUserId: 'me' };
};

const conflict = () => new AxiosError('Conflict', undefined, undefined, undefined, { status: 409, data: {} } as AxiosResponse);

test('an older list does not remove a strat that was added after it', async () => {
    const old = [strat(1, 'A split', { version: 1 })];
    let answerLoad: (book: Stratbook) => void = () => {};
    let updates = 0;
    const sheet = new StratSheet({
        load: () => new Promise(resolve => { answerLoad = resolve; }),
        add: async () => 2,
        update: async () => { if (updates++ === 0) throw conflict(); },
    });
    sheet.sync(book([strat(1, 'A split')]));
    const row = () => sheet.getSnapshot().rows[0];

    // Saving the first strat is refused, so the list is loaded again...
    sheet.edit(row(), 'description', 'Late');
    sheet.commit(row().key, 'description');
    await expect.poll(() => updates).toBe(1);

    // ...and meanwhile a new strat is added, which that list doesn't have yet.
    const added = newRow(sheet.getSnapshot().nextKey, 'Mirage', 'T', 'Setround');
    sheet.edit(added, 'name', 'B rush');
    sheet.commit(added.key, 'name');
    await expect.poll(() => sheet.getSnapshot().rows[1]?.id).toBe(2);
    sheet.edit(sheet.getSnapshot().rows[1], 'position0', 'First in');

    answerLoad(book(old));
    await sheet.settled();
    // Nor does any other list from before it was added.
    sheet.sync(book(old));
    const rows = sheet.getSnapshot().rows;
    expect(rows.map(r => [r.id, r.problem])).toEqual([[1, null], [2, null]]);
    expect(cellValue(rows[1], 'position0')).toBe('First in');
    expect(rows[0].saved).toMatchObject({ description: 'Late', version: 2 });

    // Once it was listed, a list without it means someone deleted it. What was typed stays.
    sheet.sync(book([...old, strat(2, 'B rush')]));
    sheet.sync(book(old));
    expect(sheet.getSnapshot().rows[1].problem).toEqual({ kind: 'gone' });
});
