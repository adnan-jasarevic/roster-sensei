import { Component, useEffect, useRef, useState, type ReactNode } from 'react';
import { CircleAlert, RotateCw } from 'lucide-react';
import { isReloadingForNewRelease } from '../lib/reload-on-new-release';
import { LogoMark } from './brand/logo';
import { PageSkeleton } from './page-skeletons';
import { Button } from './ui/button';

interface CrashBoundaryProps {
    /** Shown instead of the children once one of them throws. */
    fallback: ReactNode;
    /** After a crash, a new value shows the children again. Without a crash, changing it does nothing. */
    resetKey?: string;
    children: ReactNode;
}

/** Reporting happens in the root's onCaughtError (error-reporting.ts), so there's nothing to send from here. */
export class CrashBoundary extends Component<CrashBoundaryProps, { crashed: boolean }> {
    state = { crashed: false };

    static getDerivedStateFromError() {
        return { crashed: true };
    }

    componentDidUpdate(previous: CrashBoundaryProps, previousState: { crashed: boolean }) {
        // Only if it had crashed before this change: the change itself can be what made the page crash.
        if (previousState.crashed && this.state.crashed && previous.resetKey !== this.props.resetKey) this.setState({ crashed: false });
    }

    render() {
        return this.state.crashed ? this.props.fallback : this.props.children;
    }
}

function CrashMessage({ icon, children }: { icon: ReactNode; children: ReactNode }) {
    const headingRef = useRef<HTMLHeadingElement>(null);

    useEffect(() => {
        document.title = 'Something went wrong · Roster Sensei';
        // Whatever had focus on the page is gone. Focus that's still somewhere, like the menu, stays there.
        if (document.activeElement === document.body) headingRef.current?.focus();
    }, []);

    return (
        <div role="alert" className="flex max-w-sm flex-col items-center text-center">
            {icon}
            <h1 ref={headingRef} tabIndex={-1} className="mt-6 text-2xl font-black tracking-tight text-fg outline-none">
                Something went wrong
            </h1>
            <p className="mt-2 text-sm text-fg-muted">{children}</p>
            {/* A full reload, not another render: React remembers a page file that failed to load. */}
            <Button className="mt-6" onClick={() => window.location.reload()} leftIcon={<RotateCw className="size-4" aria-hidden="true" />}>
                Reload page
            </Button>
        </div>
    );
}

/** For the whole app. Uses no router, theme or other context, since any of them may be what broke. */
export function AppCrashScreen() {
    return (
        <main className="flex min-h-dvh items-center justify-center bg-canvas px-6 py-14 text-fg">
            <CrashMessage icon={<LogoMark size={72} />}>
                Roster Sensei ran into a problem. Reload the page to carry on. If that doesn't help, try again in a few minutes.
            </CrashMessage>
        </main>
    );
}

/** A reload for a new release has normally replaced the page by now. The user can also cancel it. */
const RELOAD_WAIT_MS = 5000;

/** For one page: the menu around it still works. */
export function PageCrashScreen() {
    const [reloading, setReloading] = useState(isReloadingForNewRelease);

    useEffect(() => {
        if (!reloading) return;
        const timer = setTimeout(() => setReloading(false), RELOAD_WAIT_MS);
        return () => clearTimeout(timer);
    }, [reloading]);

    if (reloading) return <PageSkeleton label="Loading page" />;

    return (
        <div className="flex justify-center px-6 py-14 lg:py-24">
            <CrashMessage
                icon={
                    <span aria-hidden="true" className="flex size-12 items-center justify-center rounded-full bg-danger-soft text-danger">
                        <CircleAlert className="size-6" />
                    </span>
                }
            >
                This page couldn't be shown. Reload it, or open another page from the menu.
            </CrashMessage>
        </div>
    );
}
