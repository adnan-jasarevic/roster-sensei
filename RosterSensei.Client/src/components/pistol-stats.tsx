import { useState } from 'react';
import { cx } from '../lib/cx';
import { type HalfSplit, type PistolSplit, type RoundRate, type RoundStats } from '../types';
import { Card, CardHeader, Field, Select } from './ui';

const ALL_MAPS = '';

const cellClass = 'border-b border-line px-4 py-2.5 text-right tabular-nums';
const headClass = 'h-11 border-b border-line px-4 font-semibold text-fg';
const numericHeadClass = cx(headClass, 'whitespace-nowrap text-right');
const groupHeadClass = 'h-9 whitespace-nowrap border-b border-line px-4 text-center font-semibold text-fg';
const rowHeadClass = 'border-b border-line px-4 py-2.5 text-left font-semibold text-fg';

function RateCells({ rate }: { rate: RoundRate }) {
    return (
        <>
            <td className={cx(cellClass, 'font-bold text-fg')}>{rate.winRatePercentage == null ? '–' : `${rate.winRatePercentage}%`}</td>
            <td className={cx(cellClass, 'text-fg-muted')}>{rate.rounds === 0 ? '–' : `${rate.wins} of ${rate.rounds}`}</td>
        </>
    );
}

/** Two header rows: the groups, then a win rate and a rounds-won column under each. */
function GroupedHead({ first, groups }: { first: string; groups: string[] }) {
    return (
        <thead className="bg-sunken">
            <tr>
                <td className="border-b border-line" />
                {groups.map(group => <th key={group} scope="colgroup" colSpan={2} className={groupHeadClass}>{group}</th>)}
            </tr>
            <tr>
                <th scope="col" className={cx(headClass, 'text-left')}>{first}</th>
                {groups.map(group => <SubHeads key={group} />)}
            </tr>
        </thead>
    );
}

function SubHeads() {
    return (
        <>
            <th scope="col" className={numericHeadClass}>Win rate</th>
            <th scope="col" className={numericHeadClass}>Won</th>
        </>
    );
}

function Groups({ count }: { count: number }) {
    return (
        <>
            <colgroup><col /></colgroup>
            {Array.from({ length: count }, (_, i) => <colgroup key={i} span={2} />)}
        </>
    );
}

function PistolRow({ label, split }: { label: string; split: PistolSplit }) {
    return (
        <tr className="hover:bg-hover">
            <th scope="row" className={rowHeadClass}>{label}</th>
            <RateCells rate={split.pistols} />
            <RateCells rate={split.afterWin} />
            <RateCells rate={split.afterLoss} />
        </tr>
    );
}

function HalfRow({ label, split }: { label: string; split: HalfSplit }) {
    return (
        <tr className="hover:bg-hover">
            <th scope="row" className={rowHeadClass}>{label}</th>
            <RateCells rate={split.t} />
            <RateCells rate={split.ct} />
            <RateCells rate={split.both} />
        </tr>
    );
}

/** Pistol round win rates and what follows them, and round win rates per half and side, per map. */
export default function PistolStats({ stats }: { stats: RoundStats }) {
    const [map, setMap] = useState(ALL_MAPS);
    const selected = stats.maps.find(m => m.mapName === map) ?? stats;
    const mapOptions = [{ value: ALL_MAPS, label: 'All maps' }, ...stats.maps.map(m => ({ value: m.mapName, label: m.mapName }))];
    const older = stats.mapsWithoutRounds;
    const onMap = map ? ` on ${map}` : '';

    // Without round data the card above already says what to do.
    if (stats.mapsWithRounds === 0)
        return null;

    return (
        <Card>
            <CardHeader
                title="Pistol rounds and halves"
                description="How often your team wins the pistol rounds and the round right after them, and its round win rate per half and side, from imported demos."
            />
            <div className="flex flex-col gap-6 px-4 pb-5 sm:px-5">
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

                <div className="flex flex-col gap-2">
                    <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="Pistol rounds">
                        <table className="w-full min-w-[40rem] border-separate border-spacing-0 text-sm">
                            <caption className="sr-only">
                                Pistol rounds won, and rounds won right after a won and after a lost pistol{onMap}, for both pistols, per half and per side.
                            </caption>
                            <Groups count={3} />
                            <GroupedHead first="Pistol" groups={['Pistol round', 'Next round after a win', 'Next round after a loss']} />
                            <tbody>
                                <PistolRow label="Both pistols" split={selected.pistols.all} />
                                <PistolRow label="First half" split={selected.pistols.firstHalf} />
                                <PistolRow label="Second half" split={selected.pistols.secondHalf} />
                                <PistolRow label="T" split={selected.pistols.t} />
                                <PistolRow label="CT" split={selected.pistols.ct} />
                            </tbody>
                        </table>
                    </div>
                    <p className="text-sm text-fg-subtle">
                        After a won pistol the other team is usually saving; after a lost one, your team is.
                    </p>
                </div>

                <div className="flex flex-col gap-2">
                    <h3 className="text-sm font-semibold text-fg">Rounds won per half and side</h3>
                    <div className="overflow-x-auto" tabIndex={0} role="region" aria-label="Rounds won per half and side">
                        <table className="w-full min-w-[40rem] border-separate border-spacing-0 text-sm">
                            <caption className="sr-only">Round win rate in each half and in overtime{onMap}, on T, on CT and on both sides.</caption>
                            <Groups count={3} />
                            <GroupedHead first="Half" groups={['T', 'CT', 'Both sides']} />
                            <tbody>
                                <HalfRow label="First half" split={selected.halves.firstHalf} />
                                <HalfRow label="Second half" split={selected.halves.secondHalf} />
                                {selected.halves.overtime.both.rounds > 0 && <HalfRow label="Overtime" split={selected.halves.overtime} />}
                                <HalfRow label="All rounds" split={selected.halves.all} />
                            </tbody>
                        </table>
                    </div>
                </div>
            </div>
        </Card>
    );
}
