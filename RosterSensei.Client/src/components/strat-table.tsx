import { memo, type KeyboardEvent, type ReactNode, type RefObject } from 'react';
import { ExternalLink, MessageSquare, Trash2 } from 'lucide-react';
import { cx } from '../lib/cx';
import { POSITION_CELLS, cellValue, isBlank, needsName, type SheetCell, type SheetRow, type StratSheet } from '../lib/strat-sheet';
import { STATUS_LABELS, STRAT_LIMITS, isWebLink, linkHost } from '../lib/stratbook';
import type { StratRoundType, StratSide } from '../types';
import { StratStatusBadge } from './stratbook-badges';
import { Button, Card, IconButton, Select } from './ui';

export interface StratTableProps {
    sheet: StratSheet;
    rows: SheetRow[];
    /** The positions and players of the side on screen. */
    side: StratSide;
    roundTypes: StratRoundType[];
    canManage: boolean;
    /** Names the table, for example "Mirage T side strats". */
    label: string;
    scrollRef: RefObject<HTMLDivElement | null>;
    onOpen: (id: number) => void;
    onDelete: (id: number) => void;
}

// Borders sit on the cells, not the rows: sticky cells leave collapsed borders behind when they scroll.
const line = 'border-r border-b border-line last:border-r-0';
const headCell = cx(line, 'sticky top-0 z-20 bg-raised px-2.5 py-2 text-left align-bottom font-semibold');
// 16px text on small screens stops iOS Safari zooming the page when a cell takes focus.
const cellText = 'px-2.5 py-2 text-base leading-snug break-words whitespace-pre-wrap sm:text-sm sm:leading-snug';
const stickyName = 'sm:sticky sm:left-0';

const STATUS_OPTIONS = [
    { value: 'NotReady' as const, label: STATUS_LABELS.NotReady },
    { value: 'Ready' as const, label: STATUS_LABELS.Ready },
];

const CELL_LABELS: Partial<Record<SheetCell, string>> = { name: 'Name', description: 'Description', link: 'Link' };

/** Every strat of one map and side, one row each. Managers type straight into the cells. */
export function StratTable({ sheet, rows, side, roundTypes, canManage, label, scrollRef, onOpen, onDelete }: StratTableProps) {
    return (
        <Card className="overflow-hidden" data-tour="stratbook">
            {/* Scrolls on its own in both directions, so the players' names stay above their columns.
                `relative` keeps the sr-only caption inside it, so it can't widen the page. */}
            <div
                ref={scrollRef}
                className="relative max-h-[calc(100dvh-6rem)] scroll-pt-16 overflow-auto sm:scroll-pl-40"
                tabIndex={0}
                role="region"
                aria-label={label}
            >
                <table className="w-full min-w-[104rem] table-fixed border-separate border-spacing-0 text-sm">
                    <caption className="sr-only">
                        {canManage ? `${label}. Type in a cell to change it. It saves when you leave the cell.` : `${label}. Open a strat by its name to see the notes.`}
                    </caption>
                    <colgroup>
                        <col className="w-32" />
                        <col className="w-36" />
                        {side.positions.map((_, i) => <col key={i} />)}
                        <col className="w-40" />
                        <col className="w-18" />
                        <col className="w-36" />
                        <col className="w-32" />
                        {canManage && <col className="w-13" />}
                    </colgroup>
                    <thead className="text-fg">
                        <tr>
                            <th scope="col" className={headCell}>Type</th>
                            <th scope="col" className={cx(headCell, stickyName, 'sm:z-30')}>Name</th>
                            {side.positions.map((position, i) => {
                                const player = side.players[i]?.username;
                                return (
                                    <th key={i} scope="col" className={headCell}>
                                        <span className="block truncate" title={player ?? position}>{player ?? position}</span>
                                        {player && <span className="block truncate text-xs font-normal text-fg-muted" title={position}>{position}</span>}
                                    </th>
                                );
                            })}
                            <th scope="col" className={headCell}>Description</th>
                            <th scope="col" className={headCell}>Notes</th>
                            <th scope="col" className={headCell}>Link</th>
                            <th scope="col" className={headCell}>Status</th>
                            {canManage && <th scope="col" className={headCell}><span className="sr-only">Delete</span></th>}
                        </tr>
                    </thead>
                    <tbody className="text-fg">
                        {rows.map(row => (
                            <StratRow key={row.key} sheet={sheet} row={row} positions={side.positions} roundTypes={roundTypes} canManage={canManage} onOpen={onOpen} onDelete={onDelete} />
                        ))}
                    </tbody>
                </table>
            </div>
        </Card>
    );
}

