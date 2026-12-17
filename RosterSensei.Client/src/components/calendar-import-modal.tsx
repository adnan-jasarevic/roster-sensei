import { useEffect, useMemo, useRef, useState, type ChangeEvent } from 'react';
import axios from 'axios';
import { FileUp } from 'lucide-react';
import api from '../services/api';
import { getApiErrorMessage } from '../services/errors';
import { MAX_CALENDAR_FILE_BYTES, type CalendarFileCalendar } from '../lib/calendar-file-shared';
import type { CalendarImportResult, ImportedCalendarEvent } from '../types';
import { Alert, Button, Checkbox, Modal } from './ui';

interface CalendarImportModalProps {
    teamId: number;
    onClose: () => void;
    /** Called once anything was saved, so the calendar reloads. */
    onImported: () => void;
}

/** The API takes at most this many events per request (ImportCalendarEventsDtoValidator). */
const BATCH_SIZE = 500;
/** TeamLimits.MaxEvents on the API. */
const TEAM_EVENT_LIMIT = 5000;

type Step =
    | { kind: 'pick' }
    | { kind: 'reading' }
    | { kind: 'review'; calendars: CalendarFileCalendar[] }
    | { kind: 'importing'; done: number; total: number }
    | { kind: 'finished'; added: number; alreadyThere: number; typeName: string; stoppedEarly: boolean };

const NO_CALENDARS: CalendarFileCalendar[] = [];

const dateFormat = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const count = (n: number, one: string, many = `${one}s`) => `${n.toLocaleString()} ${n === 1 ? one : many}`;

function readInWorker(files: File[], signal: AbortSignal): Promise<CalendarFileCalendar[]> {
    return new Promise((resolve, reject) => {
        const worker = new Worker(new URL('../lib/calendar-file.worker.ts', import.meta.url), { type: 'module' });
        const finish = () => {
            worker.terminate();
            signal.removeEventListener('abort', abort);
        };
        const abort = () => {
            finish();
            reject(new DOMException('Reading was cancelled.', 'AbortError'));
        };
        signal.addEventListener('abort', abort);
        worker.onmessage = ({ data }) => {
            finish();
            if (data.type === 'done') resolve(data.calendars);
            else reject(new Error(data.message));
        };
        worker.onerror = () => {
            finish();
            reject(new Error("This file couldn't be read as a calendar."));
        };
        worker.postMessage({ files });
    });
}

/**
 * Copies another calendar into the team's: a Google Calendar export (the .zip, or one .ics from it) or any
 * .ics file. The file is read on this device; only the events are sent, in batches, under the "Imported" type.
 * Importing the same file again only adds what's new.
 */
