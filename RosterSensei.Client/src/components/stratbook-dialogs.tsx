import { useCallback, useState, type FormEvent } from 'react';
import { ExternalLink, MessageSquare, Pencil, Plus, Trash2 } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { formatDateTime } from '../lib/format';
import { STATUS_LABELS, STRAT_LIMITS, SIDE_LABELS, cleanRequest, isWebLink, linkHost, toRequest } from '../lib/stratbook';
import type { MapSide, SavePositionsRequest, SaveStratRequest, Strat, StratNote, StratPlayer, StratRoundType, StratSide, StratStatus, TeamMember } from '../types';
import { StratStatusBadge } from './stratbook-badges';
import { Alert, AnchorButton, Button, ConfirmDialog, Field, IconButton, Input, Modal, SegmentedControl, Select, Textarea, useToast } from './ui';

const SIDE_OPTIONS = [
    { value: 'T' as const, label: 'T' },
    { value: 'CT' as const, label: 'CT' },
];

const STATUS_OPTIONS = [
    { value: 'NotReady' as const, label: STATUS_LABELS.NotReady },
    { value: 'Ready' as const, label: STATUS_LABELS.Ready },
];

// ---- Edit a strat ------------------------------------------------------------------------------

interface StratFormModalProps {
    teamId: number;
    strat: Strat;
    maps: string[];
    sides: Record<MapSide, StratSide>;
    roundTypes: StratRoundType[];
    onClose: () => void;
    onSaved: (saved: SaveStratRequest) => void;
    /** Someone else changed the strat, or deleted it. */
    onStale: (deleted: boolean) => void;
}

/** The whole strat as a form: easier than the table on a phone, and the way to move it to another map or side. */
export function StratFormModal({ teamId, strat, maps, sides, roundTypes, onClose, onSaved, onStale }: StratFormModalProps) {
    const [form, setForm] = useState(() => toRequest(strat));
    const [nameError, setNameError] = useState('');
    const [linkError, setLinkError] = useState('');
    const save = useAction();
    const set = <K extends keyof SaveStratRequest>(key: K, value: SaveStratRequest[K]) => setForm(current => ({ ...current, [key]: value }));
    const setPosition = (index: number, value: string) =>
        setForm(current => ({ ...current, positions: current.positions.map((p, i) => (i === index ? value : p)) }));

    const typeOptions = roundTypes.map(t => ({ value: t.name, label: t.name }));

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        const name = form.name.trim() ? '' : 'Give the strat a name.';
        const link = form.link?.trim() && !isWebLink(form.link) ? 'Paste a full web address, starting with https://' : '';
        setNameError(name);
        setLinkError(link);
        if (name || link) return;

        const request = cleanRequest(form);
        const result = await save.run(
            () => api.put(`/teams/${teamId}/stratbook/strats/${strat.id}`, request),
            'Failed to save the strat.',
        );
        if (result.ok) onSaved(request);
        // What was typed stays, so it can be copied before opening the newer version.
        else if (result.httpStatus === 409 || result.httpStatus === 404) onStale(result.httpStatus === 404);
    };

    return (
        <Modal
            open
            onClose={onClose}
            title={`Edit ${strat.name}`}
            size="lg"
            busy={save.isRunning}
            closeOnBackdrop={false}
            footer={(
                <>
                    <Button variant="ghost" onClick={onClose} disabled={save.isRunning}>Cancel</Button>
                    <Button type="submit" form="strat-form" loading={save.isRunning} loadingText="Saving...">Save strat</Button>
                </>
            )}
        >
            <form id="strat-form" onSubmit={handleSubmit} noValidate className="flex flex-col gap-5">
                {save.error && <Alert tone="danger">{save.error}</Alert>}

                <div className="grid gap-4 sm:grid-cols-2">
                    <Field label="Name" required error={nameError} className="sm:col-span-2">
                        <Input value={form.name} onChange={e => set('name', e.target.value)} maxLength={STRAT_LIMITS.name} placeholder="Late A split" autoComplete="off" data-autofocus />
                    </Field>
                    <Field label="Round type">
                        <Select value={form.roundType} options={typeOptions} onChange={value => set('roundType', value)} />
                    </Field>
                    <SegmentedControl<StratStatus> label="Status" value={form.status} options={STATUS_OPTIONS} onChange={value => set('status', value)} />
                    <Field label="Map">
                        <Select value={form.mapName} options={maps.map(m => ({ value: m, label: m }))} onChange={value => set('mapName', value)} />
                    </Field>
                    <SegmentedControl<MapSide> label="Side" value={form.side} options={SIDE_OPTIONS} onChange={value => set('side', value)} />
                </div>

                <fieldset className="flex flex-col gap-3">
                    <legend className="mb-1 text-sm font-semibold text-fg">What each position does</legend>
                    {sides[form.side].positions.map((position, index) => (
                        <Field key={index} label={position} optional>
                            <Textarea
                                value={form.positions[index] ?? ''}
                                onChange={e => setPosition(index, e.target.value)}
                                rows={2}
                                maxLength={STRAT_LIMITS.positionText}
                            />
                        </Field>
                    ))}
                </fieldset>

                <Field label="Description" optional>
                    <Textarea value={form.description ?? ''} onChange={e => set('description', e.target.value)} rows={4} maxLength={STRAT_LIMITS.description} placeholder="How the round plays out, the timings and what to do if it goes wrong." />
                </Field>
                <Field label="Link" optional error={linkError} hint="A YouTube video or anything else that shows the strat.">
                    <Input type="url" value={form.link ?? ''} onChange={e => set('link', e.target.value)} maxLength={STRAT_LIMITS.link} placeholder="https://www.youtube.com/watch?v=..." autoComplete="off" />
                </Field>
            </form>
        </Modal>
    );
}

