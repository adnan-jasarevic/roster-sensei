import { useCallback, useMemo, useRef, useState } from 'react';
import { BookOpen, ListPlus, Plus, SearchX, Users } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useStratbook } from '../hooks/use-stratbook';
import { useStratSheet } from '../hooks/use-strat-sheet';
import { cellValue, isBlank, isUnsaved, needsName, newRow, withEdits, type SheetRow } from '../lib/strat-sheet';
import { SIDE_LABELS, countByMap } from '../lib/stratbook';
import { type MapSide, type Strat, type Team, canManageTeam } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { PanelSkeleton } from '../components/page-skeletons';
import TeamGate from '../components/team-gate';
import { StratTable } from '../components/strat-table';
import StratbookTabs from '../components/stratbook-tabs';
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
    | { kind: 'view'; id: number }
    | { kind: 'edit'; id: number }
    /** `from` is where Cancel goes back to. */
    | { kind: 'delete'; id: number; from: 'table' | 'view' }
    | { kind: 'positions' }
    | { kind: 'roundTypes' };

const NO_DIALOG: Dialog = { kind: 'none' };

const SIDE_OPTIONS = [
    { value: 'T' as const, label: 'T side' },
    { value: 'CT' as const, label: 'CT side' },
];

const ALL_TYPES = '';

