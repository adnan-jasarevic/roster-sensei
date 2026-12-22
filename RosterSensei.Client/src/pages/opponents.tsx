import { useCallback, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, ChevronRight, Combine, Map as MapIcon, NotebookPen, Pencil, SearchX, Swords, X } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import { cx } from '../lib/cx';
import { formatDate, formatDateTime } from '../lib/format';
import { matchLink } from '../lib/notifications';
import { OPPONENTS_PATH, opponentLink, recordText, searchOpponents } from '../lib/opponents';
import { type MapStats, type MatchOutcome, type Opponent, type OpponentResult, type OpponentUpcomingMatch, type Team, canManageTeam } from '../types';
import { OutcomeBadge, UpcomingBadge } from '../components/domain-badges';
import MatchesTabs from '../components/matches-tabs';
import { MergeOpponentModal, RenameOpponentModal } from '../components/opponent-dialogs';
import PageHeader, { PageContainer } from '../components/page-header';
import { ListSkeleton } from '../components/page-skeletons';
import ScoutingNotes from '../components/scouting-notes';
import TeamGate from '../components/team-gate';
import { Alert, Button, Card, CardHeader, ConfirmDialog, EmptyState, ErrorState, Field, IconButton, Input, LinkButton, useToast } from '../components/ui';

export default function Opponents() {
    return (
        <TeamGate title="Opponents">
            {team => <OpponentsContent key={team.id} team={team} />}
        </TeamGate>
    );
}