// ---- One strat, with its notes -----------------------------------------------------------------------

interface StratDetailsModalProps {
    teamId: number;
    strat: Strat;
    positions: string[];
    players: (StratPlayer | null)[];
    currentUserId: string;
    canManage: boolean;
    onClose: () => void;
    /** Only used with `canManage`. */
    onEdit?: () => void;
    onDelete?: () => void;
    /** A note was added or deleted, so the note count on the list is out of date. */
    onNotesChanged: () => void;
}

export function StratDetailsModal({ teamId, strat, positions, players, currentUserId, canManage, onClose, onEdit, onDelete, onNotesChanged }: StratDetailsModalProps) {
    const notesUrl = `/teams/${teamId}/stratbook/strats/${strat.id}/notes`;
    const load = useCallback<ResourceLoader<StratNote[]>>(
        signal => api.get<StratNote[]>(notesUrl, { signal }).then(response => response.data),
        [notesUrl],
    );
    const { data: notes, error, isLoading, reload } = useResource(load, 'Failed to load the notes.', { keepPrevious: true });
    const [text, setText] = useState('');
    const [pendingDelete, setPendingDelete] = useState<StratNote | null>(null);
    const add = useAction();
    const removal = useAction();
    const toast = useToast();

    const handleAdd = async (event: FormEvent) => {
        event.preventDefault();
        if (!text.trim()) return;
        const result = await add.run(() => api.post(notesUrl, { text: text.trim() }), 'Failed to add the note.');
        if (!result.ok) return;
        setText('');
        reload();
        onNotesChanged();
    };

    const handleDelete = async () => {
        if (!pendingDelete) return;
        const result = await removal.run(() => api.delete(`${notesUrl}/${pendingDelete.id}`), 'Failed to delete the note.');
        if (!result.ok) return;
        setPendingDelete(null);
        toast.success('Note deleted.');
        reload();
        onNotesChanged();
    };

    const filled = positions.map((name, slot) => ({ slot, name, text: strat.positions[slot] })).filter(p => p.text);

    return (
        <Modal
            open
            onClose={onClose}
            title={strat.name}
            description={`${strat.mapName} · ${SIDE_LABELS[strat.side]} · ${strat.roundType}`}
            size="lg"
            footer={(
                <>
                    {canManage && (
                        <Button variant="ghost" className="mr-auto text-danger hover:text-danger" onClick={onDelete} leftIcon={<Trash2 className="size-4" aria-hidden="true" />}>
                            Delete
                        </Button>
                    )}
                    <Button variant="secondary" onClick={onClose}>Close</Button>
                    {canManage && <Button onClick={onEdit} leftIcon={<Pencil className="size-4" aria-hidden="true" />}>Edit</Button>}
                </>
            )}
        >
            <div className="flex flex-col gap-6">
                <div className="flex flex-wrap items-center gap-3">
                    <StratStatusBadge status={strat.status} />
                    {strat.link && isWebLink(strat.link) && (
                        <AnchorButton href={strat.link} target="_blank" rel="noopener noreferrer" size="sm" leftIcon={<ExternalLink className="size-4" aria-hidden="true" />}>
                            Open {linkHost(strat.link)}
                        </AnchorButton>
                    )}
                </div>

                {filled.length > 0 && (
                    <section aria-labelledby="strat-positions">
                        <h3 id="strat-positions" className="mb-2 text-sm font-semibold text-fg">Positions</h3>
                        <dl className="divide-y divide-line rounded-md border border-line">
                            {filled.map(p => (
                                <div key={p.slot} className="grid gap-1 px-3 py-2 text-sm sm:grid-cols-[8rem_1fr] sm:gap-3">
                                    <dt className="min-w-0 break-words text-fg-muted">
                                        <span className="font-semibold">{p.name}</span>
                                        {players[p.slot] && <span className="ml-2 text-xs sm:ml-0 sm:block">{players[p.slot]!.username}</span>}
                                    </dt>
                                    <dd className="break-words whitespace-pre-wrap text-fg">{p.text}</dd>
                                </div>
                            ))}
                        </dl>
                    </section>
                )}

                {strat.description && (
                    <section aria-labelledby="strat-description">
                        <h3 id="strat-description" className="mb-2 text-sm font-semibold text-fg">Description</h3>
                        <p className="text-sm leading-relaxed break-words whitespace-pre-wrap text-fg">{strat.description}</p>
                    </section>
                )}

                <section aria-labelledby="strat-notes">
                    <h3 id="strat-notes" className="mb-2 text-sm font-semibold text-fg">Notes</h3>
                    {error && <Alert tone="danger" className="mb-3">{error}</Alert>}
                    {isLoading ? (
                        <p className="text-sm text-fg-muted">Loading notes...</p>
                    ) : notes && notes.length > 0 ? (
                        <ul className="mb-3 flex flex-col gap-2">
                            {notes.map(note => (
                                <li key={note.id} className="flex gap-2 rounded-md border border-line bg-sunken px-3 py-2">
                                    <div className="min-w-0 flex-1">
                                        <p className="text-xs text-fg-subtle">
                                            <span className="font-semibold text-fg-muted">{note.authorName}</span> · {formatDateTime(note.createdAt)}
                                        </p>
                                        <p className="text-sm break-words whitespace-pre-wrap text-fg">{note.text}</p>
                                    </div>
                                    {(canManage || note.authorId === currentUserId) && (
                                        <IconButton
                                            size="sm"
                                            label={`Delete the note by ${note.authorName}`}
                                            icon={<Trash2 className="size-4" />}
                                            onClick={() => {
                                                removal.reset();
                                                setPendingDelete(note);
                                            }}
                                        />
                                    )}
                                </li>
                            ))}
                        </ul>
                    ) : (
                        <p className="mb-3 flex items-center gap-2 text-sm text-fg-muted">
                            <MessageSquare className="size-4" aria-hidden="true" /> No notes yet. Anyone on the team can add one.
                        </p>
                    )}
                    <form onSubmit={handleAdd} className="flex flex-col gap-2">
                        {add.error && <Alert tone="danger">{add.error}</Alert>}
                        <Field label="Add a note" hideLabel>
                            <Textarea value={text} onChange={e => setText(e.target.value)} rows={2} maxLength={STRAT_LIMITS.note} placeholder="Add a note for the team" />
                        </Field>
                        <div className="flex justify-end">
                            <Button type="submit" size="sm" variant="secondary" loading={add.isRunning} loadingText="Adding..." disabled={!text.trim()} leftIcon={<Plus className="size-4" aria-hidden="true" />}>
                                Add note
                            </Button>
                        </div>
                    </form>
                </section>
            </div>

            <ConfirmDialog
                open={pendingDelete !== null}
                onClose={() => setPendingDelete(null)}
                onConfirm={() => void handleDelete()}
                title="Delete this note?"
                confirmLabel="Delete note"
                busyLabel="Deleting..."
                busy={removal.isRunning}
                error={removal.error}
                tone="danger"
            >
                {pendingDelete?.authorId === currentUserId ? 'Your note is removed for everyone.' : `The note by ${pendingDelete?.authorName} is removed for everyone.`}
            </ConfirmDialog>
        </Modal>
    );
}

