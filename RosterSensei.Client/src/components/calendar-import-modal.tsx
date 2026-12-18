import { useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent, type ReactNode } from 'react';
import axios from 'axios';
import { formatDistanceToNow } from 'date-fns';
import { ArrowLeft, CalendarSync, FileUp, Link2, RefreshCw, Unlink } from 'lucide-react';
import api from '../services/api';
import { useAction } from '../hooks/use-action';
import { getApiErrorMessage } from '../services/errors';
import { MAX_CALENDAR_FILE_BYTES, type CalendarFileCalendar } from '../lib/calendar-file-shared';
import { otherTypeOf, pickableTypes } from '../lib/event-types';
import type { CalendarFeed, CalendarImportResult, ImportedCalendarEvent, SaveCalendarFeedRequest, TeamEventType } from '../types';
import { Alert, Button, Checkbox, ConfirmDialog, Field, Input, Modal, Select } from './ui';

interface CalendarImportModalProps {
    teamId: number;
    /** The team's event types, "Other" last. */
    types: TeamEventType[];
    /** Calendars the team already keeps in sync. */
    feeds: CalendarFeed[];
    onClose: () => void;
    /** Something on the calendar changed, so it reloads. */
    onImported: () => void;
}

/** The API takes at most this many events per request (ImportCalendarEventsDtoValidator). */
const BATCH_SIZE = 500;
/** TeamLimits.MaxEvents and MaxCalendarFeeds on the API. */
const TEAM_EVENT_LIMIT = 5000;
const MAX_FEEDS = 5;

type Step =
    | { kind: 'choose' }
    | { kind: 'pick' }
    | { kind: 'reading' }
    | { kind: 'review'; calendars: CalendarFileCalendar[] }
    | { kind: 'importing'; done: number; total: number }
    | { kind: 'finished'; added: number; alreadyThere: number; typeName: string; stoppedEarly: boolean }
    | { kind: 'link'; feed: CalendarFeed | null };

const NO_CALENDARS: CalendarFileCalendar[] = [];
const dateFormat = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
const count = (n: number, one: string, many = `${one}s`) => `${n.toLocaleString()} ${n === 1 ? one : many}`;
const browserTimeZone = () => Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';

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
 * Brings another calendar into the team's, in one of two ways. A one-time import copies everything once,
 * for a team moving over for good: from a file (read on this device) or a link. Keeping in sync links a
 * calendar the team goes on using, such as Pracc.com or Google Calendar, and its changes follow.
 */
