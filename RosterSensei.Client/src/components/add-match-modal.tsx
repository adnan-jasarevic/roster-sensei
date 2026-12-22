import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { ChevronRight, Trash2 } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { useDemoFile } from '../hooks/use-demo-file';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import {
    addCoaches,
    coachesRequest,
    demoCoaches,
    demoSeriesScore,
    linkedCount,
    mapScore,
    playersRequest,
    removeCoaches,
    savedCoaches,
    startDemoMap,
    type CoachPick,
    type DemoMap,
} from '../lib/demo-map';
import { demoMapName } from '../lib/demo-reader';
import { knownOpponents } from '../lib/opponents';
import { formatDateTime } from '../lib/format';
import { BEST_OF_OPTIONS, MATCH_TYPE_OPTIONS, toLocalInput } from '../lib/match-form';
import { MatchKind, MatchStatus, needsResult, type AddMatchFromDemosRequest, type Match, type MatchKindValue, type Team, type TeamMember } from '../types';
import { DemoCoaches, DemoMapCheck, DemoScoreLine } from './demo-check';
import { DemoDropZone, DemoFileButton, DemoReadingProgress } from './demo-file-picker';
import MatchModal from './match-modal';
import OpponentSuggestions from './opponent-suggestions';
import { Alert, Button, Field, Input, Modal, SegmentedControl, Select } from './ui';

interface AddMatchModalProps {
    team: Team;
    /** A scheduled match to add the result of. Without it, the dialog adds a new match. */
    match?: Match;
    onClose: () => void;
    /** Saved. The message is for a toast; the match comes along when its stats were imported from demos. */
    onSaved: (message: string, imported?: Match) => void;
    /** The list behind the dialog is out of date. */
    onStale: () => void;
}

type Step =
    /** Import a demo, or do it by hand. */
    | { kind: 'start' }
    /** Look at what the demos hold, then save. */
    | { kind: 'check' }
    | { kind: 'byHand'; status: typeof MatchStatus.Scheduled | typeof MatchStatus.Finished };

const NEW_MATCH = 0;
const MAX_MAPS = 5;
const DAY_MS = 24 * 60 * 60 * 1000;

/** The shortest series that holds this many maps, or the one already picked when it's long enough. */
const seriesFor = (mapCount: number, picked: number) => (picked >= mapCount ? picked : mapCount <= 3 ? 3 : 5);

/** The waiting match a demo most likely belongs to: the last one that started within a day before the file was saved. */
const likelyMatch = (waiting: Match[], savedAt: Date) =>
    waiting
        .filter(m => {
            const age = savedAt.getTime() - new Date(m.scheduledDate).getTime();
            return age >= 0 && age < DAY_MS;
        })
        .sort((a, b) => b.scheduledDate.localeCompare(a.scheduledDate))[0];

/**
 * Adds a match, or the result of a scheduled one. A demo comes first: it fills in the score, maps, players
 * and stats, and the person importing it only checks them. Typing it in by hand stays one click away.
 */