interface StratRowProps {
    sheet: StratSheet;
    row: SheetRow;
    positions: string[];
    roundTypes: StratRoundType[];
    canManage: boolean;
    onOpen: (id: number) => void;
    onDelete: (id: number) => void;
}

const StratRow = memo(function StratRow({ sheet, row, positions, roundTypes, canManage, onOpen, onDelete }: StratRowProps) {
    const strat = row.saved;
    const name = cellValue(row, 'name').trim() || (row.id === null ? 'New strat' : strat.name);
    const link = cellValue(row, 'link').trim();
    const notes = strat.noteCount === 1 ? '1 note' : `${strat.noteCount} notes`;
    const labelOf = (cell: SheetCell, index = -1) => (index === -1 ? CELL_LABELS[cell]! : positions[index]);

    const textCell = (cell: SheetCell, maxLength: number, index = -1) => (canManage
        ? <TextCell sheet={sheet} row={row} cell={cell} label={`${labelOf(cell, index)}, ${name}`} maxLength={maxLength} />
        : <div className={cx(cellText, 'text-fg-muted')}>{cellValue(row, cell)}</div>);

    const pick = (cell: 'roundType' | 'status', value: string) => {
        sheet.edit(row, cell, value);
        sheet.commit(row.key, cell);
    };

    const message = canManage ? <RowMessage sheet={sheet} row={row} positions={positions} /> : null;

    return (
        <>
            <tr data-new={row.id === null || undefined} className="group">
                <td className={cx(line, 'align-top')}>
                    {canManage ? (
                        <Select
                            aria-label={`Type, ${name}`}
                            size="sm"
                            className="mt-0.5 border-transparent! bg-transparent! hover:bg-hover!"
                            value={cellValue(row, 'roundType')}
                            options={roundTypes.map(t => ({ value: t.name, label: t.name }))}
                            onChange={value => pick('roundType', value)}
                        />
                    ) : <div className={cellText}>{strat.roundType}</div>}
                </td>
                <th scope="row" className={cx(line, stickyName, 'relative z-10 bg-surface text-left align-top font-semibold sm:sticky')}>
                    {canManage ? textCell('name', STRAT_LIMITS.name) : (
                        <button type="button" onClick={() => onOpen(strat.id)} className={cx(cellText, 'w-full text-left underline-offset-2 -outline-offset-2! hover:underline')}>
                            {strat.name}
                        </button>
                    )}
                </th>
                {POSITION_CELLS.map((cell, i) => (
                    <td key={cell} className={cx(line, 'relative align-top')}>{textCell(cell, STRAT_LIMITS.positionText, i)}</td>
                ))}
                <td className={cx(line, 'relative align-top')}>{textCell('description', STRAT_LIMITS.description)}</td>
                <td className={cx(line, 'align-top')}>
                    {row.id !== null && (
                        <button
                            type="button"
                            onClick={() => onOpen(strat.id)}
                            title="Details and notes"
                            aria-label={`Open ${strat.name}, ${notes}`}
                            className="flex h-9 w-full items-center gap-1.5 px-2.5 text-fg-muted tabular-nums -outline-offset-2! transition-colors duration-150 hover:bg-hover hover:text-fg pointer-coarse:h-11"
                        >
                            <MessageSquare className="size-4 shrink-0" aria-hidden="true" />
                            {strat.noteCount > 0 && strat.noteCount}
                        </button>
                    )}
                </td>
                <td className={cx(line, 'relative align-top')}>
                    <div className="flex items-start">
                        {canManage && <LinkInput sheet={sheet} row={row} label={`Link, ${name}`} />}
                        {isWebLink(link) && (
                            <a
                                href={link}
                                target="_blank"
                                rel="noopener noreferrer"
                                title={`Open ${linkHost(link)}`}
                                className="flex min-h-9 min-w-0 items-center gap-1.5 px-2.5 text-accent-text underline-offset-2 -outline-offset-2! hover:underline pointer-coarse:min-h-11"
                            >
                                <ExternalLink className="size-4 shrink-0" aria-hidden="true" />
                                <span className={canManage ? 'sr-only' : 'truncate'}>{linkHost(link)}</span>
                                <span className="sr-only">(opens in a new tab)</span>
                            </a>
                        )}
                    </div>
                </td>
                <td className={cx(line, 'align-top')}>
                    {canManage ? (
                        <Select
                            aria-label={`Status, ${name}`}
                            size="sm"
                            className={cx('mt-0.5 border-transparent! bg-transparent! hover:bg-hover!', isBlank(row) ? 'text-fg-subtle' : cellValue(row, 'status') === 'Ready' ? 'text-success!' : 'text-warning!')}
                            value={cellValue(row, 'status') as 'Ready' | 'NotReady'}
                            options={STATUS_OPTIONS}
                            onChange={value => pick('status', value)}
                        />
                    ) : <div className="px-2.5 py-1.5"><StratStatusBadge status={strat.status} /></div>}
                </td>
                {canManage && (
                    <td className={cx(line, 'align-top')}>
                        {row.id !== null && (
                            <IconButton size="sm" label={`Delete ${strat.name}`} icon={<Trash2 className="size-4" />} onClick={() => onDelete(strat.id)} className="mx-auto flex! -outline-offset-2!" />
                        )}
                    </td>
                )}
            </tr>
            {message}
        </>
    );
});

