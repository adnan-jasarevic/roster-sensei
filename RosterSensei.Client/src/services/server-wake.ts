// The API runs on a free Render instance that goes to sleep after 15 minutes without requests and takes
// about a minute to start again. While it starts, requests just hang, so the app checks /health first
// and shows a "waking up" screen when the answer is slow.
//
//   awake --ensureAwake()--> checking --answer within SLOW_AFTER_MS--> awake
//                                     --slow, or the proxy gives up--> waking --answer--> awake
//                                                                            --MAX_WAIT_MS--> unreachable
//   unreachable --ensureAwake() (Try again)--> checking ...
//
// There's only ever one check running; everyone who asks while it runs waits for the same one.

import { API_BASE_URL } from './api-base-url';
import { isGuest } from './session';

export type ServerState = 'awake' | 'waking' | 'unreachable';

/** How long an answer may take before the waking screen shows. */
export const SLOW_AFTER_MS = 2500;
/** One ping's limit. Render holds the request while it starts, so this is a bit over a cold start. */
const PING_TIMEOUT_MS = 75_000;
/** Pauses between failed pings: every second at first, as a starting server usually answers within half a
 *  minute, then every 3s. */
const RETRY_DELAYS_MS = [...Array<number>(30).fill(1000), 3000];
/** Past this the server is treated as down, and the screen offers a retry instead. */
const MAX_WAIT_MS = 3 * 60_000;
/** Render sleeps after 15 minutes; after 14 without an answer it's worth checking before a request. */
const IDLE_BEFORE_CHECK_MS = 14 * 60_000;

// 502/503/504 come from Render while it can't serve yet, 52x from Cloudflare when the origin doesn't answer.
const GATEWAY_STATUSES = new Set([502, 503, 504, 520, 521, 522, 523, 524]);

export const isGatewayStatus = (status: number) => GATEWAY_STATUSES.has(status);

let state: ServerState = 'awake';
let check: Promise<boolean> | null = null;
let lastAnswerAt = 0;
const listeners = new Set<(state: ServerState) => void>();

function setState(next: ServerState) {
    if (state === next) return;
    state = next;
    for (const listener of listeners) listener(next);
}

export const getServerState = () => state;

/** Calls back on every change; returns the unsubscribe. */
export function subscribeServerState(listener: (state: ServerState) => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

/** Notes that the API just answered, so the next request doesn't need a check first. */
export function markServerAnswered() {
    lastAnswerAt = Date.now();
}

/** True when the API hasn't answered for long enough that it has probably gone to sleep. */
export const mightBeAsleep = () => Date.now() - lastAnswerAt > IDLE_BEFORE_CHECK_MS;

/** Resolves true once the API answers, or false when it hasn't after MAX_WAIT_MS. */
export function ensureAwake(): Promise<boolean> {
    // Guest mode never talks to the server, so there's nothing to wake.
    if (isGuest()) return Promise.resolve(true);
    check ??= waitForServer().finally(() => {
        check = null;
    });
    return check;
}

async function waitForServer(): Promise<boolean> {
    const startedAt = Date.now();
    const slowTimer = setTimeout(() => setState('waking'), SLOW_AFTER_MS);
    try {
        for (let attempt = 0; ; attempt++) {
            if (await ping()) {
                markServerAnswered();
                setState('awake');
                return true;
            }
            setState('waking');
            const pause = RETRY_DELAYS_MS[Math.min(attempt, RETRY_DELAYS_MS.length - 1)];
            if (Date.now() + pause - startedAt > MAX_WAIT_MS) {
                setState('unreachable');
                return false;
            }
            await sleep(pause);
        }
    } finally {
        clearTimeout(slowTimer);
    }
}

/** Any answer from the API itself counts, even an error: only the gateway statuses mean it isn't up. */
async function ping(): Promise<boolean> {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), PING_TIMEOUT_MS);
    try {
        const response = await fetch(`${API_BASE_URL}/health`, { cache: 'no-store', signal: controller.signal });
        return !isGatewayStatus(response.status);
    } catch {
        // Network error or timeout.
        return false;
    } finally {
        clearTimeout(timeout);
    }
}

const sleep = (ms: number) => new Promise<void>(resolve => setTimeout(resolve, ms));

