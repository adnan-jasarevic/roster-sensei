import { useState, type ReactNode } from 'react';
import { Check, X } from 'lucide-react';
import { cx } from '../lib/cx';
import { demoMapName, openingRounds } from '../lib/demo-reader';
import { LEAVE_OUT, linkedCount, ourPlayers, withSide, type CoachPick, type DemoMap } from '../lib/demo-map';
import { formatOneDecimal } from '../lib/match-stats';
import type { DemoRound, TeamMember } from '../types';
import { Alert, Button, Input, SegmentedControl, Select } from './ui';

/** "Tokyo Ronin 17 - 7 Osaka Oni", where the opponent can be a field to fill in. */
export function DemoScoreLine({ teamName, ours, theirs, opponent }: { teamName: string; ours: number; theirs: number; opponent: ReactNode }) {
    return (
        <div className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-3 sm:grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)]">
            <p className="font-bold break-words text-fg sm:text-right">{teamName}</p>
            <p className="font-display text-3xl font-black whitespace-nowrap text-fg tabular-nums">
                <span className={cx(ours > theirs && 'text-success', ours < theirs && 'text-danger')}>{ours}</span> - {theirs}
            </p>
            <div className="col-span-2 min-w-0 font-bold break-words text-fg sm:col-span-1">{opponent}</div>
        </div>
    );
}

interface DemoMapCheckProps {
    map: DemoMap;
    members: TeamMember[];
    /** The map's own score, when the line above shows the score of a series. */
    showScore?: boolean;
    /** Shows the controls for the side and the players. Otherwise it's only there to look at. */
    fixing: boolean;
    onChange: (map: DemoMap) => void;
}

const sideLabel = (players: { name: string }[]) =>
    players.length === 0 ? 'No players' : players.slice(0, 3).map(p => p.name).join(', ') + (players.length > 3 ? ', ...' : '');

const head = 'border-b border-line px-2 py-2 font-semibold sm:px-3';
const cell = 'border-b border-line px-2 py-2 text-right tabular-nums sm:px-3';

