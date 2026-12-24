import { useCallback, useEffect, useState } from 'react';
import { BookOpen, ExternalLink, ListPlus, MessageSquare, Plus, SearchX, Users } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { cx } from '../lib/cx';
import { SIDE_LABELS, countByMap, emptyStrat, isWebLink, linkHost, loadPlace, savePlace, stratsFor, toRequest } from '../lib/stratbook';
import { type MapSide, type Strat, type Stratbook, type Team, canManageTeam } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { PanelSkeleton } from '../components/page-skeletons';
import TeamGate from '../components/team-gate';
import { StratStatusBadge } from '../components/stratbook-badges';
import { PositionsModal, RoundTypesModal, StratDetailsModal, StratFormModal } from '../components/stratbook-dialogs';
import { Alert, Button, Card, ConfirmDialog, EmptyState, ErrorState, LoadingRegion, SegmentedControl, Select, useToast } from '../components/ui';

export default function StratbookPage() {
    return (
        <TeamGate title="Stratbook">
            {team => <StratbookContent key={team.id} team={team} />}
        </TeamGate>
    );
}

type Dialog =
    | { kind: 'none' }
    | { kind: 'add' }
    | { kind: 'view'; id: number }
    | { kind: 'edit'; id: number }
    | { kind: 'delete'; id: number }
    | { kind: 'positions' }
    | { kind: 'roundTypes' };

const NO_DIALOG: Dialog = { kind: 'none' };

const SIDE_OPTIONS = [
    { value: 'T' as const, label: 'T side' },
    { value: 'CT' as const, label: 'CT side' },
];

const ALL_TYPES = '';

