import { useState } from 'react';
import { BookOpen, ChevronRight, Crosshair } from 'lucide-react';
import { useStratbook } from '../hooks/use-stratbook';
import { SIDE_LABELS, assignedSlot, countByMap, loadPosition, savePosition, stratsFor } from '../lib/stratbook';
import { type MapSide, type Strat, type StratPlayer, type Team, canManageTeam } from '../types';
import PageHeader, { PageContainer } from '../components/page-header';
import { PanelSkeleton } from '../components/page-skeletons';
import TeamGate from '../components/team-gate';
import { StratStatusBadge } from '../components/stratbook-badges';
import { StratDetailsModal } from '../components/stratbook-dialogs';
import StratbookTabs from '../components/stratbook-tabs';
import { Alert, Button, Card, EmptyState, ErrorState, Field, LoadingRegion, SegmentedControl, Select } from '../components/ui';

/** For during a match: what one position does in each strat, and nothing else until a strat is opened. */
export default function CheatSheetPage() {
    return (
        <TeamGate title="Cheat sheet">
            {team => <CheatSheetContent key={team.id} team={team} />}
        </TeamGate>
    );
}

const SIDE_OPTIONS = [
    { value: 'T' as const, label: 'T' },
    { value: 'CT' as const, label: 'CT' },
];

function CheatSheetContent({ team }: { team: Team }) {
    const { book, current, setPlace, error, isLoading, isFetching, reload } = useStratbook(team.id);
    const [picked, setPicked] = useState<Partial<Record<MapSide, number>>>({});
    const [openId, setOpenId] = useState<number | null>(null);
    const openStrat = book?.strats.find(s => s.id === openId);

    // Someone with a position always starts on it. Another one can be looked at, for example to stand in,
    // but only a pick by someone without a position is remembered.
    // Each side has its own positions, so all of this goes by the side on screen.
    const side = current?.side ?? 'T';
    const assigned = book ? assignedSlot(book, side) : null;
    const slot = picked[side] ?? assigned ?? loadPosition(team.id, side);
    const pickPosition = (next: number) => {
        setPicked(all => ({ ...all, [side]: next }));
        if (assigned === null) savePosition(team.id, side, next);
    };

    return (
        <PageContainer>
            <PageHeader title="Cheat sheet" description="Only your job in each strat, to check during a match. Open a strat to see the rest of it." />
            <StratbookTabs />

            {error && book && <Alert tone="danger" className="mb-4">{error}</Alert>}

            {isLoading ? (
                <LoadingRegion label="Loading the cheat sheet" className="flex flex-col gap-4">
                    <PanelSkeleton height="h-16" />
                    <PanelSkeleton height="h-80" />
                </LoadingRegion>
            ) : !book || !current ? (
                <Card>
                    <ErrorState title="Couldn't load the cheat sheet" message={error ?? ''} onRetry={reload} retrying={isFetching} />
                </Card>
            ) : slot === null ? (
                <Card>
                    <SegmentedControl<MapSide> label="Side" hideLabel value={side} options={SIDE_OPTIONS} onChange={next => setPlace({ ...current, side: next })} className="px-4 pt-4 text-center" />
                    <EmptyState
                        icon={<Crosshair />}
                        title={`Which position do you play on ${SIDE_LABELS[side]}?`}
                        description={canManageTeam(team)
                            ? "You aren't assigned to one yet. Pick one here, or assign everyone with Positions on the All strats tab."
                            : "Your Captain, Officers or Coach haven't assigned you to one yet. Until they do, pick one here."}
                        action={(
                            <div className="flex flex-wrap justify-center gap-2">
                                {book.sides[side].positions.map((position, i) => (
                                    <Button key={i} variant="secondary" onClick={() => pickPosition(i)}>{position}</Button>
                                ))}
                            </div>
                        )}
                    />
                </Card>
            ) : (
                <>
                    <Picker
                        maps={book.maps}
                        counts={countByMap(book.strats, side)}
                        positions={book.sides[side].positions}
                        players={book.sides[side].players}
                        currentUserId={book.currentUserId}
                        map={current.map}
                        side={current.side}
                        slot={slot}
                        onMap={map => setPlace({ ...current, map })}
                        onSide={side => setPlace({ ...current, side })}
                        onSlot={pickPosition}
                    />
                    <JobList
                        strats={stratsFor(book, current.map, current.side, null)}
                        position={book.sides[side].positions[slot]}
                        slot={slot}
                        map={current.map}
                        side={current.side}
                        onOpen={setOpenId}
                    />
                </>
            )}

            {/* Strats are edited on the other tab, so nothing here can be changed by a stray click mid-match. */}
            {book && openStrat && (
                <StratDetailsModal
                    teamId={team.id}
                    strat={openStrat}
                    positions={book.sides[openStrat.side].positions}
                    players={book.sides[openStrat.side].players}
                    currentUserId={book.currentUserId}
                    canManage={false}
                    onClose={() => setOpenId(null)}
                    onNotesChanged={reload}
                />
            )}
        </PageContainer>
    );
}