// ---- Positions and who plays them ---------------------------------------------------------------------

interface PositionsModalProps {
    teamId: number;
    sides: Record<MapSide, StratSide>;
    /** The side to open on. */
    initialSide: MapSide;
    onClose: () => void;
    onSaved: () => void;
}

const NOBODY = '';
const SIDES: MapSide[] = ['T', 'CT'];

export function PositionsModal({ teamId, sides, initialSide, onClose, onSaved }: PositionsModalProps) {
    const load = useCallback<ResourceLoader<TeamMember[]>>(
        signal => api.get<TeamMember[]>(`/Teams/${teamId}/members`, { signal }).then(response => response.data),
        [teamId],
    );
    const roster = useResource(load, 'Failed to load the roster.', { keepPrevious: true });
    const [side, setSide] = useState(initialSide);
    const [form, setForm] = useState(() => {
        const start = ({ positions, players }: StratSide) => ({ names: positions, picked: players.map(p => p?.userId ?? NOBODY) });
        return { T: start(sides.T), CT: start(sides.CT) };
    });
    const [changed, setChanged] = useState<Partial<Record<MapSide, boolean>>>({});
    const [submitted, setSubmitted] = useState(false);
    const save = useAction();

    // Until the roster is there, the players already assigned are the only names known.
    const people = roster.data?.map(m => ({ id: m.id, name: m.username }))
        ?? [...new Map(SIDES.flatMap(s => sides[s].players).filter(p => p !== null).map(p => [p.userId, { id: p.userId, name: p.username }])).values()];
    const playersOf = (of: MapSide) => form[of].picked.map(id => (people.some(p => p.id === id) ? id : NOBODY));

    const handleSubmit = async (event: FormEvent) => {
        event.preventDefault();
        setSubmitted(true);
        // Both sides are saved together, so a missing name may be on the side that isn't shown.
        const incomplete = [side, ...SIDES].find(s => form[s].names.some(n => !n.trim()));
        if (incomplete) {
            setSide(incomplete);
            return;
        }
        const request = (of: MapSide) => ({ names: form[of].names.map(n => n.trim()), playerIds: playersOf(of).map(id => id || null) });
        // Only what was changed here, so someone else's changes to the other side stay.
        const toSave = SIDES.filter(s => changed[s]);
        if (toSave.length === 0) {
            onClose();
            return;
        }
        const body: SavePositionsRequest = { sides: Object.fromEntries(toSave.map(s => [s, request(s)])) };
        const result = await save.run(() => api.put(`/teams/${teamId}/stratbook/positions`, body), 'Failed to save the positions.');
        if (result.ok) onSaved();
        // Someone may have left the team since the roster loaded.
        else roster.reload();
    };

    const { names } = form[side];
    const playerIds = playersOf(side);
    const change = (values: Partial<(typeof form)['T']>) => {
        setChanged(current => ({ ...current, [side]: true }));
        setForm(current => ({ ...current, [side]: { ...current[side], ...values } }));
    };

    // A player has one position per side, so giving them another takes them off the first.
    const assign = (slot: number, id: string) =>
        change({ picked: playerIds.map((current, i) => (i === slot ? id : current === id ? NOBODY : current)) });

    const playerOptions = (slot: number) => [
        { value: NOBODY, label: 'Nobody' },
        ...people.map(p => {
            const other = playerIds.indexOf(p.id);
            return { value: p.id, label: p.name, hint: other !== -1 && other !== slot ? `Now ${names[other].trim() || `position ${other + 1}`}` : undefined };
        }),
    ];

    return (
        <Modal
            open
            onClose={onClose}
            title="Positions"
            description="Each side has its own five positions. Name them the way your team calls them and pick who plays each one. A player's cheat sheet opens on their position."
            busy={save.isRunning}
            closeOnBackdrop={false}
            footer={(
                <>
                    <Button variant="ghost" onClick={onClose} disabled={save.isRunning}>Cancel</Button>
                    <Button type="submit" form="positions-form" loading={save.isRunning} loadingText="Saving...">Save positions</Button>
                </>
            )}
        >
            <form id="positions-form" onSubmit={handleSubmit} noValidate className="flex flex-col gap-3">
                {save.error && <Alert tone="danger">{save.error}</Alert>}
                {roster.error && <Alert tone="danger">{roster.error}</Alert>}
                <SegmentedControl<MapSide> label="Side" hideLabel value={side} options={SIDES.map(s => ({ value: s, label: SIDE_LABELS[s] }))} onChange={setSide} className="mb-1" />
                {names.map((name, index) => (
                    <div key={`${side}-${index}`} className="grid grid-cols-2 gap-3">
                        <Field label={`Position ${index + 1}`} error={submitted && !name.trim() ? 'Give this position a name.' : undefined}>
                            <Input
                                value={name}
                                onChange={e => change({ names: names.map((n, i) => (i === index ? e.target.value : n)) })}
                                maxLength={STRAT_LIMITS.positionName}
                                autoComplete="off"
                            />
                        </Field>
                        <Field label={`Player ${index + 1}`}>
                            <Select value={playerIds[index]} options={playerOptions(index)} onChange={id => assign(index, id)} />
                        </Field>
                    </div>
                ))}
            </form>
        </Modal>
    );
}