export default function CalendarImportModal({ teamId, types, feeds, onClose, onImported }: CalendarImportModalProps) {
    const [step, setStep] = useState<Step>({ kind: 'choose' });
    const [error, setError] = useState<string>();
    const [picked, setPicked] = useState<Set<number>>(new Set());
    const [importLink, setImportLink] = useState('');
    const [unlinking, setUnlinking] = useState<CalendarFeed | null>(null);
    const [removeEvents, setRemoveEvents] = useState(false);
    const fileInput = useRef<HTMLInputElement>(null);
    const running = useRef<AbortController | null>(null);
    const linkImport = useAction();
    const unlink = useAction();
    const syncNow = useAction();

    // Ends a read that is still running, or stops an import between batches, when the dialog goes away.
    useEffect(() => () => running.current?.abort(), []);

    const calendars = step.kind === 'review' ? step.calendars : NO_CALENDARS;
    const chosen = useMemo(() => {
        const events = calendars.filter((_, i) => picked.has(i)).flatMap(c => c.events);
        // The same event in two calendars (a shared invite) is sent once.
        const unique = [...new Map(events.map(e => [e.sourceId, e])).values()];
        return unique.sort((a, b) => a.startTime.localeCompare(b.startTime));
    }, [calendars, picked]);

    const go = (next: Step) => {
        setError(undefined);
        linkImport.reset();
        setStep(next);
    };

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

    const runLinkImport = async (event: FormEvent) => {
        event.preventDefault();
        if (!importLink.trim()) return;
        const result = await linkImport.run(
            () => api.post<CalendarImportResult>(`/teams/${teamId}/events/import-link`, { url: importLink.trim(), timeZone: browserTimeZone() }),
            "Couldn't import that calendar.",
        );
        if (!result.ok) return;
        const { added, alreadyThere, eventTypeName } = result.data.data;
        if (added > 0) onImported();
        setImportLink('');
        setStep({ kind: 'finished', added, alreadyThere, typeName: eventTypeName, stoppedEarly: false });
    };

    const confirmUnlink = async () => {
        if (!unlinking) return;
        const result = await unlink.run(
            () => api.delete(`/teams/${teamId}/calendar-feeds/${unlinking.id}`, { params: { keepEvents: !removeEvents } }),
            "Couldn't unlink the calendar.",
        );
        if (!result.ok) return;
        setUnlinking(null);
        onImported();
    };

    const runSyncNow = async (feed: CalendarFeed) => {
        const result = await syncNow.run(() => api.post<CalendarFeed>(`/teams/${teamId}/calendar-feeds/${feed.id}/sync`), "Couldn't sync the calendar.");
        if (result.ok) onImported();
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
    const typeName = (id: number) => types.find(t => t.id === id)?.name ?? 'Other';
    const canGoBack = step.kind === 'pick' || step.kind === 'review' || step.kind === 'finished';

    if (step.kind === 'link') {
        return (
            <LinkCalendarModal
                teamId={teamId}
                types={types}
                feed={step.feed}
                onBack={() => go({ kind: 'choose' })}
                onClose={onClose}
                onSaved={() => {
                    onImported();
                    go({ kind: 'choose' });
                }}
            />
        );
    }

    return (
        <>
            <Modal
                open
                onClose={() => (isReading ? stop() : onClose())}
                title="Import a calendar"
                description="Bring events from Google Calendar, Pracc.com or any other calendar into the team calendar."
                size="md"
                busy={isImporting || linkImport.isRunning}
                closeOnBackdrop={false}
                footer={
                    <>
                        {canGoBack && (
                            <Button variant="ghost" className="mr-auto" onClick={() => go({ kind: 'choose' })} disabled={linkImport.isRunning} leftIcon={<ArrowLeft className="size-4" aria-hidden="true" />}>
                                Back
                            </Button>
                        )}
                        {isImporting ? (
                            <Button variant="ghost" onClick={stop}>Stop</Button>
                        ) : (
                            <Button variant="ghost" onClick={isReading ? stop : onClose} disabled={linkImport.isRunning}>
                                {step.kind === 'finished' || step.kind === 'choose' ? 'Done' : 'Cancel'}
                            </Button>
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

                    {step.kind === 'choose' && (
                        <>
                            <div className="grid gap-3">
                                <ChoiceCard
                                    icon={<FileUp className="size-5" aria-hidden="true" />}
                                    title="One-time import"
                                    onClick={() => go({ kind: 'pick' })}
                                >
                                    For when you're moving away from Google Calendar (or another calendar) and want to use only Roster Sensei.
                                    Every event is copied in once, past and future. Changes made there later won't show up here.
                                </ChoiceCard>
                                <ChoiceCard
                                    icon={<CalendarSync className="size-5" aria-hidden="true" />}
                                    title="Keep in sync"
                                    onClick={() => go({ kind: 'link', feed: null })}
                                    disabledReason={feeds.length >= MAX_FEEDS ? `A team can link at most ${MAX_FEEDS} calendars.` : undefined}
                                >
                                    For a calendar you keep using, like your Pracc.com scrims or a Google Calendar. Link it once and new, moved and
                                    cancelled events follow here on their own, checked every 15 minutes while the team uses the calendar.
                                </ChoiceCard>
                            </div>

                            {feeds.length > 0 && (
                                <section aria-labelledby="linked-calendars" className="flex flex-col gap-2">
                                    <h3 id="linked-calendars" className="text-sm font-semibold text-fg">Linked calendars</h3>
                                    {syncNow.error && <Alert tone="danger">{syncNow.error}</Alert>}
                                    <ul className="flex flex-col gap-2">
                                        {feeds.map(feed => (
                                            <li key={feed.id} className="flex flex-col gap-2 rounded-md border border-line p-3 sm:flex-row sm:flex-wrap sm:items-center">
                                                <div className="min-w-0 flex-1 text-sm">
                                                    <p className="font-medium text-fg">{feed.name} <span className="font-normal text-fg-subtle">· {feed.urlHint}</span></p>
                                                    <p className="text-fg-muted">
                                                        Under {typeName(feed.eventTypeId)}{feed.createMatches ? ', adds matches' : ''}.{' '}
                                                        {feed.lastSyncedAt ? `Synced ${formatDistanceToNow(new Date(feed.lastSyncedAt), { addSuffix: true })}.` : 'Not synced yet.'}
                                                    </p>
                                                    {feed.lastError && <p className="text-danger">{feed.lastError}</p>}
                                                </div>
                                                {feed.lastSyncedAt && !feed.lastError && feed.hasUpcomingEvents === false && (
                                                    <p className="text-sm text-fg-muted sm:order-last sm:basis-full">
                                                        This calendar has no upcoming events right now.
                                                        {isPracc(feed.urlHint) && ' Pracc only shares upcoming matches, so ones you already played have to be added by hand.'}
                                                    </p>
                                                )}
                                                <div className="flex gap-1">
                                                    <Button size="sm" variant="ghost" onClick={() => runSyncNow(feed)} disabled={syncNow.isRunning} aria-label={`Sync ${feed.name} now`} leftIcon={<RefreshCw className="size-4" aria-hidden="true" />}>Sync</Button>
                                                    <Button size="sm" variant="ghost" onClick={() => go({ kind: 'link', feed })} aria-label={`Edit ${feed.name}`}>Edit</Button>
                                                    <Button size="sm" variant="ghost" onClick={() => { unlink.reset(); setRemoveEvents(false); setUnlinking(feed); }} aria-label={`Unlink ${feed.name}`} leftIcon={<Unlink className="size-4" aria-hidden="true" />}>Unlink</Button>
                                                </div>
                                            </li>
                                        ))}
                                    </ul>
                                </section>
                            )}
                        </>
                    )}

                    {step.kind === 'pick' && (
                        <div className="flex flex-col items-start gap-3">
                            <h3 className="text-sm font-semibold text-fg">One-time import</h3>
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

                            <form onSubmit={runLinkImport} className="flex w-full flex-col gap-2 border-t border-line pt-4">
                                {linkImport.error && <Alert tone="danger">{linkImport.error}</Alert>}
                                <Field label="Or copy from a link once" hint="A calendar's .ics or webcal:// link, such as your Pracc.com calendar link.">
                                    <Input type="url" inputMode="url" autoComplete="off" spellCheck={false} value={importLink} onChange={e => setImportLink(e.target.value)} placeholder="https://..." />
                                </Field>
                                <Button type="submit" variant="secondary" className="self-start" loading={linkImport.isRunning} loadingText="Importing..." disabled={!importLink.trim()} leftIcon={<Link2 className="size-4" aria-hidden="true" />}>
                                    Import from link
                                </Button>
                            </form>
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

            <ConfirmDialog
                open={unlinking !== null}
                onClose={() => setUnlinking(null)}
                onConfirm={confirmUnlink}
                title={`Unlink ${unlinking?.name ?? 'calendar'}?`}
                confirmLabel="Unlink"
                busyLabel="Unlinking..."
                busy={unlink.isRunning}
                error={unlink.error}
            >
                <p>Its events stop following the linked calendar and become normal events you can edit.</p>
                <Checkbox className="mt-3 -ml-2" checked={removeEvents} onChange={e => setRemoveEvents(e.target.checked)} label="Remove its events from the team calendar instead" />
            </ConfirmDialog>
        </>
    );
}

function ChoiceCard({ icon, title, children, onClick, disabledReason }: {
    icon: ReactNode;
    title: string;
    children: ReactNode;
    onClick: () => void;
    disabledReason?: string;
}) {
    return (
        <button
            type="button"
            onClick={onClick}
            disabled={Boolean(disabledReason)}
            className="flex items-start gap-3 rounded-lg border border-line p-4 text-left transition-colors hover:border-line-strong hover:bg-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-(--rs-focus) disabled:cursor-not-allowed disabled:opacity-60"
        >
            <span className="mt-0.5 text-fg-muted">{icon}</span>
            <span className="flex flex-col gap-1">
                <span className="font-semibold text-fg">{title}</span>
                <span className="text-sm text-fg-muted">{children}</span>
                {disabledReason && <span className="text-sm text-fg-subtle">{disabledReason}</span>}
            </span>
        </button>
    );
}

/** Whether a link's host is Pracc.com, whose calendar leaves out matches that were already played. */
const isPracc = (host: string) => /(^|\.)pracc\.com$/i.test(host);

/** Links a calendar to keep in sync, or edits a linked one. */
function LinkCalendarModal({ teamId, types, feed, onBack, onClose, onSaved }: {
    teamId: number;
    types: TeamEventType[];
    feed: CalendarFeed | null;
    onBack: () => void;
    onClose: () => void;
    onSaved: () => void;
}) {
    const choices = pickableTypes(types);
    const defaultType = (types.find(t => t.preset === 'Pracc') ?? choices[0] ?? otherTypeOf(types))?.id ?? 0;
    const [name, setName] = useState(feed?.name ?? '');
    const [url, setUrl] = useState('');
    const [eventTypeId, setEventTypeId] = useState(feed?.eventTypeId ?? defaultType);
    const [createMatches, setCreateMatches] = useState(feed?.createMatches ?? false);
    const save = useAction();

    // Names a new link after where it comes from, until a name is typed.
    const suggestedName = /pracc\.com/i.test(url) ? 'Pracc' : /google\.com/i.test(url) ? 'Google Calendar' : 'Linked calendar';
    const finalName = name.trim() || feed?.name || suggestedName;

    const submit = async (event: FormEvent) => {
        event.preventDefault();
        if (!feed && !url.trim()) return;
        const body: SaveCalendarFeedRequest = {
            name: finalName,
            url: url.trim() || undefined,
            eventTypeId,
            createMatches,
            timeZone: browserTimeZone(),
        };
        const result = await save.run(
            () => (feed ? api.put(`/teams/${teamId}/calendar-feeds/${feed.id}`, body) : api.post(`/teams/${teamId}/calendar-feeds`, body)),
            feed ? "Couldn't save the linked calendar." : "Couldn't link the calendar.",
        );
        if (result.ok) onSaved();
    };

    return (
        <Modal
            open
            onClose={onClose}
            title={feed ? `Edit ${feed.name}` : 'Keep a calendar in sync'}
            description="New, moved and cancelled events follow here on their own, checked every 15 minutes while the team uses the calendar. Synced events can only be changed in the original calendar."
            size="md"
            busy={save.isRunning}
            closeOnBackdrop={false}
            footer={
                <>
                    <Button variant="ghost" className="mr-auto" onClick={onBack} disabled={save.isRunning} leftIcon={<ArrowLeft className="size-4" aria-hidden="true" />}>Back</Button>
                    <Button variant="ghost" onClick={onClose} disabled={save.isRunning}>Cancel</Button>
                    <Button type="submit" form="link-calendar-form" loading={save.isRunning} loadingText={feed ? 'Saving...' : 'Linking...'} disabled={!feed && !url.trim()}>
                        {feed ? 'Save' : 'Link calendar'}
                    </Button>
                </>
            }
        >
            <form id="link-calendar-form" onSubmit={submit} noValidate className="flex flex-col gap-4">
                {save.error && <Alert tone="danger">{save.error}</Alert>}
                <Field
                    label={feed ? 'New link' : 'Calendar link'}
                    required={!feed}
                    optional={Boolean(feed)}
                    hint={feed ? `Leave empty to keep the current link (${feed.urlHint}).` : 'An .ics or webcal:// link.'}
                >
                    <Input type="url" inputMode="url" autoComplete="off" spellCheck={false} value={url} onChange={e => setUrl(e.target.value)} placeholder="https://..." data-autofocus />
                </Field>
                {!feed && (
                    <div className="flex flex-col gap-1 text-sm text-fg-muted">
                        <p><span className="font-medium text-fg">Pracc.com:</span> copy your team's calendar link from Pracc. It only holds upcoming matches, so ones you already played won't be added.</p>
                        <p><span className="font-medium text-fg">Google Calendar:</span> on a computer, open Settings, pick the calendar on the left, and copy "Secret address in iCal format" under Integrate calendar.</p>
                        <p>The link works like a password: anyone with it can see that calendar. It's stored encrypted and never shown again, even to you.</p>
                    </div>
                )}
                <Field label="Name" optional hint={feed ? undefined : `Shown on the list of linked calendars. Leave it empty to use "${suggestedName}".`}>
                    <Input value={name} onChange={e => setName(e.target.value)} maxLength={50} placeholder={feed?.name ?? suggestedName} />
                </Field>
                <Field label="Event type" hint="The type its events get on the team calendar.">
                    <Select value={eventTypeId} onChange={setEventTypeId} options={choices.map(t => ({ value: t.id, label: t.name }))} />
                </Field>
                <Checkbox
                    className="-ml-2"
                    checked={createMatches}
                    onChange={e => setCreateMatches(e.target.checked)}
                    label="Also add each upcoming event as a scrim on the Matches page, so results and demos can be added later"
                />
            </form>
        </Modal>
    );
}
