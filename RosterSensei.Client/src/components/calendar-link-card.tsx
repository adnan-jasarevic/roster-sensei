import { useRef, useState } from 'react';
import { CalendarPlus, Check, Copy, ExternalLink, Link2Off, RefreshCw } from 'lucide-react';
import api from '../services/api';
import { API_BASE_URL } from '../services/api-base-url';
import { useAction } from '../hooks/use-action';
import { useResource, type ResourceLoader } from '../hooks/use-resource';
import type { CalendarSubscription } from '../types';
import { Alert, AnchorButton, Button, Card, CardHeader, ConfirmDialog, ErrorState, Field, Input, LoadingRegion, Skeleton, useToast } from './ui';

const loadCalendarLink: ResourceLoader<CalendarSubscription> = signal =>
    api.get<CalendarSubscription>('/account/calendar-link', { signal }).then(response => response.data);

/** The full address calendar apps fetch. In production the API sits under the site's own /api. */
const calendarLink = (token: string) => new URL(`${API_BASE_URL}/calendar/${token}.ics`, window.location.origin).href;

/** webcal:// opens the phone's calendar app with "subscribe" ready to tap. */
const webcalLink = (link: string) => link.replace(/^https?:/, 'webcal:');

const googleLink = (link: string) => `https://calendar.google.com/calendar/r?cid=${encodeURIComponent(webcalLink(link))}`;

type Confirming = 'reset' | 'off' | null;

export default function CalendarLinkCard() {
    const toast = useToast();
    const { data, error, isLoading, isFetching, reload } = useResource(loadCalendarLink, 'Failed to load your calendar link.');
    // The last change wins over the loaded link, like the other cards on this page.
    const [saved, setSaved] = useState<CalendarSubscription | null>(null);
    const subscription = saved ?? data;
    const link = subscription?.token ? calendarLink(subscription.token) : null;

    const make = useAction();
    const turnOff = useAction();
    const [confirming, setConfirming] = useState<Confirming>(null);
    const [copied, setCopied] = useState(false);
    const linkInput = useRef<HTMLInputElement>(null);

    const makeLink = async () => {
        const result = await make.run(() => api.post<CalendarSubscription>('/account/calendar-link'), "Couldn't make your calendar link.");
        if (!result.ok) return;
        const replaced = Boolean(link);
        setSaved(result.data.data);
        setCopied(false);
        setConfirming(null);
        toast.success(replaced ? 'New calendar link made. The old one no longer works.' : 'Your calendar link is ready.');
    };

    const switchOff = async () => {
        const result = await turnOff.run(() => api.delete('/account/calendar-link'), "Couldn't turn off your calendar link.");
        if (!result.ok) return;
        setSaved({ token: null, createdAt: null });
        setConfirming(null);
        toast.success('Your calendar link is turned off.');
    };

    const copyLink = async () => {
        if (!link) return;
        try {
            await navigator.clipboard.writeText(link);
            setCopied(true);
            toast.success('Calendar link copied.');
        } catch {
            // No clipboard access (an old browser, or permission denied): select it for a manual copy.
            linkInput.current?.select();
            toast.error("Couldn't copy automatically. The link is selected, so copy it by hand.");
        }
    };

    return (
        <Card>
            <CardHeader
                title="Calendar on your phone"
                description="Subscribe to your own private link in Google Calendar, Apple Calendar or Outlook, and the events and matches of every team you're in show up next to the rest of your plans."
            />
            <div className="border-t border-line px-5 py-4">
                {isLoading ? (
                    <LoadingRegion label="Loading your calendar link" className="space-y-2">
                        <Skeleton className="h-4 w-1/3" />
                        <Skeleton className="h-11 w-full" />
                    </LoadingRegion>
                ) : error && !subscription ? (
                    <ErrorState compact title="Couldn't load your calendar link" message={error} onRetry={reload} retrying={isFetching} />
                ) : link ? (
                    <div className="flex flex-col gap-4">
                        <Field
                            label="Your calendar link"
                            hint="Calendar apps check for changes on their own schedule, often every few hours, so a new or moved event can take a while to show up. Anyone with this link can see your teams' schedule, so keep it to yourself."
                        >
                            <Input ref={linkInput} value={link} readOnly onFocus={e => e.currentTarget.select()} />
                        </Field>
                        <div className="flex flex-wrap gap-2">
                            <Button
                                onClick={copyLink}
                                leftIcon={copied ? <Check className="size-4" aria-hidden="true" /> : <Copy className="size-4" aria-hidden="true" />}
                            >
                                {copied ? 'Copied' : 'Copy link'}
                            </Button>
                            <AnchorButton href={webcalLink(link)} leftIcon={<CalendarPlus className="size-4" aria-hidden="true" />}>
                                Open in calendar app
                            </AnchorButton>
                            <AnchorButton href={googleLink(link)} target="_blank" rel="noopener noreferrer" rightIcon={<ExternalLink className="size-4" aria-hidden="true" />}>
                                Add to Google Calendar
                            </AnchorButton>
                        </div>
                        <div className="flex flex-wrap gap-2 border-t border-line pt-4">
                            <Button
                                variant="ghost"
                                onClick={() => { make.reset(); setConfirming('reset'); }}
                                leftIcon={<RefreshCw className="size-4" aria-hidden="true" />}
                            >
                                Make a new link
                            </Button>
                            <Button
                                variant="ghost"
                                onClick={() => { turnOff.reset(); setConfirming('off'); }}
                                leftIcon={<Link2Off className="size-4" aria-hidden="true" />}
                            >
                                Turn off
                            </Button>
                        </div>
                    </div>
                ) : (
                    <div className="flex flex-col gap-3">
                        {make.error && <Alert tone="danger">{make.error}</Alert>}
                        <div>
                            <Button
                                onClick={makeLink}
                                loading={make.isRunning}
                                loadingText="Making..."
                                leftIcon={<CalendarPlus className="size-4" aria-hidden="true" />}
                            >
                                Make my calendar link
                            </Button>
                        </div>
                    </div>
                )}
            </div>

            <ConfirmDialog
                open={confirming === 'reset'}
                onClose={() => setConfirming(null)}
                onConfirm={makeLink}
                title="Make a new calendar link"
                confirmLabel="Make a new link"
                busyLabel="Making..."
                busy={make.isRunning}
                error={make.error}
            >
                The link you have now stops working, so any calendar subscribed to it stops getting your teams' events.
                Do this if the link got into the wrong hands, then subscribe to the new one.
            </ConfirmDialog>
            <ConfirmDialog
                open={confirming === 'off'}
                onClose={() => setConfirming(null)}
                onConfirm={switchOff}
                title="Turn off your calendar link"
                confirmLabel="Turn off"
                busyLabel="Turning off..."
                busy={turnOff.isRunning}
                error={turnOff.error}
            >
                Calendars subscribed to your link stop getting your teams' events. You can make a new link any time.
            </ConfirmDialog>
        </Card>
    );
}
