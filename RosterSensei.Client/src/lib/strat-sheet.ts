import axios from 'axios';
import { getApiErrorMessage } from '../services/errors';
import type { MapSide, SaveStratRequest, Strat, Stratbook, StratStatus } from '../types';
import { cleanRequest, isWebLink, toRequest } from './stratbook';

export const POSITION_CELLS = ['position0', 'position1', 'position2', 'position3', 'position4'] as const;

export type SheetCell = 'roundType' | 'name' | (typeof POSITION_CELLS)[number] | 'description' | 'link' | 'status';

interface Edit {
    value: string;
    /** What the cell held when the edit started, to notice when someone else changed the same cell. */
    was: string;
    /** The user left the cell, so it can be saved. */
    done: boolean;
}

export type SheetProblem =
    | { kind: 'failed'; message: string }
    /** Someone else changed the same cells. */
    | { kind: 'conflict'; cells: SheetCell[] }
    /** Someone else deleted the strat. */
    | { kind: 'gone' };

/** One row of the table. Never changed in place: an edit makes a new object, so only that row renders again. */
export interface SheetRow {
    /** Stays the same when a new row gets its id, so the cell being typed in keeps its focus. */
    key: string;
    /** Null until it's saved for the first time. */
    id: number | null;
    /** The strat as the server has it. For a new row, what it starts with. */
    saved: Strat;
    edits: Partial<Record<SheetCell, Edit>>;
    invalid: Partial<Record<SheetCell, string>>;
    saving: boolean;
    problem: SheetProblem | null;
    /** The server has listed it. Until then, a list without it is only an older one. */
    listed: boolean;
    /**
     * Adding it got no answer, so it may be saved after all. Holds the name it was sent
     * with and the ids known before that try.
     */
    maybeAdded: { name: string; known: ReadonlySet<number> } | null;
}

export interface SheetSnapshot {
    rows: SheetRow[];
    /** The key the next new row gets. */
    nextKey: string;
}

export interface SheetApi {
    load: () => Promise<Stratbook>;
    /** Returns the new strat's id. */
    add: (request: SaveStratRequest) => Promise<number>;
    update: (id: number, request: SaveStratRequest) => Promise<unknown>;
}

const TEXT_CELLS: readonly SheetCell[] = ['name', ...POSITION_CELLS, 'description', 'link'];

function without<T extends object>(cells: T, cell: keyof T): T {
    const rest = { ...cells };
    delete rest[cell];
    return rest;
}

const positionOf = (cell: SheetCell) => (POSITION_CELLS as readonly string[]).indexOf(cell);

function savedValue(strat: Strat, cell: SheetCell): string {
    const position = positionOf(cell);
    if (position !== -1) return strat.positions[position] ?? '';
    return strat[cell as 'roundType' | 'name' | 'description' | 'link' | 'status'] ?? '';
}

function withValue(strat: Strat, cell: SheetCell, value: string): Strat {
    const position = positionOf(cell);
    if (position !== -1) return { ...strat, positions: strat.positions.map((p, i) => (i === position ? value.trim() || null : p)) };
    switch (cell) {
        case 'status': return { ...strat, status: value as StratStatus };
        case 'roundType': return { ...strat, roundType: value };
        case 'name': return { ...strat, name: value.trim() };
        default: return { ...strat, [cell]: value.trim() || null };
    }
}

/** What a cell shows: what was typed, or else what's saved. */
export const cellValue = (row: SheetRow, cell: SheetCell) => row.edits[cell]?.value ?? savedValue(row.saved, cell);

const editsOf = (row: SheetRow) => Object.entries(row.edits) as [SheetCell, Edit][];

/** A new row nothing is written in yet. Picking a type or status alone doesn't count. */
export const isBlank = (row: SheetRow) => row.id === null && TEXT_CELLS.every(cell => !cellValue(row, cell).trim());

/** A new row with something in it that can't be saved until it has a name. */
export const needsName = (row: SheetRow) => row.id === null && !isBlank(row) && !cellValue(row, 'name').trim();

export const isUnsaved = (row: SheetRow) => !isBlank(row) && editsOf(row).length > 0;

