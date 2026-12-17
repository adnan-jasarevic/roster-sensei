import { useState } from 'react';
import { Crosshair } from 'lucide-react';
import { cx } from '../lib/cx';
import { type OpeningSides, type OpeningSplit, type OpeningStats as OpeningStatsData } from '../types';
import { Card, CardHeader, EmptyState, Field, Select } from './ui';

const ALL_MAPS = '';

const cellClass = 'border-b border-line px-4 py-2.5 text-right tabular-nums';
const headClass = 'h-11 border-b border-line px-4 font-semibold text-fg';
const numericHeadClass = cx(headClass, 'text-right');

function percent(value: number | null) {
    return value == null ? '–' : `${value}%`;
}

function SplitCells({ wins, rounds, rate }: { wins: number; rounds: number; rate: number | null }) {
    return (
        <>
            <td className={cx(cellClass, 'font-bold text-fg')}>{percent(rate)}</td>
            <td className={cx(cellClass, 'text-fg-muted')}>{rounds === 0 ? '–' : `${wins} of ${rounds}`}</td>
        </>
    );
}

function SplitRow({ label, split }: { label: string; split: OpeningSplit }) {
    return (
        <tr className="hover:bg-hover">
            <th scope="row" className="border-b border-line px-4 py-2.5 text-left font-semibold text-fg">{label}</th>
            <SplitCells wins={split.advantageWins} rounds={split.advantageRounds} rate={split.advantageWinRatePercentage} />
            <SplitCells wins={split.disadvantageWins} rounds={split.disadvantageRounds} rate={split.disadvantageWinRatePercentage} />
        </tr>
    );
}

/** Round win rates after the first kill (5v4 and 4v5), per side and map, and each player's opening duels. */
export default function OpeningStats({ stats }: { stats: OpeningStatsData }) {
    const [map, setMap] = useState(ALL_MAPS);
    const selected: OpeningSides = stats.maps.find(m => m.mapName === map) ?? stats;
    const mapOptions = [{ value: ALL_MAPS, label: 'All maps' }, ...stats.maps.map(m => ({ value: m.mapName, label: m.mapName }))];
    const players = [...stats.players].sort((a, b) => b.openingKills - a.openingKills || a.firstDeaths - b.firstDeaths || a.username.localeCompare(b.username));
    const older = stats.mapsWithoutRounds;

    return (
        <Card>
            <CardHeader
                title="After the first kill"
                description="Round win rate when your team got the first kill (5v4) and when it lost a player first (4v5), from imported demos."
            />
            <div className="flex flex-col gap-6 px-4 pb-5 sm:px-5">
                {stats.mapsWithRounds === 0 ? (
                    <EmptyState
                        compact
                        icon={<Crosshair />}
                        title="No round data yet"
                        description={older > 0
                            ? 'Your demos were imported before round data was read. Import them again to see this.'
                            : 'Import a demo into a finished match to see this.'}
                    />
                ) : (
                    <>
                        <div className="flex flex-wrap items-end justify-between gap-3">
                            <p className="text-sm text-fg-subtle" aria-live="polite">
                                From {stats.mapsWithRounds} imported {stats.mapsWithRounds === 1 ? 'map' : 'maps'}.
                                {older > 0 && ` ${older} older ${older === 1 ? 'import has' : 'imports have'} no round data; import ${older === 1 ? 'that demo' : 'those demos'} again to include ${older === 1 ? 'it' : 'them'}.`}
                            </p>
                            {stats.maps.length > 1 && (
                                <Field label="Map" className="w-40">
                                    <Select value={map} options={mapOptions} onChange={setMap} size="sm" />
                                </Field>
                            )}
                        </div>

                        <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="Win rate after the first kill">
                            <table className="w-full min-w-[30rem] border-separate border-spacing-0 text-sm">
                                <caption className="sr-only">
                                    Rounds won after getting the first kill (5v4) and after losing a player first (4v5){map ? ` on ${map}` : ''}, overall and per side.
                                </caption>
                                <thead className="bg-sunken">
                                    <tr>
                                        <th scope="col" className={cx(headClass, 'text-left')}>Side</th>
                                        <th scope="col" className={numericHeadClass}>5v4 win rate</th>
                                        <th scope="col" className={numericHeadClass}>5v4 rounds won</th>
                                        <th scope="col" className={numericHeadClass}>4v5 win rate</th>
                                        <th scope="col" className={numericHeadClass}>4v5 rounds won</th>
                                    </tr>
                                </thead>
                                <tbody>
                                    <SplitRow label="Both sides" split={selected.overall} />
                                    <SplitRow label="T" split={selected.t} />
                                    <SplitRow label="CT" split={selected.ct} />
                                </tbody>
                            </table>
                        </div>

                        {players.length > 0 && (
                            <div className="flex flex-col gap-2">
                                <h3 className="text-sm font-semibold text-fg">Opening duels per player, all maps</h3>
                                <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="Opening duels per player">
                                    <table className="w-full min-w-[30rem] border-separate border-spacing-0 text-sm">
                                        <caption className="sr-only">Opening kills and first deaths per player, over all maps with round data.</caption>
                                        <thead className="bg-sunken">
                                            <tr>
                                                <th scope="col" className={cx(headClass, 'text-left')}>Player</th>
                                                <th scope="col" className={numericHeadClass} title="Rounds where this player got the first kill">Opening kills</th>
                                                <th scope="col" className={numericHeadClass} title="Rounds where this player died first">First deaths</th>
                                                <th scope="col" className={numericHeadClass} title="Opening kills out of opening kills plus first deaths">Opening success</th>
                                                <th scope="col" className={numericHeadClass}>Rounds</th>
                                            </tr>
                                        </thead>
                                        <tbody>
                                            {players.map(player => (
                                                <tr key={player.userId} className="hover:bg-hover">
                                                    <th scope="row" className="border-b border-line px-4 py-2.5 text-left font-semibold text-fg">{player.username}</th>
                                                    <td className={cx(cellClass, 'text-fg')}>{player.openingKills}</td>
                                                    <td className={cx(cellClass, 'text-fg')}>{player.firstDeaths}</td>
                                                    <td className={cx(cellClass, 'font-bold text-fg')}>{percent(player.openingSuccessPercentage)}</td>
                                                    <td className={cx(cellClass, 'text-fg-muted')}>{player.rounds}</td>
                                                </tr>
                                            ))}
                                        </tbody>
                                    </table>
                                </div>
                            </div>
                        )}
                    </>
                )}
            </div>
        </Card>
    );
}