interface CellProps {
    sheet: StratSheet;
    row: SheetRow;
    cell: SheetCell;
    label: string;
    maxLength: number;
}

/** The hidden copy of the text gives the row its height; the textarea lies over the whole cell. */
function TextCell({ sheet, row, cell, label, maxLength }: CellProps) {
    const value = cellValue(row, cell);
    const placeholder = cell !== 'name' || row.id !== null ? undefined : needsName(row) ? 'Needs a name' : 'New strat';
    return (
        <>
            <div aria-hidden="true" className={cx(cellText, 'invisible min-h-9 pointer-coarse:min-h-11')}>{`${value || placeholder || ''} `}</div>
            <textarea
                {...cellProps(sheet, row, cell)}
                aria-label={label}
                value={value}
                maxLength={maxLength}
                placeholder={placeholder}
                rows={1}
                className={cx(cellText, 'absolute inset-0 size-full resize-none overflow-hidden bg-transparent', editable, cell === 'name' && 'font-semibold')}
            />
        </>
    );
}

function LinkInput({ sheet, row, label }: Omit<CellProps, 'cell' | 'maxLength'>) {
    return (
        <input
            {...cellProps(sheet, row, 'link')}
            type="url"
            aria-label={label}
            value={cellValue(row, 'link')}
            maxLength={STRAT_LIMITS.link}
            className={cx('h-9 min-w-0 flex-1 truncate bg-transparent px-2.5 text-base sm:text-sm pointer-coarse:h-11', editable)}
        />
    );
}

const editable = 'text-fg -outline-offset-2! transition-colors duration-150 placeholder:text-fg-subtle hover:bg-hover focus:bg-sunken aria-invalid:bg-danger-soft';