export function newRow(key: string, mapName: string, side: MapSide, roundType: string): SheetRow {
    const saved: Strat = {
        id: 0, mapName, side, roundType, name: '', positions: [null, null, null, null, null],
        description: null, link: null, status: 'NotReady', noteCount: 0, updatedAt: '', version: 0,
    };
    return { key, id: null, saved, edits: {}, invalid: {}, saving: false, problem: null, listed: false, maybeAdded: null };
}

/** The strat with everything typed so far, for the form that edits all of it. */
export const withEdits = (row: SheetRow) => editsOf(row).reduce((strat, [cell, edit]) => withValue(strat, cell, edit.value), row.saved);

function invalidReason(cell: SheetCell, value: string): string | null {
    if (cell === 'name' && !value.trim()) return 'Give the strat a name.';
    if (cell === 'link' && value.trim() && !isWebLink(value)) return 'Paste a full web address, starting with https://';
    return null;
}

// A page that shows the strats waits this long for a save that is still running.
const SETTLE_MS = 5000;

// Someone else can save again between reading their changes and saving ours. Past this, the user is told.
const MAX_ATTEMPTS = 4;

/**
 * The stratbook as a table that saves itself, one row at a time. Kept outside React because a save goes on
 * while the user types in the next cell, and has to see what was typed since it started.
 *
 * Only the cells that were edited are laid over the newest version of the strat, so two people can work on
 * different cells of one strat. When both changed the same cell, the user picks whose text stays.
 */
export class StratSheet {
    private snapshot: SheetSnapshot = { rows: [], nextKey: 'new-1' };
    private created = 1;
    private readonly listeners = new Set<() => void>();
    /** Rows with something to save that was finished while another save of the row was running. */
    private readonly again = new Set<string>();
    private readonly running = new Set<Promise<void>>();
    private readonly api: SheetApi;
    private onSaved: () => void = () => {};
    private attached = false;

    constructor(api: SheetApi) {
        this.api = api;
    }

    readonly subscribe = (listener: () => void) => {
        this.listeners.add(listener);
        return () => void this.listeners.delete(listener);
    };

    readonly getSnapshot = () => this.snapshot;

    /** The table is on screen. `onSaved` runs after a row was saved. */
    attach(onSaved: () => void) {
        this.onSaved = onSaved;
        this.attached = true;
    }

    /**
     * The table is leaving the screen. Saves the cell still being typed in. What can't be saved stays here for
     * when the table is opened again, and `onUnsaved` runs so the user knows.
     */
    detach(onUnsaved: () => void) {
        this.onSaved = () => {};
        this.attached = false;
        this.flush();
        void this.settled().then(() => {
            if (!this.attached && this.hasUnsaved()) onUnsaved();
        });
    }

    hasUnsaved() {
        return this.snapshot.rows.some(isUnsaved);
    }

    /** Resolves when the saves running now are done, or after a few seconds if the connection hangs. */
    async settled() {
        if (this.running.size === 0) return;
        let timer: ReturnType<typeof setTimeout> | undefined;
        await Promise.race([Promise.allSettled(this.running), new Promise(resolve => { timer = setTimeout(resolve, SETTLE_MS); })]);
        clearTimeout(timer);
    }

    private set(rows: SheetRow[], nextKey = this.snapshot.nextKey) {
        this.snapshot = { rows, nextKey };
        this.listeners.forEach(listener => listener());
    }

    private find(key: string) {
        return this.snapshot.rows.find(r => r.key === key);
    }

    private change(key: string, change: (row: SheetRow) => SheetRow) {
        this.set(this.snapshot.rows.map(r => (r.key === key ? change(r) : r)));
    }

    /**
     * Takes in what the server has now. Anything being edited stays. `keepMissing` is for a list that may be
     * older than the newest rows, so it can't tell that a strat was deleted.
     */
    sync(book: Stratbook, keepMissing = false) {
        const incoming = new Map(book.strats.map(s => [s.id, s]));
        const rows: SheetRow[] = [];
        for (const row of this.snapshot.rows) {
            const strat = row.id === null ? undefined : incoming.get(row.id);
            if (row.id !== null) incoming.delete(row.id);
            if (strat) {
                rows.push({
                    ...row,
                    saved: strat.version >= row.saved.version ? strat : row.saved,
                    listed: true,
                    problem: row.problem?.kind === 'gone' ? null : row.problem,
                });
            } else if (row.id === null || row.saving || !row.listed || keepMissing) rows.push(row);
            // Deleted by someone else. What was typed stays, so it can be copied.
            else if (isUnsaved(row)) rows.push({ ...row, problem: { kind: 'gone' } });
        }
        for (const strat of incoming.values()) {
            rows.push({ key: `strat-${strat.id}`, id: strat.id, saved: strat, edits: {}, invalid: {}, saving: false, problem: null, listed: true, maybeAdded: null });
        }
        // In the order they were added, new rows last, so a row never jumps away while it's being edited.
        rows.sort((a, b) => (a.id ?? Infinity) - (b.id ?? Infinity) || 0);
        this.set(rows);
    }

