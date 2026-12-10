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

function Waking() {
    const seconds = useSecondsSinceMount();
    return (
        <div className="flex h-full flex-col items-center justify-center gap-6 px-6 text-center">
            <LogoMark size={72} className="animate-[rs-pulse_1.6s_ease-in-out_infinite]" />
            <div role="status" className="max-w-sm">
                <h1 id="server-wake-title" className="font-display text-2xl font-black tracking-tight">
                    Waking up the server
                </h1>
                <p className="mt-2 text-sm text-fg-muted">
                    Roster Sensei sleeps when nobody has used it for a while. Starting it again takes about a minute.
                </p>
            </div>
            <p className="text-xs text-fg-muted tabular-nums" aria-hidden="true">{seconds}s</p>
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

function useSecondsSinceMount() {
    const [seconds, setSeconds] = useState(0);
    useEffect(() => {
        const startedAt = Date.now();
        const timer = setInterval(() => setSeconds(Math.floor((Date.now() - startedAt) / 1000)), 1000);
        return () => clearInterval(timer);
    }, []);
    return seconds;
}