/** What was read from one map's demo: the result and our players' stats. */
export function DemoMapCheck({ map, members, showScore = false, fixing, onChange }: DemoMapCheckProps) {
    const { preview, demo, ourSide, links } = map;
    const ours = preview.sides[ourSide];
    const theirs = preview.sides[1 - ourSide];
    const linked = linkedCount(map);
    const players = ourPlayers(map);
    const taken = Object.values(links);
    const nameOf = (userId: string) => members.find(m => m.id === userId)?.username ?? players.find(p => p.userId === userId)?.username ?? players.find(p => p.suggestedUserId === userId)?.suggestedUsername ?? 'Team member';
    const linkOptions = [{ value: LEAVE_OUT, label: 'Leave out' }, ...members.filter(m => m.role !== 'Coach').map(m => ({ value: m.id, label: m.username }))];
    const link = (steamId: string, userId: string) => onChange({ ...map, links: { ...links, [steamId]: userId } });

    return (
        <div className="flex flex-col gap-4">
            <div className="flex flex-col gap-1 text-sm text-fg-muted">
                <p>
                    <span className="font-semibold text-fg">{demoMapName(demo.mapName)}{showScore && ` ${ours.score} - ${theirs.score}`}</span>,
                    {' '}halves {ours.firstHalf}-{theirs.firstHalf} and {ours.secondHalf}-{theirs.secondHalf}, {demo.rounds} rounds
                </p>
                <OpeningLine log={demo.roundLog} side={ourSide} />
            </div>

            {preview.ourSide == null && linked === 0 && (
                <Alert tone="warning">No player in this demo has a Steam account linked to your team. Pick your side, then say who each player is.</Alert>
            )}

            {fixing && (
                <SegmentedControl
                    label="Which side is your team?"
                    value={ourSide}
                    options={[0, 1].map(side => ({ value: side, label: sideLabel(preview.sides[side].players) }))}
                    onChange={side => onChange(withSide(map, side))}
                />
            )}

            <div className="overflow-x-auto rounded-md border border-line" tabIndex={0} role="region" aria-label="Players in the demo">
                <table className="w-full border-separate border-spacing-0 text-sm [&_tbody_tr:last-child>*]:border-b-0">
                    <caption className="sr-only">Your side's players from the demo, and who each one is on your team.</caption>
                    <thead className="bg-sunken">
                        <tr>
                            <th scope="col" className={cx(head, 'text-left')}>Player</th>
                            <th scope="col" className={cx(head, 'text-right')}><abbr title="Kills" className="no-underline">K</abbr></th>
                            <th scope="col" className={cx(head, 'text-right')}><abbr title="Deaths" className="no-underline">D</abbr></th>
                            <th scope="col" className={cx(head, 'text-right')}><abbr title="Assists" className="no-underline">A</abbr></th>
                            <th scope="col" className={cx(head, 'text-right')}><abbr title="Average damage per round" className="no-underline">ADR</abbr></th>
                            <th scope="col" className={cx(head, 'text-right')}><abbr title="Headshot percentage" className="no-underline">HS%</abbr></th>
                        </tr>
                    </thead>
                    <tbody>
                        {players.map(player => {
                            const userId = links[player.steamId];
                            const suggested = !userId && player.canPlay && player.suggestedUserId && !taken.includes(player.suggestedUserId) ? player.suggestedUserId : null;
                            return (
                                <tr key={player.steamId}>
                                    <th scope="row" className="border-b border-line px-2 py-2 text-left font-normal sm:px-3">
                                        <span className="block font-semibold break-words text-fg">{userId && !fixing ? nameOf(userId) : player.name}</span>
                                        {fixing ? (
                                            <Select
                                                size="sm"
                                                className="mt-1 min-w-32 sm:max-w-56"
                                                aria-label={`Team member for ${player.name}`}
                                                value={userId}
                                                options={linkOptions.filter(o => o.value === LEAVE_OUT || o.value === userId || !taken.includes(o.value))}
                                                onChange={value => link(player.steamId, value)}
                                            />
                                        ) : userId ? (
                                            nameOf(userId) !== player.name && <span className="block text-xs break-words text-fg-subtle">{player.name} in the demo</span>
                                        ) : (
                                            <span className="block text-xs text-warning">Not linked to your team, left out</span>
                                        )}
                                        {suggested && (
                                            <span className="mt-1 flex flex-wrap items-center gap-1.5 text-xs text-fg-muted">
                                                <span>Maybe {player.suggestedUsername} (unverified Steam link)</span>
                                                <Button
                                                    size="sm"
                                                    variant="secondary"
                                                    aria-label={`Link ${player.name} to ${player.suggestedUsername}`}
                                                    leftIcon={<Check className="size-3.5" aria-hidden="true" />}
                                                    onClick={() => link(player.steamId, suggested)}
                                                >
                                                    Confirm
                                                </Button>
                                            </span>
                                        )}
                                    </th>
                                    <td className={cell}>{player.kills}</td>
                                    <td className={cell}>{player.deaths}</td>
                                    <td className={cell}>{player.assists}</td>
                                    <td className={cell}>{formatOneDecimal(player.adr)}</td>
                                    <td className={cell}>{formatOneDecimal(player.headshotPercentage)}%</td>
                                </tr>
                            );
                        })}
                    </tbody>
                </table>
            </div>
        </div>
    );
}

function OpeningLine({ log, side }: { log: DemoRound[] | null; side: number }) {
    if (!log) return <p className="text-xs">The rounds of this demo couldn't be followed, so it won't count toward the 5v4 and 4v5 win rates.</p>;
    const rounds = openingRounds(log, side);
    return (
        <p>
            After the first kill: 5v4 won <span className="font-semibold text-fg tabular-nums">{rounds.advantageWins} of {rounds.advantageRounds}</span>,
            {' '}4v5 won <span className="font-semibold text-fg tabular-nums">{rounds.disadvantageWins} of {rounds.disadvantageRounds}</span>.
        </p>
    );
}