function StratbookContent({ team }: { team: Team }) {
    const load = useCallback<ResourceLoader<Stratbook>>(
        signal => api.get<Stratbook>(`/teams/${team.id}/stratbook`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: book, error, isLoading, isFetching, reload } = useResource(load, 'Failed to load the stratbook.', { keepPrevious: true });
    const canManage = canManageTeam(team);
    const toast = useToast();
    const removal = useAction();

    const [place, setPlace] = useState<{ map: string; side: MapSide } | null>(null);
    const [roundType, setRoundType] = useState(ALL_TYPES);
    const [dialog, setDialog] = useState<Dialog>(NO_DIALOG);
    const closeDialog = () => setDialog(NO_DIALOG);

    // The last map and side are only known once the map list has loaded.
    const current = place ?? (book ? loadPlace(book.maps) : null);
    useEffect(() => {
        if (place) savePlace(place);
    }, [place]);

    const stratOf = (id: number) => book?.strats.find(s => s.id === id);

    const handleDelete = async (strat: Strat) => {
        const result = await removal.run(() => api.delete(`/teams/${team.id}/stratbook/strats/${strat.id}`), 'Failed to delete the strat.');
        if (!result.ok) return;
        closeDialog();
        toast.success(`${strat.name} deleted.`);
        reload();
    };

    // A changed strat keeps the form open, so what was typed can be copied. A deleted one has nothing to go back to.
    const onStale = (deleted: boolean) => {
        if (deleted) {
            toast.error('Someone else deleted this strat.');
            closeDialog();
        }
        reload();
    };

    const roundTypeOptions = [
        { value: ALL_TYPES, label: 'All round types' },
        ...(book?.roundTypes ?? []).map(t => ({ value: t.name, label: t.name })),
    ];
    // A type that was removed while it was picked: show everything again.
    const typeFilter = roundType && book?.roundTypes.some(t => t.name === roundType) ? roundType : null;

    return (
        <PageContainer>
            <PageHeader
                title="Stratbook"
                description="Your team's strats for every map and side, with what each position does."
                actions={book && canManage && (
                    <>
                        <Button variant="secondary" onClick={() => setDialog({ kind: 'positions' })} leftIcon={<Users className="size-4" aria-hidden="true" />}>Positions</Button>
                        <Button variant="secondary" onClick={() => setDialog({ kind: 'roundTypes' })} leftIcon={<ListPlus className="size-4" aria-hidden="true" />}>Round types</Button>
                        <Button onClick={() => setDialog({ kind: 'add' })} leftIcon={<Plus className="size-4" aria-hidden="true" />}>Add strat</Button>
                    </>
                )}
            />

            {error && book && <Alert tone="danger" className="mb-4">{error}</Alert>}

            {isLoading ? (
                <LoadingRegion label="Loading the stratbook" className="flex flex-col gap-4">
                    <PanelSkeleton height="h-24" />
                    <PanelSkeleton height="h-80" />
                </LoadingRegion>
            ) : !book || !current ? (
                <Card>
                    <ErrorState title="Couldn't load the stratbook" message={error ?? ''} onRetry={reload} retrying={isFetching} />
                </Card>
            ) : (
                <>
                    <Picker
                        book={book}
                        map={current.map}
                        side={current.side}
                        roundType={typeFilter ?? ALL_TYPES}
                        roundTypeOptions={roundTypeOptions}
                        onMap={map => setPlace({ ...current, map })}
                        onSide={side => setPlace({ ...current, side })}
                        onRoundType={setRoundType}
                    />
                    <StratTable
                        book={book}
                        strats={stratsFor(book, current.map, current.side, typeFilter)}
                        map={current.map}
                        side={current.side}
                        filtered={typeFilter !== null}
                        canManage={canManage}
                        onOpen={id => setDialog({ kind: 'view', id })}
                        onAdd={() => setDialog({ kind: 'add' })}
                        onClearFilter={() => setRoundType(ALL_TYPES)}
                    />
                </>
            )}

            {book && current && dialog.kind === 'add' && (
                <StratFormModal
                    teamId={team.id}
                    strat={null}
                    initial={{ ...emptyStrat(current.map, current.side, book.roundTypes), roundType: typeFilter ?? book.roundTypes[0]?.name ?? 'Setround' }}
                    maps={book.maps}
                    positions={book.positions}
                    roundTypes={book.roundTypes}
                    onClose={closeDialog}
                    onSaved={saved => {
                        closeDialog();
                        // Show the map and side it was added to, which may not be the ones on screen.
                        setPlace({ map: saved.mapName, side: saved.side });
                        if (typeFilter !== saved.roundType) setRoundType(ALL_TYPES);
                        toast.success(`${saved.name} added.`);
                        reload();
                    }}
                    onStale={onStale}
                />
            )}
            {book && dialog.kind === 'edit' && stratOf(dialog.id) && (
                <StratFormModal
                    teamId={team.id}
                    strat={stratOf(dialog.id)!}
                    initial={toRequest(stratOf(dialog.id)!)}
                    maps={book.maps}
                    positions={book.positions}
                    roundTypes={book.roundTypes}
                    onClose={() => setDialog({ kind: 'view', id: dialog.id })}
                    onSaved={saved => {
                        setDialog({ kind: 'view', id: dialog.id });
                        toast.success(`${saved.name} saved.`);
                        reload();
                    }}
                    onStale={onStale}
                />
            )}
            {book && (dialog.kind === 'view' || dialog.kind === 'delete') && stratOf(dialog.id) && (
                <StratDetailsModal
                    teamId={team.id}
                    strat={stratOf(dialog.id)!}
                    positions={book.positions}
                    currentUserId={book.currentUserId}
                    canManage={canManage}
                    onClose={closeDialog}
                    onEdit={() => setDialog({ kind: 'edit', id: dialog.id })}
                    onDelete={() => {
                        removal.reset();
                        setDialog({ kind: 'delete', id: dialog.id });
                    }}
                    onNotesChanged={reload}
                />
            )}
            <ConfirmDialog
                open={dialog.kind === 'delete'}
                onClose={() => dialog.kind === 'delete' && setDialog({ kind: 'view', id: dialog.id })}
                onConfirm={() => {
                    const strat = dialog.kind === 'delete' ? stratOf(dialog.id) : undefined;
                    if (strat) void handleDelete(strat);
                }}
                title={`Delete ${dialog.kind === 'delete' ? stratOf(dialog.id)?.name ?? 'strat' : 'strat'}?`}
                confirmLabel="Delete strat"
                busyLabel="Deleting..."
                busy={removal.isRunning}
                error={removal.error}
                tone="danger"
            >
                The strat and its notes are deleted for the whole team.
            </ConfirmDialog>
            {book && dialog.kind === 'positions' && (
                <PositionsModal
                    teamId={team.id}
                    positions={book.positions}
                    onClose={closeDialog}
                    onSaved={() => {
                        closeDialog();
                        toast.success('Positions saved.');
                        reload();
                    }}
                />
            )}
            {book && dialog.kind === 'roundTypes' && (
                <RoundTypesModal teamId={team.id} roundTypes={book.roundTypes} onClose={closeDialog} onChanged={reload} />
            )}
        </PageContainer>
    );
}

interface PickerProps {
    book: Stratbook;
    map: string;
    side: MapSide;
    roundType: string;
    roundTypeOptions: { value: string; label: string }[];
    onMap: (map: string) => void;
    onSide: (side: MapSide) => void;
    onRoundType: (roundType: string) => void;
}

function Picker({ book, map, side, roundType, roundTypeOptions, onMap, onSide, onRoundType }: PickerProps) {
    const counts = countByMap(book, side);
    return (
        <div className="mb-4 flex flex-col gap-4">
            <SegmentedControl
                label="Map"
                hideLabel
                value={map}
                options={book.maps.map(m => ({
                    value: m,
                    label: (
                        <>
                            {m}
                            {counts.get(m) ? <span className="ml-1.5 text-xs opacity-75 tabular-nums">{counts.get(m)}</span> : null}
                        </>
                    ),
                }))}
                onChange={onMap}
            />
            <div className="flex flex-wrap items-center gap-4">
                <SegmentedControl<MapSide> label="Side" hideLabel value={side} options={SIDE_OPTIONS} onChange={onSide} />
                <div className="w-48">
                    <Select aria-label="Round type" value={roundType} options={roundTypeOptions} onChange={onRoundType} />
                </div>
            </div>
        </div>
    );
}

interface StratTableProps {
    book: Stratbook;
    strats: Strat[];
    map: string;
    side: MapSide;
    filtered: boolean;
    canManage: boolean;
    onOpen: (id: number) => void;
    onAdd: () => void;
    onClearFilter: () => void;
}

const cell = 'px-3 py-2.5 align-top first:pl-5 last:pr-5';
const headCell = cx(cell, 'text-left font-medium whitespace-nowrap');

function StratTable({ book, strats, map, side, filtered, canManage, onOpen, onAdd, onClearFilter }: StratTableProps) {
    if (strats.length === 0) {
        return (
            <Card>
                {filtered ? (
                    <EmptyState icon={<SearchX />} title="No strats of this round type here" action={<Button variant="secondary" onClick={onClearFilter}>Show all round types</Button>} />
                ) : (
                    <EmptyState
                        icon={<BookOpen />}
                        title={`No ${side} strats on ${map} yet`}
                        description={canManage ? 'Write down the plays your team runs, with what each position does.' : 'The Owner, Captain, Officers and Coaches add strats. You can read them and add notes.'}
                        action={canManage && <Button onClick={onAdd} leftIcon={<Plus className="size-4" aria-hidden="true" />}>Add strat</Button>}
                    />
                )}
            </Card>
        );
    }

    return (
        <Card className="overflow-hidden">
            {/* `relative` keeps the sr-only caption inside the scrolling area, so it can't widen the page. */}
            <div className="relative overflow-x-auto" tabIndex={0} role="region" aria-label={`${map} ${SIDE_LABELS[side]} strats`}>
                <table className="w-full min-w-[64rem] text-sm">
                    <caption className="sr-only">{`${map} ${SIDE_LABELS[side]} strats. Open a strat by its name to see everything and the notes.`}</caption>
                    <thead className="text-fg-muted">
                        <tr className="border-b border-line">
                            <th scope="col" className={headCell}>Type</th>
                            <th scope="col" className={headCell}>Name</th>
                            {book.positions.map((position, i) => <th key={i} scope="col" className={headCell}>{position}</th>)}
                            <th scope="col" className={headCell}>Description</th>
                            <th scope="col" className={headCell}>Link</th>
                            <th scope="col" className={headCell}>Status</th>
                            <th scope="col" className={headCell}><span className="sr-only">Notes</span><MessageSquare className="size-4" aria-hidden="true" /></th>
                        </tr>
                    </thead>
                    <tbody className="divide-y divide-line text-fg">
                        {strats.map(strat => (
                            <tr key={strat.id} className="transition-colors duration-150 hover:bg-hover">
                                <td className={cx(cell, 'whitespace-nowrap text-fg-muted')}>{strat.roundType}</td>
                                <th scope="row" className={cx(cell, 'text-left font-semibold')}>
                                    <button type="button" onClick={() => onOpen(strat.id)} className="max-w-48 text-left break-words underline-offset-2 hover:underline">
                                        {strat.name}
                                    </button>
                                </th>
                                {strat.positions.map((text, i) => (
                                    <td key={i} className={cx(cell, 'max-w-40')}>
                                        <span className="line-clamp-3 break-words text-fg-muted">{text}</span>
                                    </td>
                                ))}
                                <td className={cx(cell, 'max-w-64')}>
                                    <span className="line-clamp-3 break-words text-fg-muted">{strat.description}</span>
                                </td>
                                <td className={cx(cell, 'whitespace-nowrap')}>
                                    {strat.link && isWebLink(strat.link) && (
                                        <a href={strat.link} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 text-accent-text underline-offset-2 hover:underline">
                                            <ExternalLink className="size-4" aria-hidden="true" />
                                            {linkHost(strat.link)}
                                            <span className="sr-only">(opens in a new tab)</span>
                                        </a>
                                    )}
                                </td>
                                <td className={cx(cell, 'whitespace-nowrap')}><StratStatusBadge status={strat.status} /></td>
                                <td className={cx(cell, 'text-fg-muted tabular-nums')}>
                                    {strat.noteCount > 0 && (
                                        <>
                                            {strat.noteCount}
                                            <span className="sr-only">{strat.noteCount === 1 ? ' note' : ' notes'}</span>
                                        </>
                                    )}
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
        </Card>
    );
}