    edit(row: SheetRow, cell: SheetCell, value: string) {
        if (!this.find(row.key)) this.set([...this.snapshot.rows, row], `new-${++this.created}`);
        this.change(row.key, current => {
            const was = current.edits[cell]?.was ?? savedValue(current.saved, cell);
            // An emptied new row starts over, with the round type that is filtered on now.
            const saved = isBlank(current) ? row.saved : current.saved;
            return { ...current, saved, invalid: without(current.invalid, cell), edits: { ...current.edits, [cell]: { value, was, done: false } } };
        });
    }

    /** Puts the cell back to what's saved. */
    revert(key: string, cell: SheetCell) {
        if (!this.find(key)) return;
        this.change(key, row => {
            const edits = without(row.edits, cell);
            let { problem } = row;
            if (problem?.kind === 'conflict') {
                const cells = problem.cells.filter(c => c !== cell);
                problem = cells.length > 0 ? { ...problem, cells } : null;
            } else if (problem?.kind === 'failed' && Object.keys(edits).length === 0) problem = null;
            return { ...row, edits, invalid: without(row.invalid, cell), problem };
        });
    }

    /** The user is done with a cell: save it. */
    commit(key: string, cell: SheetCell) {
        const row = this.find(key);
        if (!row?.edits[cell]) return;
        this.change(key, r => ({ ...r, edits: { ...r.edits, [cell]: { ...r.edits[cell]!, done: true } } }));
        void this.save(key);
    }

    private flush() {
        for (const row of this.snapshot.rows) {
            for (const [cell, edit] of editsOf(row)) if (!edit.done) this.commit(row.key, cell);
        }
    }

    /** Ends a conflict: the user's text goes over the other one, or is dropped for it. */
    resolve(key: string, keep: 'mine' | 'theirs') {
        const problem = this.find(key)?.problem;
        if (problem?.kind !== 'conflict') return;
        this.change(key, row => {
            const edits = { ...row.edits };
            for (const cell of problem.cells) {
                if (keep === 'theirs') delete edits[cell];
                else if (edits[cell]) edits[cell] = { ...edits[cell], was: savedValue(row.saved, cell), done: true };
            }
            return { ...row, edits, problem: null };
        });
        void this.save(key);
    }

    /** The whole strat was saved in the form, which started with everything typed in the table. */
    savedInForm(id: number, request: SaveStratRequest) {
        this.set(this.snapshot.rows.map(row => (row.id === id
            ? { ...row, saved: { ...row.saved, ...request, version: request.version + 1 }, edits: {}, invalid: {}, problem: null }
            : row)));
    }

    remove(key: string) {
        this.again.delete(key);
        this.set(this.snapshot.rows.filter(r => r.key !== key));
    }

    save(key: string): Promise<void> {
        const run = this.run(key).finally(() => this.running.delete(run));
        this.running.add(run);
        return run;
    }

    private async run(key: string) {
        const start = this.find(key);
        if (!start) return;
        if (start.saving) {
            this.again.add(key);
            return;
        }
        this.change(key, row => ({ ...row, saving: true, problem: null }));
        let savedSomething = false;
        try {
            do {
                this.again.delete(key);
                savedSomething = (await this.saveOnce(key)) || savedSomething;
            } while (this.again.has(key));
        } catch (error: unknown) {
            const gone = axios.isAxiosError(error) && error.response?.status === 404;
            const message = getApiErrorMessage(error, 'Failed to save the strat.');
            this.again.delete(key);
            this.change(key, r => ({ ...r, problem: gone ? { kind: 'gone' } : { kind: 'failed', message } }));
        }
        if (this.find(key)) this.change(key, row => ({ ...row, saving: false }));
        if (savedSomething) this.onSaved();
    }

