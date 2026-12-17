import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { RotateCw } from 'lucide-react';
import { ensureAwake, getServerState, mightBeAsleep, subscribeServerState } from '../services/server-wake';
import { Logo, LogoMark } from './brand/logo';
import { PageSkeleton } from './page-skeletons';
import { Button, Skeleton } from './ui';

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

/** The app's own layout in skeleton form, so the wait looks like a normal (if slow) page load. */
function Waking() {
    return (
        <div className="flex h-full overflow-hidden">
            <aside aria-hidden="true" className="hidden w-60 shrink-0 flex-col gap-2 border-r border-line bg-surface p-5 lg:flex">
                <Logo className="mb-4" />
                {Array.from({ length: 7 }, (_, index) => <Skeleton key={index} className="h-9 w-full" />)}
            </aside>
            <div className="flex min-w-0 flex-1 flex-col">
                <div aria-hidden="true" className="flex h-16 shrink-0 items-center gap-3 border-b border-line bg-surface px-3 lg:px-6">
                    <LogoMark size={28} className="shrink-0 lg:hidden" />
                    <Skeleton className="h-9 w-48" />
                    <Skeleton className="ml-auto size-9 rounded-full" />
                </div>
                <div className="min-h-0 flex-1 overflow-hidden">
                    <p id="server-wake-title" className="mx-auto w-full max-w-7xl px-4 pt-4 text-sm text-fg-muted sm:px-6 sm:pt-6 lg:px-8 lg:pt-8">
                        Getting everything ready. The first load can take up to a minute.
                    </p>
                    <PageSkeleton label="Loading Roster Sensei" />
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