interface DemoCoachesProps {
    coaches: CoachPick[];
    members: TeamMember[];
    fixing: boolean;
    onChange: (coaches: CoachPick[]) => void;
}

/** The coaches who will be saved with the match. */
export function DemoCoaches({ coaches, members, fixing, onChange }: DemoCoachesProps) {
    const [newCoach, setNewCoach] = useState('');
    if (coaches.length === 0 && !fixing) return null;

    const confirm = (index: number) => {
        const { suggestion, steamId } = coaches[index];
        if (!suggestion) return;
        const alreadyListed = coaches.some(c => c.userId === suggestion.userId);
        onChange(coaches.map((c, i) => (i !== index ? c : alreadyListed ? { ...c, suggestion: undefined } : { userId: suggestion.userId, steamId, label: suggestion.username })));
    };
    const addMember = (userId: string) => {
        const member = members.find(m => m.id === userId);
        if (member) onChange([...coaches, { userId, label: member.username }]);
    };
    const addName = () => {
        const name = newCoach.trim();
        if (name && !coaches.some(c => !c.userId && c.label.toLowerCase() === name.toLowerCase())) onChange([...coaches, { name, label: name }]);
        setNewCoach('');
    };
    const memberOptions = [{ value: '', label: 'Add a team member...' }, ...members.filter(m => !coaches.some(c => c.userId === m.id)).map(m => ({ value: m.id, label: m.username }))];

    return (
        <section aria-labelledby="demo-coaches" className="flex flex-col gap-2">
            <h3 id="demo-coaches" className="font-sans text-sm font-medium text-fg-muted">Coaches</h3>
            {coaches.length === 0 ? (
                <p className="text-sm text-fg-subtle">No coach.</p>
            ) : (
                <ul aria-label="Coaches of this match" className="flex flex-wrap gap-1.5">
                    {coaches.map((coach, index) => (
                        <li key={`${coach.userId ?? coach.steamId ?? coach.label}-${index}`} className="flex items-center gap-1 rounded border border-line bg-sunken px-2 py-1 text-xs text-fg">
                            <span className="font-semibold">{coach.label}</span>
                            {!coach.userId && !coach.suggestion && <span className="text-fg-subtle">(not on the team)</span>}
                            {!coach.userId && coach.suggestion && (
                                <button
                                    type="button"
                                    className="flex min-h-6 items-center gap-0.5 rounded px-1 text-fg-muted underline hover:bg-hover"
                                    aria-label={`Confirm coach ${coach.label} is ${coach.suggestion.username}`}
                                    onClick={() => confirm(index)}
                                >
                                    <Check className="size-3" aria-hidden="true" />
                                    {coach.suggestion.username}? (unverified Steam link)
                                </button>
                            )}
                            {fixing && (
                                <button type="button" className="-mr-1 flex size-6 items-center justify-center rounded hover:bg-hover" aria-label={`Remove coach ${coach.label}`} onClick={() => onChange(coaches.filter((_, i) => i !== index))}>
                                    <X className="size-3.5" aria-hidden="true" />
                                </button>
                            )}
                        </li>
                    ))}
                </ul>
            )}
            {fixing && (
                <div className="flex flex-wrap items-center gap-2">
                    <Select className="sm:w-56" aria-label="Add a team member as coach" value="" options={memberOptions} onChange={addMember} />
                    <Input className="sm:w-56" aria-label="Name of a coach from outside the team" placeholder="Or type a name" value={newCoach} maxLength={64} onChange={e => setNewCoach(e.target.value)} />
                    <Button variant="secondary" onClick={addName} disabled={!newCoach.trim()}>Add coach</Button>
                </div>
            )}
        </section>
    );
}