export default function CalendarImportModal({ teamId, onClose, onImported }: CalendarImportModalProps) {
    const [step, setStep] = useState<Step>({ kind: 'pick' });
    const [error, setError] = useState<string>();
    const [picked, setPicked] = useState<Set<number>>(new Set());
    const fileInput = useRef<HTMLInputElement>(null);
    const running = useRef<AbortController | null>(null);

    // Ends a read that is still running, or stops an import between batches, when the dialog goes away.
    useEffect(() => () => running.current?.abort(), []);

    const calendars = step.kind === 'review' ? step.calendars : NO_CALENDARS;
    const chosen = useMemo(() => {
        const events = calendars.filter((_, i) => picked.has(i)).flatMap(c => c.events);
        // The same event in two calendars (a shared invite) is sent once.
        const unique = [...new Map(events.map(e => [e.sourceId, e])).values()];
        return unique.sort((a, b) => a.startTime.localeCompare(b.startTime));
    }, [calendars, picked]);

    const handleFile = async (event: ChangeEvent<HTMLInputElement>) => {
        const files = Array.from(event.target.files ?? []);
        event.target.value = '';
        if (files.length === 0) return;
        if (files.some(f => f.size > MAX_CALENDAR_FILE_BYTES)) {
            setError('That file is bigger than 25 MB.');
            return;
        }
        setError(undefined);

        const controller = new AbortController();
        running.current = controller;
        setStep({ kind: 'reading' });
        try {
            const read = await readInWorker(files, controller.signal);
            const withEvents = read.filter(c => c.events.length > 0 || c.tooLong > 0);
            if (withEvents.length === 0) {
                setError('There are no events in this calendar.');
                setStep({ kind: 'pick' });
                return;
            }
            // One calendar is ticked straight away; with several (a whole Google account), the person picks.
            setPicked(new Set(withEvents.length === 1 ? [0] : []));
            setStep({ kind: 'review', calendars: withEvents });
        } catch (failure) {
            if (controller.signal.aborted) return;
            setError(failure instanceof Error ? failure.message : "This file couldn't be read as a calendar.");
            setStep({ kind: 'pick' });
        } finally {
            if (running.current === controller) running.current = null;
        }
    };

    const runImport = async () => {
        const events: ImportedCalendarEvent[] = chosen;
        const controller = new AbortController();
        running.current = controller;
        setError(undefined);
        setStep({ kind: 'importing', done: 0, total: events.length });

        let added = 0;
        let alreadyThere = 0;
        let typeName = 'Imported';
        let failure: string | undefined;
        for (let at = 0; at < events.length && !controller.signal.aborted; at += BATCH_SIZE) {
            const batch = events.slice(at, at + BATCH_SIZE);
            try {
                // One quiet retry when another change got in the way; the API skips what was already saved.
                const response = await api.post<CalendarImportResult>(`/teams/${teamId}/events/import`, { events: batch }, { signal: controller.signal })
                    .catch((err: unknown) => {
                        if (axios.isAxiosError(err) && err.response?.status === 409) {
                            return api.post<CalendarImportResult>(`/teams/${teamId}/events/import`, { events: batch }, { signal: controller.signal });
                        }
                        throw err;
                    });
                added += response.data.added;
                alreadyThere += response.data.alreadyThere;
                typeName = response.data.eventTypeName;
            } catch (err) {
                if (!controller.signal.aborted) failure = getApiErrorMessage(err, "Couldn't save the events. Try again in a moment.");
                break;
            }
            setStep({ kind: 'importing', done: Math.min(at + BATCH_SIZE, events.length), total: events.length });
        }

        if (running.current === controller) running.current = null;
        if (added > 0) onImported();
        if (failure && added === 0 && alreadyThere === 0) {
            setError(failure);
            setStep({ kind: 'review', calendars });
            return;
        }
        setError(failure);
        setStep({ kind: 'finished', added, alreadyThere, typeName, stoppedEarly: Boolean(failure) || controller.signal.aborted });
    };

    const isReading = step.kind === 'reading';
    const isImporting = step.kind === 'importing';
    const stop = () => running.current?.abort();
    const toggle = (index: number) => setPicked(current => {
        const next = new Set(current);
        if (next.has(index)) next.delete(index);
        else next.add(index);
        return next;
    });

    const first = chosen[0];
    const last = chosen[chosen.length - 1];
    const skipped = calendars.filter((_, i) => picked.has(i)).reduce((sum, c) => sum + c.tooLong, 0);

    return (
        <Modal
            open
            onClose={() => (isReading ? stop() : onClose())}
            title="Import a calendar"
            description="Copy the events of another calendar, such as your Google Calendar, into the team calendar, past and future."
            size="md"
            busy={isImporting}
            closeOnBackdrop={false}
            footer={
                <>
                    {isImporting ? (
                        <Button variant="ghost" onClick={stop}>Stop</Button>
                    ) : (
                        <Button variant="ghost" onClick={isReading ? stop : onClose}>{step.kind === 'finished' ? 'Done' : 'Cancel'}</Button>
                    )}
                    {step.kind === 'review' && (
                        <Button onClick={runImport} disabled={chosen.length === 0}>
                            {chosen.length === 0 ? 'Import events' : `Import ${count(chosen.length, 'event')}`}
                        </Button>
                    )}
                </>
            }
        >
            <div className="flex flex-col gap-4">
                {error && <Alert tone="danger">{error}</Alert>}

                {step.kind === 'pick' && (
                    <div className="flex flex-col items-start gap-3">
                        <ol className="list-decimal space-y-1 pl-5 text-sm text-fg-muted">
                            <li>In Google Calendar on a computer, open Settings, then Import &amp; export.</li>
                            <li>Under Export, click Export. Google downloads a .zip with every calendar you have.</li>
                            <li>Pick that .zip here (or one .ics file from it), then choose which calendars to copy.</li>
                        </ol>
                        <p className="text-sm text-fg-muted">
                            The file is read on this device. Events are added under the event type "Imported", which you can rename.
                            Importing the same calendar again later only adds events that are new.
                        </p>
                        <input ref={fileInput} type="file" accept=".ics,.zip,text/calendar,application/zip" className="sr-only" aria-label="Calendar file" onChange={handleFile} />
                        <Button data-autofocus onClick={() => fileInput.current?.click()} leftIcon={<FileUp className="size-4" aria-hidden="true" />}>
                            Choose calendar file
                        </Button>
                    </div>
                )}

                {isReading && <p className="text-sm text-fg" aria-live="polite">Reading the calendar...</p>}

                {step.kind === 'review' && (
                    <>
                        {calendars.length > 1 && <p className="text-sm text-fg">Pick the calendars to copy into the team calendar.</p>}
                        <ul className="flex flex-col gap-1" aria-label="Calendars in the file">
                            {calendars.map((calendar, index) => (
                                <li key={index}>
                                    <Checkbox
                                        checked={picked.has(index)}
                                        onChange={() => toggle(index)}
                                        label={<span><span className="font-medium text-fg">{calendar.name}</span> · {count(calendar.events.length, 'event')}</span>}
                                    />
                                </li>
                            ))}
                        </ul>
                        {first && last && (
                            <p className="text-sm text-fg-muted" aria-live="polite">
                                {count(chosen.length, 'event')} from {dateFormat.format(new Date(first.startTime))} to {dateFormat.format(new Date(last.startTime))}.
                                {' '}Each time a repeating event happens becomes its own event; one with no end date is copied up to a year ahead.
                            </p>
                        )}
                        {skipped > 0 && (
                            <p className="text-sm text-fg-muted">{count(skipped, 'event')} longer than 14 days will be left out.</p>
                        )}
                        {chosen.length > TEAM_EVENT_LIMIT && (
                            <Alert tone="warning">
                                A team can have at most {TEAM_EVENT_LIMIT.toLocaleString()} calendar events, so not all of these will fit. Pick fewer calendars.
                            </Alert>
                        )}
                    </>
                )}

                {step.kind === 'importing' && (
                    <div className="flex flex-col gap-2" aria-live="polite">
                        <p className="text-sm text-fg">Saving events...</p>
                        <progress className="h-2 w-full accent-[var(--color-accent,currentColor)]" max={Math.max(step.total, 1)} value={step.done} aria-label="Saving the events" />
                        <p className="text-xs text-fg-subtle tabular-nums">{step.done.toLocaleString()} of {step.total.toLocaleString()}</p>
                    </div>
                )}

                {step.kind === 'finished' && (
                    <p className="text-sm text-fg" aria-live="polite">
                        {step.added > 0
                            ? `Added ${count(step.added, 'event')} under "${step.typeName}".`
                            : 'No new events were added.'}
                        {step.alreadyThere > 0 && ` ${count(step.alreadyThere, 'event was', 'events were')} already on the calendar from an earlier import.`}
                        {step.stoppedEarly && ' The import stopped early. Import the same file again to add the rest.'}
                    </p>
                )}
            </div>
        </Modal>
    );
}