// ---- Round types --------------------------------------------------------------------------------------

interface RoundTypesModalProps {
    teamId: number;
    roundTypes: StratRoundType[];
    onClose: () => void;
    /** Something changed: reload, which passes the new list back in. */
    onChanged: () => void;
}

export function RoundTypesModal({ teamId, roundTypes, onClose, onChanged }: RoundTypesModalProps) {
    const [name, setName] = useState('');
    const [pendingRemoval, setPendingRemoval] = useState<StratRoundType | null>(null);
    const add = useAction();
    const removal = useAction();
    const toast = useToast();
    const presets = roundTypes.filter(t => !t.custom);
    const custom = roundTypes.filter(t => t.custom);

    const handleAdd = async (event: FormEvent) => {
        event.preventDefault();
        const trimmed = name.trim();
        if (!trimmed) return;
        const result = await add.run(() => api.post(`/teams/${teamId}/stratbook/round-types`, { name: trimmed }), 'Failed to add the round type.');
        if (!result.ok) return;
        setName('');
        toast.success(`${trimmed} added.`);
        onChanged();
    };

    const handleRemove = async () => {
        if (!pendingRemoval) return;
        const result = await removal.run(() => api.delete(`/teams/${teamId}/stratbook/round-types/${pendingRemoval.id}`), 'Failed to remove the round type.');
        onChanged();
        if (!result.ok) return;
        toast.success(`${pendingRemoval.name} removed.`);
        setPendingRemoval(null);
    };

    return (
        <Modal
            open
            onClose={onClose}
            title="Round types"
            description="The premade types are always there. Add your own next to them."
            busy={add.isRunning || removal.isRunning}
            footer={<Button variant="secondary" onClick={onClose}>Done</Button>}
        >
            <div className="flex flex-col gap-6">
                <section aria-labelledby="premade-round-types">
                    <h3 id="premade-round-types" className="mb-2 text-sm font-semibold text-fg">Premade</h3>
                    <ul className="flex flex-wrap gap-2">
                        {presets.map(t => (
                            <li key={t.name} className="flex h-9 items-center rounded-md border border-line bg-sunken px-3 text-sm text-fg">{t.name}</li>
                        ))}
                    </ul>
                </section>

                <section aria-labelledby="custom-round-types">
                    <h3 id="custom-round-types" className="mb-2 text-sm font-semibold text-fg">Your own</h3>
                    {custom.length === 0 ? (
                        <p className="text-sm text-fg-muted">None yet.</p>
                    ) : (
                        <ul className="flex flex-col gap-2">
                            {custom.map(t => (
                                <li key={t.id} className="flex items-center gap-3 rounded-md border border-line px-3 py-1.5">
                                    <span className="min-w-0 flex-1">
                                        <span className="block text-sm font-semibold break-words text-fg">{t.name}</span>
                                        <span className="block text-xs text-fg-muted">
                                            {t.stratCount === 0 ? 'Not used yet' : `Used by ${t.stratCount === 1 ? '1 strat' : `${t.stratCount} strats`}. Give them another type to remove it.`}
                                        </span>
                                    </span>
                                    <IconButton
                                        size="sm"
                                        label={`Remove ${t.name}`}
                                        icon={<Trash2 className="size-4" />}
                                        disabled={t.stratCount > 0}
                                        onClick={() => {
                                            removal.reset();
                                            setPendingRemoval(t);
                                        }}
                                    />
                                </li>
                            ))}
                        </ul>
                    )}
                </section>

                <form onSubmit={handleAdd} className="flex flex-col gap-2">
                    {add.error && <Alert tone="danger">{add.error}</Alert>}
                    <div className="flex items-end gap-2">
                        <Field label="New round type" className="flex-1">
                            <Input value={name} onChange={e => setName(e.target.value)} maxLength={STRAT_LIMITS.roundType} placeholder="Eco" autoComplete="off" />
                        </Field>
                        <Button type="submit" variant="secondary" loading={add.isRunning} loadingText="Adding..." disabled={!name.trim()} leftIcon={<Plus className="size-4" aria-hidden="true" />}>
                            Add
                        </Button>
                    </div>
                </form>
            </div>

            <ConfirmDialog
                open={pendingRemoval !== null}
                onClose={() => setPendingRemoval(null)}
                onConfirm={() => void handleRemove()}
                title={`Remove ${pendingRemoval?.name ?? ''}?`}
                confirmLabel="Remove type"
                busyLabel="Removing..."
                busy={removal.isRunning}
                error={removal.error}
            >
                It can be added again later.
            </ConfirmDialog>
        </Modal>
    );
}
