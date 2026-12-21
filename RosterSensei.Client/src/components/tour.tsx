import { useCallback, useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type SyntheticEvent } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { useReducedMotion } from 'framer-motion';
import { ArrowLeft, ArrowRight, Check } from 'lucide-react';
import { cx } from '../lib/cx';
import { Button } from './ui';

/** One stop of a tour. Tours themselves are plain data, kept apart from this component (see lib/tours.ts). */
export interface TourStep {
    /** The page the step is about. The tour opens it first. */
    path?: string;
    /** A CSS selector for the element to point at, like `[data-tour="roster"]`. The first visible match is
     *  used. Without one, or when nothing matches in time, the step shows in the middle of the screen. */
    target?: string;
    title: string;
    body: ReactNode;
}

export interface TourProps {
    steps: readonly TourStep[];
    /** The tour's name for screen readers, e.g. "Guided tour". */
    label: string;
    /** `finished` is true when the last step's button was pressed, false when the tour was skipped. */
    onClose: (finished: boolean) => void;
}

/** Room around the highlighted element, and between it and the card. */
const PADDING = 8;
const GAP = 12;
const EDGE = 12;
/** How long to wait for a step's element, e.g. while its page and data load. */
const FIND_TIMEOUT_MS = 5000;

interface Box {
    top: number;
    left: number;
    width: number;
    height: number;
}

/** The first match that is actually on screen: phones and desktops can show different copies of a control. */
function findTarget(selector: string): HTMLElement | null {
    for (const element of document.querySelectorAll<HTMLElement>(selector)) {
        if (element.getClientRects().length > 0) return element;
    }
    return null;
}

function measure(element: HTMLElement): Box {
    const rect = element.getBoundingClientRect();
    // Clipped to the window, so a tall element (the calendar on a phone) still gets a sensible frame.
    const top = Math.max(rect.top - PADDING, EDGE / 2);
    const bottom = Math.min(rect.bottom + PADDING, window.innerHeight - EDGE / 2);
    const left = Math.max(rect.left - PADDING, EDGE / 2);
    const right = Math.min(rect.right + PADDING, window.innerWidth - EDGE / 2);
    return { top, left, width: Math.max(0, right - left), height: Math.max(0, bottom - top) };
}

/** Where the card goes: under the element if it fits, else above it, else over its lower edge. */
function cardPosition(box: Box | null, cardWidth: number, cardHeight: number) {
    const viewportWidth = window.innerWidth;
    const viewportHeight = window.innerHeight;
    if (!box) {
        return { top: Math.max(EDGE, (viewportHeight - cardHeight) / 2), left: (viewportWidth - cardWidth) / 2 };
    }
    const left = Math.min(Math.max(box.left + box.width / 2 - cardWidth / 2, EDGE), viewportWidth - cardWidth - EDGE);
    if (box.top + box.height + GAP + cardHeight <= viewportHeight - EDGE) return { top: box.top + box.height + GAP, left };
    if (box.top - GAP - cardHeight >= EDGE) return { top: box.top - GAP - cardHeight, left };
    return { top: Math.max(EDGE, viewportHeight - cardHeight - EDGE), left };
}

/**
 * A step-by-step walkthrough that points at parts of the app. It's generic: give it any list of steps.
 * Mount it to start the tour and unmount it in `onClose`.
 *
 * Built on a native modal <dialog>, so the page behind can't be used meanwhile, focus stays in the card
 * and Esc skips the tour. The arrow keys go back and forth. Moves are instant with reduced motion.
 */