function StratbookContent({ team }: { team: Team }) {
    const { book, current, setPlace, error, isLoading, isFetching, reload } = useStratbook(team.id);
    const canManage = canManageTeam(team);
    const toast = useToast();
    const removal = useAction();

    const [roundType, setRoundType] = useState(ALL_TYPES);
    const [dialog, setDialog] = useState<Dialog>(NO_DIALOG);
    const closeDialog = () => setDialog(NO_DIALOG);
    const { sheet, rows, nextKey } = useStratSheet(team.id, book, reload);
    const tableRef = useRef<HTMLDivElement>(null);

    const stratOf = (id: number) => rows.find(r => r.id === id)?.saved;

    const handleDelete = async (strat: Strat) => {
        const result = await removal.run(() => api.delete(`/teams/${team.id}/stratbook/strats/${strat.id}`), 'Failed to delete the strat.');
        if (!result.ok) return;
        closeDialog();
        const row = rows.find(r => r.id === strat.id);
        if (row) sheet.remove(row.key);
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

    const map = current?.map;
    const side = current?.side ?? 'T';
    const firstType = typeFilter ?? book?.roundTypes[0]?.name ?? 'Setround';
    const shown = useMemo(() => {
        if (!map) return [];
        const here = rows.filter(r => r.saved.mapName === map && r.saved.side === side && (typeFilter === null || r.id === null || r.saved.roundType === typeFilter));
        if (!canManage) return here;
        const blank = newRow(nextKey, map, side, firstType);
        // There's always one new row at the end without a name, to write the next strat in.
        const open = here.find(r => r.id === null && !cellValue(r, 'name').trim());
        if (!open) return [...here, blank];
        // Emptied again, it follows the round type that is filtered on now.
        return isBlank(open) ? here.map(r => (r === open ? { ...open, saved: blank.saved } : r)) : here;
    }, [rows, nextKey, map, side, typeFilter, firstType, canManage]);
    const hasStrats = shown.some(r => r.id !== null || !isBlank(r));

    const openStrat = useCallback((id: number) => setDialog({ kind: 'view', id }), []);
    const { reset: resetRemoval } = removal;
    const askDelete = useCallback((id: number) => {
        resetRemoval();
        setDialog({ kind: 'delete', id, from: 'table' });
    }, [resetRemoval]);

    const goToNewRow = () => {
        // The last one: the new rows before it have a name and are being saved.
        const cell = Array.from(tableRef.current?.querySelectorAll<HTMLElement>('[data-new] [data-cell="name"]') ?? []).at(-1);
        cell?.scrollIntoView({ block: 'center' });
        cell?.focus({ preventScroll: true });
    };

    return (
        <PageContainer wide>
            <PageHeader
                title="Stratbook"
                description={canManage
                    ? 'Type in the table to add or change a strat. It saves when you leave the cell.'
                    : "Your team's strats for every map and side, with what each position does."}
                actions={book && canManage && (
                    <>
                        <Button variant="secondary" onClick={() => setDialog({ kind: 'positions' })} leftIcon={<Users className="size-4" aria-hidden="true" />}>Positions</Button>
                        <Button variant="secondary" onClick={() => setDialog({ kind: 'roundTypes' })} leftIcon={<ListPlus className="size-4" aria-hidden="true" />}>Round types</Button>
                        <Button onClick={goToNewRow} leftIcon={<Plus className="size-4" aria-hidden="true" />}>Add strat</Button>
                    </>
                )}
            />
            <StratbookTabs />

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
                    <div className="mb-4 flex flex-col gap-4">
                        <MapPicker maps={book.maps} counts={countByMap(rows.filter(r => r.id !== null).map(r => r.saved), side)} map={current.map} onMap={next => setPlace({ ...current, map: next })} />
                        <div className="flex flex-wrap items-center gap-4">
                            <SegmentedControl<MapSide> label="Side" hideLabel value={side} options={SIDE_OPTIONS} onChange={next => setPlace({ ...current, side: next })} />
                            <div className="w-48">
                                <Select aria-label="Round type" value={typeFilter ?? ALL_TYPES} options={roundTypeOptions} onChange={setRoundType} />
                            </div>
                            {canManage && <SaveState rows={rows} />}
                        </div>
                    </div>
                    {!hasStrats && canManage && (
                        <p className="mb-3 flex flex-wrap items-center gap-x-4 gap-y-2 text-sm text-fg-muted">
                            {typeFilter
                                ? `No ${typeFilter} strats here yet. Write the first one in the row below.`
                                : `No ${side} strats on ${current.map} yet. Write the first one in the row below.`}
                            {typeFilter && <Button size="sm" variant="secondary" onClick={() => setRoundType(ALL_TYPES)}>Show all round types</Button>}
                        </p>
                    )}
                    {hasStrats || canManage ? (
                        <StratTable
                            // A new table per map and side, so each one starts scrolled to the top.
                            key={`${current.map}-${side}`}
                            sheet={sheet}
                            rows={shown}
                            side={book.sides[side]}
                            roundTypes={book.roundTypes}
                            canManage={canManage}
                            label={`${current.map} ${SIDE_LABELS[side]} strats`}
                            scrollRef={tableRef}
                            onOpen={openStrat}
                            onDelete={askDelete}
                        />
                    ) : (
                        <Card>
                            {typeFilter ? (
                                <EmptyState icon={<SearchX />} title="No strats of this round type here" action={<Button variant="secondary" onClick={() => setRoundType(ALL_TYPES)}>Show all round types</Button>} />
                            ) : (
                                <EmptyState
                                    icon={<BookOpen />}
                                    title={`No ${side} strats on ${current.map} yet`}
                                    description="The Owner, Captain, Officers and Coaches add strats. You can read them and add notes."
                                />
                            )}
                        </Card>
                    )}
                </>
            )}

            {book && dialog.kind === 'edit' && stratOf(dialog.id) && (
                <StratFormModal
                    teamId={team.id}
                    strat={withEdits(rows.find(r => r.id === dialog.id)!)}
                    maps={book.maps}
                    sides={book.sides}
                    roundTypes={book.roundTypes}
                    onClose={() => setDialog({ kind: 'view', id: dialog.id })}
                    onSaved={saved => {
                        sheet.savedInForm(dialog.id, saved);
                        setDialog({ kind: 'view', id: dialog.id });
                        toast.success(`${saved.name} saved.`);
                        reload();
                    }}
                    onStale={onStale}
                />
            )}
            {book && (dialog.kind === 'view' || (dialog.kind === 'delete' && dialog.from === 'view')) && stratOf(dialog.id) && (
                <StratDetailsModal
                    teamId={team.id}
                    strat={stratOf(dialog.id)!}
                    positions={book.sides[stratOf(dialog.id)!.side].positions}
                    players={book.sides[stratOf(dialog.id)!.side].players}
                    currentUserId={book.currentUserId}
                    canManage={canManage}
                    onClose={closeDialog}
                    onEdit={() => {
                        // A cell that is still saving would make the form's save look like someone else was first.
                        void sheet.settled().then(() => setDialog(now => (now === dialog ? { kind: 'edit', id: dialog.id } : now)));
                    }}
                    onDelete={() => {
                        removal.reset();
                        setDialog({ kind: 'delete', id: dialog.id, from: 'view' });
                    }}
                    onNotesChanged={reload}
                />
            )}
            <ConfirmDialog
                open={dialog.kind === 'delete'}
                onClose={() => dialog.kind === 'delete' && setDialog(dialog.from === 'view' ? { kind: 'view', id: dialog.id } : NO_DIALOG)}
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
                    sides={book.sides}
                    initialSide={side}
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

interface MapPickerProps {
    maps: string[];
    counts: Map<string, number>;
    map: string;
    onMap: (map: string) => void;
}

function MapPicker({ maps, counts, map, onMap }: MapPickerProps) {
    return (
        <SegmentedControl
            label="Map"
            hideLabel
            value={map}
            options={maps.map(m => ({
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
    );
}

/** Says when the table is saved, for every map: a row with a problem may be on another one. */
function SaveState({ rows }: { rows: SheetRow[] }) {
    const stuck = rows.filter(r => r.problem || needsName(r) || Object.keys(r.invalid).length > 0);
    const places = [...new Set(stuck.map(r => `${r.saved.mapName} ${r.saved.side}`))].join(', ');
    return (
        <p role="status" className={stuck.length > 0 ? 'text-sm font-medium text-danger' : 'text-sm text-fg-muted'}>
            {stuck.length > 0 ? `Not everything is saved: ${places}` : rows.some(r => r.saving) ? 'Saving...' : rows.some(isUnsaved) ? 'Editing' : 'All changes saved'}
        </p>
    );
}
