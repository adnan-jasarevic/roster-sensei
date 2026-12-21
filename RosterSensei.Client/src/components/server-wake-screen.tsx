import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { RotateCw } from 'lucide-react';
import { ensureAwake, getServerState, mightBeAsleep, subscribeServerState } from '../services/server-wake';
import { LogoMark } from './brand/logo';
import { Button } from './ui';

/**
 * Covers the app while the API starts up after sleeping, so nobody stares at a page that does nothing.
 * Checks on load, and again when the tab comes back after long enough for the server to have slept.
 */
export default function ServerWakeScreen() {
    const state = useSyncExternalStore(subscribeServerState, getServerState);
    const dialogRef = useRef<HTMLDialogElement>(null);
    const open = state !== 'awake';

    useEffect(() => {
        void ensureAwake();
        const onVisible = () => {
            if (document.visibilityState === 'visible' && mightBeAsleep()) void ensureAwake();
        };
        document.addEventListener('visibilitychange', onVisible);
        return () => document.removeEventListener('visibilitychange', onVisible);
    }, []);

    // A modal <dialog> sits in the top layer, above any other dialog that's open, and keeps focus inside.
    useEffect(() => {
        const dialog = dialogRef.current;
        if (!dialog) return;
        if (open && !dialog.open) dialog.showModal();
        if (!open && dialog.open) dialog.close();
    }, [open]);

    return (
        <dialog
            ref={dialogRef}
            aria-labelledby="server-wake-title"
            // Nothing works until the server is up, so Escape doesn't dismiss it.
            onCancel={event => event.preventDefault()}
            className="rs-dialog m-0 h-dvh max-h-none w-full max-w-none bg-canvas text-fg backdrop:bg-canvas"
        >
            {open && (state === 'waking' ? <Waking /> : <Unreachable />)}
        </dialog>
    );
}

/** A starting server usually answers within this; the bar is a bit over half full by then. */
const TYPICAL_START_MS = 20_000;
/** Past this the text admits it's taking longer than usual. */
const SLOW_START_MS = 45_000;

/**
 * A progress bar instead of a skeleton, so a long wait doesn't look like a page that's stuck. The server can't
 * say how far along it is, so the bar follows the clock: it moves quickly at first and slows down as it nears
 * 90%, and the screen simply goes away once the server answers.
 */
function Waking() {
    const [elapsed, setElapsed] = useState(0);
    useEffect(() => {
        const startedAt = Date.now();
        const timer = setInterval(() => setElapsed(Date.now() - startedAt), 250);
        return () => clearInterval(timer);
    }, []);

    const percent = Math.round(90 * (1 - Math.exp(-elapsed / TYPICAL_START_MS)));
    const slow = elapsed >= SLOW_START_MS;

    return (
        <div className="flex h-full flex-col items-center justify-center gap-6 px-6 text-center">
            <LogoMark size={72} />
            <div className="w-full max-w-sm">
                <h1 id="server-wake-title" className="font-display text-2xl font-black tracking-tight">
                    Getting everything ready
                </h1>
                <p className="mt-2 text-sm text-fg-muted">
                    {slow
                        ? 'Taking a bit longer than usual. Hang on, it keeps trying.'
                        : 'Starting up, this usually takes under half a minute.'}
                </p>
                <div
                    role="progressbar"
                    aria-labelledby="server-wake-title"
                    aria-valuemin={0}
                    aria-valuemax={100}
                    aria-valuenow={percent}
                    aria-valuetext={slow ? 'Still starting' : 'Starting'}
                    className="mt-6 h-2 w-full overflow-hidden rounded-full bg-sunken"
                >
                    <div
                        className="h-full rounded-full bg-accent transition-[width] duration-300 ease-out motion-reduce:transition-none"
                        style={{ width: `${percent}%` }}
                    />
                </div>
            </div>
        </div>
    );
}

function Unreachable() {
    const [retrying, setRetrying] = useState(false);
    const retry = () => {
        setRetrying(true);
        void ensureAwake().finally(() => setRetrying(false));
    };
    return (
        <div role="alert" className="flex h-full flex-col items-center justify-center gap-6 px-6 text-center">
            <LogoMark size={72} />
            <div className="max-w-sm">
                <h1 id="server-wake-title" className="font-display text-2xl font-black tracking-tight">
                    The server isn't answering
                </h1>
                <p className="mt-2 text-sm text-fg-muted">
                    It should have started by now. Check your connection, or try again in a few minutes.
                </p>
            </div>
            <Button variant="secondary" onClick={retry} loading={retrying} leftIcon={<RotateCw className="size-4" aria-hidden="true" />}>
                Try again
            </Button>
        </div>
    );
}