export default function AddMatchModal({ team, match, onClose, onSaved, onStale }: AddMatchModalProps) {
    const loadMembers = useCallback<ResourceLoader<TeamMember[]>>(
        signal => api.get<TeamMember[]>(`/Teams/${team.id}/members`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: members = [] } = useResource(loadMembers, 'Failed to load the roster.');

    // Matches still waiting for a result, so a demo can go to one of them instead of adding it twice.
    const isResult = match !== undefined;
    const loadMatches = useCallback<ResourceLoader<Match[]>>(
        signal => api.get<Match[]>(`/Matches/${team.id}`, { signal }).then(response => response.data),
        [team.id],
    );
    const { data: matches, error: matchesError, reload: reloadMatches } = useResource(isResult ? null : loadMatches, "Couldn't check for matches waiting for a result.");
    const opponentNames = knownOpponents(matches ?? []);
    const opponentListId = useId();
    const [now] = useState(() => new Date());
    const waiting = match ? [match] : (matches ?? []).filter(m => needsResult(m, now));
    // Reading a demo takes a while, and the list can load meanwhile: this is always the latest one.
    const latestWaiting = useRef(waiting);
    useEffect(() => {
        latestWaiting.current = waiting;
    });

    const file = useDemoFile(`/DemoImport/${team.id}/preview`);
    const [step, setStep] = useState<Step>({ kind: 'start' });
    const [maps, setMaps] = useState<DemoMap[]>([]);
    const [current, setCurrent] = useState(0);
    const [coaches, setCoaches] = useState<CoachPick[]>([]);
    const [fixing, setFixing] = useState(false);
    const [targetId, setTargetId] = useState(match?.id ?? NEW_MATCH);
    const [opponentName, setOpponentName] = useState('');
    const [tournament, setTournament] = useState('');
    const [playedAt, setPlayedAt] = useState('');
    const [type, setType] = useState<MatchKindValue>(MatchKind.Scrim);
    const [bestOf, setBestOf] = useState(match?.bestOf ?? 1);
    const [showFieldErrors, setShowFieldErrors] = useState(false);
    const [problem, setProblem] = useState<string>();
    const save = useAction();
    const isSaving = save.isRunning;

    const target = waiting.find(m => m.id === targetId);
    const map: DemoMap | undefined = maps[current];
    const score = demoSeriesScore(maps, bestOf);

    // After each demo that was read, focus moves to what it holds, since the button that had it is gone.
    const [readCount, setReadCount] = useState(0);
    const checkRef = useRef<HTMLDivElement>(null);
    const opponentRef = useRef<HTMLInputElement>(null);
    useEffect(() => {
        if (readCount === 0) return;
        checkRef.current?.focus({ preventScroll: true });
        checkRef.current?.parentElement?.scrollTo(0, 0);
    }, [readCount]);

    /** The coaches who belong here whatever happens to the map at `index`: saved on the match, or in another demo. */
    const coachesWithout = (index: number) => [...savedCoaches(target), ...maps.filter((_, i) => i !== index).flatMap(m => demoCoaches(m))];

    const chooseTarget = (id: number) => {
        const next = waiting.find(m => m.id === id);
        const fromDemos = removeCoaches(coaches, savedCoaches(target), maps.flatMap(m => demoCoaches(m)));
        setCoaches(next ? addCoaches(savedCoaches(next), fromDemos) : fromDemos);
        setTargetId(id);
        if (next?.bestOf) setBestOf(seriesFor(maps.length, next.bestOf));
    };

    /** Reads a demo as the map at `index`: a new one past the end, or in place of the one there. */
    const handleFile = async (picked: File, index: number) => {
        save.reset();
        setProblem(undefined);
        const read = await file.read(picked);
        if (!read) return;

        const others = maps.filter((_, i) => i !== index);
        const twin = maps.findIndex((m, i) => i !== index && m.demo.fingerprint === read.demo.fingerprint);
        if (twin !== -1) {
            file.fail(`This demo is already here as map ${twin + 1}. Choose the demo of another map.`);
            return;
        }

        const next = startDemoMap(read, others);
        const replaced = maps[index];
        let people = addCoaches(replaced ? removeCoaches(coaches, demoCoaches(replaced), coachesWithout(index)) : coaches, demoCoaches(next));
        const nextMaps = [...maps.slice(0, index), next, ...maps.slice(index + 1)];
        let series = bestOf;

        if (step.kind === 'start') {
            setPlayedAt(toLocalInput(read.savedAt.toISOString()));
            const likely = match ?? likelyMatch(latestWaiting.current, read.savedAt);
            if (likely) {
                setTargetId(likely.id);
                people = addCoaches(savedCoaches(likely), people);
                series = likely.bestOf ?? series;
            }
        }
        setMaps(nextMaps);
        setCurrent(index);
        setCoaches(people);
        setBestOf(seriesFor(nextMaps.length, series));
        setFixing(linkedCount(next) === 0);
        setStep({ kind: 'check' });
        setReadCount(count => count + 1);
    };

    const handleMapChange = (next: DemoMap) => {
        if (next.ourSide !== map.ourSide) setCoaches(addCoaches(removeCoaches(coaches, demoCoaches(map), coachesWithout(current)), demoCoaches(next)));
        setMaps(maps.map((m, i) => (i === current ? next : m)));
        setProblem(undefined);
    };

    const removeMap = () => {
        const rest = maps.filter((_, i) => i !== current);
        setCoaches(removeCoaches(coaches, demoCoaches(map), coachesWithout(current)));
        setMaps(rest);
        setCurrent(Math.max(0, current - 1));
        setProblem(undefined);
        setReadCount(count => count + 1);
    };

    const handleSave = async () => {
        const unlinked = maps.findIndex(m => linkedCount(m) === 0);
        if (unlinked !== -1) {
            setCurrent(unlinked);
            setFixing(true);
            setProblem(`Say who at least one player on ${demoMapName(maps[unlinked].demo.mapName)} is, so there are stats to save.`);
            return;
        }
        if (!target && (!opponentName.trim() || !playedAt)) {
            setShowFieldErrors(true);
            if (!opponentName.trim()) opponentRef.current?.focus();
            return;
        }

        const body: AddMatchFromDemosRequest = {
            ...(target
                ? { matchId: target.id, version: target.version }
                : {
                    opponentName: opponentName.trim(),
                    tournament: tournament.trim() || undefined,
                    scheduledDate: new Date(playedAt).toISOString(),
                    type,
                }),
            bestOf,
            maps: maps.map(m => ({ demo: m.demo, ourSide: m.ourSide, players: playersRequest(m) })),
            coaches: coachesRequest(coaches),
        };
        const result = await save.run(() => api.post<Match>(`/DemoImport/${team.id}`, body), 'Failed to save the match.');
        if (result.ok) {
            const saved = result.data.data;
            onSaved(target ? `Result saved for the match vs ${saved.opponentName}.` : `Match vs ${saved.opponentName} added.`, saved);
            return;
        }
        // Removed, or changed by someone else: the dialog keeps the message, the lists reload.
        if (result.httpStatus === 404 || result.httpStatus === 409) {
            onStale();
            if (!isResult) reloadMatches();
        }
    };

    if (step.kind === 'byHand') {
        return (
            <MatchModal
                teamId={team.id}
                match={match}
                recordResult={isResult}
                newStatus={step.status}
                opponentNames={opponentNames}
                onBack={() => setStep({ kind: 'start' })}
                onClose={onClose}
                onSaved={onSaved}
                onStale={onStale}
            />
        );
    }

    const startTitle = match ? `Add result vs ${match.opponentName}` : 'Add match';
    const isCheck = step.kind === 'check' && !file.reading;

    return (
        <Modal
            open
            onClose={file.reading ? file.cancel : onClose}
            title={isCheck ? 'Does this look right?' : startTitle}
            description={isCheck ? `Read from ${map.fileName}` : undefined}
            size={isCheck ? 'lg' : 'md'}
            busy={isSaving}
            closeOnBackdrop={false}
            footer={isCheck ? (
                <>
                    <Button className="max-sm:grow" variant="secondary" onClick={() => setFixing(!fixing)} disabled={isSaving}>{fixing ? 'Done fixing' : "Something's wrong"}</Button>
                    <Button className="max-sm:grow" onClick={handleSave} loading={isSaving} loadingText="Saving...">{target ? 'Looks right, save result' : 'Looks right, add match'}</Button>
                </>
            ) : (
                <Button key={file.reading ? 'reading' : 'start'} autoFocus={!!file.reading} variant="ghost" onClick={file.reading ? file.cancel : onClose}>Cancel</Button>
            )}
        >
            {file.reading && <DemoReadingProgress {...file.reading} />}

            {!file.reading && step.kind === 'start' && (
                <div className="flex flex-col gap-5">
                    {file.error && <Alert tone="danger">{file.error}</Alert>}
                    <DemoDropZone onFile={picked => handleFile(picked, 0)} />
                    <section aria-labelledby="without-demo" className="flex flex-col gap-2">
                        <p id="without-demo" className="text-sm font-medium text-fg-muted">No demo yet? You can import it later from the match's details.</p>
                        <div className="divide-y divide-line overflow-hidden rounded-md border border-line">
                            <ByHandButton title="Enter the result by hand" hint="Score, maps and who played" onClick={() => setStep({ kind: 'byHand', status: MatchStatus.Finished })} />
                            {!match && <ByHandButton title="Schedule an upcoming match" hint="Opponent, date and format" onClick={() => setStep({ kind: 'byHand', status: MatchStatus.Scheduled })} />}
                        </div>
                    </section>
                </div>
            )}

            {isCheck && (
                <div ref={checkRef} tabIndex={-1} role="group" aria-label="What the demo holds" className="flex flex-col gap-5 outline-none">
                    {file.error && <Alert tone="danger">{file.error}</Alert>}
                    {save.error && <Alert tone="danger">{save.error}</Alert>}
                    {problem && <Alert tone="danger">{problem}</Alert>}

                    {!isResult && waiting.length > 0 && (
                        <Field label="Which match is this?" hint="Matches still waiting for a result are listed here, so the same one isn't added twice.">
                            <Select
                                value={target ? targetId : NEW_MATCH}
                                onChange={chooseTarget}
                                options={[
                                    ...waiting.map(m => ({ value: m.id, label: `vs ${m.opponentName}, ${formatDateTime(m.scheduledDate)}` })),
                                    { value: NEW_MATCH, label: 'A new match' },
                                ]}
                            />
                        </Field>
                    )}
                    {matchesError && <Alert tone="warning">{matchesError} Make sure this match isn't already on the Matches page.</Alert>}

                    <DemoScoreLine
                        teamName={team.name}
                        {...score}
                        opponent={target ? target.opponentName : (
                            <Field label="Opponent" hideLabel required error={showFieldErrors && !opponentName.trim() ? "Enter the opponent's name." : undefined}>
                                <Input ref={opponentRef} value={opponentName} onChange={e => setOpponentName(e.target.value)} placeholder="Who did you play?" maxLength={100} autoComplete="off" list={opponentListId} />
                                <OpponentSuggestions id={opponentListId} names={opponentNames} />
                            </Field>
                        )}
                    />

                    {maps.length > 1 && (
                        <SegmentedControl
                            label="Maps"
                            value={current}
                            onChange={setCurrent}
                            options={maps.map((m, index) => {
                                const { ours, theirs } = mapScore(m);
                                return { value: index, label: `${index + 1}. ${demoMapName(m.demo.mapName)} ${ours}-${theirs}` };
                            })}
                        />
                    )}

                    <DemoMapCheck map={map} showScore={maps.length > 1 || bestOf > 1} members={members} fixing={fixing} onChange={handleMapChange} />

                    <div className="flex flex-wrap gap-2">
                        {fixing && <DemoFileButton size="sm" variant="secondary" inputLabel="Another demo for this map" onFile={picked => handleFile(picked, current)}>Choose another demo</DemoFileButton>}
                        {fixing && maps.length > 1 && (
                            <Button size="sm" variant="secondary" onClick={removeMap} leftIcon={<Trash2 className="size-4" aria-hidden="true" />}>Remove this map</Button>
                        )}
                        {!fixing && maps.length < MAX_MAPS && (
                            <DemoFileButton size="sm" variant="secondary" inputLabel="Demo of the next map" onFile={picked => handleFile(picked, maps.length)}>Add next map's demo</DemoFileButton>
                        )}
                    </div>

                    <DemoCoaches coaches={coaches} members={members} fixing={fixing} onChange={setCoaches} />

                    <div className="grid grid-cols-1 gap-4 border-t border-line pt-5 sm:grid-cols-2">
                        {!target && (
                            <>
                                <Field label="Played" required hint="From the demo file. Change it if you played at another time." error={showFieldErrors && !playedAt ? 'Pick a date and time.' : undefined}>
                                    <Input type="datetime-local" value={playedAt} onChange={e => setPlayedAt(e.target.value)} />
                                </Field>
                                <Field label="Tournament" optional>
                                    <Input value={tournament} onChange={e => setTournament(e.target.value)} placeholder="e.g. Local LAN Cup" maxLength={100} autoComplete="off" />
                                </Field>
                                <SegmentedControl label="Type" value={type} options={MATCH_TYPE_OPTIONS} onChange={setType} />
                            </>
                        )}
                        <SegmentedControl label="Format" value={bestOf} options={BEST_OF_OPTIONS.map(o => ({ ...o, disabled: o.value < maps.length }))} onChange={setBestOf} />
                    </div>
                </div>
            )}
        </Modal>
    );
}

function ByHandButton({ title, hint, onClick }: { title: string; hint: string; onClick: () => void }) {
    return (
        <button type="button" onClick={onClick} className="flex min-h-14 w-full items-center justify-between gap-3 px-4 py-2.5 text-left transition-colors duration-150 hover:bg-hover focus-visible:-outline-offset-2">
            <span>
                <span className="block text-sm font-semibold text-fg">{title}</span>
                <span className="block text-xs text-fg-subtle">{hint}</span>
            </span>
            <ChevronRight className="size-4 shrink-0 text-fg-muted" aria-hidden="true" />
        </button>
    );
}
