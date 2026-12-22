import { useId, useState } from 'react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { MAP_POOL } from '../constants/maps';
import { formatPlayerRating, parsePlayerRating, ratingsAreValid } from '../lib/player-ratings';
import { BEST_OF_OPTIONS, MATCH_TYPE_OPTIONS, toLocalInput } from '../lib/match-form';
import { statsOf } from '../lib/match-stats';
import {
    MatchKind,
    MatchStatus,
    hasResult,
    type CreateMatchRequest,
    type LineupPlayer,
    type Match,
    type MatchKindValue,
    type MatchMap,
    type MatchStatusValue,
    type UpdateMatchRequest,
} from '../types';
import { Alert, Button, Field, Input, Modal, SegmentedControl, Select, Textarea, ToggleChip } from './ui';
import OpponentSuggestions from './opponent-suggestions';
import MatchPlayersField, { type PlayerPick } from './match-players-field';

interface MatchModalProps {
    teamId: number;
    /** The match to edit. Without it, the dialog adds a new match. */
    match?: Match;
    /** Opens the edit with the status set to Finished: the "Add result" action. */
    recordResult?: boolean;
    /** What a new match is: one to play, or one that was played. Only an edit can change the status. */
    newStatus?: typeof MatchStatus.Scheduled | typeof MatchStatus.Finished;
    /** Returns to the step before this one, in place of Cancel. */
    onBack?: () => void;
    /** Opponents the team already has, suggested while typing the name. */
    opponentNames?: string[];
    onClose: () => void;
    /** Saved: closes the dialog. The message is for a toast. */
    onSaved: (message: string) => void;
    /** The list behind the dialog is out of date: the match was removed or changed by someone else. */
    onStale: () => void;
}

// Score inputs are kept as text so a field can be left empty (map not played, halves not tracked).
type ScoreField = 'ourScore' | 'opponentScore' | 'ourFirstHalf' | 'opponentFirstHalf' | 'ourSecondHalf' | 'opponentSecondHalf';
type MapScoreInput = Record<ScoreField, string>;

const EMPTY_MAP_SCORE: MapScoreInput = {
    ourScore: '',
    opponentScore: '',
    ourFirstHalf: '',
    opponentFirstHalf: '',
    ourSecondHalf: '',
    opponentSecondHalf: '',
};

const toNumber = (value: string) => (value.trim() === '' ? undefined : Math.max(0, Number(value)));
const toText = (value: number | null | undefined) => (value == null ? '' : String(value));

/** One map of the series. The key tells two maps with the same name apart: a scrim can play one twice. */
interface MapSlot {
    key: string;
    name: string;
}

const slotsOf = (match: Match | undefined): MapSlot[] =>
    (match?.maps ?? []).map((m, index, all) => {
        const earlier = all.slice(0, index).filter(other => other.mapName === m.mapName).length;
        return { key: earlier === 0 ? m.mapName : `${m.mapName} (${earlier + 1})`, name: m.mapName };
    });

/** The series score of a finished match, read from "13 - 9". */
const seriesScore = (match: Match) => {
    const [ours, theirs] = (match.finalScore ?? '').split(' - ').map(Number);
    return { ours: Number.isFinite(ours) ? ours : 0, theirs: Number.isFinite(theirs) ? theirs : 0 };
};

/**
 * The lineup to send with an edit of a finished match. The dialog only shows who played and their
 * ratings, so everything else is kept as it was: roles, stats, substitutes and players who have left.
 */
function mergeLineup(match: Match, picks: PlayerPick[]): LineupPlayer[] {
    const existing = new Map(match.lineup.map(entry => [entry.userId, entry]));
    const picked = new Set(picks.map(p => p.userId));
    const played = picks.map(p => {
        const rating = parsePlayerRating(p.rating);
        return {
            userId: p.userId,
            role: existing.get(p.userId)?.role ?? undefined,
            played: true,
            rating: rating.ok && rating.value !== null ? rating.value : undefined,
            // Keep stats only for players who already played.
            ...(existing.get(p.userId)?.played ? statsOf(existing.get(p.userId)) : {}),
        };
    });
    const substitutes = match.lineup
        .filter(entry => !entry.played && !picked.has(entry.userId))
        .map(entry => ({ userId: entry.userId, role: entry.role ?? undefined, played: false }));
    return [...played, ...substitutes];
}