    /** Sends what can be sent. False when there was nothing to send. */
    private async saveOnce(key: string): Promise<boolean> {
        await this.findAdded(key);
        for (let attempt = 1; ; attempt++) {
            const row = this.prepare(key);
            if (!row) return false;
            const sent = editsOf(row).filter(([cell, edit]) => edit.done && !row.invalid[cell] && !this.conflicts(row, cell, edit));
            if (row.id === null ? !sent.some(([cell]) => cell === 'name') : sent.length === 0) return false;

            const strat = sent.reduce((result, [cell, edit]) => withValue(result, cell, edit.value), row.saved);
            const request = cleanRequest(toRequest(strat));
            const known = new Set(this.snapshot.rows.flatMap(r => r.id ?? []));
            let id = row.id;
            try {
                if (id === null) id = await this.api.add(request);
                else await this.api.update(id, request);
            } catch (error: unknown) {
                // No answer, or only a gateway's: the strat may have been added all the same.
                if (row.id === null && axios.isAxiosError(error) && (error.response?.status ?? 500) >= 500) {
                    this.change(key, r => ({ ...r, maybeAdded: { name: request.name, known } }));
                }
                if (!axios.isAxiosError(error) || error.response?.status !== 409 || attempt === MAX_ATTEMPTS) throw error;
                this.sync(await this.api.load(), true);
                continue;
            }

            // The server counts the version up by one on every save.
            const saved = { ...strat, id, version: row.id === null ? 0 : row.saved.version + 1 };
            // A reload that ran at the same time may have brought the new strat in as a row of its own.
            if (row.id === null) this.set(this.snapshot.rows.filter(r => r.id !== id));
            this.change(key, current => {
                const edits = { ...current.edits };
                for (const [cell, edit] of sent) {
                    const now = edits[cell];
                    if (now?.value === edit.value) delete edits[cell];
                    else if (now) edits[cell] = { ...now, was: savedValue(saved, cell) };
                }
                return { ...current, id, edits, maybeAdded: null, saved: { ...saved, noteCount: current.saved.noteCount } };
            });
            return true;
        }
    }

    /** After an add without an answer, looks whether the strat is there, so it isn't added twice. */
    private async findAdded(key: string) {
        const row = this.find(key);
        if (!row?.maybeAdded) return;
        const { maybeAdded, saved: { mapName, side } } = row;
        const book = await this.api.load();
        const added = book.strats.find(s => !maybeAdded.known.has(s.id) && s.mapName === mapName && s.side === side && s.name === maybeAdded.name);
        this.change(key, r => ({ ...r, maybeAdded: null }));
        if (!added) return;
        // A reload may have listed it already as a row of its own.
        this.set(this.snapshot.rows.filter(r => r.id !== added.id));
        this.change(key, r => ({
            ...r,
            id: added.id,
            saved: added,
            edits: Object.fromEntries(editsOf(r).map(([cell, edit]) => [cell, { ...edit, was: savedValue(added, cell) }])),
        }));
    }

    private conflicts(row: SheetRow, cell: SheetCell, edit: Edit) {
        const theirs = savedValue(row.saved, cell);
        return row.id !== null && theirs !== edit.was && theirs !== edit.value.trim();
    }

    /** Drops edits that changed nothing and marks the ones that can't be saved. */
    private prepare(key: string): SheetRow | undefined {
        if (!this.find(key)) return undefined;
        this.change(key, row => {
            const edits = { ...row.edits };
            const invalid: SheetRow['invalid'] = {};
            const cells: SheetCell[] = [];
            for (const [cell, edit] of editsOf(row)) {
                if (!edit.done) continue;
                const reason = invalidReason(cell, edit.value);
                if (edit.value.trim() === savedValue(row.saved, cell)) delete edits[cell];
                // A new row without a name isn't wrong yet, only unfinished.
                else if (reason && !(cell === 'name' && row.id === null)) invalid[cell] = reason;
                else if (this.conflicts(row, cell, edit)) cells.push(cell);
            }
            return { ...row, edits, invalid, problem: cells.length > 0 ? { kind: 'conflict', cells } : null };
        });
        return this.find(key);
    }
}