export default function Tour({ steps, label, onClose }: TourProps) {
    const navigate = useNavigate();
    const { pathname } = useLocation();
    const reduceMotion = useReducedMotion();
    const dialogRef = useRef<HTMLDialogElement>(null);
    const cardRef = useRef<HTMLDivElement>(null);
    const nextRef = useRef<HTMLButtonElement>(null);
    const titleId = useId();
    const bodyId = useId();

    const [index, setIndex] = useState(0);
    // The element of the current step once found, and where it is on screen. Null shows the card centred.
    const [found, setFound] = useState<{ index: number; element: HTMLElement | null } | null>(null);
    const [box, setBox] = useState<Box | null>(null);
    const [cardSize, setCardSize] = useState({ width: 360, height: 220 });

    const step = steps[index];
    const isLast = index === steps.length - 1;
    const element = found?.index === index ? found.element : null;
    const located = found?.index === index;

    // Open as a modal dialog on mount; close on unmount, putting focus back where it was.
    useLayoutEffect(() => {
        const dialog = dialogRef.current;
        if (!dialog) return;
        const returnTarget = document.activeElement as HTMLElement | null;
        if (!dialog.open) dialog.showModal();
        return () => {
            dialog.close();
            if (returnTarget?.isConnected) returnTarget.focus();
            else document.getElementById('main')?.focus();
        };
    }, []);

    // Each step opens its page, then waits for its element to show up.
    useEffect(() => {
        if (step.path && pathname !== step.path) {
            navigate(step.path);
            return;
        }
        const selector = step.target;
        const startedAt = performance.now();
        let frame = 0;
        const look = () => {
            const match = selector ? findTarget(selector) : null;
            if (!selector || match || performance.now() - startedAt > FIND_TIMEOUT_MS) {
                // A tall element (the calendar, a long list) is shown from its top rather than its middle.
                const tall = !!match && match.getBoundingClientRect().height > window.innerHeight * 0.6;
                match?.scrollIntoView({ block: tall ? 'start' : 'center', inline: 'nearest', behavior: reduceMotion ? 'auto' : 'smooth' });
                setFound({ index, element: match });
                return;
            }
            frame = requestAnimationFrame(look);
        };
        frame = requestAnimationFrame(look);
        return () => cancelAnimationFrame(frame);
    }, [index, step, pathname, navigate, reduceMotion]);

    // Keeps the frame on the element while it scrolls into view, the window resizes or the page reflows.
    useEffect(() => {
        if (!element) return;
        let frame = 0;
        const update = () => {
            cancelAnimationFrame(frame);
            frame = requestAnimationFrame(() => setBox(element.isConnected ? measure(element) : null));
        };
        update();
        const observer = new ResizeObserver(update);
        observer.observe(element);
        window.addEventListener('resize', update);
        document.addEventListener('scroll', update, true);
        return () => {
            cancelAnimationFrame(frame);
            observer.disconnect();
            window.removeEventListener('resize', update);
            document.removeEventListener('scroll', update, true);
        };
    }, [element]);

    // The card's own size decides where it fits.
    useLayoutEffect(() => {
        const card = cardRef.current;
        if (!card) return;
        const observer = new ResizeObserver(() => setCardSize({ width: card.offsetWidth, height: card.offsetHeight }));
        observer.observe(card);
        return () => observer.disconnect();
    }, []);

    // A new step puts focus on its main button, so Enter or Space keeps going.
    useEffect(() => {
        if (located) nextRef.current?.focus({ preventScroll: true });
    }, [located, index]);

    const go = useCallback((next: number) => {
        if (next >= steps.length) onClose(true);
        else if (next >= 0) setIndex(next);
    }, [steps.length, onClose]);

    const handleCancel = (event: SyntheticEvent) => {
        event.preventDefault(); // React state decides when the dialog goes.
        onClose(false);
    };

    const handleKeyDown = (event: KeyboardEvent) => {
        if (event.key === 'ArrowRight') {
            event.preventDefault();
            go(index + 1);
        } else if (event.key === 'ArrowLeft') {
            event.preventDefault();
            go(index - 1);
        }
    };

    const position = cardPosition(element ? box : null, cardSize.width, cardSize.height);
    const moving = reduceMotion ? '' : 'transition-[top,left,width,height] duration-300 ease-out';

    return (
        <dialog
            ref={dialogRef}
            aria-label={label}
            onCancel={handleCancel}
            onKeyDown={handleKeyDown}
            className="fixed inset-0 m-0 h-full max-h-none w-full max-w-none overflow-hidden border-0 bg-transparent p-0 text-fg backdrop:bg-transparent"
        >
            {/* The dimmed page, with a hole over the element the step is about. */}
            {element && box ? (
                <div
                    aria-hidden="true"
                    className={cx('pointer-events-none fixed rounded-lg ring-2 ring-accent', moving)}
                    style={{ top: box.top, left: box.left, width: box.width, height: box.height, boxShadow: '0 0 0 200vmax var(--rs-scrim)' }}
                />
            ) : (
                <div aria-hidden="true" className="fixed inset-0 bg-scrim" />
            )}

            <div
                ref={cardRef}
                role="group"
                aria-roledescription="step"
                aria-labelledby={titleId}
                aria-describedby={bodyId}
                className={cx(
                    'fixed flex w-[min(22.5rem,calc(100vw-1.5rem))] flex-col gap-3 rounded-lg border border-line bg-raised p-5 shadow-overlay',
                    moving,
                    !located && 'invisible',
                )}
                style={{ top: position.top, left: position.left }}
            >
                <p className="text-xs font-semibold tracking-wide text-fg-subtle uppercase tabular-nums">
                    Step {index + 1} of {steps.length}
                </p>
                <h2 id={titleId} className="text-lg font-bold text-fg">{step.title}</h2>
                <div id={bodyId} className="text-sm text-fg-muted">{step.body}</div>

                {/* Progress dots: how far along, at a glance. */}
                <div aria-hidden="true" className="flex gap-1.5 pt-1">
                    {steps.map((_, i) => (
                        <span key={i} className={cx('h-1.5 rounded-full', i === index ? 'w-5 bg-accent' : 'w-1.5 bg-line-strong')} />
                    ))}
                </div>

                <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                    {!isLast ? (
                        <Button variant="ghost" size="sm" onClick={() => onClose(false)}>Skip tour</Button>
                    ) : <span />}
                    <div className="flex gap-2">
                        {index > 0 && (
                            <Button variant="secondary" size="sm" onClick={() => go(index - 1)} leftIcon={<ArrowLeft className="size-4" aria-hidden="true" />}>
                                Back
                            </Button>
                        )}
                        <Button
                            ref={nextRef}
                            size="sm"
                            onClick={() => go(index + 1)}
                            rightIcon={isLast ? <Check className="size-4" aria-hidden="true" /> : <ArrowRight className="size-4" aria-hidden="true" />}
                        >
                            {isLast ? 'Finish' : 'Next'}
                        </Button>
                    </div>
                </div>

                {/* Screen readers hear each new step, as focus stays on the button. */}
                <p role="status" className="sr-only">{located ? `Step ${index + 1} of ${steps.length}: ${step.title}` : ''}</p>
            </div>
        </dialog>
    );
}