export default function MatchModal({ teamId, match: currentMatch, recordResult = false, newStatus = MatchStatus.Scheduled, onBack, opponentNames = [], onClose, onSaved, onStale }: MatchModalProps) {
    // The match as it was when the dialog opened, which is what the form shows. When a save is refused, the list
    // reloads and passes in the newer match; saving with its version would overwrite that change.
    const [match] = useState(currentMatch);
    const opponentListId = useId();
    const isEdit = match !== undefined;
    const [opponentName, setOpponentName] = useState(match?.opponentName ?? '');
    const [tournament, setTournament] = useState(match?.tournament ?? '');
    const [scheduledDate, setScheduledDate] = useState(match ? toLocalInput(match.scheduledDate) : '');
    const [status, setStatus] = useState<MatchStatusValue>(
        recordResult ? MatchStatus.Finished : match ? MatchStatus[match.status] : newStatus,
    );
    const [type, setType] = useState<MatchKindValue>(match ? MatchKind[match.type] : MatchKind.Official);
    const [ourScore, setOurScore] = useState(match && hasResult(match) ? seriesScore(match).ours : 0);
    const [opponentScore, setOpponentScore] = useState(match && hasResult(match) ? seriesScore(match).theirs : 0);
    const [bestOf, setBestOf] = useState(match?.bestOf ?? 1);
    const [maps, setMaps] = useState<MapSlot[]>(() => slotsOf(match));
    const [mapScores, setMapScores] = useState<Record<string, MapScoreInput>>(() => Object.fromEntries(
        (match?.maps ?? []).map((m, index) => [slotsOf(match)[index].key, {
            ourScore: toText(m.ourScore),
            opponentScore: toText(m.opponentScore),
            ourFirstHalf: toText(m.ourFirstHalf),
            opponentFirstHalf: toText(m.opponentFirstHalf),
            ourSecondHalf: toText(m.ourSecondHalf),
            opponentSecondHalf: toText(m.opponentSecondHalf),
        }]),
    ));
    const [notes, setNotes] = useState(match?.notes ?? '');
    // Everyone who played, with their rating. A scheduled match's lineup counts too: they're
    // the expected players, ready to be confirmed when the result goes in.
    const [players, setPlayers] = useState<PlayerPick[]>(() => (match?.lineup ?? [])
        .filter(entry => entry.played)
        .map(entry => ({ userId: entry.userId, rating: entry.rating != null ? formatPlayerRating(entry.rating) : '' })));

    const savedPlayers = (match?.lineup ?? []).filter(entry => entry.played);

    const save = useAction();
    const isSubmitting = save.isRunning;
    const [showFieldErrors, setShowFieldErrors] = useState(false);

    const isFinished = status === MatchStatus.Finished;
    const hasMapScores = isFinished && maps.length > 0;

    const scoreFor = (key: string) => mapScores[key] ?? EMPTY_MAP_SCORE;

    const setMapScore = (key: string, field: ScoreField, value: string) => {
        setMapScores(current => ({ ...current, [key]: { ...(current[key] ?? EMPTY_MAP_SCORE), [field]: value } }));
    };

    const buildMap = ({ key, name }: MapSlot): MatchMap => {
        const score = scoreFor(key);
        if (!isFinished) return { mapName: name };
        return {
            mapName: name,
            ourScore: toNumber(score.ourScore),
            opponentScore: toNumber(score.opponentScore),
            ourFirstHalf: toNumber(score.ourFirstHalf),
            opponentFirstHalf: toNumber(score.opponentFirstHalf),
            ourSecondHalf: toNumber(score.ourSecondHalf),
            opponentSecondHalf: toNumber(score.opponentSecondHalf),
        };
    };

    // Mirrors the API: a Bo1 shows the round score, a longer series shows maps won.
    const playedMaps = maps.map(buildMap).filter(m => m.ourScore != null && m.opponentScore != null);
    const seriesPreview = playedMaps.length === 0
        ? null
        : bestOf === 1 && playedMaps.length === 1
            ? `${playedMaps[0].ourScore} - ${playedMaps[0].opponentScore}`
            : `${playedMaps.filter(m => m.ourScore! > m.opponentScore!).length} - ${playedMaps.filter(m => m.opponentScore! > m.ourScore!).length}`;

    // Without any map score the series would be saved as 0 - 0, a draw nobody played.
    const needsMapScore = hasMapScores && playedMaps.length === 0 && ourScore === 0 && opponentScore === 0;

    const toggleMap = (map: string) => {
        setMaps(current => {
            // Of a map that's in there twice, the last one goes first.
            const last = current.filter(m => m.name === map).at(-1);
            if (last) return current.filter(m => m !== last);
            if (current.length >= bestOf) return current;
            return [...current, { key: map, name: map }];
        });
    };

    // A match can have a map that has left the pool since. It's offered too, so it can be taken off.
    const mapChoices = [...new Set([...MAP_POOL, ...slotsOf(match).map(m => m.name)])];

    const handleBestOfChange = (value: number) => {
        setBestOf(value);
        setMaps(current => current.slice(0, value));
    };

    const handleSubmit = async (e: React.FormEvent<HTMLFormElement>) => {
        e.preventDefault();

        // The button stays enabled so pressing it can explain what's missing, right on the fields.
        if (!opponentName.trim() || !scheduledDate || needsMapScore || (isFinished && !ratingsAreValid(players))) {
            save.reset();
            setShowFieldErrors(true);
            return;
        }

        // datetime-local has no time zone; new Date() reads it as the user's local time and toISOString() sends UTC.
        const scheduledIso = new Date(scheduledDate).toISOString();

        const lineup: LineupPlayer[] | undefined = !isFinished
            // On an edit, leaving the lineup out keeps it (the API drops ratings from a match that isn't finished).
            ? undefined
            : isEdit
                ? mergeLineup(match, players)
                : players.length > 0
                    ? players.map(p => {
                        const rating = parsePlayerRating(p.rating);
                        return { userId: p.userId, played: true, rating: rating.ok && rating.value !== null ? rating.value : undefined };
                    })
                    : undefined;

        const payload: CreateMatchRequest = {
            opponentName: opponentName.trim(),
            tournament: tournament.trim() || undefined,
            scheduledDate: scheduledIso,
            playedDate: isFinished ? scheduledIso : undefined,
            status,
            type,
            ourScore: isFinished ? ourScore : 0,
            opponentScore: isFinished ? opponentScore : 0,
            bestOf,
            maps: maps.map(buildMap),
            notes: notes.trim() || undefined,
            lineup,
        };

        if (!isEdit) {
            const result = await save.run(() => api.post(`/Matches/${teamId}`, payload), 'Failed to add the match.');
            if (result.ok) onSaved(`Match vs ${payload.opponentName} added.`);
            return;
        }

        const body: UpdateMatchRequest = { ...payload, version: match.version };
        const result = await save.run(() => api.put<Match>(`/Matches/${teamId}/${match.id}`, body), 'Failed to save the match.');
        if (result.ok) {
            onSaved(recordResult ? `Result saved for the match vs ${payload.opponentName}.` : `Match vs ${payload.opponentName} saved.`);
            return;
        }
        // Removed, or changed by someone else: the dialog keeps the message, the list behind reloads.
        if (result.httpStatus === 404 || result.httpStatus === 409) onStale();
    };

    const title = !isEdit ? (isFinished ? 'Add a result by hand' : 'Schedule a match') : recordResult ? `Add result vs ${match.opponentName}` : `Edit match vs ${match.opponentName}`;
    const submitLabel = !isEdit ? 'Add match' : recordResult ? 'Save result' : 'Save changes';

    return (
        <Modal
            open
            onClose={onClose}
            title={title}
            busy={isSubmitting}
            closeOnBackdrop={false}
            footer={
                <>
                    <Button variant="ghost" onClick={onBack ?? onClose} disabled={isSubmitting}>{onBack ? 'Back' : 'Cancel'}</Button>
                    <Button type="submit" form="match-form" loading={isSubmitting} loadingText="Saving...">{submitLabel}</Button>
                </>
            }
        >
            <form id="match-form" onSubmit={handleSubmit} noValidate className="flex flex-col gap-5">
                {save.error && <Alert tone="danger">{save.error}</Alert>}

                <SegmentedControl label="Type" value={type} options={MATCH_TYPE_OPTIONS} onChange={setType} />

                <Field label="Opponent" required error={showFieldErrors && !opponentName.trim() ? 'Enter the opponent\'s name.' : undefined}>
                    <Input value={opponentName} onChange={(e) => setOpponentName(e.target.value)} placeholder="e.g. Tokyo Ronin" maxLength={100} autoComplete="off" list={opponentListId} data-autofocus />
                </Field>
                <OpponentSuggestions id={opponentListId} names={opponentNames} />

                <Field label="Tournament" optional>
                    <Input value={tournament} onChange={(e) => setTournament(e.target.value)} placeholder="e.g. Local LAN Cup" maxLength={100} autoComplete="off" />
                </Field>

                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <Field label="Date and time" required error={showFieldErrors && !scheduledDate ? 'Pick a date and time.' : undefined}>
                        <Input type="datetime-local" value={scheduledDate} onChange={(e) => setScheduledDate(e.target.value)} />
                    </Field>
                    {isEdit && (
                        <Field label="Status">
                            <Select<MatchStatusValue>
                                value={status}
                                onChange={setStatus}
                                options={[
                                    { value: MatchStatus.Scheduled, label: 'Scheduled' },
                                    { value: MatchStatus.Finished, label: 'Finished' },
                                    { value: MatchStatus.Cancelled, label: 'Cancelled' },
                                ]}
                            />
                        </Field>
                    )}
                </div>

                {isFinished && !hasMapScores && (
                    <div className="grid grid-cols-2 gap-4">
                        <Field label="Our score">
                            <Input type="number" inputMode="numeric" min={0} value={ourScore} onChange={(e) => setOurScore(Math.max(0, Number(e.target.value)))} />
                        </Field>
                        <Field label="Opponent score">
                            <Input type="number" inputMode="numeric" min={0} value={opponentScore} onChange={(e) => setOpponentScore(Math.max(0, Number(e.target.value)))} />
                        </Field>
                    </div>
                )}

                <SegmentedControl label="Format" value={bestOf} options={BEST_OF_OPTIONS} onChange={handleBestOfChange} />

                <fieldset>
                    <legend className="mb-1.5 text-sm font-medium text-fg-muted">
                        Maps <span className="font-normal text-fg-subtle tabular-nums">({maps.length}/{bestOf}, in play order)</span>
                    </legend>
                    <div className="flex flex-wrap gap-2">
                        {mapChoices.map(map => {
                            const places = maps.flatMap((m, index) => (m.name === map ? [index + 1] : []));
                            const selected = places.length > 0;
                            return (
                                <ToggleChip key={map} pressed={selected} disabled={!selected && maps.length >= bestOf} onToggle={() => toggleMap(map)}>
                                    {selected && <span className="mr-1 font-bold text-accent-text">{places.join(', ')}.</span>}{map}
                                </ToggleChip>
                            );
                        })}
                    </div>
                </fieldset>

                {hasMapScores && (
                    <div className="flex flex-col gap-3">
                        <div className="flex items-baseline justify-between gap-4">
                            <span className="text-sm font-medium text-fg-muted">Map scores <span className="font-normal text-fg-subtle">(leave a map empty if it wasn't played)</span></span>
                            {seriesPreview && <span className="shrink-0 font-display font-black text-fg tabular-nums">{seriesPreview}</span>}
                        </div>
                        {showFieldErrors && needsMapScore && <Alert tone="danger">Enter the score of at least one map.</Alert>}
                        {maps.map(({ key, name }, index) => {
                            const score = scoreFor(key);
                            const scoreInput = (field: ScoreField, label: string) => (
                                <Input
                                    type="number"
                                    inputMode="numeric"
                                    min={0}
                                    value={score[field]}
                                    onChange={(e) => setMapScore(key, field, e.target.value)}
                                    className="px-1 text-center"
                                    placeholder="-"
                                    aria-label={`${key} ${label}`}
                                />
                            );
                            return (
                                <fieldset key={key} className="rounded-md border border-line bg-sunken p-3">
                                    <legend className="px-1 text-sm font-bold text-fg">{index + 1}. {name}</legend>
                                    <div className="grid grid-cols-[auto_repeat(3,minmax(0,1fr))] items-center gap-2 text-xs text-fg-subtle">
                                        <span />
                                        <span className="text-center">Final</span>
                                        <span className="text-center">1st half</span>
                                        <span className="text-center">2nd half</span>
                                        <span>Us</span>
                                        {scoreInput('ourScore', 'our final score')}
                                        {scoreInput('ourFirstHalf', 'our first half')}
                                        {scoreInput('ourSecondHalf', 'our second half')}
                                        <span>Them</span>
                                        {scoreInput('opponentScore', 'opponent final score')}
                                        {scoreInput('opponentFirstHalf', 'opponent first half')}
                                        {scoreInput('opponentSecondHalf', 'opponent second half')}
                                    </div>
                                </fieldset>
                            );
                        })}
                        <p className="text-xs text-fg-subtle">Halves are optional. If the final score is higher than both halves added up, the map went to overtime.</p>
                    </div>
                )}

                {isFinished && <MatchPlayersField teamId={teamId} value={players} onChange={setPlayers} savedLineup={savedPlayers} showErrors={showFieldErrors} />}

                <Field label="Notes" optional>
                    <Textarea value={notes} onChange={(e) => setNotes(e.target.value)} maxLength={1000} />
                </Field>
            </form>
        </Modal>
    );
}