// The list and one opponent share the loaded data, so going back and forth between them is instant.
function OpponentsContent({ team }: { team: Team }) {
    const { opponentId } = useParams();
    const load = useCallback<ResourceLoader<Opponent[]>>(
        signal => api.get<Opponent[]>(`/Opponents/${team.id}`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: opponents, error, isLoading, isFetching, reload } = useResource(load, 'Failed to load opponents.');
    const [search, setSearch] = useState('');

    if (opponents && opponentId) {
        const opponent = opponents.find(o => String(o.id) === opponentId);
        return (
            <PageContainer>
                <Link to={OPPONENTS_PATH} className="mb-3 inline-flex h-11 items-center gap-1.5 text-sm font-semibold text-fg-muted hover:text-fg">
                    <ArrowLeft className="size-4" aria-hidden="true" />
                    All opponents
                </Link>
                {error && <Alert tone="danger" className="mb-4">{error}</Alert>}
                {opponent ? (
                    <OpponentDetails key={opponent.id} team={team} opponent={opponent} opponents={opponents} reload={reload} />
                ) : (
                    <>
                        <PageHeader title="Opponent not found" />
                        <Card>
                            <EmptyState
                                icon={<SearchX />}
                                title={`${team.name} has no such opponent`}
                                description="It may have been merged with another one, or belong to another of your teams."
                                action={<LinkButton to={OPPONENTS_PATH}>See all opponents</LinkButton>}
                            />
                        </Card>
                    </>
                )}
            </PageContainer>
        );
    }

    const found = searchOpponents(opponents ?? [], search);
    return (
        <PageContainer>
            <PageHeader title="Opponents" description="Your record against every team you play, and what you know about them." />
            <MatchesTabs />

            {error && opponents && <Alert tone="danger" className="mb-4">{error}</Alert>}

            {opponents && opponents.length > 0 && (
                <Field label="Search opponents" hideLabel className="mb-4 sm:max-w-xs">
                    <Input type="search" value={search} onChange={e => setSearch(e.target.value)} placeholder="Search opponents" autoComplete="off" />
                </Field>
            )}

            <Card className="overflow-hidden">
                {isLoading ? (
                    <ListSkeleton rows={6} label="Loading opponents" />
                ) : !opponents ? (
                    <ErrorState title="Couldn't load opponents" message={error ?? ''} onRetry={reload} retrying={isFetching} />
                ) : opponents.length === 0 ? (
                    <EmptyState
                        icon={<Swords />}
                        title="No opponents yet"
                        description="Teams appear here once you add a match against them."
                        action={<LinkButton to="/matches">Go to matches</LinkButton>}
                    />
                ) : found.length === 0 ? (
                    <EmptyState icon={<SearchX />} title={`No opponent matches "${search.trim()}"`} action={<Button variant="secondary" onClick={() => setSearch('')}>Clear search</Button>} />
                ) : (
                    <ul className="divide-y divide-line">
                        {found.map(opponent => <OpponentRow key={opponent.id} opponent={opponent} />)}
                    </ul>
                )}
            </Card>
        </PageContainer>
    );
}

function OpponentRow({ opponent }: { opponent: Opponent }) {
    const next = opponent.upcoming[0];
    const details = [
        opponent.otherNames.length > 0 && `Also ${opponent.otherNames.map(n => n.name).join(', ')}`,
        next && `Next match ${formatDateTime(next.date)}`,
    ].filter(Boolean).join(' · ');

    return (
        <li>
            <Link to={opponentLink(opponent.id)} className="flex items-center gap-3 p-4 transition-colors duration-150 hover:bg-hover focus-visible:-outline-offset-2 lg:px-5">
                <span className="flex min-w-0 flex-1 flex-col gap-x-6 gap-y-2 sm:flex-row sm:items-center sm:justify-between">
                    <span className="min-w-0">
                        <span className="flex items-center gap-2">
                            <span className="truncate font-semibold text-fg">{opponent.name}</span>
                            {opponent.notes && (
                                <span className="shrink-0 text-fg-subtle" title="Has scouting notes">
                                    <NotebookPen className="size-4" aria-hidden="true" />
                                    <span className="sr-only">has scouting notes</span>
                                </span>
                            )}
                        </span>
                        {details && <span className="block text-xs break-words text-fg-subtle">{details}</span>}
                    </span>
                    <span className="flex shrink-0 items-center gap-4">
                        <span className="text-sm text-fg-muted tabular-nums">{recordText(opponent)}</span>
                        <Form results={opponent.recentResults} />
                    </span>
                </span>
                <ChevronRight className="size-4 shrink-0 text-fg-subtle" aria-hidden="true" />
            </Link>
        </li>
    );
}

const FORM_CLASSES: Record<MatchOutcome, string> = {
    Win: 'bg-success-soft text-success',
    Loss: 'bg-danger-soft text-danger',
    Draw: 'bg-neutral-soft text-fg-muted',
};

/** The last results as letters, oldest first, so the newest is on the right. */
function Form({ results }: { results: OpponentResult[] }) {
    // Keeps its width, so the records of all rows line up.
    if (results.length === 0) return <span className="hidden w-34 sm:block" />;
    const oldestFirst = [...results].reverse();
    return (
        <span className="flex gap-1 sm:w-34 sm:justify-end">
            <span className="sr-only">Last results, oldest first: {oldestFirst.map(r => r.matchOutcome).join(', ')}</span>
            {oldestFirst.map(result => (
                <span key={result.matchId} aria-hidden="true" className={cx('flex size-6 items-center justify-center rounded text-xs font-bold', FORM_CLASSES[result.matchOutcome])}>
                    {result.matchOutcome.charAt(0)}
                </span>
            ))}
        </span>
    );
}

type Dialog = { kind: 'none' } | { kind: 'rename' } | { kind: 'merge' } | { kind: 'removeName'; id: number; name: string };

const NO_DIALOG: Dialog = { kind: 'none' };

function OpponentDetails({ team, opponent, opponents, reload }: { team: Team; opponent: Opponent; opponents: Opponent[]; reload: () => void }) {
    const canManage = canManageTeam(team);
    const [dialog, setDialog] = useState<Dialog>(NO_DIALOG);
    const closeDialog = () => setDialog(NO_DIALOG);
    const removal = useAction();
    const toast = useToast();
    const navigate = useNavigate();
    const others = opponents.filter(o => o.id !== opponent.id);

    const handleRemoveName = async (id: number) => {
        const result = await removal.run(() => api.delete(`/Opponents/${team.id}/${opponent.id}/names/${id}`), 'Failed to remove the name.');
        if (!result.ok) return;
        closeDialog();
        toast.success('Name removed.');
        reload();
    };

    return (
        <>
            <PageHeader
                title={opponent.name}
                description={recordText(opponent)}
                actions={canManage && (
                    <>
                        <Button variant="secondary" onClick={() => setDialog({ kind: 'rename' })} leftIcon={<Pencil className="size-4" aria-hidden="true" />}>Rename</Button>
                        {others.length > 0 && (
                            <Button variant="secondary" onClick={() => setDialog({ kind: 'merge' })} leftIcon={<Combine className="size-4" aria-hidden="true" />}>Merge</Button>
                        )}
                    </>
                )}
            />

            {opponent.otherNames.length > 0 && (
                <div className="mb-6 flex flex-wrap items-center gap-2 text-sm">
                    <span id="other-names" className="text-fg-muted">Also known as</span>
                    <ul aria-labelledby="other-names" className="flex min-w-0 flex-wrap gap-2">
                        {opponent.otherNames.map(other => (
                            <li key={other.id} className={cx('flex max-w-full min-h-9 items-center rounded-md border border-line bg-surface pl-3 text-fg', !canManage && 'pr-3')}>
                                <span className="min-w-0 break-words">{other.name}</span>
                                {canManage && (
                                    <IconButton
                                        size="sm"
                                        label={`Remove the name ${other.name}`}
                                        icon={<X className="size-4" />}
                                        onClick={() => {
                                            removal.reset();
                                            setDialog({ kind: 'removeName', id: other.id, name: other.name });
                                        }}
                                    />
                                )}
                            </li>
                        ))}
                    </ul>
                </div>
            )}

            <div className="grid items-start gap-4 lg:grid-cols-2 lg:gap-6">
                <ScoutingNotes
                    teamId={team.id}
                    opponent={opponent}
                    canEdit={canManage}
                    onSaved={() => {
                        toast.success('Scouting notes saved.');
                        reload();
                    }}
                    onStale={reload}
                />
                <div className="flex min-w-0 flex-col gap-4 lg:gap-6">
                    <MapsCard maps={opponent.maps} />
                    <MatchesCard opponent={opponent} />
                </div>
            </div>

            {dialog.kind === 'rename' && (
                <RenameOpponentModal
                    teamId={team.id}
                    opponent={opponent}
                    onClose={closeDialog}
                    onSaved={() => {
                        closeDialog();
                        toast.success('Opponent renamed.');
                        reload();
                    }}
                    onStale={reload}
                />
            )}
            {dialog.kind === 'merge' && (
                <MergeOpponentModal
                    teamId={team.id}
                    opponent={opponent}
                    others={others}
                    onClose={closeDialog}
                    onMerged={into => {
                        toast.success(`${opponent.name} is now part of ${into.name}.`);
                        navigate(opponentLink(into.id), { replace: true });
                        reload();
                    }}
                    onStale={reload}
                />
            )}
            <ConfirmDialog
                open={dialog.kind === 'removeName'}
                onClose={closeDialog}
                onConfirm={() => {
                    if (dialog.kind === 'removeName') void handleRemoveName(dialog.id);
                }}
                title={dialog.kind === 'removeName' ? `Remove the name ${dialog.name}?` : ''}
                confirmLabel="Remove name"
                busyLabel="Removing..."
                busy={removal.isRunning}
                error={removal.error}
            >
                New matches with this name will count for a separate opponent. Matches already here stay with {opponent.name}.
            </ConfirmDialog>
        </>
    );
}

const cell = 'px-3 py-2.5 tabular-nums first:pl-5 last:pr-5';
const numberCell = cx(cell, 'text-right');

function MapsCard({ maps }: { maps: MapStats[] }) {
    return (
        <Card className="overflow-hidden">
            <CardHeader title="Maps" />
            {maps.length === 0 ? (
                <EmptyState compact icon={<MapIcon />} title="No maps yet" description="Maps with a score appear here after your first result." />
            ) : (
                <table className="w-full text-sm">
                    <caption className="sr-only">Maps played against this opponent, most played first</caption>
                    <thead className="text-fg-muted">
                        <tr className="border-b border-line">
                            <th scope="col" className={cx(cell, 'text-left font-medium')}>Map</th>
                            <th scope="col" className={cx(numberCell, 'font-medium')}>Record</th>
                            <th scope="col" className={cx(numberCell, 'font-medium')}>Rounds</th>
                            <th scope="col" className={cx(numberCell, 'font-medium')}>Win rate</th>
                        </tr>
                    </thead>
                    <tbody className="divide-y divide-line text-fg">
                        {maps.map(map => (
                            <tr key={map.mapName}>
                                <th scope="row" className={cx(cell, 'text-left font-semibold')}>{map.mapName}</th>
                                <td className={numberCell}>{map.wins}W {map.losses}L{map.draws > 0 && ` ${map.draws}D`}</td>
                                <td className={numberCell}>{map.roundsWon}-{map.roundsLost}</td>
                                <td className={numberCell}>{map.winRatePercentage}%</td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            )}
        </Card>
    );
}

function MatchesCard({ opponent }: { opponent: Opponent }) {
    const { upcoming, recentResults, played } = opponent;
    return (
        <Card className="overflow-hidden">
            <CardHeader
                title="Matches"
                description={played > recentResults.length ? `The last ${recentResults.length} of ${played} results` : undefined}
            />
            {upcoming.length + recentResults.length === 0 ? (
                <EmptyState compact icon={<Swords />} title="No results yet" />
            ) : (
                <ul className="divide-y divide-line">
                    {upcoming.map(match => <MatchLink key={match.matchId} match={match} badge={<UpcomingBadge />} date={formatDateTime(match.date)} />)}
                    {recentResults.map(match => (
                        <MatchLink key={match.matchId} match={match} badge={<OutcomeBadge outcome={match.matchOutcome} />} date={formatDate(match.date)} score={match.finalScore} />
                    ))}
                </ul>
            )}
        </Card>
    );
}

function MatchLink({ match, badge, date, score }: { match: OpponentUpcomingMatch; badge: React.ReactNode; date: string; score?: string }) {
    return (
        <li>
            <Link to={matchLink(String(match.matchId))} className="flex min-h-14 items-center gap-3 px-5 py-2.5 transition-colors duration-150 hover:bg-hover focus-visible:-outline-offset-2">
                <span className="shrink-0">{badge}</span>
                <span className="min-w-0 flex-1">
                    <span className="block text-sm font-semibold text-fg">{date}</span>
                    <span className="block text-xs break-words text-fg-subtle">{[match.type, match.tournament].filter(Boolean).join(' · ')}</span>
                </span>
                {score && <span className="shrink-0 font-display text-lg font-black whitespace-nowrap text-fg tabular-nums">{score}</span>}
            </Link>
        </li>
    );
}