interface PickerProps {
    maps: string[];
    counts: Map<string, number>;
    positions: string[];
    players: (StratPlayer | null)[];
    currentUserId: string;
    map: string;
    side: MapSide;
    slot: number;
    onMap: (map: string) => void;
    onSide: (side: MapSide) => void;
    onSlot: (slot: number) => void;
}

/** Kept to one or two short rows, so the strats start near the top on a phone. */
function Picker({ maps, counts, positions, players, currentUserId, map, side, slot, onMap, onSide, onSlot }: PickerProps) {
    return (
        <div className="mb-6 flex flex-wrap items-end gap-x-4 gap-y-3">
            <Field label="Map" className="min-w-40 flex-1 sm:w-48 sm:flex-none">
                <Select
                    value={map}
                    options={maps.map(m => {
                        const count = counts.get(m) ?? 0;
                        return { value: m, label: m, hint: count === 1 ? '1 strat' : `${count} strats` };
                    })}
                    onChange={onMap}
                />
            </Field>
            <SegmentedControl<MapSide> label="Side" value={side} options={SIDE_OPTIONS} onChange={onSide} />
            <Field label="Position" className="w-full sm:w-48">
                <Select
                    value={slot}
                    options={positions.map((name, i) => ({ value: i, label: name, hint: players[i]?.userId === currentUserId ? 'You' : players[i]?.username }))}
                    onChange={onSlot}
                />
            </Field>
        </div>
    );
}

interface JobListProps {
    strats: Strat[];
    position: string;
    slot: number;
    map: string;
    side: MapSide;
    onOpen: (id: number) => void;
}

function JobList({ strats, position, slot, map, side, onOpen }: JobListProps) {
    if (strats.length === 0) {
        return (
            <Card>
                <EmptyState icon={<BookOpen />} title={`No ${side} strats on ${map} yet`} description="Strats your team adds on the All strats tab show up here." />
            </Card>
        );
    }

    // Already sorted by round type, so each type's strats are next to each other.
    const groups: { roundType: string; strats: Strat[] }[] = [];
    for (const strat of strats) {
        const last = groups.at(-1);
        if (last?.roundType === strat.roundType) last.strats.push(strat);
        else groups.push({ roundType: strat.roundType, strats: [strat] });
    }

    return (
        <div className="flex flex-col gap-6" role="region" aria-label={`${position} on ${map}, ${SIDE_LABELS[side]}`}>
            {groups.map(group => (
                <section key={group.roundType} aria-label={group.roundType}>
                    <h2 className="mb-2 text-base font-bold break-words text-fg">{group.roundType}</h2>
                    <Card className="overflow-hidden">
                        <ul className="divide-y divide-line">
                            {group.strats.map(strat => (
                                <li key={strat.id}>
                                    <button
                                        type="button"
                                        onClick={() => onOpen(strat.id)}
                                        className="flex w-full items-center gap-3 px-4 py-3 text-left transition-colors duration-150 hover:bg-hover focus-visible:-outline-offset-2 sm:px-5"
                                    >
                                        <span className="grid min-w-0 flex-1 items-baseline gap-x-6 gap-y-1 md:grid-cols-[16rem_1fr]">
                                            <span className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1">
                                                <span className="min-w-0 text-base font-semibold break-words text-fg-muted">{strat.name}</span>
                                                {strat.status === 'NotReady' && <StratStatusBadge status={strat.status} />}
                                            </span>{' '}
                                            {strat.positions[slot] ? (
                                                <span className="min-w-0 text-lg leading-snug font-semibold break-words whitespace-pre-wrap text-fg">{strat.positions[slot]}</span>
                                            ) : (
                                                <span className="min-w-0 text-sm text-fg-muted">Nothing written for {position}</span>
                                            )}
                                        </span>
                                        <ChevronRight className="size-5 shrink-0 text-fg-subtle" aria-hidden="true" />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    </Card>
                </section>
            ))}
        </div>
    );
}