/** What the typed cells share: saved on leaving, Enter goes down a row, Esc puts the saved text back. */
function cellProps(sheet: StratSheet, row: SheetRow, cell: SheetCell) {
    return {
        'data-cell': cell,
        'aria-invalid': row.invalid[cell] || (cell === 'name' && needsName(row)) ? true : undefined,
        autoComplete: 'off',
        onChange: (event: { target: { value: string } }) => sheet.edit(row, cell, event.target.value),
        onBlur: () => sheet.commit(row.key, cell),
        onKeyDown: (event: KeyboardEvent<HTMLElement>) => {
            // While typing Japanese or Chinese, Enter and Esc belong to the list of suggestions.
            if (event.nativeEvent.isComposing) return;
            if (event.key === 'Escape') {
                event.preventDefault();
                sheet.revert(row.key, cell);
                return;
            }
            // On a phone there is no Shift+Enter, so there Enter stays a new line.
            if (event.key !== 'Enter' || event.shiftKey) return;
            if (cell !== 'link' && cell !== 'name' && window.matchMedia('(pointer: coarse)').matches) return;
            event.preventDefault();
            const column = Array.from(event.currentTarget.closest('table')?.querySelectorAll<HTMLElement>(`[data-cell="${cell}"]`) ?? []);
            const below = column[column.indexOf(event.currentTarget) + 1];
            if (below) below.focus();
            else sheet.commit(row.key, cell);
        },
    };
}

/** What's wrong with a row, right under it. */
function RowMessage({ sheet, row, positions }: { sheet: StratSheet; row: SheetRow; positions: string[] }) {
    const invalid = Object.values(row.invalid);
    const cellName = (cell: SheetCell) => {
        const index = (POSITION_CELLS as readonly string[]).indexOf(cell);
        return index === -1 ? { roundType: 'the type', name: 'the name', description: 'the description', link: 'the link', status: 'the status' }[cell as 'name'] : positions[index];
    };

    let text: ReactNode;
    let actions: ReactNode = null;
    const action = (label: string, onClick: () => void) => <Button size="sm" variant="secondary" onClick={onClick}>{label}</Button>;
    if (row.problem?.kind === 'conflict') {
        text = `Someone else changed ${row.problem.cells.map(cellName).join(', ')} too.`;
        actions = <>{action('Keep mine', () => sheet.resolve(row.key, 'mine'))}{action('Use theirs', () => sheet.resolve(row.key, 'theirs'))}</>;
    } else if (row.problem?.kind === 'gone') {
        text = 'Someone else deleted this strat. Copy what you still need, then remove the row.';
        actions = action('Remove row', () => sheet.remove(row.key));
    } else if (row.problem?.kind === 'failed') {
        text = row.problem.message;
        actions = action('Try again', () => void sheet.save(row.key));
    } else if (invalid.length > 0) {
        text = invalid.join(' ');
    } else if (needsName(row)) {
        return (
            <MessageRow className="text-fg-muted">
                <span>Give this strat a name to save it.</span>
                {action('Discard', () => sheet.remove(row.key))}
            </MessageRow>
        );
    } else {
        return null;
    }
    return (
        <MessageRow className="bg-danger-soft text-danger">
            <span role="alert" className="font-medium">{text}</span>
            {actions}
        </MessageRow>
    );
}

// Exactly as many as a manager's table has: with a fixed layout, spanning more would add empty columns.
const COLUMNS = 12;

function MessageRow({ className, children }: { className: string; children: ReactNode }) {
    return (
        <tr>
            <td colSpan={COLUMNS} className={cx('border-b border-line', className)}>
                <div className="sticky left-0 flex w-fit max-w-[calc(100vw-3rem)] flex-wrap items-center gap-x-4 gap-y-2 px-2.5 py-2">{children}</div>
            </td>
        </tr>
    );
}
